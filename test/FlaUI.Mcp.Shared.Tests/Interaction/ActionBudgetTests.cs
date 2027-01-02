// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FlaUI.Mcp.Core.Interaction;
using Xunit;

namespace FlaUI.Mcp.Tests.Interaction;

public class ActionBudgetTests
{
    private static DateTime T(int s) => new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(s);

    [Fact]
    public void Allows_up_to_limit_then_refuses_within_window()
    {
        var b = new ActionBudget(maxPerWindow: 3, windowSeconds: 60);
        var lease = T(0);
        for (int i = 0; i < 3; i++) Assert.True(b.TryConsume(window: (nint)1, now: T(i), leaseWriteUtc: lease));
        Assert.False(b.TryConsume((nint)1, T(3), lease));        // 4th within 60s → refused
    }

    [Fact]
    public void Window_slides_so_old_actions_expire()
    {
        var b = new ActionBudget(3, 60);
        var lease = T(0);
        for (int i = 0; i < 3; i++) b.TryConsume((nint)1, T(i), lease);
        Assert.True(b.TryConsume((nint)1, T(61), lease));        // first three aged out
    }

    [Fact]
    public void A_slot_comes_back_exactly_when_the_window_ends_and_all_old_ones_at_once()
    {
        var b = new ActionBudget(3, 60);
        foreach (int s in new[] { 0, 0, 1 }) Assert.True(b.TryConsume(1, T(s), T(0)));
        Assert.Equal(0, b.Remaining(1, T(59), T(0)));
        Assert.Equal(2, b.Remaining(1, T(60), T(0)));
        Assert.Equal(3, b.Remaining(1, T(61), T(0)));
    }

    /// The server uses the defaults: 60 actions in 60 seconds.
    [Fact]
    public void The_default_is_sixty_actions_in_sixty_seconds()
    {
        var b = new ActionBudget();
        for (int i = 0; i < 60; i++) Assert.True(b.TryConsume(1, T(0), T(0)));
        Assert.False(b.TryConsume(1, T(59), T(0)));
        Assert.Equal(60, b.Remaining(1, T(60), T(0)));
    }

    [Fact]
    public void New_lease_write_resets_the_budget()
    {
        var b = new ActionBudget(3, 60);
        for (int i = 0; i < 3; i++) b.TryConsume((nint)1, T(i), T(0));
        Assert.True(b.TryConsume((nint)1, T(3), leaseWriteUtc: T(2)));   // lease re-granted → reset
    }

    [Fact]
    public void Budget_is_per_window()
    {
        var b = new ActionBudget(1, 60);
        Assert.True(b.TryConsume((nint)1, T(0), T(0)));
        Assert.True(b.TryConsume((nint)2, T(0), T(0)));          // different window, own budget
        Assert.False(b.TryConsume((nint)1, T(0), T(0)));
    }

    [Fact]
    public void HasFreeSlot_peeks_without_consuming_then_reflects_exhaustion()
    {
        var b = new ActionBudget(maxPerWindow: 2, windowSeconds: 60);
        Assert.True(b.TryConsume((nint)1, T(0), leaseWriteUtc: T(0)));   // observe lease@T0 + 1 hit (1 slot left)
        Assert.True(b.HasFreeSlot((nint)1, T(0), leaseWriteUtc: T(0)));  // 1 slot free; peek does not consume
        Assert.True(b.HasFreeSlot((nint)1, T(0), leaseWriteUtc: T(0)));  // still free (proves no consume)
        Assert.True(b.TryConsume((nint)1, T(0), leaseWriteUtc: T(0)));   // consume the 2nd slot
        Assert.False(b.HasFreeSlot((nint)1, T(0), leaseWriteUtc: T(0))); // exhausted
    }

    [Fact]
    public void HasFreeSlot_reports_free_after_a_fresh_lease_write_even_when_the_window_was_exhausted()
    {
        var b = new ActionBudget(maxPerWindow: 1, windowSeconds: 60);
        Assert.True(b.TryConsume((nint)1, T(0), leaseWriteUtc: T(0)));   // exhaust the single slot under lease@T0
        Assert.False(b.HasFreeSlot((nint)1, T(1), leaseWriteUtc: T(0))); // same lease -> still exhausted
        Assert.True(b.HasFreeSlot((nint)1, T(1), leaseWriteUtc: T(2)));  // fresh unlock (newer write) -> budget considered free
    }

    [Fact]
    public void Two_windows_spend_together_or_not_at_all()
    {
        var b = new ActionBudget(2, 60);
        Assert.True(b.TryConsume(1, T(0), T(0)));
        Assert.True(b.TryConsume(1, T(0), T(0), also: 2));       // 1 is now full, 2 has one left
        Assert.False(b.TryConsume(1, T(1), T(0), also: 2));
        Assert.False(b.TryConsume(2, T(1), T(0), also: 1));
        Assert.Equal(1, b.Remaining(2, T(1), T(0)));             // the refusals cost window 2 nothing
    }

    [Fact]
    public void The_same_window_twice_spends_once()
    {
        var b = new ActionBudget(2, 60);
        Assert.True(b.TryConsume(1, T(0), T(0), also: 1));
        Assert.Equal(1, b.Remaining(1, T(0), T(0)));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public void Two_windows_report_the_lower_count_and_the_longer_wait(int start, int end)
    {
        var b = new ActionBudget(1, 60);
        Assert.True(b.TryConsume(1, T(0), T(0)));
        Assert.True(b.TryConsume(2, T(20), T(0)));
        Assert.Equal(50, b.SecondsUntilFreeSlot(start, T(30), end));   // 30 s for window 1, 50 s for window 2
        Assert.Equal(0, b.Remaining(start, T(70), T(0), end));         // window 1 is free again, window 2 is not
        Assert.False(b.HasFreeSlot(start, T(70), T(0), end));
        Assert.Equal(10, b.SecondsUntilFreeSlot(start, T(70), end));
    }

    [Fact]
    public async Task Parallel_drags_cannot_overrun_the_window_they_end_in()
    {
        const int threads = 4, each = 5000, max = 10000;         // twice as many attempts as slots
        var b = new ActionBudget(max, 60);
        int allowed = 0;
        using var start = new Barrier(threads);  // all at once, so they really collide
        var workers = Enumerable.Range(0, threads).Select(t => Task.Factory.StartNew(() =>
        {
            start.SignalAndWait();
            for (int i = 0; i < each; i++)
                if (b.TryConsume(100 + t, T(0), T(0), also: 1)) Interlocked.Increment(ref allowed);
        }, TaskCreationOptions.LongRunning)).ToArray();
        await Task.WhenAll(workers);
        Assert.Equal(max, allowed);
    }
}
