// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

using FlaUI.Mcp.Core.Interaction;

namespace FlaUI.Mcp.Tests.Interaction;

/// <summary>A small policy for tests of shared code, which cannot use the Windows lists.</summary>
internal static class TestAppPolicy
{
    public static AppPolicy Instance { get; } = new(new AppLists
    {
        CredentialStores = ["keepass"],
        Terminals = ["windowsterminal"],
        SystemPrompts = ["consent"],
        TerminalWindowClasses = ["CASCADIA_HOSTING_WINDOW_CLASS"],
    });
}
