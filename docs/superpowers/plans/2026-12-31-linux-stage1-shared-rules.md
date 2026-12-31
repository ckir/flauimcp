# Stage 1: Shared Safety Rules Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Put the safety rules in one project that both the Windows and the Linux server use, with no change on Windows.

**Architecture:** 19 files move unchanged from `FlaUI.Mcp.Core` to a new `net10.0` project, `FlaUI.Mcp.Shared`, which Core references. Afterwards the app lists become something each server supplies.

**Tech Stack:** .NET 10, xUnit 2.9.3.

**Spec:** `docs/superpowers/specs/2026-12-31-linux-agent-desktop-design.md` (sections 6 and 8). Parent plan: `docs/superpowers/plans/2026-12-31-linux-agent-desktop.md`.

## Global Constraints

- "Moves must not change Windows behaviour or any namespace."
- New `.cs` files start with the licence header used by every file in the repo (text in `header.txt`).
- No `.csproj` may mention `TreatWarningsAsErrors`; `BuildPropertySweepTests` fails if one does.
- `Microsoft.Extensions.Logging.Abstractions` stays at `10.0.9`.
- Baseline on Linux, measured twice: 1,251 headless tests, 1,168 pass, 83 fail. The same tests must pass and fail afterwards. The 83 are judged by Windows CI.
- Commit only the files a task names. Do not push.

## Review Focus

- A process that cannot be identified must stay denied (Task 1).
- A denied window class with an ordinary process, and the reverse (Task 1).
- Names with spaces around them or different capitals (Task 1).
- Names close to a listed one, such as `keepass2`, must not change their answer (Task 1).
- A server that supplies no lists must refuse everything (Task 3).

---

### Task 1: Record today's Windows answers

**Files:**
- Test: `test/FlaUI.Mcp.Tests/Interaction/WindowsPolicyAnswersTests.cs` (create)

**Interfaces:**
- Consumes: `ActionPolicy.Classify(string? processName, string? windowClass)` returning `ActionVerdict`, and `PerceptionPolicy.IsDenied(string? processName)` returning `bool`.
- Produces: tests that Tasks 2 and 3 must keep green. Only the two private helpers may change later.

These tests describe existing behaviour, so they pass on the first run. If one fails, STOP and report it; do not change the expected value.

- [ ] **Step 1: Create the test file** with the licence header, then:

```csharp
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
}
```

- [ ] **Step 2: Run the headless suite** with the harness command given in the dispatch. Expected: 45 new tests, all passing; `missing []`; `CHANGED []`.
- [ ] **Step 3: Prove the tests can fail.** Temporarily remove `"pwsafe"` from `PerceptionPolicy.cs`, run again, confirm that exactly one new test fails, then restore the file (`git diff --stat -- src` must print nothing).
- [ ] **Step 4: Commit** only the test file: `test(policy): record the Windows app list answers`

### Task 2: Move the 19 files

**Files:**
- Test: `test/FlaUI.Mcp.Tests/Interaction/WindowsPolicyAnswersTests.cs` (add one theory, before the move)
- Create: `src/FlaUI.Mcp.Shared/FlaUI.Mcp.Shared.csproj`
- Modify: `src/FlaUI.Mcp.Core/FlaUI.Mcp.Core.csproj`, `FlaUI.Mcp.slnx`
- Move from `src/FlaUI.Mcp.Core/` to the same subfolder of `src/FlaUI.Mcp.Shared/`:
  - `Interaction/`: `InputLease.cs`, `ActionBudget.cs`, `InputAudit.cs`, `InputGuard.cs`, `ActionPolicy.cs`, `FileLeaseProvider.cs`, `ILeaseProvider.cs`, `ISyntheticInput.cs`, `IPlatformEnvironment.cs`, `KeyChordParser.cs`
  - `Perception/`: `PerceptionPolicy.cs`, `SensitivityClassifier.cs`, `Sensitivity.cs`, `RedactionRules.cs`, `RedactionPolicy.cs`
  - `Errors/`: `ToolErrorCode.cs`, `ToolException.cs`
  - `Logging/`: `LogEvent.cs`, `LogAttributes.cs`

**Interfaces:**
- Produces: assembly `FlaUI.Mcp.Shared` (`net10.0`) with every moved type under its existing `FlaUI.Mcp.Core.*` namespace.

- [ ] **Step 0: Close gaps found in the Task 1 review.** Add this theory to the end of the test class, run the headless suite (10 new cases, all passing) and commit it alone: `test(policy): record near-miss and mixed-up list answers`

```csharp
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
```

- [ ] **Step 1: Create the project file**

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <LangVersion>latest</LangVersion>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" Version="10.0.9" />
  </ItemGroup>

</Project>
```

- [ ] **Step 2: Move the files** with `git mv`, changing nothing in them.
- [ ] **Step 3: Reference it.** Add `<ProjectReference Include="..\FlaUI.Mcp.Shared\FlaUI.Mcp.Shared.csproj" />` to Core in its own `ItemGroup`, and the project to the `/src/` folder of `FlaUI.Mcp.slnx`. Keep each file's existing byte order mark and line endings.
- [ ] **Step 4: Check.** `git diff --cached -M --name-status` shows `R100` for all 19 files. The headless suite shows `missing [] new 0 CHANGED []` against the Step 0 result.
- [ ] **Step 5: Commit** `refactor: move the safety rules to FlaUI.Mcp.Shared`

### Tasks 3 and 4: not written yet

- Task 3: let each server supply its app lists. The approach is an open choice for the owner.
- Task 4: run the shared tests on Linux with plain `dotnet test`, and add that to CI.

They are written against the code that exists once Task 2 is committed.
