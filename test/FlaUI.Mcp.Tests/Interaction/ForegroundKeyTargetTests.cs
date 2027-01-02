// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using FlaUI.Mcp.Core.Interaction;
using FlaUI.Mcp.Server.Tools;
using Xunit;

namespace FlaUI.Mcp.Tests.Interaction;

/// <summary>Which program the guard judges for desktop_key without a target.</summary>
public class ForegroundKeyTargetTests
{
    private static ActionTarget Target((int, string?, string?)? focused) => InputTools.ForegroundKeyTarget(7, focused,
        new FakePlatformEnvironment { RootResult = new PointTarget(7, "notepad", "Notepad") });

    [Fact]
    public void The_focused_element_is_judged_not_the_window_around_it() =>
        Assert.Equal(new ActionTarget(7, 42, "WindowsTerminal", "TermControl"), Target((42, "WindowsTerminal", "TermControl")));

    [Fact]
    public void Nothing_focused_means_the_window_is_judged() =>
        Assert.Equal(new ActionTarget(7, 0, "notepad", "Notepad"), Target(null));

    [Fact]
    public void A_focused_element_of_an_unknown_process_is_refused_even_in_an_allowed_window()
    {
        var t = Target((0, null, "ConsoleWindowClass"));
        Assert.Equal(new ActionTarget(7, 0, null, "ConsoleWindowClass"), t);
        Assert.Equal(ActionVerdict.Denied, WindowsAppPolicy.Instance.Classify(t.ProcessName, t.WindowClass));
    }
}
