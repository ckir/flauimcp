// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System;
using FlaUI.Mcp.Core.Interaction;
using FlaUI.Mcp.Core.Perception;
using Xunit;

namespace FlaUI.Mcp.Tests.Interaction;

/// <summary>Records every answer the Windows app lists give, so that moving or restructuring the lists
/// cannot change one unnoticed. Only the two helpers may change; the expected values may not.</summary>
public class WindowsPolicyAnswersTests
{
    private static ActionVerdict Classify(string? process, string? windowClass) => ActionPolicy.Classify(process, windowClass);
    private static bool IsDenied(string? process) => PerceptionPolicy.IsDenied(process);

    public static TheoryData<string> CredentialStores => new()
    {
        "1password", "1passwordbrowsersupport", "bitwarden", "bitwarden-desktop", "keepass", "keepassxc",
        "keeper", "dashlane", "lastpass", "nordpass", "enpass", "protonpass", "proton pass", "roboform",
        "passwordsafe", "pwsafe",
    };

    public static TheoryData<string> SystemPrompts => new()
    {
        "consent", "winlogon", "lockapp", "logonui", "credentialuihost",
    };

    public static TheoryData<string> TerminalProcesses => new()
    {
        "windowsterminal", "cmd", "powershell", "pwsh", "conhost",
    };

    public static TheoryData<string> TerminalClasses => new()
    {
        "ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS",
    };

    public static TheoryData<string> UnlistedNames => new()
    {
        "notepad", "chrome", "explorer", "code", "electron", "unknown", "keepass2", "keepass.exe", "cmd.exe",
        "bash", "wsl", "konsole", "gnome-terminal-server", "foot",
    };

    [Theory, MemberData(nameof(CredentialStores))]
    public void Credential_stores_cannot_be_read_or_operated(string name)
    {
        Assert.True(IsDenied(name));
        Assert.True(IsDenied($" {name.ToUpperInvariant()} "));
        Assert.Equal(ActionVerdict.Denied, Classify(name, "AnyClass"));
        Assert.Equal(ActionVerdict.Denied, Classify($" {name.ToUpperInvariant()} ", null));
    }

    [Theory, MemberData(nameof(SystemPrompts))]
    public void System_prompts_can_be_read_but_not_operated(string name)
    {
        Assert.False(IsDenied(name));
        Assert.Equal(ActionVerdict.Denied, Classify(name, null));
        Assert.Equal(ActionVerdict.Denied, Classify($" {name.ToUpperInvariant()} ", "AnyClass"));
    }

    [Theory, MemberData(nameof(TerminalProcesses))]
    public void Terminal_processes_are_interlocked(string name)
    {
        Assert.False(IsDenied(name));
        Assert.Equal(ActionVerdict.Interlocked, Classify(name, null));
        Assert.Equal(ActionVerdict.Interlocked, Classify($" {name.ToUpperInvariant()} ", "AnyClass"));
    }

    [Theory, MemberData(nameof(TerminalClasses))]
    public void Terminal_window_classes_are_interlocked_unless_the_process_is_denied(string windowClass)
    {
        Assert.Equal(ActionVerdict.Interlocked, Classify("notepad", windowClass));
        Assert.Equal(ActionVerdict.Interlocked, Classify("notepad", $" {windowClass.ToUpperInvariant()} "));
        Assert.Equal(ActionVerdict.Denied, Classify("consent", windowClass));
        Assert.Equal(ActionVerdict.Denied, Classify("keepass", windowClass));
        Assert.Equal(ActionVerdict.Denied, Classify(null, windowClass));
    }

    [Theory, MemberData(nameof(UnlistedNames))]
    public void Unlisted_names_are_allowed(string name)
    {
        Assert.False(IsDenied(name));
        Assert.Equal(ActionVerdict.Allowed, Classify(name, null));
        Assert.Equal(ActionVerdict.Allowed, Classify(name, "AnyClass"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_unidentified_process_is_denied(string? name)
    {
        Assert.True(IsDenied(name));
        Assert.Equal(ActionVerdict.Denied, Classify(name, null));
        Assert.Equal(ActionVerdict.Denied, Classify(name, "Notepad"));
    }

    [Theory]
    [InlineData("notepad", "")]
    [InlineData("notepad", "   ")]
    [InlineData("notepad", "ConsoleWindowClassEx")]
    [InlineData("notepad", "cmd")]
    [InlineData("notepad", "consent")]
    [InlineData("notepad", "keepass")]
    [InlineData("ConsoleWindowClass", null)]
    public void Lists_match_whole_names_and_only_their_own_argument(string process, string? windowClass)
        => Assert.Equal(ActionVerdict.Allowed, Classify(process, windowClass));

    [Theory]
    [InlineData("\tkeepass\r\n", ActionVerdict.Denied)]
    [InlineData("\tcmd\r\n", ActionVerdict.Interlocked)]
    [InlineData("\t\r\n", ActionVerdict.Denied)]
    public void Any_whitespace_around_a_name_is_ignored(string process, ActionVerdict expected)
        => Assert.Equal(expected, Classify(process, null));
}
