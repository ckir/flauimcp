// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using System.IO;
using FlaUI.Mcp.Core.Errors;
using FlaUI.Mcp.Core.Interaction;
using Xunit;

namespace FlaUI.Mcp.Tests.Interaction;

public class InputGuardTests
{
    private const string Sid = "S-1-5-21-1";
    private static DateTime Now => new(2030, 1, 1, 0, 0, 30, DateTimeKind.Utc);

    private static (InputGuard guard, RecordingSyntheticInput sink, FakePlatformEnvironment env) Build(
        InputLease? lease, bool elevated = false, bool allowElevation = false, AppPolicy? policy = null,
        ActionBudget? budget = null, TextWriter? audit = null)
    {
        var env = new FakePlatformEnvironment { CanDeliver = true, ForegroundRoot = nint.Zero };
        var sink = new RecordingSyntheticInput(env);   // targets below use Root=nint.Zero, so re-verify matches
        var leaseProv = new StubLeaseProvider(lease, default);
        var guard = new InputGuard(sink, env, leaseProv,
            budget ?? new ActionBudget(60, 60), new InputAudit(audit ?? TextWriter.Null), policy ?? TestAppPolicy.Instance,
            currentSid: Sid, isElevated: elevated, allowElevation: allowElevation, clock: () => Now);
        return (guard, sink, env);
    }

    private static InputLease ValidLease(string[]? caps = null) =>
        new(new DateTime(2030, 1, 1, 0, 1, 0, DateTimeKind.Utc), Sid, caps ?? Array.Empty<string>());

    [Fact]
    public void No_lease_refuses_with_InputNotLeased()
    {
        var (g, sink, _) = Build(lease: null);
        var ex = Assert.Throws<ToolException>(() => g.KeyType("hi", new(nint.Zero, 0, "notepad", "Notepad")));
        Assert.Equal(ToolErrorCode.InputNotLeased, ex.Code);
        Assert.Empty(sink.Calls);
    }

    [Fact]
    public void Expired_lease_refuses()
    {
        var expired = new InputLease(new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc), Sid, Array.Empty<string>());
        var (g, _, _) = Build(expired);
        Assert.Throws<ToolException>(() => g.KeyType("hi", new(nint.Zero, 0, "notepad", "Notepad")));
    }

    [Fact]
    public void Denied_target_refuses_with_TargetDenied()
    {
        var (g, _, _) = Build(ValidLease());
        var ex = Assert.Throws<ToolException>(() => g.KeyType("hi", new(nint.Zero, 0, "consent", "Credential")));
        Assert.Equal(ToolErrorCode.TargetDenied, ex.Code);
    }

    [Fact]
    public void A_refusal_says_when_the_program_is_unknown()
    {
        var (g, _, _) = Build(ValidLease());
        var ex = Assert.Throws<ToolException>(() => g.KeyType("hi", new(nint.Zero, 0, null, "ConsoleWindowClass")));
        Assert.Equal(ToolErrorCode.TargetDenied, ex.Code);
        Assert.Contains("'unknown'", ex.Message);
    }

    [Fact]
    public void Interlocked_without_shells_cap_refuses_with_SinkInterlocked()
    {
        var (g, _, _) = Build(ValidLease(caps: Array.Empty<string>()));
        var ex = Assert.Throws<ToolException>(() => g.KeyType("ls", new(nint.Zero, 0, "WindowsTerminal", "CASCADIA_HOSTING_WINDOW_CLASS")));
        Assert.Equal(ToolErrorCode.SinkInterlocked, ex.Code);
    }

    [Fact]
    public void Interlocked_with_shells_cap_is_permitted()
    {
        var (g, sink, _) = Build(ValidLease(caps: new[] { "shells" }));
        g.KeyType("ls", new(nint.Zero, 0, "WindowsTerminal", "CASCADIA_HOSTING_WINDOW_CLASS"));
        Assert.Single(sink.Calls);
    }

    [Fact]
    public void Locked_session_refuses_with_InputDesktopUnavailable()
    {
        var (g, _, env) = Build(ValidLease());
        env.CanDeliver = false;
        var ex = Assert.Throws<ToolException>(() => g.KeyType("hi", new(nint.Zero, 0, "notepad", "Notepad")));
        Assert.Equal(ToolErrorCode.InputDesktopUnavailable, ex.Code);
    }

    [Fact]
    public void Elevated_without_optin_refuses()
    {
        var (g, _, _) = Build(ValidLease(), elevated: true, allowElevation: false);
        var ex = Assert.Throws<ToolException>(() => g.KeyType("hi", new(nint.Zero, 0, "notepad", "Notepad")));
        Assert.Equal(ToolErrorCode.AccessDeniedIntegrity, ex.Code);
    }

    [Fact]
    public void Allowed_target_with_lease_delegates_to_the_sink()
    {
        var (g, sink, _) = Build(ValidLease());
        g.KeyType("hi", new(nint.Zero, 0, "notepad", "Notepad"));
        Assert.Equal("KeyType:hi", Assert.Single(sink.Calls));
    }

    [Fact]
    public void KeyType_forwards_the_inter_key_delay_to_the_sink()
    {
        var (g, sink, _) = Build(ValidLease());
        g.KeyType("hi", new(nint.Zero, 0, "notepad", "Notepad"), 15);
        Assert.Equal(new[] { 15 }, sink.TypeDelays);
    }

    [Fact]
    public void Drag_denies_when_the_END_endpoint_is_a_denied_target()
    {
        var (g, sink, _) = Build(ValidLease());
        var start = new ActionTarget(nint.Zero, 0, "explorer", "CabinetWClass");
        var end   = new ActionTarget(nint.Zero, 0, "consent", "Credential");   // drop into UAC
        var ex = Assert.Throws<ToolException>(() => g.MouseDrag(0, 0, 10, 10, "left", start, end));
        Assert.Equal(ToolErrorCode.TargetDenied, ex.Code);
        Assert.Empty(sink.Calls);
    }

    [Fact]
    public void The_guard_uses_the_policy_it_was_given()
    {
        var policy = new AppPolicy(new AppLists { CredentialStores = ["vault"], Terminals = ["term"], SystemPrompts = [] });
        var (g, sink, _) = Build(ValidLease(), policy: policy);
        Assert.Equal(ToolErrorCode.TargetDenied,
            Assert.Throws<ToolException>(() => g.KeyType("hi", new(nint.Zero, 0, "vault", null))).Code);
        Assert.Equal(ToolErrorCode.SinkInterlocked,
            Assert.Throws<ToolException>(() => g.KeyType("hi", new(nint.Zero, 0, "term", null))).Code);
        Assert.Empty(sink.Calls);
        g.KeyType("hi", new(nint.Zero, 0, "consent", null));   // not on this policy's lists
        Assert.Single(sink.Calls);
    }

    [Fact]
    public void A_policy_without_lists_refuses_every_target()
    {
        var (g, sink, _) = Build(ValidLease(), policy: new AppPolicy(new AppLists { CredentialStores = [], Terminals = [], SystemPrompts = [] }));
        Assert.Equal(ToolErrorCode.TargetDenied,
            Assert.Throws<ToolException>(() => g.KeyType("hi", new(nint.Zero, 0, "notepad", "Notepad"))).Code);
        Assert.Empty(sink.Calls);
    }

    [Fact]
    public void A_guard_cannot_be_built_without_a_policy()
    {
        var env = new FakePlatformEnvironment();
        Assert.Throws<ArgumentNullException>(() => new InputGuard(new RecordingSyntheticInput(env), env,
            new StubLeaseProvider(null, default), new ActionBudget(60, 60), new InputAudit(TextWriter.Null),
            policy: null!, currentSid: Sid, isElevated: false, allowElevation: false));
    }

    private static (InputGuard guard, RecordingSyntheticInput sink, System.IO.StringWriter audit) BuildWithAudit(
        InputLease? lease, DateTime leaseWrite = default, ActionBudget? budget = null)
    {
        var env = new FakePlatformEnvironment { CanDeliver = true, ForegroundRoot = nint.Zero };
        var sink = new RecordingSyntheticInput(env);
        var leaseProv = new StubLeaseProvider(lease, leaseWrite);
        var audit = new System.IO.StringWriter();
        var guard = new InputGuard(sink, env, leaseProv,
            budget ?? new ActionBudget(60, 60), new InputAudit(audit), TestAppPolicy.Instance,
            currentSid: Sid, isElevated: false, allowElevation: false, clock: () => Now);
        return (guard, sink, audit);
    }

    [Fact]
    public void Budget_exhaustion_refuses_with_InputBudgetExceeded()
    {
        var (g, sink, _) = BuildWithAudit(ValidLease(), budget: new ActionBudget(maxPerWindow: 2, windowSeconds: 60));
        var t = new ActionTarget(nint.Zero, 0, "notepad", "Notepad");
        g.KeyType("a", t);
        g.KeyType("b", t);
        var ex = Assert.Throws<ToolException>(() => g.KeyType("c", t));
        Assert.Equal(ToolErrorCode.InputBudgetExceeded, ex.Code);
        Assert.Equal(2, sink.Calls.Count); // the 3rd never reached the sink
    }

    [Fact]
    public void A_lease_for_a_different_sid_refuses_with_InputNotLeased()
    {
        var foreign = new InputLease(new DateTime(2030, 1, 1, 0, 1, 0, DateTimeKind.Utc), "S-1-5-21-OTHER", Array.Empty<string>());
        var (g, _, _) = BuildWithAudit(foreign);
        var ex = Assert.Throws<ToolException>(() => g.KeyType("hi", new(nint.Zero, 0, "notepad", "Notepad")));
        Assert.Equal(ToolErrorCode.InputNotLeased, ex.Code);
    }

    [Fact]
    public void Drag_audits_BOTH_endpoints()
    {
        var (g, _, audit) = BuildWithAudit(ValidLease());
        // both roots must match the fake HitTestRoot (0) so the sink's START and END re-verify both pass
        var start = new ActionTarget(nint.Zero, 100, "explorer", "CabinetWClass");
        var end   = new ActionTarget(nint.Zero, 200, "notepad", "Notepad");
        g.MouseDrag(0, 0, 10, 10, "left", start, end);
        var log = audit.ToString();
        Assert.Contains("process=explorer", log);   // start endpoint
        Assert.Contains("process=notepad", log);    // drop endpoint
        Assert.Contains("action=drag-drop", log);   // drop endpoint audited distinctly (F4)
    }

    [Fact]
    public void Budget_exceeded_message_names_a_retry_wait()
    {
        var (g, _, _) = BuildWithAudit(ValidLease(), budget: new ActionBudget(maxPerWindow: 1, windowSeconds: 60));
        var t = new ActionTarget(nint.Zero, 0, "notepad", "Notepad"); // root must match the fake ForegroundRoot (0) so the sink re-verify passes
        g.KeyType("a", t);
        var ex = Assert.Throws<ToolException>(() => g.KeyType("b", t));
        Assert.Contains("Retry in", ex.Message);
    }

    [Fact]
    public void Key_into_a_denied_foreground_root_refuses()
    {
        var (g, sink, _) = BuildWithAudit(ValidLease());
        var ex = Assert.Throws<ToolException>(() => g.KeyChord(System.Array.Empty<string>(), "Enter",
            new ActionTarget(nint.Zero, 0, "consent", "Credential")));
        Assert.Equal(ToolErrorCode.TargetDenied, ex.Code);
        Assert.Empty(sink.Calls);
    }

    [Fact]
    public void Type_into_an_embedded_interlocked_element_needs_the_shells_cap()
    {
        // ref-path resolves the ELEMENT's identity (a windowsterminal pane), even if its host window is Allowed
        var (g, sink, _) = BuildWithAudit(ValidLease()); // valid lease, NO shells cap
        var ex = Assert.Throws<ToolException>(() => g.KeyType("dir",
            new ActionTarget((nint)42, 300, "windowsterminal", "CASCADIA_HOSTING_WINDOW_CLASS")));
        Assert.Equal(ToolErrorCode.SinkInterlocked, ex.Code);
        Assert.Empty(sink.Calls);
    }

    [Fact]
    public void Click_at_an_unidentifiable_point_is_denied()
    {
        var (g, sink, _) = BuildWithAudit(ValidLease());
        var ex = Assert.Throws<ToolException>(() => g.MouseClick(5, 5, "left", 1,
            System.Array.Empty<string>(), new ActionTarget((nint)1, 0, null, null))); // no proc, no class
        Assert.Equal(ToolErrorCode.TargetDenied, ex.Code);
        Assert.Empty(sink.Calls);
    }

    [Fact]
    public void Status_reports_active_with_seconds_remaining_and_shells()
    {
        var (g, _, _) = BuildWithAudit(ValidLease(caps: new[] { "shells" }));
        var s = g.Status();
        Assert.True(s.Active);
        Assert.Equal(30, s.SecondsRemaining);
        Assert.True(s.Shells);
    }

    [Fact]
    public void Status_reports_locked_without_a_lease()
    {
        var (g, _, _) = BuildWithAudit(lease: null);
        var s = g.Status();
        Assert.False(s.Active);
        Assert.Equal(0, s.SecondsRemaining);
    }

    [Fact]
    public void Text_mutation_into_a_denied_target_refuses_even_with_no_lease()
    {
        var (g, _, _) = BuildWithAudit(lease: null); // text-mutation is lease-EXEMPT; deny-list still runs
        var ex = Assert.Throws<ToolException>(() => g.AuthorizeTextMutation(
            new ActionTarget(nint.Zero, 0, "consent", "Credential"), "set_caret"));
        Assert.Equal(ToolErrorCode.TargetDenied, ex.Code);
    }

    [Fact]
    public void Text_mutation_into_an_allowed_target_passes_without_a_lease_and_audits()
    {
        var (g, _, audit) = BuildWithAudit(lease: null); // lease-EXEMPT: no throw despite null lease
        g.AuthorizeTextMutation(new ActionTarget((nint)7, 100, "notepad", "Edit"), "select_text_range");
        Assert.Contains("action=select_text_range", audit.ToString());
        Assert.Contains("window=7", audit.ToString());
    }

    [Fact]
    public void Text_mutation_into_an_interlocked_sink_needs_the_shells_cap()
    {
        // interlock OVERRIDE still lives in the lease's 'shells' cap (spec §3.2); no shells -> refused
        var (g, _, _) = BuildWithAudit(ValidLease()); // valid lease but NO shells cap
        var ex = Assert.Throws<ToolException>(() => g.AuthorizeTextMutation(
            new ActionTarget((nint)9, 200, "windowsterminal", "CASCADIA_HOSTING_WINDOW_CLASS"), "set_caret"));
        Assert.Equal(ToolErrorCode.SinkInterlocked, ex.Code);
    }

    [Fact]
    public void PreflightInput_throws_InputNotLeased_when_no_lease()
    {
        var (g, _, _) = Build(lease: null);
        var target = new ActionTarget(nint.Zero, 0, "notepad", "Notepad");
        var ex = Assert.Throws<ToolException>(() => g.PreflightInput(target, "click"));
        Assert.Equal(ToolErrorCode.InputNotLeased, ex.Code);
    }

    [Fact]
    public void PreflightInput_throws_TargetDenied_for_a_denied_window()
    {
        var (g, _, _) = Build(ValidLease());
        var denied = new ActionTarget(nint.Zero, 0, "consent", "Credential");
        var ex = Assert.Throws<ToolException>(() => g.PreflightInput(denied, "click"));
        Assert.Equal(ToolErrorCode.TargetDenied, ex.Code);
    }

    [Fact]
    public void PreflightInput_does_not_consume_budget()
    {
        var budget = new ActionBudget(maxPerWindow: 1, windowSeconds: 60);
        var (g, _, audit) = BuildWithAudit(ValidLease(), budget: budget);
        var target = new ActionTarget(nint.Zero, 0, "notepad", "Notepad");
        g.PreflightInput(target, "click");                          // passes all gates
        Assert.True(budget.HasFreeSlot(nint.Zero, Now, default));   // slot NOT spent (same window root + same clock); leaseWrite matches BuildWithAudit's default StubLeaseProvider write-time
        Assert.Empty(audit.ToString());                             // the action itself writes the one audit line
    }

    private sealed class StubLeaseProvider : ILeaseProvider
    {
        private readonly InputLease? _lease; private readonly DateTime _w;
        public StubLeaseProvider(InputLease? lease, DateTime w) { _lease = lease; _w = w; }
        public InputLease? Read(out DateTime lastWriteUtc) { lastWriteUtc = _w; return _lease; }
    }

    private static readonly ActionTarget Notepad = new(nint.Zero, 0, "notepad", "Notepad");
    private static readonly ActionTarget Terminal = new(nint.Zero, 0, "WindowsTerminal", "CASCADIA_HOSTING_WINDOW_CLASS");

    [Fact]
    public void PreflightInput_refuses_an_elevated_server_unless_it_opted_in()
    {
        var (g, _, _) = Build(ValidLease(), elevated: true);
        Assert.Equal(ToolErrorCode.AccessDeniedIntegrity, Assert.Throws<ToolException>(() => g.PreflightInput(Notepad, "click")).Code);
        Build(ValidLease(), elevated: true, allowElevation: true).guard.PreflightInput(Notepad, "click");
    }

    [Fact]
    public void PreflightInput_refuses_a_locked_session()
    {
        var (g, _, env) = Build(ValidLease());
        env.CanDeliver = false;
        Assert.Equal(ToolErrorCode.InputDesktopUnavailable, Assert.Throws<ToolException>(() => g.PreflightInput(Notepad, "click")).Code);
    }

    [Fact]
    public void PreflightInput_refuses_when_the_budget_is_used_up()
    {
        var (g, _, _) = Build(ValidLease());
        for (int i = 0; i < 60; i++) g.KeyType("x", Notepad);
        Assert.Equal(ToolErrorCode.InputBudgetExceeded, Assert.Throws<ToolException>(() => g.PreflightInput(Notepad, "click")).Code);
    }

    [Fact]
    public void PreflightInput_into_a_terminal_needs_the_shells_cap()
    {
        var (g, _, _) = Build(ValidLease());
        Assert.Equal(ToolErrorCode.SinkInterlocked, Assert.Throws<ToolException>(() => g.PreflightInput(Terminal, "click")).Code);
        Build(ValidLease(caps: new[] { "shells" })).guard.PreflightInput(Terminal, "click");
    }

    [Fact]
    public void A_drag_that_ends_in_a_terminal_needs_the_shells_cap()
    {
        var (g, sink, _) = Build(ValidLease());
        var ex = Assert.Throws<ToolException>(() => g.MouseDrag(0, 0, 9, 9, "left", Notepad, Terminal));
        Assert.Equal(ToolErrorCode.SinkInterlocked, ex.Code);
        Assert.Empty(sink.Calls);
    }

    [Fact]
    public void PreflightInput_checks_where_a_drag_ends()
    {
        var (g, _, _) = Build(ValidLease());
        Assert.Equal(ToolErrorCode.SinkInterlocked,
            Assert.Throws<ToolException>(() => g.PreflightInput(Notepad, "drag", Terminal)).Code);
        for (int i = 0; i < 60; i++) g.KeyType("x", Notepad);
        Assert.Equal(ToolErrorCode.InputBudgetExceeded,
            Assert.Throws<ToolException>(() => g.PreflightInput(OtherWindow, "drag", Notepad)).Code);
    }

    private static readonly ActionTarget OtherWindow = new(7, 0, "explorer", "CabinetWClass");

    [Fact]
    public void A_drag_counts_against_the_window_it_ends_in()
    {
        var (g, sink, env) = Build(ValidLease());
        env.HitTest = (x, _) => new PointTarget(x == 0 ? OtherWindow.Root : Notepad.Root, null, null);
        for (int i = 0; i < 59; i++) g.KeyType("x", Notepad);
        g.MouseDrag(0, 0, 9, 9, "left", OtherWindow, Notepad);
        int sent = sink.Calls.Count;
        Assert.Equal(ToolErrorCode.InputBudgetExceeded,
            Assert.Throws<ToolException>(() => g.MouseDrag(0, 0, 9, 9, "left", OtherWindow, Notepad)).Code);
        Assert.Equal(sent, sink.Calls.Count);
    }

    [Fact]
    public void A_drag_counts_against_the_window_it_starts_in()
    {
        var budget = new ActionBudget(maxPerWindow: 1, windowSeconds: 60);
        var (g, sink, _) = Build(ValidLease(), budget: budget);
        Assert.True(budget.TryConsume(OtherWindow.Root, Now, default));
        Assert.Equal(ToolErrorCode.InputBudgetExceeded,
            Assert.Throws<ToolException>(() => g.PreflightInput(OtherWindow, "drag", Notepad)).Code);
        Assert.Equal(ToolErrorCode.InputBudgetExceeded,
            Assert.Throws<ToolException>(() => g.MouseDrag(0, 0, 9, 9, "left", OtherWindow, Notepad)).Code);
        Assert.Empty(sink.Calls);
        Assert.True(budget.HasFreeSlot(Notepad.Root, Now, default)); // refused, so the end window paid nothing
    }

    [Theory]
    [InlineData("consent", ToolErrorCode.TargetDenied)]
    [InlineData(null, ToolErrorCode.TargetDenied)]
    [InlineData("WindowsTerminal", ToolErrorCode.SinkInterlocked)]
    public void A_drag_out_of_a_refused_window_is_refused(string? process, ToolErrorCode expected)
    {
        var audit = new StringWriter();
        var (g, sink, _) = Build(ValidLease(), audit: audit);
        var start = new ActionTarget(nint.Zero, 0, process, "AnyClass");
        Assert.Equal(expected, Assert.Throws<ToolException>(() => g.PreflightInput(start, "drag", Notepad)).Code);
        Assert.Equal(expected, Assert.Throws<ToolException>(() => g.MouseDrag(0, 0, 9, 9, "left", start, Notepad)).Code);
        Assert.Empty(sink.Calls);
        Assert.Empty(audit.ToString());
    }

    [Fact]
    public void A_drag_within_one_window_counts_once()
    {
        var (g, _, _) = Build(ValidLease());
        for (int i = 0; i < 60; i++) g.MouseDrag(0, 0, 9, 9, "left", Notepad, Notepad);
        Assert.Throws<ToolException>(() => g.MouseDrag(0, 0, 9, 9, "left", Notepad, Notepad));
    }

    [Fact]
    public void A_drag_refused_for_the_end_windows_budget_costs_the_start_window_nothing()
    {
        var budget = new ActionBudget(maxPerWindow: 1, windowSeconds: 60);
        var (g, _, _) = BuildWithAudit(ValidLease(), budget: budget);
        Assert.True(budget.TryConsume(Notepad.Root, Now, default));
        Assert.Throws<ToolException>(() => g.MouseDrag(0, 0, 9, 9, "left", OtherWindow, Notepad));
        Assert.True(budget.HasFreeSlot(OtherWindow.Root, Now, default));
    }

    public static TheoryData<int, string> UnusableShellsLeases => new() { { 0, Sid }, { 1, "S-1-5-21-2" } };

    [Theory, MemberData(nameof(UnusableShellsLeases))]
    public void Text_mutation_in_a_terminal_ignores_an_expired_or_foreign_shells_lease(int minute, string sid)
    {
        var lease = new InputLease(new DateTime(2030, 1, 1, 0, minute, 0, DateTimeKind.Utc), sid, new[] { "shells" });
        var (g, _, _) = Build(lease);
        Assert.Equal(ToolErrorCode.SinkInterlocked, Assert.Throws<ToolException>(() => g.AuthorizeTextMutation(Terminal, "set_caret")).Code);
        Assert.Equal(ToolErrorCode.SinkInterlocked, Assert.Throws<ToolException>(() => g.PreflightTextMutation(Terminal)).Code);
    }

    [Fact]
    public void Text_mutation_in_a_terminal_is_permitted_with_a_valid_shells_lease()
    {
        var (g, _, audit) = BuildWithAudit(ValidLease(caps: new[] { "shells" }));
        g.PreflightTextMutation(Terminal);
        Assert.Empty(audit.ToString());   // the edit itself writes the one audit line
        g.AuthorizeTextMutation(Terminal, "set_caret");
        Assert.Contains("action=set_caret", audit.ToString());
    }

    [Theory, MemberData(nameof(UnusableShellsLeases))]
    public void An_expired_or_foreign_lease_reads_as_locked_everywhere(int minute, string sid)
    {
        var lease = new InputLease(new DateTime(2030, 1, 1, 0, minute, 0, DateTimeKind.Utc), sid, new[] { "shells" });
        var (g, sink, _) = Build(lease);
        Assert.Equal(ToolErrorCode.InputNotLeased, Assert.Throws<ToolException>(() => g.KeyType("x", Notepad)).Code);
        Assert.Equal(ToolErrorCode.InputNotLeased, Assert.Throws<ToolException>(() => g.PreflightInput(Notepad, "click")).Code);
        Assert.Equal(new LeaseStatus(false, 0, false), g.Status());
        Assert.Empty(sink.Calls);
    }

    [Fact]
    public void An_elevated_server_that_opted_in_sends_input()
    {
        var (g, sink, _) = Build(ValidLease(), elevated: true, allowElevation: true);
        g.KeyType("hi", Notepad);
        Assert.Equal("KeyType:hi", Assert.Single(sink.Calls));
    }

    /// Each row clears one more gate and leaves every later one failing, so the code names the gate that ran first.
    [Theory]
    [InlineData(0, ToolErrorCode.AccessDeniedIntegrity)]
    [InlineData(1, ToolErrorCode.InputNotLeased)]
    [InlineData(2, ToolErrorCode.TargetDenied)]
    [InlineData(3, ToolErrorCode.InputDesktopUnavailable)]
    [InlineData(4, ToolErrorCode.InputBudgetExceeded)]
    public void The_gates_run_in_one_order_and_a_refusal_leaves_no_audit_line(int cleared, ToolErrorCode expected)
    {
        var audit = new StringWriter();
        var (g, sink, env) = Build(cleared > 1 ? ValidLease() : null, elevated: cleared == 0,
            budget: new ActionBudget(maxPerWindow: 0), audit: audit);
        env.CanDeliver = cleared > 3;
        var target = cleared > 2 ? Notepad : new ActionTarget(nint.Zero, 0, "consent", "Credential");

        Assert.Equal(expected, Assert.Throws<ToolException>(() => g.KeyType("x", target)).Code);
        Assert.Equal(expected, Assert.Throws<ToolException>(() => g.PreflightInput(target, "type")).Code);
        Assert.Equal(expected, Assert.Throws<ToolException>(() => g.MouseDrag(0, 0, 9, 9, "left", Notepad, target)).Code);
        Assert.Equal(expected, Assert.Throws<ToolException>(() => g.PreflightInput(Notepad, "drag", target)).Code);
        Assert.Empty(sink.Calls);
        Assert.Empty(audit.ToString());
    }

    [Fact]
    public void A_refusal_before_the_budget_gate_spends_no_slot()
    {
        var budget = new ActionBudget(maxPerWindow: 1, windowSeconds: 60);
        var (g, _, env) = Build(ValidLease(), budget: budget);
        Assert.Throws<ToolException>(() => g.KeyType("x", Terminal));
        env.CanDeliver = false;
        Assert.Throws<ToolException>(() => g.KeyType("x", Notepad));
        Assert.Equal(1, budget.Remaining(Notepad.Root, Now, default));
    }

    private sealed class CountingLeases(InputLease? lease) : ILeaseProvider
    {
        public int Reads { get; private set; }
        public InputLease? Read(out DateTime lastWriteUtc) { Reads++; lastWriteUtc = default; return lease; }
    }

    /// Two reads in one decision could check one unlock and act on another.
    [Fact]
    public void Each_decision_reads_the_lease_once()
    {
        var env = new FakePlatformEnvironment();
        var leases = new CountingLeases(ValidLease());
        var g = new InputGuard(new RecordingSyntheticInput(env), env, leases, new ActionBudget(), new InputAudit(TextWriter.Null),
            TestAppPolicy.Instance, currentSid: Sid, isElevated: false, allowElevation: false, clock: () => Now);
        g.KeyType("x", Notepad);
        Assert.Equal(1, leases.Reads);
        g.PreflightInput(Notepad, "type");
        Assert.Equal(2, leases.Reads);
        g.AuthorizeTextMutation(Notepad, "set_caret");
        Assert.Equal(3, leases.Reads);
    }

    private static ActionTarget WithElement(string runtimeId) =>
        new(nint.Zero, 5, "notepad", "Notepad", new ElementIdentity(runtimeId, null, null, null, default));

    /// The sender compares this number with the window it is about to reach. Most tests here use 0 on both sides, where
    /// a lost number would go unnoticed.
    [Fact]
    public void Every_action_names_its_own_window_to_the_sender_and_the_audit()
    {
        var audit = new StringWriter();
        var budget = new ActionBudget(maxPerWindow: 4, windowSeconds: 60);
        var (g, sink, env) = Build(ValidLease(), budget: budget, audit: audit);
        ActionTarget target = new(42, 0, "notepad", "Notepad"), drop = new(43, 0, "explorer", "CabinetWClass");
        env.ForegroundRoot = 42;
        env.HitTest = (x, _) => new PointTarget(x == 9 ? 43 : 42, null, null);

        g.KeyType("x", target);
        g.KeyChord([], "Enter", target);
        g.MouseClick(1, 1, "left", 1, [], target);
        g.MouseDrag(0, 0, 9, 9, "left", target, drop);
        g.AuthorizeTextMutation(target, "set_caret");

        Assert.Equal(4, sink.Calls.Count);
        Assert.Equal(0, budget.Remaining(42, Now, default));
        Assert.Equal(3, budget.Remaining(43, Now, default));
        var windows = audit.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Split(' ').Single(f => f.StartsWith("window=")));
        Assert.Equal(["window=42", "window=42", "window=42", "window=42", "window=43", "window=42"], windows);
    }

    [Fact]
    public void Every_action_is_audited_with_its_name_its_size_and_its_element()
    {
        var (g, sink, audit) = BuildWithAudit(ValidLease());
        g.KeyType("hello", WithElement("1"));
        g.KeyChord(new[] { "Ctrl", "Shift" }, "S", WithElement("2"));
        g.MouseClick(10, 20, "left", 2, new[] { "Shift", "Alt" }, WithElement("3"));
        g.MouseDrag(0, 0, 9, 9, "left", WithElement("4"), WithElement("5"));
        g.AuthorizeTextMutation(WithElement("6"), "set_caret");

        var lines = audit.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Collection(lines,
            l => Assert.Contains("action=type len=5 rid=\"1\"", l),
            l => Assert.Contains("action=key len=3 rid=\"2\"", l),
            l => Assert.Contains("action=click len=2 rid=\"3\"", l),
            l => Assert.Contains("action=drag len=1 rid=\"4\"", l),
            l => Assert.Contains("action=drag-drop len=1 rid=\"5\"", l),
            l => Assert.Contains("action=set_caret len=0 rid=\"6\"", l));
        Assert.Equal(new[] { "KeyType:hello", "KeyChord:Ctrl+Shift+S", "MouseClick:left:10,20:2", "MouseDrag:left:0,0->9,9" }, sink.Calls);
        Assert.Equal("Shift+Alt", Assert.Single(sink.ClickModifiers));
    }
}
