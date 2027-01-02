// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using FlaUI.Core.AutomationElements;
using FlaUI.Mcp.Core.Errors;
using FlaUI.Mcp.Core.Interaction;
using FlaUI.Mcp.Core.Logging;
using FlaUI.Mcp.Core.Threading;
using FlaUI.UIA3;
using Microsoft.Extensions.Logging;

namespace FlaUI.Mcp.Core.Windows;

public sealed record WindowBounds(int X, int Y, int W, int H);
public sealed record WindowInfo(
    // ⚠ ProcessName is NULLABLE on purpose: null means the owning process could not be determined, and
    // PerceptionPolicy.IsDenied fails CLOSED on it. Do NOT substitute a placeholder here to make a
    // consumer tidier — that is precisely the defect this nullability replaced. Render a display string
    // at the projection (see WindowTools.DesktopListWindows) instead.
    string Title, string? ProcessName, int Pid, bool IsForeground,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WindowBounds? Bounds = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ZOrder = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Handle = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Hint = null);

/// <summary>Result of a focus attempt: whether foreground was actually gained (spec §4.1 — a background
/// process's SetForeground can silently no-op under the foreground-lock), plus the raw target/foreground
/// HWNDs so the tool layer can build a leak-safe currentForeground via ForegroundGate when it wasn't.</summary>
public readonly record struct FocusResult(bool ForegroundGained, IntPtr TargetHwnd, IntPtr ForegroundHwnd);

/// <summary>Best-effort HWND lookup seam. Extracted so attention signals (flash / wait-for-foreground)
/// can depend on just the raw HWND read without a hard dependency on WindowManager itself (WindowManager
/// is only constructible under the Desktop-category test gate — real UIA/STA setup — so a headless unit
/// test needs a narrower seam to fake).</summary>
public interface IHwndSource
{
    bool TryGetHwnd(WindowHandle handle, out IntPtr hwnd);
}

public sealed class WindowManager : IDisposable, IHwndSource
{
    private readonly AutomationDispatcher _dispatcher;
    private readonly UIA3Automation _automation;
    private readonly ConcurrentDictionary<string, Window> _handles = new();
    private readonly ConcurrentDictionary<string, IntPtr> _hwnds = new();
    // Exactly-once invalidation gate + recorded pid. Written UNCONDITIONALLY by every mint path
    // (eager Register AND lazy list-mint) — unlike _handles (a lazy COM cache, absent for a never-read
    // lazy handle) and _hwnds/_watched (best-effort, inside try/catch). So _ids is the only honest gate.
    private readonly ConcurrentDictionary<string, int> _ids = new();
    // Reverse map hwnd -> current wN, so list(includeHandles) polling reuses ids (mint-or-reuse) instead
    // of leaking a fresh handle per call. Populated/cleaned alongside _hwnds.
    private readonly ConcurrentDictionary<IntPtr, string> _byHwnd = new();
    private readonly ConcurrentDictionary<string, Process> _watched = new();
    private int _counter;
    private readonly ILogger? _log;

    /// <summary>Raised when a window handle is invalidated (process exit, close_window, or a
    /// PruneClosedWindows sweep observing a dead HWND). Carries the windowId. Fires at most once per
    /// invalidation and only when tracked state was actually removed. Subscribers must be thread-safe:
    /// this can fire on a ThreadPool thread (via proc.Exited). Subscriber exceptions are swallowed on
    /// the invalidation path (they do NOT propagate to the invalidator).</summary>
    public event Action<string>? WindowInvalidated;

    public WindowManager(AutomationDispatcher dispatcher, ILogger<WindowManager>? logger = null)
    {
        _log = logger;   // set FIRST: nothing below may log before it exists
        _dispatcher = dispatcher;
        // UIA objects must be created on the STA thread that uses them.
        _automation = _dispatcher.RunQueryAsync(() => new UIA3Automation()).GetAwaiter().GetResult();
    }

    public Task<IReadOnlyList<WindowInfo>> ListWindowsAsync() => ListWindowsAsync(false, false);

    public Task<IReadOnlyList<WindowInfo>> ListWindowsAsync(bool includeBounds) => ListWindowsAsync(includeBounds, false);

    public Task<IReadOnlyList<WindowInfo>> ListWindowsAsync(bool includeBounds, bool includeHandles) =>
        _dispatcher.RunQueryAsync<IReadOnlyList<WindowInfo>>(() =>
        {
            PruneClosedWindows(); // Phase 6 backstop: reclaim windows closed w/o a process exit
            // PURE Win32 — no UIA. A UIA Title/ProcessId read on the query STA blocks with no
            // timeout on ANY momentarily-unresponsive desktop window; Win32 GetWindowText does not.
            // includeHandles mints via LazyHandleFor (pure Win32 + dict writes) — still no UIA touch.
            var foreground = GetForegroundWindow();
            var list = new List<WindowInfo>(); int z = 0;
            foreach (var (hwnd, title, pid) in EnumTopLevel())
            {
                WindowBounds? b = null;
                if (includeBounds && GetWindowRect(hwnd, out var r))
                    b = new WindowBounds(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
                string? handle = includeHandles ? LazyHandleFor(hwnd, pid) : null;
                var procName = SafeProcessName(pid);
                list.Add(new WindowInfo(title, procName, pid, hwnd == foreground, b,
                    includeBounds ? z : (int?)null, handle, MultiplexerHint.For(procName)));
                z++;
            }
            return list;
        });

    /// <summary>Run an arbitrary read on the query STA (used by full-desktop capture, which needs an STA hop without a specific window).</summary>
    public Task<T> RunOnQueryAsync<T>(Func<T> func) => _dispatcher.RunQueryAsync(func);

    /// <summary>Fire-and-forget: marshal an action onto the single query STA so it serializes BEHIND any
    /// in-flight query (snapshot/find walk). Used to run RefRegistry.EvictWindow on the SAME thread that
    /// Register/BeginSnapshot run on — restoring RefRegistry's single-STA invariant even when the
    /// invalidation originates off-STA (a proc.Exited ThreadPool callback). The marshaled action
    /// (EvictWindow) only does locked dictionary removals and cannot throw, so the un-awaited task can
    /// never surface an unobserved fault.</summary>
    public void PostToQuerySta(Action action) => _ = _dispatcher.RunQueryAsync(action);

    public Task<WindowHandle> OpenByPidAsync(int pid) =>
        _dispatcher.RunQueryAsync(() =>
        {
            // A just-launched app's top-level window isn't always enumerable the instant the process
            // goes input-idle. Poll briefly so launch->open (and slow-rendering apps under load) don't
            // spuriously fail with "No window for pid".
            var deadline = DateTime.UtcNow.AddSeconds(12);
            IntPtr hwnd;
            while (true)
            {
                hwnd = EnumTopLevel().FirstOrDefault(w => w.Pid == pid).Hwnd;
                if (hwnd != IntPtr.Zero || DateTime.UtcNow >= deadline) break;
                Thread.Sleep(100);
            }
            if (hwnd == IntPtr.Zero)
                throw new ToolException(ToolErrorCode.WindowNotFound,
                    $"No window for pid {pid}.", "re-list windows");
            // Touch UIA only for the ONE resolved target (our app's window — responsive).
            return Register(_automation.FromHandle(hwnd).AsWindow(), pid);
        });

    public Task<T> RunOnWindowAsync<T>(WindowHandle handle, Func<Window, T> func) =>
        _dispatcher.RunQueryAsync(() => func(ResolveWindow(handle)));

    /// <summary>Run a read callback on the query STA with the resolved window AND the Desktop
    /// element (the snapshot engine needs the Desktop to graft owner-process popups, which are
    /// children of the Desktop — not the target window). Reuses the stale-handle guard.</summary>
    public Task<T> RunWithWindowAndDesktopAsync<T>(WindowHandle handle, Func<Window, AutomationElement, T> func) =>
        _dispatcher.RunQueryAsync(() => func(ResolveWindow(handle), _automation.GetDesktop()));

    /// <summary>Resolve a handle to its UIA Window ON THE QUERY STA. Eager handles hit the cached
    /// _handles Window directly (unchanged). A lazily-minted handle (list includeHandles) has no _handles
    /// entry yet: bind it now from the recorded HWND — but ONLY after the M2 Win32 pid-reverify confirms
    /// the HWND still belongs to the recorded pid, so a recycled HWND can never inject UIA into a
    /// different process. Single query STA ⇒ the check-then-bind is race-free and GetOrAdd is safe.</summary>
    /// <summary>Best-effort HWND lookup for a handle WITHOUT binding UIA (pure dict read). Used by the
    /// attention signals (flash / wait-for-foreground), which need only the raw HWND, never a COM Window.
    /// Does NOT run the M2 pid-reverify (the signal is a benign flash/observe, not an input write).</summary>
    public bool TryGetHwnd(WindowHandle handle, out IntPtr hwnd)
        => _hwnds.TryGetValue(handle.Id, out hwnd) && hwnd != IntPtr.Zero;

    /// <summary>The target handle's own process base-name (the app the agent already chose to act on), for the
    /// TTS utterance. Null when unknown. Pure Win32 — no UIA, safe off-STA.</summary>
    public string? TryGetAppName(WindowHandle handle)
    {
        if (!_hwnds.TryGetValue(handle.Id, out var hwnd) || hwnd == IntPtr.Zero) return null;
        GetWindowThreadProcessId(hwnd, out uint pid);
        return SafeProcessName((int)pid); // null for a window that has closed (pid 0)
    }

    /// <summary>GW_OWNER of an HWND (0 if none). Used by the leak rule to detect a modal owned by the exact
    /// target window. Pure Win32.</summary>
    public IntPtr OwnerHwnd(IntPtr hwnd) { try { return GetWindow(hwnd, GW_OWNER); } catch { return IntPtr.Zero; } }
    private const uint GW_OWNER = 4;
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    /// <summary>Cached window caption via Win32 GetWindowText (does NOT block on a hung window). Only ever
    /// consulted for an owner-verified modal (leak rule). Null/empty → null.</summary>
    public string? WindowTitle(IntPtr hwnd)
    {
        try
        {
            int len = GetWindowTextLengthW(hwnd);
            if (len == 0) return null;
            var sb = new StringBuilder(len + 1);
            GetWindowTextW(hwnd, sb, sb.Capacity);
            var s = sb.ToString();
            return string.IsNullOrEmpty(s) ? null : s;
        }
        catch { return null; }
    }

    private Window ResolveWindow(WindowHandle handle)
    {
        if (_handles.TryGetValue(handle.Id, out var cached)) return cached;
        if (!_ids.TryGetValue(handle.Id, out var recordedPid)
            || !_hwnds.TryGetValue(handle.Id, out var hwnd) || hwnd == IntPtr.Zero)
            throw new ToolException(ToolErrorCode.WindowHandleStale,
                $"Handle {handle.Id} is no longer valid.", "re-list windows and re-open");
        GetWindowThreadProcessId(hwnd, out uint curPid);
        if (!HwndStillOwnedBy(recordedPid, (int)curPid))
            throw new ToolException(ToolErrorCode.WindowHandleStale,
                $"Handle {handle.Id} no longer refers to its original window (its HWND was recycled).",
                "re-list windows and re-open");
        var bound = _handles.GetOrAdd(handle.Id, _ => _automation.FromHandle(hwnd).AsWindow());
        // Close the Invalidate-vs-lazy-bind race (AGY-AFTER seat B): a ThreadPool proc.Exited can run
        // Invalidate BETWEEN the _ids check above and this GetOrAdd — consuming the exactly-once gate and
        // clearing _hwnds while _handles was still empty. Our GetOrAdd would then insert an ORPHANED COM
        // wrapper that (a) leaks (the gate is spent, so it is never evicted) AND (b) keeps resolving on the
        // fast _handles path above with NO pid-reverify, silently defeating the invalidation. Re-check the
        // gate after binding: if it is gone, evict our own insert and fail closed. (ids are monotonic /
        // never-reused, so removing our own orphan is unambiguous; TryRemove is idempotent vs Invalidate's.)
        if (!_ids.ContainsKey(handle.Id))
        {
            _handles.TryRemove(handle.Id, out _);
            throw new ToolException(ToolErrorCode.WindowHandleStale,
                $"Handle {handle.Id} was invalidated during resolution.", "re-list windows and re-open");
        }
        return bound;
    }

    public void Invalidate(WindowHandle handle)
    {
        // Exactly-once gate on _ids — the ONLY dict written UNCONDITIONALLY by every mint path (eager
        // Register AND lazy list-mint). ConcurrentDictionary.TryRemove returns true to EXACTLY ONE caller
        // per key, so electing _ids as the sole gate makes WindowInvalidated fire at most once even under
        // concurrent invalidation (proc.Exited racing CloseAsync, or a sweep racing proc.Exited). _handles
        // is now a lazy COM cache (may be absent for a never-read lazy handle); _hwnds/_watched are
        // best-effort — none can serve as the gate. Remove all three unconditionally; do NOT let their
        // removal set `removed`. Capture the hwnd before removing _hwnds so the _byHwnd reverse entry is
        // cleaned (only if it still points at THIS id — a recycled hwnd may already point elsewhere).
        bool removed = _ids.TryRemove(handle.Id, out _);
        _handles.TryRemove(handle.Id, out _);
        if (_hwnds.TryRemove(handle.Id, out var hwnd))
            ((System.Collections.Generic.ICollection<System.Collections.Generic.KeyValuePair<IntPtr, string>>)_byHwnd)
                .Remove(new System.Collections.Generic.KeyValuePair<IntPtr, string>(hwnd, handle.Id));
        if (_watched.TryRemove(handle.Id, out var p))
            try { p.Dispose(); } catch { }
        if (removed)
            // Swallow subscriber faults: this can fire on a raw ThreadPool thread (proc.Exited), where an
            // unhandled exception is process-fatal, and from CloseAsync's finally, where it would mask an
            // in-flight exception. Invalidation-path robustness > surfacing a subscriber bug here.
            try { WindowInvalidated?.Invoke(handle.Id); } catch { }
    }

    /// <summary>Pure liveness decision (no UIA / no instance state beyond the passed pairs) so it is
    /// unit-testable headless: given the tracked (windowId, hwnd) pairs and an aliveness predicate,
    /// return the windowIds whose HWND is gone (IntPtr.Zero, or !isAlive). IntPtr.Zero is dead without
    /// consulting the predicate.</summary>
    internal static IReadOnlyList<string> DeadWindowIds(
        IReadOnlyCollection<KeyValuePair<string, IntPtr>> tracked, Func<IntPtr, bool> isAlive)
    {
        var dead = new List<string>();
        foreach (var (id, hwnd) in tracked)
            if (hwnd == IntPtr.Zero || !isAlive(hwnd))
                dead.Add(id);
        return dead;
    }

    /// <summary>Best-effort memory hygiene: invalidate any tracked handle whose HWND is no longer a live
    /// window (user/app closed it without a process exit, so neither proc.Exited nor CloseAsync fired).
    /// Routes each dead id through Invalidate, so _handles/_hwnds/_watched AND (via the WindowInvalidated
    /// event) RefRegistry are all reclaimed on one path. Pure Win32 (IsWindow) + ConcurrentDictionary ops
    /// — needs no STA, safe to call off the query STA. Snapshots _hwnds first so the Invalidate-driven
    /// TryRemove inside the loop can't corrupt the enumeration. <paramref name="isAlive"/> is injectable
    /// for tests (default = <see cref="IsLive"/>: IsWindow, except that the Windows 11 tray overflow window
    /// survives hidden when it closes, so it counts as closed when it is not visible).</summary>
    internal void PruneClosedWindows(Func<IntPtr, bool>? isAlive = null)
    {
        isAlive ??= IsLive;
        foreach (var id in DeadWindowIds(_hwnds.ToArray(), isAlive))
            Invalidate(new WindowHandle(id));
    }

    /// <summary>Reuse a cached handle for an enumerated (hwnd,pid) only when the cached id's recorded pid
    /// equals the currently-enumerated pid. A mismatch means the OS recycled the HWND integer to a
    /// DIFFERENT process, so a fresh id must be minted. 0 means "no such window" and never matches. Pure/headless.</summary>
    internal static bool CanReuseHandle(int cachedPid, int enumeratedPid) => cachedPid > 0 && cachedPid == enumeratedPid;

    /// <summary>M2 pure identity check for lazy resolution: the HWND recorded at mint time must still
    /// belong to the recorded pid before UIA binds to it (a recycled HWND may now host a different,
    /// possibly sensitive process). The live GetWindowThreadProcessId read is the caller's; this is the
    /// pure decision. currentPidForHwnd==0 (dead/invalid hwnd) never matches, not even a recorded 0.</summary>
    internal static bool HwndStillOwnedBy(int recordedPid, int currentPidForHwnd) =>
        recordedPid > 0 && currentPidForHwnd == recordedPid;

    internal WindowHandle Register(Window window, int pid)
    {
        var id = $"w{Interlocked.Increment(ref _counter)}";
        _ids[id] = pid;                 // unconditional gate/identity write (mirrors the lazy mint site)
        _handles[id] = window;
        IntPtr hwnd = IntPtr.Zero;
        try
        {
            hwnd = window.Properties.NativeWindowHandle.ValueOrDefault;
            _hwnds[id] = hwnd;
            if (hwnd != IntPtr.Zero) _byHwnd[hwnd] = id;
        }
        catch { /* no hwnd */ }
        TryWatchProcessExit(id, pid);
        EmitBind(id, hwnd, pid);
        return new WindowHandle(id);
    }

    /// <summary>Lazy handle for `list includeHandles` (fork 1a). Reuse the existing wN for this HWND when
    /// its recorded pid still matches (same live window); else mint a fresh wN — first sight, or the HWND
    /// was recycled (drop the stale id first so refs/watches/wakes for the gone window are reclaimed).
    /// PURE Win32 + dict writes, NO UIA touch, so ListWindowsAsync stays non-blocking; the UIA Window is
    /// bound later, lazily, by ResolveWindow (with the M2 pid-reverify). Populates _hwnds so
    /// PruneClosedWindows reclaims this handle if its window closes without a process exit. Runs on the
    /// query STA (called from inside ListWindowsAsync).</summary>
    internal string LazyHandleFor(IntPtr hwnd, int pid)
    {
        if (_byHwnd.TryGetValue(hwnd, out var existing)
            && _ids.TryGetValue(existing, out var cachedPid)
            && CanReuseHandle(cachedPid, pid))
            return existing;
        // Recycled (stale id bound to this hwnd but a different pid): reclaim the gone window's state.
        if (existing is not null) Invalidate(new WindowHandle(existing));
        var id = $"w{Interlocked.Increment(ref _counter)}";
        _ids[id] = pid;
        _hwnds[id] = hwnd;
        _byHwnd[hwnd] = id;
        TryWatchProcessExit(id, pid);
        EmitBind(id, hwnd, pid);
        return id;
    }

    // spec §5.2 window.bind: gives `wN` a post-mortem meaning. Win32 only (WindowTitle does not block on a
    // hung window); the title is UI text, masked by the provider by THIS window's own process.
    private void EmitBind(string id, IntPtr hwnd, int pid) =>
        LogEvent.Emit(_log, LogLevel.Information, "window.bind",
            LogEvent.F("handle", id), LogEvent.F("hwnd", hwnd.ToInt64()), LogEvent.F("pid", pid),
            LogEvent.F("process", SafeProcessName(pid)),
            LogEvent.Ui("title", hwnd == IntPtr.Zero ? null : WindowTitle(hwnd)));

    // spec §5.2 focus.attempt. Foreground fields only when focus was NOT gained (that is the diagnostic case).
    internal void EmitFocus(WindowHandle handle, FocusResult r)
    {
        if (r.ForegroundGained)
        {
            LogEvent.Emit(_log, LogLevel.Information, "focus.attempt", LogEvent.F("target", handle.Id), LogEvent.F("gained", true));
            return;
        }
        GetWindowThreadProcessId(r.ForegroundHwnd, out uint fgPid);
        LogEvent.Emit(_log, LogLevel.Information, "focus.attempt",
            LogEvent.F("target", handle.Id), LogEvent.F("gained", false),
            LogEvent.F("fgHwnd", r.ForegroundHwnd.ToInt64()),
            LogEvent.F("fgHandle", _byHwnd.TryGetValue(r.ForegroundHwnd, out var fgId) ? fgId : null),
            LogEvent.F("fgProcess", fgPid == 0 ? null : SafeProcessName((int)fgPid)));
    }

    // spec §5.2 action.blocked: the window that holds the foreground when an action hangs is usually the
    // modal that blocked it. Win32 only; observed here because the dispatcher's AwaitWithTimeout is static
    // and does not know the window.
    internal async Task<T> ObserveBlockedAsync<T>(Task<T> work)
    {
        try { return await work.ConfigureAwait(false); }
        catch (ToolException ex) when (ex.Code == ToolErrorCode.ActionBlockedPending)
        {
            var fg = GetForegroundWindow();
            uint pid = 0;
            if (fg != IntPtr.Zero) GetWindowThreadProcessId(fg, out pid);
            LogEvent.Emit(_log, LogLevel.Warning, "action.blocked",
                LogEvent.F("fgHwnd", fg.ToInt64()),
                LogEvent.F("fgHandle", fg != IntPtr.Zero && _byHwnd.TryGetValue(fg, out var id) ? id : null),
                LogEvent.F("fgProcess", pid == 0 ? null : SafeProcessName((int)pid)),
                LogEvent.Ui("fgTitle", fg == IntPtr.Zero ? null : WindowTitle(fg)));
            throw;
        }
    }

    /// <summary>B2: mint (or reuse) a wN for an arbitrary HWND on the query STA — the tray tools' path to a
    /// handle for `Shell_TrayWnd` / the overflow window, which EnumTopLevel never lists (untitled).</summary>
    internal Task<string> MintHandleAsync(IntPtr hwnd, int pid)
        => _dispatcher.RunQueryAsync(() => LazyHandleFor(hwnd, pid));

    /// <summary>B2: run a read on the query STA against an element bound from a raw HWND (no handle needed).
    /// Same STA, same automation as every other read; the caller must not retain the element.</summary>
    internal Task<T> RunOnHwndAsync<T>(IntPtr hwnd, Func<AutomationElement, T> func)
        => _dispatcher.RunQueryAsync(() => func(_automation.FromHandle(hwnd)));

    private static bool IsLive(IntPtr h) => IsLiveWindow(IsWindow(h), ClassNameOf(h), IsWindowVisible(h));

    /// <summary>Pure liveness decision. The Windows 11 tray overflow window (class literal shared with
    /// TrayMenuClassifier.OverflowClass; not referenced here to keep Windows free of a Tray dependency) is
    /// hidden, not destroyed, when the overflow closes, so IsWindow stays true: treat it as closed when not
    /// visible. Any other existing window stays live even when hidden.</summary>
    internal static bool IsLiveWindow(bool isWindow, string? className, bool isVisible)
        => isWindow && !(className == "TopLevelWindowForOverflowXamlIsland" && !isVisible);

    /// <summary>SPEC B2 §1.1: the taskbar and its overflow are never closed, minimized or resized through a
    /// handle. Sending `Shell_TrayWnd` a close request is the classic way to raise "Shut Down Windows". Keyed
    /// on the window CLASS so a tray handle obtained any way is covered. Pure, headless-testable.</summary>
    internal static bool IsTrayWindowClass(string? className)
        => className is "Shell_TrayWnd" or "TopLevelWindowForOverflowXamlIsland";

    internal static void RefuseIfTrayWindow(string? className, string verb)
    {
        if (IsTrayWindowClass(className))
            throw new ToolException(ToolErrorCode.ElementNotActionable,
                $"the taskbar cannot be {verb}: this handle is bound to the system tray.",
                "use desktop_tray_action for tray icons; the taskbar is not a window you close");
    }

    private static string ClassNameOf(IntPtr hwnd)
    {
        var sb = new StringBuilder(64);
        return GetClassNameW(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : string.Empty;
    }

    private void TryWatchProcessExit(string id, int pid)
    {
        if (pid <= 0) return; // 0 would open the Idle process
        try
        {
            var proc = Process.GetProcessById(pid);
            proc.EnableRaisingEvents = true;
            proc.Exited += (_, _) => Invalidate(new WindowHandle(id));
            _watched[id] = proc;
        }
        catch { /* process already gone; next RunOnWindow surfaces WindowHandleStale */ }
    }

    /// <summary>NULL when the owning process cannot be determined — never a placeholder.
    ///
    /// ⚠⚠ THIS USED TO RETURN THE LITERAL STRING "unknown", AND THAT SENTINEL WAS A LEAK. "unknown" is not
    /// on WindowsAppPolicy's credential store list, so DenylistedWindowsVisibleAsync asked IsDenied("unknown"),
    /// got FALSE, and ScreenshotTools let a FULL-DESKTOP CAPTURE proceed — photographing a credential-store
    /// window whose process merely could not be resolved. The fail-closed handling of an unknown process
    /// never reached this path, because the placeholder had already disguised "I could not determine" as a
    /// determined answer before any policy saw it.
    ///
    /// A policy must never be able to mistake "could not determine" for a value. Display-facing callers
    /// render their own "unknown" at the projection; policy-facing callers get the truth.</summary>
    private static string? SafeProcessName(int pid)
        => FlaUI.Mcp.Core.Perception.ProcessIdentity.OfPid(pid);

    // ── Win32 top-level window enumeration ────────────────────────────────────────────────
    // A UIA Title/ProcessId read (the old GetDesktop().FindAllChildren() path) on the query STA
    // blocks with NO timeout on ANY momentarily-unresponsive desktop window. GetWindowText, by
    // MSDN design, does NOT block on a hung window of another process (it returns the cached
    // caption). So we enumerate/match via pure Win32 and touch UIA only for the ONE resolved
    // target window (via FromHandle).
    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr extraData);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLengthW(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hwnd, StringBuilder buffer, int maxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hwnd, StringBuilder buffer, int maxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    private const uint GA_ROOT = 2;

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    /// <summary>True for a window that perception must never surface — currently only the intent-overlay's
    /// sentinel class (spec §5.4). Extracted so the enum filter is unit-testable without a live window.</summary>
    public static bool ShouldSkipTopLevel(string className) =>
        string.Equals(className, FlaUI.Mcp.Core.Interaction.OverlaySentinel.ClassName, System.StringComparison.Ordinal);

    /// <summary>Enumerate visible, titled top-level windows via pure Win32 — never blocks on an
    /// unresponsive window of another process (unlike a UIA Title read). Mirrors the old filter
    /// (visible + non-empty title).</summary>
    private static List<(IntPtr Hwnd, string Title, int Pid)> EnumTopLevel()
    {
        var result = new List<(IntPtr, string, int)>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            int len = GetWindowTextLengthW(hwnd);
            if (len == 0) return true; // mirrors the old !string.IsNullOrEmpty(w.Title) filter
            var sb = new StringBuilder(len + 1);
            GetWindowTextW(hwnd, sb, sb.Capacity);
            var title = sb.ToString();
            if (string.IsNullOrEmpty(title)) return true;
            var clsSb = new StringBuilder(64);
            GetClassNameW(hwnd, clsSb, clsSb.Capacity);
            if (ShouldSkipTopLevel(clsSb.ToString())) return true; // skip the intent overlay (spec §5.4)
            GetWindowThreadProcessId(hwnd, out uint pid);
            result.Add((hwnd, title, (int)pid));
            return true;
        }, IntPtr.Zero);
        return result;
    }

    public async Task<(WindowHandle handle, int pid)> LaunchAppAsync(string path, string? args, int timeoutMs)
    {
        // Snapshot all existing PIDs before launch so we can detect newly spawned ones
        // (needed for apps like Win11 Notepad that delegate to a host process under a different PID).
        // The launched exe's base name (e.g. "notepad"), used to attach only to a window
        // owned by the app we actually started — not the first unrelated window that opens.
        var expectedProcessName = Path.GetFileNameWithoutExtension(path);

        var preExisting = Process.GetProcesses();
        var preExistingPids = preExisting.Select(p => p.Id).ToHashSet();

        // Captured UP FRONT, and that timing is the point. A single-instance app hands the launch off
        // to its ambient process and exits, so the window that appears belongs to a PRE-EXISTING pid
        // and both eligibility branches below correctly reject it — the loop then starves. Deciding
        // this at the throw site instead would re-enumerate a desktop that may no longer contain the
        // ambient instance, degrading the diagnostic to the generic message in exactly the case it
        // exists to explain.
        // The NAMES, not a pre-computed verdict, are what get handed to the throw builder: that keeps
        // the match decision inside the unit-tested function instead of leaving a bare bool at the
        // call site that a later edit could hardcode while every test stayed green.
        var preExistingProcessNames = preExisting.Select(SafeProcessNameOf).ToArray();

        Process proc;
        try
        {
            var psi = new ProcessStartInfo(path) { UseShellExecute = true };
            if (!string.IsNullOrEmpty(args)) psi.Arguments = args;
            proc = Process.Start(psi)
                   ?? throw new ToolException(ToolErrorCode.LaunchTimeout, $"Failed to start {path}.", "verify the path");
        }
        catch (ToolException) { throw; }
        catch (Exception ex)
        {
            throw new ToolException(ToolErrorCode.LaunchTimeout, $"Could not launch {path}: {ex.Message}", "verify the path");
        }

        try { proc.WaitForInputIdle(Math.Min(timeoutMs, 5000)); } catch { /* console/no message loop */ }

        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            // First try the exact launched PID.
            var handle = await TryOpenByPidQuiet(proc.Id);
            if (handle is { } h) return (h, proc.Id);

            // Also scan NEW pids whose process name matches the launched exe (e.g. Win11
            // Notepad's host spawns the real editor under a different PID with the same name).
            // Matching by name avoids grabbing an unrelated window that opened mid-launch.
            var result = await TryOpenByMatchingNewPidQuiet(preExistingPids, expectedProcessName);
            if (result is { } r) return r;

            await Task.Delay(150);
        }
        throw LaunchTimeoutFor(path, expectedProcessName, timeoutMs, preExistingProcessNames);
    }

    /// <summary>Builds the LaunchTimeout thrown when the wait loop starves. Pure, so the DECISION and
    /// the wording are unit-tested together and headlessly: the backlog entry this closes
    /// (launch-starves-on-ambient-single-instance) argued that an end-to-end test would pin a THIRD
    /// PARTY's single-instance behaviour — VS Code's IPC hand-off, Notepad's tabbing — and would go
    /// green when Microsoft changed a launcher rather than when we fixed the wording.
    /// Takes the pre-existing process NAMES rather than a ready-made bool, so the match runs inside the
    /// tested function. Matching via LaunchedWindowMatcher — the SAME matcher as the eligibility filter
    /// — so the explanation can never claim a cause the filter would not actually have hit.</summary>
    internal static ToolException LaunchTimeoutFor(
        string path, string expectedProcessName, int timeoutMs,
        IEnumerable<string> preExistingProcessNames)
    {
        bool ambientInstanceWasRunning = preExistingProcessNames
            .Any(n => LaunchedWindowMatcher.IsExpectedApp(expectedProcessName, n));

        if (!ambientInstanceWasRunning)
            return new ToolException(ToolErrorCode.LaunchTimeout,
                $"{path} started but showed no titled window within {timeoutMs} ms.",
                "increase timeoutMs or check for a splash screen");

        // Say ONLY what is known, and mark the rest as inference. What the code can prove: an instance
        // of this name was already running, and no ELIGIBLE window appeared. What it cannot prove is
        // that a window appeared at all — an immediate post-start failure (bad arguments, say) is
        // indistinguishable from a single-instance hand-off from in here, since the process we started
        // exits promptly either way. An earlier draft asserted the hand-off as fact, which would have
        // sent a caller hunting an instance-isolation problem when their real problem was a typo in
        // args: the same confidently-wrong attribution this whole change exists to remove.
        return new ToolException(ToolErrorCode.LaunchTimeout,
            $"'{expectedProcessName}' was ALREADY running when this launch began, and only the pid we " +
            $"started — or a NEW pid of the same name — is eligible to attach; no such window appeared " +
            $"within {timeoutMs} ms. LIKELY cause: a single-instance app hands the launch to its " +
            $"existing process and exits, so its window belongs to a pre-existing pid and is refused BY " +
            $"DESIGN — in which case no timeout can help. But a launch that failed for an unrelated " +
            $"reason looks identical from here, so rule that out too.",
            "attach to the running instance with desktop_open_window by:pid|title instead of launching; " +
            "or verify the arguments actually start a window; or pass instance-isolating arguments " +
            "(Chromium/Electron: a fresh --user-data-dir plus --new-window). Note a pristine profile " +
            "shows FIRST-RUN UI — trust prompts, welcome tabs, extension toasts — which changes the node " +
            "count, so isolation alone trades one nondeterminism for another unless first-run is " +
            "suppressed too.");
    }

    private static string SafeProcessNameOf(Process p)
    {
        try { return p.ProcessName; } catch { return "unknown"; }
    }

    private Task<WindowHandle?> TryOpenByPidQuiet(int pid) =>
        _dispatcher.RunQueryAsync<WindowHandle?>(() =>
        {
            var hwnd = EnumTopLevel().FirstOrDefault(w => w.Pid == pid).Hwnd;
            return hwnd == IntPtr.Zero
                ? (WindowHandle?)null
                : Register(_automation.FromHandle(hwnd).AsWindow(), pid);
        });

    private Task<(WindowHandle handle, int pid)?> TryOpenByMatchingNewPidQuiet(
        HashSet<int> preExistingPids, string expectedProcessName) =>
        _dispatcher.RunQueryAsync<(WindowHandle, int)?>(() =>
        {
            foreach (var (hwnd, _, pid) in EnumTopLevel())
            {
                if (preExistingPids.Contains(pid)) continue;
                if (!LaunchedWindowMatcher.IsExpectedApp(expectedProcessName, SafeProcessName(pid))) continue;
                return (Register(_automation.FromHandle(hwnd).AsWindow(), pid), pid);
            }
            return ((WindowHandle, int)?)null;
        });

    public Task<WindowHandle> OpenByTitleAsync(string title) =>
        _dispatcher.RunQueryAsync(() =>
        {
            var matches = EnumTopLevel().Where(w => w.Title == title).ToList();
            if (matches.Count == 0)
                throw new ToolException(ToolErrorCode.WindowNotFound, $"No window titled '{title}'.", "re-list windows");
            if (matches.Count > 1)
            {
                var candidates = string.Join("; ", matches.Select(m => $"pid={m.Pid} hwnd={m.Hwnd}"));
                throw new ToolException(ToolErrorCode.AmbiguousMatch,
                    $"{matches.Count} windows titled '{title}': {candidates}",
                    "re-open by:pid using one of the listed pids");
            }
            var match = matches[0];
            return Register(_automation.FromHandle(match.Hwnd).AsWindow(), match.Pid);
        });

    /// <summary>Run a callback on a transient ACTION STA with the window and Desktop resolved
    /// by that thread's OWN automation (via the cached HWND) — so no query-STA COM object is
    /// marshaled across apartments. Used by all state-changing pattern actions.</summary>
    public Task<T> RunOnWindowActionAsync<T>(
        WindowHandle handle, Func<AutomationElement, AutomationElement, T> func, int timeoutMs)
    {
        if (!_hwnds.TryGetValue(handle.Id, out var hwnd) || hwnd == IntPtr.Zero)
            throw new ToolException(ToolErrorCode.WindowHandleStale,
                $"Handle {handle.Id} is no longer valid.", "re-list windows and re-open");
        // Capture the pid recorded at mint time for the M2 reverify done on the action STA below. If _ids
        // has no entry the handle was invalidated (its gate is gone) — fail closed.
        if (!_ids.TryGetValue(handle.Id, out var recordedPid))
            throw new ToolException(ToolErrorCode.WindowHandleStale,
                $"Handle {handle.Id} is no longer valid.", "re-list windows and re-open");
        var work = _dispatcher.RunActionAsync(() =>
        {
            // M2 on the WRITE path (mirrors ResolveWindow's read-path guard): reverify the HWND still
            // belongs to the recorded pid IMMEDIATELY before binding UIA and acting on it. An HWND is
            // immutably owned by its creating process for the window's lifetime, so a differing current
            // owner pid proves the OS destroyed the original window and recycled the integer to a DIFFERENT
            // (possibly sensitive) process — acting on it would be cross-process injection. Lazy handles are
            // held/reused across long gaps, widening this recycle window, so the action path must guard it
            // too, not just the read path. Pure-Win32, no false-positive for a live window. A dead hwnd
            // yields curPid 0, which never matches a real recordedPid → fail closed. Run here (action STA,
            // right before FromHandle) to minimize the check-to-bind TOCTOU.
            GetWindowThreadProcessId(hwnd, out uint curPid);
            if (!HwndStillOwnedBy(recordedPid, (int)curPid))
                throw new ToolException(ToolErrorCode.WindowHandleStale,
                    $"Handle {handle.Id} no longer refers to its original window (its HWND was recycled).",
                    "re-list windows and re-open");
            using var automation = new UIA3Automation();
            var win = automation.FromHandle(hwnd);
            var desktop = automation.GetDesktop();
            return func(win, desktop);
        }, timeoutMs);
        return _log is null ? work : ObserveBlockedAsync(work);
    }

    public Task<bool> FocusAsync(WindowHandle handle) =>
        RunOnWindowAsync(handle, w =>
        {
            w.Focus(); w.SetForeground();
            IntPtr hwnd = IntPtr.Zero;
            try { hwnd = w.Properties.NativeWindowHandle.ValueOrDefault; } catch { }
            // Under the foreground-lock a background process's SetForeground can silently no-op; report the
            // truth so the agent sees the ceiling instead of assuming success.
            return hwnd != IntPtr.Zero && GetForegroundWindow() == hwnd;
        });

    /// <summary>Focus + report the truth for the tool layer (spec §4.1): the gained bool PLUS the raw HWNDs so
    /// the tool can build the leak-safe currentForeground. Runs on the query STA like FocusAsync.</summary>
    public Task<FocusResult> FocusWithWhyNotAsync(WindowHandle handle) =>
        RunOnWindowAsync(handle, w =>
        {
            w.Focus(); w.SetForeground();
            IntPtr hwnd = IntPtr.Zero;
            try { hwnd = w.Properties.NativeWindowHandle.ValueOrDefault; } catch { }
            var fg = GetForegroundWindow();
            var result = new FocusResult(hwnd != IntPtr.Zero && fg == hwnd, hwnd, fg);
            EmitFocus(handle, result);
            return result;
        });

    public Task<(WindowHandle Handle, string Title, int Pid)?> ResolveFocusedWindowAsync() =>
        _dispatcher.RunQueryAsync<(WindowHandle, string, int)?>(() =>
        {
            var focused = _automation.FocusedElement();
            if (focused is null) return null;
            IntPtr hwnd = IntPtr.Zero;
            try { hwnd = focused.Properties.NativeWindowHandle.ValueOrDefault; } catch { }
            // True top-level window via Win32 GA_ROOT; fall back to the foreground window
            // (a focused element is always in it) when the element exposes no own HWND.
            hwnd = hwnd != IntPtr.Zero ? GetAncestor(hwnd, GA_ROOT) : GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return null;
            // The WINDOW's owner, not the focused element's: in Calculator those are two programs, and every later
            // action compares the recorded number with the window's owner.
            GetWindowThreadProcessId(hwnd, out uint owner);
            if (owner == 0) return null; // closed meanwhile
            int pid = (int)owner;
            var root = _automation.FromHandle(hwnd).AsWindow();

            // A5: `title` is the OWNING WINDOW's title. It used to be `focused.Properties.Name` — the
            // focused ELEMENT's Name, i.e. element content, published as `window.title` with no classifier
            // touchpoint. Win32 first, for the reason this file already documents at :340: a UIA property
            // read on the query STA can block with NO timeout on an unresponsive window; GetWindowText
            // cannot.
            string title = WindowTitle(hwnd) ?? "";

            // Some frameworks draw their own title bar, leaving the Win32 caption empty while the visible
            // title exists only in the UIA tree; returning empty there would silently blind the agent to
            // those windows' titles. The WINDOW ROOT's Name IS the window's title — this is NOT a return to
            // the defect above, which read the FOCUSED ELEMENT's Name. It is ordered second because it is
            // the slower, blockable source, not because it is the wrong one.
            //
            // ⚠ EXCEPTION-GUARDED DELIBERATELY: this is a cross-process COM call and throws on an
            // unresponsive or tearing-down window. Unguarded, a harmless captionless window would crash
            // desktop_get_focused_element outright — reintroducing the exact unhandled-UIA failure mode that
            // moving to GetWindowText exists to escape. A throw degrades to an empty title, as an empty read
            // does.
            if (title.Length == 0) { try { title = root.Properties.Name.ValueOrDefault ?? ""; } catch { } }

            var handle = Register(root, pid);
            return (handle, title, pid);
        });

    /// <summary>The owning process base-name + class of the CURRENT UIA focused element (for the no-ref
    /// foreground-key deny-list — classify the element that will actually receive the keystroke, not just
    /// its host window). Null if nothing is focused. Read on the query STA like ResolveFocusedWindowAsync.</summary>
    public Task<(int Pid, string? Process, string? Class)?> ResolveFocusedIdentityAsync() =>
        _dispatcher.RunQueryAsync<(int, string?, string?)?>(() =>
        {
            var focused = _automation.FocusedElement();
            if (focused is null) return null;
            string? cls = null;
            int pid = FlaUI.Mcp.Core.Perception.ProcessIdentity.PidOfElement(focused);
            var proc = SafeProcessName(pid);
            try { cls = focused.Properties.ClassName.ValueOrDefault; } catch { }
            return (pid < 0 ? 0 : pid, proc, cls);
        });

    public async Task CloseAsync(WindowHandle handle)
    {
        if (_hwnds.TryGetValue(handle.Id, out var guardHwnd) && guardHwnd != IntPtr.Zero)
            RefuseIfTrayWindow(ClassNameOf(guardHwnd), "closed, minimized or resized");
        try
        {
            await RunOnWindowAsync(handle, w =>
            {
                // Capture the target's hwnd + whether it OWNS the OS foreground BEFORE closing it, so we
                // can heal the keyboard-focus orphan that closing the foreground window causes: this server
                // is a BACKGROUND process, so Windows' auto-activation of the next window is unreliable
                // under foreground-lock and the human's keystrokes land nowhere until they click a window.
                IntPtr hwnd = IntPtr.Zero;
                try { hwnd = w.Properties.NativeWindowHandle.ValueOrDefault; } catch { }
                bool wasForeground = hwnd != IntPtr.Zero && GetForegroundWindow() == hwnd;
                w.Close();
                if (wasForeground) RestoreForegroundAfterCollapse(hwnd, () => !IsWindow(hwnd));
                return true;
            });
        }
        catch (ToolException) { /* already gone */ }
        finally { Invalidate(handle); }
    }

    /// <summary>Run a window transform (maximize|minimize|restore) with session hygiene: minimizing the
    /// OS-foreground window orphans keyboard focus the same way closing it does (background process +
    /// foreground-lock), so capture foreground ownership BEFORE and restore it AFTER via the shared healer.
    /// maximize/restore keep the window foreground, so they are pass-through.</summary>
    public Task<bool> WindowTransformAsync(WindowHandle handle, string action, int timeoutMs) =>
        RunOnWindowActionAsync(handle, (winEl, _) =>
        {
            RefuseIfTrayWindow(ClassNameOf(winEl.Properties.NativeWindowHandle.ValueOrDefault), "minimized, maximized or resized");
            var w = winEl.AsWindow();
            bool minimizing = string.Equals(action?.Trim(), "minimize", StringComparison.OrdinalIgnoreCase);
            IntPtr hwnd = IntPtr.Zero;
            bool wasForeground = false;
            if (minimizing)
            {
                try { hwnd = w.Properties.NativeWindowHandle.ValueOrDefault; } catch { }
                wasForeground = hwnd != IntPtr.Zero && GetForegroundWindow() == hwnd;
            }
            Interactor.WindowTransform(w, action!);
            // A minimized window still exists (IsWindow stays true), so the "collapsed" tell is that it has
            // yielded the foreground — NOT !IsWindow.
            if (minimizing && wasForeground)
                RestoreForegroundAfterCollapse(hwnd, () => GetForegroundWindow() != hwnd);
            return true;
        }, timeoutMs);

    /// <summary>Best-effort keyboard-focus restoration after the OS-foreground window COLLAPSES (is closed
    /// or minimized). The Win32 foreground-lock only relaxes once the window stops being a valid foreground,
    /// so spin-wait (bounded) for <paramref name="hasCollapsed"/> before claiming foreground for the next
    /// Z-ordered top-level. Runs on the caller's STA; pure Win32 (no UIA). NEVER throws (the transform has
    /// already succeeded, so a failed refocus must not surface as an error). No AttachThreadInput
    /// (deadlock-prone against a thread hanging during shutdown).</summary>
    private void RestoreForegroundAfterCollapse(IntPtr collapsedHwnd, Func<bool> hasCollapsed)
    {
        try
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(500);
            while (!hasCollapsed() && DateTime.UtcNow < deadline) Thread.Sleep(25);
            // No-steal guard (AGY-AFTER plan-review): only restore if we are ACTUALLY orphaned — foreground
            // is null, or still the collapsing window. If some OTHER window already holds it (human clicked
            // away mid-wait, or the OS reactivated a good window), leave it — never yank focus off the
            // human's deliberate choice.
            var current = GetForegroundWindow();
            if (current != IntPtr.Zero && current != collapsedHwnd) return;
            var next = PickForegroundFallback(EnumTopLevel(), collapsedHwnd);
            if (next != IntPtr.Zero) SetForegroundWindow(next);
        }
        catch { /* focus restoration is best-effort; the window is already collapsed */ }
    }

    /// <summary>Pick the window to give foreground after a close: the first Z-ordered top-level that is
    /// NOT the one we just closed. <see cref="EnumTopLevel"/> already filters to visible, titled,
    /// non-sentinel windows in Z-order (Alt+Tab parity), so this only has to drop the closed hwnd. Pure
    /// over its input (no Win32) -> headless-testable.</summary>
    internal static IntPtr PickForegroundFallback(IReadOnlyList<(IntPtr Hwnd, string Title, int Pid)> zorder, IntPtr closedHwnd)
    {
        foreach (var w in zorder)
            if (w.Hwnd != closedHwnd) return w.Hwnd;
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var p in _watched.Values) try { p.Dispose(); } catch { }
        _dispatcher.RunQueryAsync(() => _automation.Dispose()).GetAwaiter().GetResult();
    }
}
