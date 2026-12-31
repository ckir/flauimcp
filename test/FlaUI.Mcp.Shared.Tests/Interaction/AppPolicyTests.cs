// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using FlaUI.Mcp.Core.Interaction;
using Xunit;

namespace FlaUI.Mcp.Tests.Interaction;

public class AppPolicyTests
{
    private static AppPolicy Policy(string[]? stores, string[]? terminals) =>
        new(new AppLists { CredentialStores = stores!, Terminals = terminals!, SystemPrompts = [] });

    public static TheoryData<string[]?, string[]?> MissingRequiredLists => new()
    {
        { null, ["term"] }, { [], ["term"] }, { [" ", null!], ["term"] },
        { ["vault"], null }, { ["vault"], [] }, { ["vault"], [" ", null!] },
    };

    [Theory, MemberData(nameof(MissingRequiredLists))]
    public void A_missing_or_empty_required_list_blocks_everything(string[]? stores, string[]? terminals)
    {
        var policy = Policy(stores, terminals);
        Assert.True(policy.IsReadDenied("notepad"));
        Assert.Equal(ActionVerdict.Denied, policy.Classify("notepad", "Notepad"));
        Assert.Equal(ActionVerdict.Denied, policy.Classify("term", null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t")]
    public void An_app_that_cannot_be_identified_is_refused_whatever_its_window_class(string? processName)
    {
        var policy = Policy(["vault"], ["term"]);
        Assert.True(policy.IsReadDenied(processName));
        Assert.Equal(ActionVerdict.Denied, policy.Classify(processName, null));
        Assert.Equal(ActionVerdict.Denied, policy.Classify(processName, "DirectUIHWND"));
    }

    [Fact]
    public void The_window_class_list_may_be_left_out()
    {
        var policy = Policy(["vault"], ["term"]);
        Assert.False(policy.IsReadDenied("notepad"));
        Assert.Equal(ActionVerdict.Allowed, policy.Classify("notepad", "ConsoleWindowClass"));
        Assert.Equal(ActionVerdict.Interlocked, policy.Classify("term", null));
        Assert.Equal(ActionVerdict.Denied, policy.Classify("vault", null));
    }

    [Fact]
    public void A_null_prompt_or_window_class_list_counts_as_empty()
    {
        var policy = new AppPolicy(new AppLists
        {
            CredentialStores = ["vault"], Terminals = ["term"], SystemPrompts = null!, TerminalWindowClasses = null!,
        });
        Assert.Equal(ActionVerdict.Allowed, policy.Classify("notepad", "Notepad"));
        Assert.Equal(ActionVerdict.Denied, policy.Classify("vault", null));
        Assert.Equal(ActionVerdict.Interlocked, policy.Classify("term", null));
    }

    [Fact]
    public void Supplied_entries_are_trimmed_and_blank_ones_ignored()
    {
        var policy = Policy([" Vault ", "", null!], ["\tTerm\n"]);
        Assert.True(policy.IsReadDenied("vault"));
        Assert.Equal(ActionVerdict.Interlocked, policy.Classify("term", null));
        Assert.Equal(ActionVerdict.Allowed, policy.Classify("notepad", ""));
    }

    [Fact]
    public void Changing_a_supplied_list_later_changes_nothing()
    {
        var stores = new List<string> { "vault" };
        var policy = new AppPolicy(new AppLists { CredentialStores = stores, Terminals = ["term"], SystemPrompts = [] });
        stores.Clear();
        Assert.True(policy.IsReadDenied("vault"));
        Assert.False(policy.IsReadDenied("notepad"));
    }

    [Theory]
    [InlineData(nameof(AppLists.CredentialStores))]
    [InlineData(nameof(AppLists.Terminals))]
    [InlineData(nameof(AppLists.SystemPrompts))]
    public void A_server_cannot_leave_out_this_list_by_accident(string list)
        => Assert.True(typeof(AppLists).GetProperty(list)!.IsDefined(typeof(RequiredMemberAttribute), inherit: false));

    [Fact]
    public void A_terminal_window_class_is_interlocked_whatever_the_process()
    {
        var policy = new AppPolicy(new AppLists
        {
            CredentialStores = ["vault"], Terminals = ["term"], SystemPrompts = ["prompt"], TerminalWindowClasses = [" TermClass "],
        });
        Assert.Equal(ActionVerdict.Interlocked, policy.Classify("notepad", "termclass"));
        Assert.Equal(ActionVerdict.Denied, policy.Classify("vault", "TermClass"));
        Assert.Equal(ActionVerdict.Denied, policy.Classify("prompt", "TermClass"));
    }
}
