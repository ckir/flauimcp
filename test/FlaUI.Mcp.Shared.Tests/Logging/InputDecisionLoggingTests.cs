// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using System.IO;
using System.Linq;
using FlaUI.Mcp.Core.Errors;
using FlaUI.Mcp.Core.Interaction;
using FlaUI.Mcp.Tests.Interaction;
using Xunit;

namespace FlaUI.Mcp.Tests.Logging;

public class InputDecisionLoggingTests
{
    private const string Sid = "S-1-5-21-1";
    private static DateTime Now => new(2030, 1, 1, 0, 0, 30, DateTimeKind.Utc);

    private static (InputGuard, CapturingLogger<InputGuard>) Build(InputLease? lease)
    {
        var env = new FakePlatformEnvironment { CanDeliver = true, ForegroundRoot = nint.Zero };
        var log = new CapturingLogger<InputGuard>();
        var guard = new InputGuard(new RecordingSyntheticInput(env), env, new LeaseStub(lease),
            new ActionBudget(60, 60), new InputAudit(TextWriter.Null), TestAppPolicy.Instance,
            currentSid: Sid, isElevated: false, allowElevation: false, clock: () => Now, logger: log);
        return (guard, log);
    }

    [Fact]
    public void A_refusal_logs_allowed_false_with_its_code()
    {
        var (g, log) = Build(null);
        Assert.Throws<ToolException>(() => g.KeyType("hi", new(nint.Zero, 0, "notepad", "Notepad")));
        var ev = log.Inner.Single("input.decision");
        Assert.False((bool)ev.Fields.Single(f => f.Key == "allowed").Value!);
        Assert.Equal("InputNotLeased", ev.Fields.Single(f => f.Key == "code").Value);
        Assert.Equal("type", ev.Fields.Single(f => f.Key == "action").Value);
    }

    /// The overlay and paste check first, and a refusal there means Authorize never runs.
    [Fact]
    public void A_preflight_refusal_logs_the_decision_and_a_pass_logs_nothing()
    {
        var target = new ActionTarget(nint.Zero, 0, "notepad", "Notepad");
        var (refused, log) = Build(null);
        Assert.Throws<ToolException>(() => refused.PreflightInput(target, "paste"));
        var ev = log.Inner.Single("input.decision");
        Assert.False((bool)ev.Fields.Single(f => f.Key == "allowed").Value!);
        Assert.Equal("InputNotLeased", ev.Fields.Single(f => f.Key == "code").Value);
        Assert.Equal("paste", ev.Fields.Single(f => f.Key == "action").Value);

        var (allowed, quiet) = Build(new InputLease(new DateTime(2030, 1, 1, 0, 1, 0, DateTimeKind.Utc), Sid, Array.Empty<string>()));
        allowed.PreflightInput(target, "paste");
        allowed.KeyType("hi", target);
        quiet.Inner.Single("input.decision"); // only the one from KeyType
    }

    [Fact]
    public void An_allowed_input_logs_the_remaining_budget()
    {
        var (g, log) = Build(new InputLease(new DateTime(2030, 1, 1, 0, 1, 0, DateTimeKind.Utc), Sid, Array.Empty<string>()));
        g.KeyType("hi", new(nint.Zero, 0, "notepad", "Notepad"));
        var ev = log.Inner.Single("input.decision");
        Assert.True((bool)ev.Fields.Single(f => f.Key == "allowed").Value!);
        Assert.Equal(59, ev.Fields.Single(f => f.Key == "budgetLeft").Value);
    }

    [Fact]
    public void Each_kind_of_input_logs_its_own_action_name()
    {
        var (g, log) = Build(new InputLease(Now.AddMinutes(1), Sid, Array.Empty<string>()));
        var target = new ActionTarget(nint.Zero, 0, "notepad", "Notepad");
        g.KeyType("hi", target);
        g.KeyChord(Array.Empty<string>(), "Enter", target);
        g.MouseClick(1, 2, "left", 1, Array.Empty<string>(), target);
        g.MouseDrag(0, 0, 9, 9, "left", target, target);
        Assert.Equal(new object?[] { "type", "key", "click", "drag" },
            log.Inner.Events.Select(e => e.State).Where(s => s.Event == "input.decision")
                .Select(s => s.Fields.Single(f => f.Key == "action").Value).ToArray());
    }

    [Fact]
    public void A_drag_refused_for_its_end_windows_budget_logs_that_nothing_is_left()
    {
        var env = new FakePlatformEnvironment { ForegroundRoot = nint.Zero };
        var log = new CapturingLogger<InputGuard>();
        var budget = new ActionBudget(1, 60);
        budget.TryConsume(2, Now, default);
        var lease = new InputLease(Now.AddMinutes(1), Sid, Array.Empty<string>());
        var guard = new InputGuard(new RecordingSyntheticInput(env), env, new LeaseStub(lease),
            budget, new InputAudit(TextWriter.Null), TestAppPolicy.Instance,
            currentSid: Sid, isElevated: false, allowElevation: false, clock: () => Now, logger: log);
        ActionTarget start = new(1, 0, "notepad", "Notepad"), end = new(2, 0, "explorer", "CabinetWClass");

        Assert.Contains("~60s", Assert.Throws<ToolException>(() => guard.MouseDrag(0, 0, 9, 9, "left", start, end)).Message);
        Assert.Contains("~60s", Assert.Throws<ToolException>(() => guard.PreflightInput(start, "drag", end)).Message);

        var decisions = log.Inner.Events.Select(e => e.State).Where(s => s.Event == "input.decision").ToList();
        Assert.Equal(2, decisions.Count);
        Assert.All(decisions, d => Assert.Equal(0, d.Fields.Single(f => f.Key == "budgetLeft").Value));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void An_allowed_drag_logs_the_lower_count_of_its_two_windows(int usedWindow)
    {
        var env = new FakePlatformEnvironment { HitTest = (x, _) => new PointTarget(x == 0 ? 1 : 2, null, null) };
        var log = new CapturingLogger<InputGuard>();
        var budget = new ActionBudget(5, 60);
        budget.TryConsume(usedWindow, Now, default);
        var guard = new InputGuard(new RecordingSyntheticInput(env), env, new LeaseStub(new InputLease(Now.AddMinutes(1), Sid, [])),
            budget, new InputAudit(TextWriter.Null), TestAppPolicy.Instance,
            currentSid: Sid, isElevated: false, allowElevation: false, clock: () => Now, logger: log);
        guard.MouseDrag(0, 0, 9, 9, "left", new(1, 0, "notepad", "Notepad"), new(2, 0, "explorer", "CabinetWClass"));
        Assert.Equal(3, log.Inner.Single("input.decision").Fields.Single(f => f.Key == "budgetLeft").Value);
    }

    /// A new unlock resets the budget, so a refusal right after it must not report the old count.
    [Fact]
    public void A_refusal_after_a_new_unlock_logs_the_full_budget()
    {
        var env = new FakePlatformEnvironment { CanDeliver = false, ForegroundRoot = nint.Zero };
        var log = new CapturingLogger<InputGuard>();
        var budget = new ActionBudget(2, 60);
        budget.TryConsume(nint.Zero, Now, Now.AddMinutes(-2));
        var lease = new InputLease(Now.AddMinutes(1), Sid, Array.Empty<string>());
        var guard = new InputGuard(new RecordingSyntheticInput(env), env, new LeaseStub(lease, Now.AddMinutes(-1)),
            budget, new InputAudit(TextWriter.Null), TestAppPolicy.Instance,
            currentSid: Sid, isElevated: false, allowElevation: false, clock: () => Now, logger: log);
        var target = new ActionTarget(nint.Zero, 0, "notepad", "Notepad");

        Assert.Throws<ToolException>(() => guard.KeyType("hi", target));
        Assert.Throws<ToolException>(() => guard.PreflightInput(target, "click"));

        var decisions = log.Inner.Events.Select(e => e.State).Where(s => s.Event == "input.decision").ToList();
        Assert.Equal(2, decisions.Count);
        Assert.All(decisions, d => Assert.Equal(2, d.Fields.Single(f => f.Key == "budgetLeft").Value));
    }

    [Fact]
    public void Remaining_counts_down_and_prunes_expired_hits()
    {
        var b = new ActionBudget(3, 60);
        Assert.Equal(3, b.Remaining(1, Now, default));
        b.TryConsume(1, Now, default);
        Assert.Equal(2, b.Remaining(1, Now, default));
        Assert.Equal(3, b.Remaining(1, Now.AddSeconds(61), default));
    }

    private sealed class LeaseStub(InputLease? lease, DateTime written = default) : ILeaseProvider
    {
        public InputLease? Read(out DateTime lastWriteUtc) { lastWriteUtc = written; return lease; }
    }
}
