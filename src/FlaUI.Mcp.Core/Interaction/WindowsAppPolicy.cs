// Copyright (c) 2026 Costas Kirgoussios
//
// This software is licensed under the PolyForm Noncommercial License 1.0.0.
// You may obtain a copy of the License at:
// https://polyformproject.org/licenses/noncommercial/1.0.0/

namespace FlaUI.Mcp.Core.Interaction;

/// <summary>The Windows app lists. Process base names have no ".exe", as
/// System.Diagnostics.Process.ProcessName reports them.</summary>
public static class WindowsAppPolicy
{
    public static AppPolicy Instance { get; } = new(new AppLists
    {
        // Conservative default set of common desktop credential stores.
        CredentialStores =
        [
            "1password", "1passwordbrowsersupport",
            "bitwarden", "bitwarden-desktop",
            "keepass", "keepassxc",
            "keeper",
            "dashlane",
            "lastpass",
            "nordpass",
            "enpass",
            "protonpass", "proton pass",
            "roboform",
            "passwordsafe", "pwsafe",
        ],
        SystemPrompts = ["consent", "winlogon", "lockapp", "logonui", "credentialuihost"],
        Terminals = ["windowsterminal", "cmd", "powershell", "pwsh", "conhost"],
        TerminalWindowClasses = ["ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS"],
    });
}
