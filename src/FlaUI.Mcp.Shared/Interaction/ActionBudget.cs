// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using System.Collections.Generic;

namespace FlaUI.Mcp.Core.Interaction;

/// <summary>Per-target-window rolling rate limit. Stops an injected click/keystroke flood from turning
/// a valid lease window into a blank cheque. Resets a window's counter when the lease write-time
/// advances (a fresh `unlock`). Deterministic — caller passes `now` and `leaseWriteUtc`.</summary>
public sealed class ActionBudget
{
    private readonly int _max;
    private readonly double _windowSeconds;
    private readonly Dictionary<nint, Queue<DateTime>> _hits = new();
    private DateTime _seenLeaseWrite = default;
    private readonly object _gate = new();

    public ActionBudget(int maxPerWindow = 60, double windowSeconds = 60)
    { _max = maxPerWindow; _windowSeconds = windowSeconds; }

    /// <summary>Spend one slot, or refuse and spend nothing. `also` is a drag's end window: when it is a
    /// different window it spends a slot too, in the same step, so parallel drags cannot overrun it.</summary>
    public bool TryConsume(nint window, DateTime now, DateTime leaseWriteUtc, nint? also = null)
    {
        lock (_gate)
        {
            if (leaseWriteUtc > _seenLeaseWrite) { _hits.Clear(); _seenLeaseWrite = leaseWriteUtc; }
            if (Left(window, now) == 0 || (also is { } a && Left(a, now) == 0)) return false;
            Spend(window, now);
            if (also is { } b && b != window) Spend(b, now);
            return true;
        }
    }

    /// <summary>Non-consuming peek: does this window (and a drag's end window) currently have a free budget
    /// slot? Used by desktop_paste_text's pre-flight to fail-closed BEFORE mutating the clipboard, without
    /// spending the slot (the later KeyChord's TryConsume spends it).</summary>
    public bool HasFreeSlot(nint window, DateTime now, DateTime leaseWriteUtc, nint? also = null) =>
        Remaining(window, now, leaseWriteUtc, also) > 0;

    /// <summary>Whole seconds until this window (and a drag's end window) has a free budget slot, 0 if it
    /// has one now. For the InputBudgetExceeded recovery hint.</summary>
    public int SecondsUntilFreeSlot(nint window, DateTime now, nint? also = null)
    {
        lock (_gate) return Math.Max(Wait(window, now), also is { } a ? Wait(a, now) : 0);
    }

    /// <summary>Slots left for this window right now; for a drag, the lower of its two windows. Never
    /// consumes. Mirrors TryConsume's lease-renewal reset: a fresh unlock (leaseWriteUtc past what we've
    /// consumed against) means a full budget, while the actual _hits.Clear() is left to TryConsume.</summary>
    public int Remaining(nint window, DateTime now, DateTime leaseWriteUtc, nint? also = null)
    {
        lock (_gate)
        {
            if (leaseWriteUtc > _seenLeaseWrite) return _max;
            return Math.Min(Left(window, now), also is { } a ? Left(a, now) : _max);
        }
    }

    // The three below run under _gate.
    private int Left(nint window, DateTime now)
    {
        if (!_hits.TryGetValue(window, out var q)) return _max;
        var cutoff = now.AddSeconds(-_windowSeconds);
        while (q.Count > 0 && q.Peek() <= cutoff) q.Dequeue();
        return Math.Max(0, _max - q.Count);
    }

    private int Wait(nint window, DateTime now) => Left(window, now) > 0 || !_hits.TryGetValue(window, out var q) || q.Count == 0
        ? 0
        : (int)Math.Max(0, Math.Ceiling((q.Peek().AddSeconds(_windowSeconds) - now).TotalSeconds));

    private void Spend(nint window, DateTime now)
    {
        if (!_hits.TryGetValue(window, out var q)) _hits[window] = q = new Queue<DateTime>();
        q.Enqueue(now);
    }
}
