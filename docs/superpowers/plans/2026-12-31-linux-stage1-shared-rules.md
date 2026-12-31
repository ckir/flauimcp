# Stage 1: Shared Safety Rules Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Put the safety rules in one project that both the Windows and the Linux server use, with no change on Windows.

**Architecture:** 19 files move unchanged from `FlaUI.Mcp.Core` to a new `net10.0` project, `FlaUI.Mcp.Shared`, which Core references. Then the app lists become something each server supplies.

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

### Task 3: Let each server supply its app lists

**Files:**
- Create: `src/FlaUI.Mcp.Shared/Interaction/AppPolicy.cs`, `src/FlaUI.Mcp.Core/Interaction/WindowsAppPolicy.cs`, `test/FlaUI.Mcp.Tests/Interaction/AppPolicyTests.cs`, `test/FlaUI.Mcp.Tests/Interaction/TestAppPolicy.cs`
- Move back to Core as thin wrappers: `Interaction/ActionPolicy.cs`, `Perception/PerceptionPolicy.cs` (from `src/FlaUI.Mcp.Shared/` to `src/FlaUI.Mcp.Core/`)
- Modify: `src/FlaUI.Mcp.Shared/Interaction/InputGuard.cs`, `src/FlaUI.Mcp.Server/Program.cs`
- Modify (constructor call only): `test/FlaUI.Mcp.Tests/Interaction/InputToolsTests.cs`, `test/FlaUI.Mcp.Tests/Logging/InputDecisionLoggingTests.cs`, `test/FlaUI.Mcp.Tests/Tray/TrayDesktopTests.cs`, `test/FlaUI.Mcp.Tests/Tray/TrayRightClickTests.cs`
- Modify: `test/FlaUI.Mcp.Tests/Interaction/InputGuardTests.cs`

**Interfaces (produced), all in namespace `FlaUI.Mcp.Core.Interaction`:**

```csharp
public enum ActionVerdict { Allowed, Interlocked, Denied }   // moves from ActionPolicy.cs to AppPolicy.cs

public sealed record AppLists
{
    public required IReadOnlyCollection<string> CredentialStores { get; init; }  // cannot be read or operated
    public required IReadOnlyCollection<string> Terminals { get; init; }         // need the shells capability
    public IReadOnlyCollection<string> SystemPrompts { get; init; } = [];         // can be read, not operated
    public IReadOnlyCollection<string> TerminalWindowClasses { get; init; } = []; // need the shells capability
}

public sealed class AppPolicy
{
    public AppPolicy(AppLists lists);
    public bool IsReadDenied(string? processName);
    public ActionVerdict Classify(string? processName, string? windowClass);
}

public static class WindowsAppPolicy { public static AppPolicy Instance { get; } }   // in Core
```

- `InputGuard`'s constructor gains a required `AppPolicy policy` directly after `InputAudit audit`, checked with `ArgumentNullException.ThrowIfNull`. It has no default and no fallback.
- `ActionPolicy.Classify` and `PerceptionPolicy.IsDenied` keep their signatures and only call `WindowsAppPolicy.Instance`.

**Rules `AppPolicy` must keep**
- The matching logic is today's `Classify` and `IsDenied`, unchanged in order and result.
- It copies the lists when constructed: entries trimmed, blank and null entries dropped, compared with `StringComparer.OrdinalIgnoreCase`.
- If `CredentialStores` or `Terminals` is null, or empty after that clean-up, it blocks everything: `IsReadDenied` is always true and `Classify` is always `Denied`.
- The two explanatory comments (F5 fail-closed in `Classify`; "AN UNIDENTIFIABLE PROCESS IS DENIED" on `IsDenied`) move with the logic. The comment naming "Win+R / browser address bar" is copied as it is; correcting it is not part of this task.

- [ ] **Step 1: Write the failing tests.** `TestAppPolicy.cs` (licence header, then):

```csharp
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
```

`AppPolicyTests.cs` (licence header, then):

```csharp
using System.Collections.Generic;
using FlaUI.Mcp.Core.Interaction;
using Xunit;

namespace FlaUI.Mcp.Tests.Interaction;

public class AppPolicyTests
{
    private static AppPolicy Policy(string[]? stores, string[]? terminals) =>
        new(new AppLists { CredentialStores = stores!, Terminals = terminals! });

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

    [Fact]
    public void Optional_lists_may_be_left_out()
    {
        var policy = Policy(["vault"], ["term"]);
        Assert.False(policy.IsReadDenied("notepad"));
        Assert.Equal(ActionVerdict.Allowed, policy.Classify("notepad", "ConsoleWindowClass"));
        Assert.Equal(ActionVerdict.Interlocked, policy.Classify("term", null));
        Assert.Equal(ActionVerdict.Denied, policy.Classify("vault", null));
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
        var policy = new AppPolicy(new AppLists { CredentialStores = stores, Terminals = ["term"] });
        stores.Clear();
        Assert.True(policy.IsReadDenied("vault"));
        Assert.False(policy.IsReadDenied("notepad"));
    }
}
```

In `InputGuardTests.cs`, give `Build` a last parameter `AppPolicy? policy = null`, pass `policy ?? TestAppPolicy.Instance` to the guard, pass `TestAppPolicy.Instance` in `BuildWithAudit`, and add:

```csharp
    [Fact]
    public void The_guard_uses_the_policy_it_was_given()
    {
        var policy = new AppPolicy(new AppLists { CredentialStores = ["vault"], Terminals = ["term"] });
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
        var (g, sink, _) = Build(ValidLease(), policy: new AppPolicy(new AppLists { CredentialStores = [], Terminals = [] }));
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
```

- [ ] **Step 2: Confirm they fail** because `AppPolicy` does not exist (build error).
- [ ] **Step 3: Implement** the types above. `WindowsAppPolicy` holds the 16 + 5 + 5 + 2 names exactly as they are today.
- [ ] **Step 4: Update the callers.** `Program.cs` and the two Tray tests and `InputToolsTests` pass `WindowsAppPolicy.Instance`; `InputDecisionLoggingTests` passes `TestAppPolicy.Instance`.
- [ ] **Step 5: Run the headless suite.** Expected: 12 new tests passing, `missing []`, `CHANGED []`. `WindowsPolicyAnswersTests.cs` is not edited.
- [ ] **Step 6: Commit** `feat(policy): let each server supply its app lists`

### Task 4: Run the shared tests on Linux

**Files:**
- Modify first (Step 0): `src/FlaUI.Mcp.Shared/Interaction/AppPolicy.cs`, `AppPolicyTests.cs`, `InputGuardTests.cs`
- Create: `test/FlaUI.Mcp.Shared.Tests/FlaUI.Mcp.Shared.Tests.csproj`, `test/FlaUI.Mcp.Shared.Tests/TestParallelization.cs`
- Move unchanged: `src/FlaUI.Mcp.Core/Interaction/InputReverify.cs` to `src/FlaUI.Mcp.Shared/Interaction/`
- Move unchanged from `test/FlaUI.Mcp.Tests/` to the same subfolder of `test/FlaUI.Mcp.Shared.Tests/`:
  - `Errors/`: `ToolErrorCodeAdditionsTests.cs`, `ToolExceptionTests.cs`
  - `Interaction/`: `ActionBudgetTests.cs`, `AppPolicyTests.cs`, `TestAppPolicy.cs`, `FileLeaseProviderTests.cs`, `InputAuditTests.cs`, `InputGuardTests.cs`, `InputLeaseTests.cs`, `InputReverifyTests.cs`, `KeyChordParserTests.cs`, `FakePlatformEnvironment.cs`, `RecordingSyntheticInput.cs`, `RecordingSyntheticInputTests.cs`
  - `Logging/`: `CapturingLogger.cs`, `InputDecisionLoggingTests.cs`, `LogEventTests.cs`
  - `Perception/`: `RedactionRuleLoaderTests.cs`, `SensitivityClassifierTests.cs`
- Modify: `test/FlaUI.Mcp.Tests/FlaUI.Mcp.Tests.csproj`, `FlaUI.Mcp.slnx`, `.github/workflows/ci.yml`, `Directory.Build.props` (comment only)
- Modify, comments only: `src/FlaUI.Mcp.Core/Perception/PerceptionManager.cs`, `src/FlaUI.Mcp.Core/Windows/WindowManager.cs`, `src/FlaUI.Mcp.Server/Logging/CallSensitivity.cs`

**Interfaces:**
- Produces: `dotnet test test/FlaUI.Mcp.Shared.Tests -c Release` works on plain Ubuntu. Moved files keep their `FlaUI.Mcp.Tests.*` namespaces, so test names do not change.

- [ ] **Step 0: Make the system prompt list mandatory** (from the Task 3 review), as its own commit `feat(policy): require the system prompt list`. In `src/FlaUI.Mcp.Shared/Interaction/AppPolicy.cs`, `SystemPrompts` becomes `public required IReadOnlyCollection<string> SystemPrompts { get; init; }` with no default. It may be empty, and null or empty does not block everything; its comment says an empty list must be a deliberate choice. In `AppPolicyTests.cs` and `InputGuardTests.cs`, every `new AppLists` that lacks it gets `SystemPrompts = []`. Rename the test `Optional_lists_may_be_left_out` to `The_window_class_list_may_be_left_out`, and add to `AppPolicyTests.cs`:

```csharp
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
```

- [ ] **Step 1: Create the test project**: `net10.0`; the same test package versions as `FlaUI.Mcp.Tests.csproj` except `Microsoft.CodeAnalysis.CSharp` and `Xunit.SkippableFact`; the global `Xunit` using; a reference to `FlaUI.Mcp.Shared` only. `TestParallelization.cs` has the licence header and `[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]`, because some tests set environment variables.
- [ ] **Step 2: Move the files** with `git mv`. If one does not compile against `FlaUI.Mcp.Shared` alone, STOP and report it.
- [ ] **Step 3: Wire it up.** `FlaUI.Mcp.Tests.csproj` references the new project, for the shared fakes. `FlaUI.Mcp.slnx` lists it under `/test/`. The comment in `Directory.Build.props` that says "all FOUR projects in FlaUI.Mcp.slnx (Core, Server, TestApp, Tests)" becomes "every project in FlaUI.Mcp.slnx".
  Also correct three comments that still describe the old `PerceptionPolicy.cs`, without line numbers: `PerceptionManager.cs:1358` (the check is `AppPolicy.IsReadDenied`), `CallSensitivity.cs:30-31` (`AppPolicy.IsReadDenied`), `WindowManager.cs:424` (`WindowsAppPolicy`'s credential store list).
- [ ] **Step 4: Add the CI job** after `unit`:

```yaml
  shared-linux:
    name: Shared rules (Linux)
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v7
      - uses: actions/setup-dotnet@v6
        with:
          dotnet-version: "10.0.x"
      - name: Test
        run: dotnet test test/FlaUI.Mcp.Shared.Tests -c Release
```

- [ ] **Step 5: Check.** The new project passes with plain `dotnet test`. No test is lost and none runs twice: Windows-project tests plus shared tests equal the Step 0 total, with every remaining result unchanged.
- [ ] **Step 6: Commit** `test: run the shared safety rules on Linux`
