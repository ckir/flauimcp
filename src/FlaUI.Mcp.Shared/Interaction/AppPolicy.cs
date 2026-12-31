// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

namespace FlaUI.Mcp.Core.Interaction;

public enum ActionVerdict { Allowed, Interlocked, Denied }

/// <summary>The app names and window classes a server supplies for its platform. Process names are base
/// names; every list is matched case-insensitively.</summary>
public sealed record AppLists
{
    public required IReadOnlyCollection<string> CredentialStores { get; init; }  // cannot be read or operated
    public required IReadOnlyCollection<string> Terminals { get; init; }         // need the shells capability
    /// <summary>Apps that can be read, not operated. May be empty, and null or empty does not block
    /// everything, so an empty list must be a deliberate choice.</summary>
    public required IReadOnlyCollection<string> SystemPrompts { get; init; }
    public IReadOnlyCollection<string> TerminalWindowClasses { get; init; } = []; // need the shells capability
}

/// <summary>Decides what may be read and operated, from the lists it was given. Denied = hard refuse
/// (system prompts/credential stores). Interlocked = refuse unless the lease carries the `shells`
/// capability (terminals). A policy without credential stores or without terminals was not configured,
/// so it blocks everything.</summary>
public sealed class AppPolicy
{
    private readonly HashSet<string> _credentialStores;
    private readonly HashSet<string> _terminals;
    private readonly HashSet<string> _systemPrompts;
    private readonly HashSet<string> _terminalWindowClasses;
    private readonly bool _blocksEverything;

    public AppPolicy(AppLists lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        _credentialStores = Copy(lists.CredentialStores);
        _terminals = Copy(lists.Terminals);
        _systemPrompts = Copy(lists.SystemPrompts);
        _terminalWindowClasses = Copy(lists.TerminalWindowClasses);
        _blocksEverything = _credentialStores.Count == 0 || _terminals.Count == 0;
    }

    private static HashSet<string> Copy(IReadOnlyCollection<string>? list) =>
        new((list ?? []).Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e.Trim()),
            StringComparer.OrdinalIgnoreCase);

    /// <summary>True if a window owned by this process must not be snapshotted.
    ///
    /// ⚠⚠ AN UNIDENTIFIABLE PROCESS IS DENIED. This used to read
    /// `!string.IsNullOrWhiteSpace(processName) &amp;&amp; DeniedProcesses.Contains(...)`, so `IsDenied(null)`
    /// was FALSE — a window whose owning process could not be named was ALLOWED, including one that might
    /// be a credential store. That is the security floor failing open on the exact input it cannot judge,
    /// and it predates the redaction feature entirely (found at capstone round 5, finding Q-j2, while
    /// verifying the same null-handling bug in the rules path).
    ///
    /// "I could not identify this process" is not evidence that it is safe. The denylist exists to refuse
    /// things it recognises as dangerous, and an unreadable name means recognition did not happen — so the
    /// honest answer is refusal, not permission.
    ///
    /// ⚠ Affordable ONLY because the null rate is genuinely low: PerceptionManager.SafeProcessName resolves
    /// elevated and protected processes (measured: wininit, services, csrss, lsass, MsMpEng from a
    /// NON-elevated caller) and falls back to the window's HWND when the UIA ProcessId read throws. After
    /// that, null means the process is gone or unidentifiable — a window there is nothing to automate
    /// anyway. If that ever stops being true, fix the identification, do NOT relax this back to fail-open.</summary>
    public bool IsReadDenied(string? processName) =>
        _blocksEverything || string.IsNullOrWhiteSpace(processName) || _credentialStores.Contains(processName.Trim());

    public ActionVerdict Classify(string? processName, string? windowClass)
    {
        if (_blocksEverything)
            return ActionVerdict.Denied;
        var proc = processName?.Trim();
        var cls = windowClass?.Trim();
        // F5 (fail-closed, hardened per agy BLOCKER): a target with NO resolvable process name is
        // intrinsically untrustworthy and must be refused — never allowed. This closes the bypass where
        // an elevated/protected target makes Process.GetProcessById throw (proc=null) yet Win32
        // GetClassName still returns a class (e.g. "DirectUIHWND"); the old `proc && cls` empty check
        // skipped the fail-closed branch AND the denied-process check, falling through to Allowed.
        // Every legitimate target (ref or coordinate) resolves an in-session process name.
        if (string.IsNullOrEmpty(proc))
            return ActionVerdict.Denied;
        if (_systemPrompts.Contains(proc) || IsReadDenied(proc))
            return ActionVerdict.Denied;
        if ((!string.IsNullOrEmpty(cls) && _terminalWindowClasses.Contains(cls)) ||
            _terminals.Contains(proc))
            return ActionVerdict.Interlocked;
        return ActionVerdict.Allowed;
    }
}
