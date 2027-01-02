// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

// src/FlaUI.Mcp.Server/Tools/FindTextTools.cs  (desktop_find_text; desktop_wait_for_text added in Task 11)
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using FlaUI.Mcp.Core.Attention;
using FlaUI.Mcp.Core.Errors;
using FlaUI.Mcp.Core.Interaction;
using FlaUI.Mcp.Core.Perception;
using FlaUI.Mcp.Core.Vision;
using FlaUI.Mcp.Core.Windows;
using ModelContextProtocol.Server;
using FlaUI.Mcp.Core.Logging;

namespace FlaUI.Mcp.Server.Tools;

/// <summary>Prong B MCP surface (§3/§6): OCR a window/region and return every text run matching a query with
/// coordinates in BOTH physical screen px and desktop_click_at window-fractions. ReadOnly + lease-exempt.
/// Also hosts desktop_wait_for_foreground (SP-A T8) — grouped with the other DesktopWaitFor* siblings for
/// naming consistency, even though its deps (foreground waiter/attention/window manager) differ from OCR.</summary>
[McpServerToolType]
public sealed class FindTextTools
{
    private readonly PerceptionManager _perception;
    private readonly TextFinder _finder;
    private readonly IForegroundWaiter _foregroundWaiter;
    private readonly WaitForForeground.WaiterGate _waiterGate;
    private readonly IAttentionSignal _attention;
    private readonly WindowManager _windows;
    private readonly IPlatformEnvironment _env;

    public FindTextTools(PerceptionManager perception, TextFinder finder,
        IForegroundWaiter foregroundWaiter, WaitForForeground.WaiterGate waiterGate,
        IAttentionSignal attention, WindowManager windows, IPlatformEnvironment env)
    {
        _perception = perception; _finder = finder;
        _foregroundWaiter = foregroundWaiter; _waiterGate = waiterGate;
        _attention = attention; _windows = windows; _env = env;
    }

    [McpServerTool(ReadOnly = true), Description(
        "OCR a window (or a sub-region of it) and return every visible text run matching your query, with click " +
        "coordinates. Use for opaque/canvas/game surfaces or an editor's text body where UIA can't see the text. " +
        "Returns {matches:[{text, bounds:[x,y,w,h] (physical screen px), center:[x,y] (screen px), xPct, yPct " +
        "(window fractions for desktop_click_at), confidence}]}, best match first. matchMode defaults to 'fuzzy' " +
        "(OCR mis-reads UI text - 'Submit' may read '5ubmit'); pass 'exact' to require an exact normalized match. " +
        "region (optional) is window-relative FRACTIONS [xPct,yPct,wPct,hPct] in [0,1] to OCR only part of the " +
        "window. IMPORTANT: a fuzzy query can match inside body text ('Click Submit below') - inspect each match's " +
        "text+bounds (or the screenshot) before desktop_click_at. all defaults true (return every occurrence so " +
        "you pick the right one). ReadOnly + lease-exempt. OcrUnavailable if no OCR language pack is installed.")]
    public Task<string> DesktopFindText(
        [LogUiText, Description("Text to find (fuzzy by default).")] string query,
        [LogStructural, Description("Window handle, e.g. w1.")] string window,
        [Description("Optional window-relative region fractions [xPct,yPct,wPct,hPct] in [0,1].")] double[]? region = null,
        [LogStructural, Description("'fuzzy' (default) or 'exact'.")] string matchMode = "fuzzy",
        [Description("Return all matches (default true) or only the best.")] bool all = true)
        => ToolResponse.Guard(async () =>
        {
            var mode = matchMode.Equals("exact", System.StringComparison.OrdinalIgnoreCase) ? MatchMode.Exact : MatchMode.Fuzzy;
            // Resolve capture geometry (capture rect + full window rect) on the STA + deny-list; capture OFF the STA.
            var geo = await _perception.ResolveTextCaptureGeometryAsync(new WindowHandle(window), region); // Step 0 shape
            if (geo.Denied) throw new ToolException(ToolErrorCode.TargetDenied, $"OCR of windows owned by '{geo.DeniedProcess ?? "unknown"}' is blocked.", "target a non-sensitive window");
            if (geo.Minimized) throw new ToolException(ToolErrorCode.ElementNotActionable, "Window is minimized; restore it first.", "desktop_window_transform restore, then retry");
            // ⚠ BOOKEND, HALF 1 of 2 — FAIL FAST. If the window has ALREADY changed since the walk,
            // there is no point paying for the capture. This half is cheap and catches the common case.
            // ⛔ POSITION TOO, NOT JUST SIZE, AND THIS PATH IS WHY. It compared Size only, and that is
            // correct for the SCREENSHOT path -- PrintWindow renders the window's own handle, so a pure
            // MOVE cannot affect it, and the screenshot bookend deliberately tolerates one. **This path
            // SCRAPES ABSOLUTE SCREEN COORDINATES.** A window that moves without resizing passes a
            // size-only check, and the scrape then photographs the rectangle the window USED to occupy --
            // whatever application is there now -- paints the target's masks over it, and OCRs the result
            // into the response. The guard was inherited from a path it fits and is insufficient here.
            // *(AGY-CAPSTONE round 2, finding 2.)*
            if (ScreenCapture.WindowRectChanged(geo.NativeWindowHandle, geo.WindowBounds))
                throw new ToolException(ToolErrorCode.ElementNotActionable,
                    "The window moved or changed size between reading its redacted regions and capturing " +
                    "it, so those regions can no longer be located.",
                    "wait for the window to settle, then retry");

            // ⚠ OcrRegion, not Window. This path SCRAPES and always has; it is neither a whole desktop
            // nor a PrintWindow capture, so it runs NO uniform detector. Item 8 did not change this
            // path's backend -- it only forced the scope to be named. See risk 6.
            var cap = await Task.Run(() => ScreenCapture.CaptureRectangle(
                geo.CaptureBounds, geo.MaskRects, maxWidth: 0, CaptureScope.OcrRegion,
                System.Array.Empty<CaptureWarning>())); // maxWidth:0 -> best OCR accuracy (still 1920-clamped)

            // ⚠⚠ BOOKEND, HALF 2 of 2 — THIS IS THE HALF THAT CLOSES THE RACE, and half 1 alone does not.
            // A reflow BETWEEN the pre-check and the capture leaves pixels from the NEW layout carrying
            // masks computed for the OLD one. On the screenshot path that returns a wrong-looking image;
            // here the OCR engine reads the newly-exposed pixels and returns the redacted text as a
            // STRING. Re-reading the rect after acquisition is one GetWindowRect, and it is the only
            // check that can see a change that happened DURING the capture.
            //
            // ⚠ A DISTINCT MESSAGE from half 1, deliberately. Both recourses are "wait and retry", but
            // "changed DURING" and "changed BEFORE" are different diagnoses and this design's standing
            // rule is that no two distinct causes share one message.
            if (ScreenCapture.WindowRectChanged(geo.NativeWindowHandle, geo.WindowBounds))
                throw new ToolException(ToolErrorCode.ElementNotActionable,
                    "The window moved or changed size while it was being captured, so the redacted " +
                    "regions in this image can no longer be trusted to cover what they were computed for.",
                    "wait for the window to settle, then retry");

            var matches = await _finder.FindAsync(query, cap.Png, mode, all,
                cap.ScaleApplied, cap.X, cap.Y, geo.WindowLeft, geo.WindowTop, geo.WindowWidth, geo.WindowHeight);
            return ToolResponse.Ok(new
            {
                matches = matches.Select(m => new
                {
                    text = m.Text, confidence = m.Confidence,
                    bounds = new[] { m.BoundsX, m.BoundsY, m.BoundsW, m.BoundsH },
                    center = new[] { m.CenterX, m.CenterY },
                    xPct = m.XPct, yPct = m.YPct
                })
            });
        });

    [McpServerTool(ReadOnly = true), Description(
        "Poll a window (or region) with OCR until visible text matching your query appears, or timeout. Use to " +
        "wait for an opaque/canvas surface to render text UIA can't see (desktop_wait_for is the UIA equivalent). " +
        "Fuzzy match. Timeout returns {satisfied:false} (NOT an error). On success returns {satisfied:true, match:" +
        "{text,bounds,center,xPct,yPct,confidence}}. OCR is heavy, so polling is throttled to >= 750ms between " +
        "passes; pick a timeout accordingly. ReadOnly + lease-exempt. OcrUnavailable if no OCR language pack.")]
    public Task<string> DesktopWaitForText(
        [LogUiText, Description("Text to wait for (fuzzy).")] string query,
        [LogStructural, Description("Window handle, e.g. w1.")] string window,
        [Description("Optional window-relative region fractions [xPct,yPct,wPct,hPct] in [0,1].")] double[]? region = null,
        [Description("Total wait budget ms (default 10000).")] int timeoutMs = 10000)
        => ToolResponse.Guard(async () =>
        {
            // Resolve geometry ONCE up-front to fail fast on deny/minimized before entering the poll loop.
            var initial = await _perception.ResolveTextCaptureGeometryAsync(new WindowHandle(window), region);
            if (initial.Denied) throw new ToolException(ToolErrorCode.TargetDenied, $"OCR of windows owned by '{initial.DeniedProcess ?? "unknown"}' is blocked.", "target a non-sensitive window");
            if (initial.Minimized) throw new ToolException(ToolErrorCode.ElementNotActionable, "Window is minimized; restore it first.", "desktop_window_transform restore, then retry");

            System.Collections.Generic.IReadOnlyList<TextFindMatch>? found = null;
            var result = await TextWaiter.WaitAsync(async () =>
            {
                // AGY-AFTER R1 Seat 1: RE-RESOLVE geometry EACH pass — a window can MOVE/RESIZE during a multi-second
                // wait; a once-resolved rect would capture the stale location and compute wrong xPct/yPct. The rect
                // read is a cheap (~1ms) STA op (fine at a >=750ms cadence — §9's off-STA rule targets the EXPENSIVE
                // ~50-150ms CAPTURE, which stays on Task.Run). If the window vanished mid-wait, treat as not-found.
                TextCaptureGeometry geo;
                try { geo = await _perception.ResolveTextCaptureGeometryAsync(new WindowHandle(window), region); }
                // A1: a RedactionUnmaskable refusal must NOT degrade to "not found". This path captures the
                // same pixels the screenshot path refused to show and OCRs them, so swallowing the refusal
                // would read back in plaintext exactly what the mask was there to withhold. Every OTHER
                // ToolException still means the window vanished/closed mid-wait -> not found.
                catch (ToolException ex) when (ex.Code != ToolErrorCode.RedactionUnmaskable) { return false; }
                if (geo.Denied || geo.Minimized) return false;
                // ⚠ BOOKEND, HALF 1 of 2 — FAIL FAST. If the window has ALREADY changed since the walk,
                // there is no point paying for the capture. This half is cheap and catches the common case.
                if (ScreenCapture.WindowRectChanged(geo.NativeWindowHandle, geo.WindowBounds))
                    throw new ToolException(ToolErrorCode.ElementNotActionable,
                        "The window moved or changed size between reading its redacted regions and capturing it, so " +
                        "those regions can no longer be located.",
                        "wait for the window to settle, then retry");

                var cap = await Task.Run(() => ScreenCapture.CaptureRectangle(
                    geo.CaptureBounds, geo.MaskRects, maxWidth: 0, CaptureScope.OcrRegion,
                    System.Array.Empty<CaptureWarning>())); // scope: see the note at :62

                // ⚠⚠ BOOKEND, HALF 2 of 2 — THIS IS THE HALF THAT CLOSES THE RACE, and half 1 alone does not.
                // A reflow BETWEEN the pre-check and the capture leaves pixels from the NEW layout carrying
                // masks computed for the OLD one. On the screenshot path that returns a wrong-looking image;
                // here the OCR engine reads the newly-exposed pixels and returns the redacted text as a
                // STRING. Re-reading the rect after acquisition is one GetWindowRect, and it is the only
                // check that can see a change that happened DURING the capture.
                //
                // ⚠ A DISTINCT MESSAGE from half 1, deliberately. Both recourses are "wait and retry", but
                // "changed DURING" and "changed BEFORE" are different diagnoses and this design's standing
                // rule is that no two distinct causes share one message.
                if (ScreenCapture.WindowRectChanged(geo.NativeWindowHandle, geo.WindowBounds))
                    throw new ToolException(ToolErrorCode.ElementNotActionable,
                        "The window moved or changed size while it was being captured, so the redacted regions in this " +
                        "image can no longer be trusted to cover what they were computed for.",
                        "wait for the window to settle, then retry");

                var matches = await _finder.FindAsync(query, cap.Png, MatchMode.Fuzzy, all: false,
                    cap.ScaleApplied, cap.X, cap.Y, geo.WindowLeft, geo.WindowTop, geo.WindowWidth, geo.WindowHeight);
                if (matches.Count > 0) { found = matches; return true; }
                return false;
            }, timeoutMs, TextWaiter.MinPollIntervalMs);

            if (!result.Satisfied || found is null || found.Count == 0)
                return ToolResponse.Ok(new { satisfied = false });
            var m = found[0];
            return ToolResponse.Ok(new
            {
                satisfied = true,
                match = new
                {
                    text = m.Text, confidence = m.Confidence,
                    bounds = new[] { m.BoundsX, m.BoundsY, m.BoundsW, m.BoundsH },
                    center = new[] { m.CenterX, m.CenterY }, xPct = m.XPct, yPct = m.YPct
                }
            });
        });

    [McpServerTool(ReadOnly = true), Description("Block until a window gains the OS foreground (the human clicks it), the window is closed, or timeout. Flashes the window first. Lease-EXEMPT (no synthetic input). timeoutMs is server-capped to 45s — on a \"timeout\" result, CALL THIS TOOL AGAIN to keep waiting (do NOT yield the chat turn). Returns { foregroundGained, reason: \"gained\"|\"timeout\"|\"window-destroyed\", currentForeground }. Use after a targetNotForeground result to let the human bring your target forward.")]
    public Task<string> DesktopWaitForForeground(
        [LogStructural, Description("Window handle, e.g. w1.")] string window,
        [Description("Max ms to block (server-capped to 45000).")] int timeoutMs = 45000)
        => ToolResponse.Guard(async () =>
        {
            if (!_windows.TryGetHwnd(new WindowHandle(window), out var hwnd))
                throw new ToolException(ToolErrorCode.WindowHandleStale, $"Handle {window} is no longer valid.", "re-list windows and re-open");
            if (!_waiterGate.TryEnter())
                throw new ToolException(ToolErrorCode.TooManyPendingActions, "Another wait_for_foreground is already in progress.", "wait for it to finish, or retry shortly");
            try
            {
                _attention.Signal(new WindowHandle(window));                 // flash (+ speak if autosound)
                // Run the blocking Win32 message-pump wait off the request thread (matches the codebase
                // convention of wrapping blocking work in Task.Run); the single-slot WaiterGate still caps
                // this at one in-flight wait, so at most one pool thread is ever occupied.
                var r = await Task.Run(() => _foregroundWaiter.Wait(hwnd, WaitForForeground.ClampTimeout(timeoutMs)));
                var fg = _env.GetForegroundRoot();
                // SEAT-D fold: build currentForeground via the SHARED leak-safe helper so this tool's shape is
                // IDENTICAL to desktop_type/desktop_focus_window — incl. the owner-modal title rule.
                var cf = FlaUI.Mcp.Core.Attention.ForegroundGate.DescribeForeground(
                    foregroundRoot: fg, targetRoot: hwnd,
                    resolveProcess: h => _env.ResolveRoot(h).ProcessName,
                    ownerHwnd: _windows.OwnerHwnd, resolveTitle: _windows.WindowTitle);
                return ToolResponse.Ok(new
                {
                    foregroundGained = r.ForegroundGained,
                    reason = r.Reason switch { WaitReason.Gained => "gained", WaitReason.WindowDestroyed => "window-destroyed", _ => "timeout" },
                    currentForeground = cf,
                });
            }
            finally { _waiterGate.Exit(); }
        });
}
