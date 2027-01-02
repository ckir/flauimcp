// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using FlaUI.Mcp.Core.Perception;
using FlaUI.Mcp.Core.Threading;
using FlaUI.Mcp.Core.Windows;
using FlaUI.Mcp.Server;
using FlaUI.Mcp.Server.Logging;
using FlaUI.Mcp.Server.Tools;
using Xunit;

namespace FlaUI.Mcp.Tests.Logging;

/// <summary>Spec §6.3: how a call is classified. Which window is in front depends on the
/// real desktop, so for the foreground branch only the parts that do not are tested.</summary>
public sealed class CallSensitivityTests : IDisposable
{
    private readonly AutomationDispatcher _d = new();
    private readonly WindowManager _wm;
    public CallSensitivityTests() { _wm = new WindowManager(_d, new CapturingLogger<WindowManager>()); }
    public void Dispose() { if (_hwnd != IntPtr.Zero) DestroyWindow(_hwnd); _d.Dispose(); }

    private IntPtr _hwnd;

    /// A real, invisible window of this process: Windows cannot say who owns a made-up window number.
    private string OwnWindow()
    {
        _hwnd = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, HwndMessage, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero, _hwnd);
        return _wm.LazyHandleFor(_hwnd, Environment.ProcessId);
    }

    private static readonly IntPtr HwndMessage = -3;
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(uint exStyle, string cls, string? name, uint style, int x, int y, int w, int h,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);

    private CallSensitivity Make(bool rulesLoaded, SensitivityClassifier? classifier = null) => new(_wm, classifier ?? SensitivityClassifier.OsOnly,
        new ServerOptions(ReadOnly: false, AllowElevation: false, RedactionRules: rulesLoaded ? "rules.json" : null));

    private static ToolEntry Tool(string name) =>
        ToolParameterCatalog.FromAssembly(typeof(ToolResponse).Assembly).Find(name)!;

    private static Dictionary<string, JsonElement> Args(string json) => OnDiskHarness.Args(json);

    [Fact]
    public void A_handle_minted_for_this_process_is_not_sensitive_and_not_targetless()
    {
        var self = Process.GetCurrentProcess().ProcessName;
        Assert.False(PerceptionPolicy.IsDenied(self), $"test host '{self}' is on the deny list");
        var id = OwnWindow();
        Assert.Equal((false, false), Make(false).Decide(Tool("desktop_get_text"), Args($$"""{"window":"{{id}}"}""")));
    }

    internal static SensitivityClassifier RuleFor(string? process) => SensitivityClassifier.ForRules(
        [new RedactionRule("r", process, global: process is null, automationId: "acct", automationIdPattern: null, namePattern: null)]);

    [Fact]
    public void A_window_of_an_app_with_a_rule_is_sensitive()
    {
        var id = OwnWindow();
        var sut = Make(true, RuleFor(Process.GetCurrentProcess().ProcessName));
        Assert.Equal((true, false), sut.Decide(Tool("desktop_get_text"), Args($$"""{"window":"{{id}}"}""")));
    }

    [Fact]
    public void A_window_that_has_closed_is_sensitive()
    {
        var id = OwnWindow();
        Assert.True(DestroyWindow(_hwnd));
        _hwnd = IntPtr.Zero;
        Assert.Equal((true, false), Make(false).Decide(Tool("desktop_get_text"), Args($$"""{"window":"{{id}}"}""")));
    }

    [Fact]
    public void An_unknown_window_id_fails_closed()
    {
        Assert.Equal((true, false), Make(false).Decide(Tool("desktop_get_text"), Args("""{"window":"w999"}""")));
    }

    [Fact]
    public void No_window_arg_is_targetless_and_sensitive_only_when_rules_are_loaded()
    {
        var tool = Tool("desktop_clipboard_set");
        Assert.False(tool.ForegroundTarget);
        var args = Args("""{"text":"x"}""");
        Assert.Equal((false, true), Make(false).Decide(tool, args));
        Assert.Equal((true, true), Make(true).Decide(tool, args));
    }

    /// A rule for every app makes any window in front sensitive, whichever it is.
    [Fact]
    public void A_tool_that_acts_on_the_window_in_front_is_judged_by_that_window()
    {
        var tool = Tool("desktop_key");
        Assert.True(tool.ForegroundTarget);
        var args = Args("""{"chord":"Enter"}""");
        Assert.False(Make(false).Decide(tool, args).Targetless);
        Assert.Equal((true, false), Make(false, RuleFor(null)).Decide(tool, args));
    }

    [Fact]
    public void An_empty_window_arg_falls_through_to_the_targetless_rule()
    {
        var tool = Tool("desktop_get_text");
        var args = Args("""{"window":""}""");
        Assert.Equal((false, true), Make(false).Decide(tool, args));
        Assert.Equal((true, true), Make(true).Decide(tool, args));
    }
}

/// <summary>Which process names are masked in the log, and make a call sensitive.</summary>
public sealed class SensitiveProcessTests
{
    [Theory]
    [InlineData("keepass", "other", true)]    // on the deny list
    [InlineData(null, "other", true)]         // unknown
    [InlineData("", "other", true)]
    [InlineData("billing", "Billing", true)]  // has a rule
    [InlineData("notepad", "Billing", false)] // the rule is for another app
    [InlineData("notepad", null, true)]       // a rule for every app
    public void A_process_is_sensitive_when_denied_unknown_or_covered_by_a_rule(string? process, string? ruleFor, bool expected) =>
        Assert.Equal(expected, CallSensitivity.IsSensitiveProcess(process, CallSensitivityTests.RuleFor(ruleFor)));

    [Theory]
    [InlineData("keepass", true)]
    [InlineData("", true)]
    [InlineData("notepad", false)]
    public void Without_rules_only_denied_or_unknown_processes_are_sensitive(string process, bool expected) =>
        Assert.Equal(expected, CallSensitivity.IsSensitiveProcess(process, SensitivityClassifier.OsOnly));
}
