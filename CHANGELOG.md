# Changelog

All notable changes to this project are documented here. This project adheres to
[Semantic Versioning](https://semver.org/).

## [Unreleased]

### Changed

- **The server no longer starts with a redaction rules file that contains one of the mistakes below.** They used to
  load without a warning and hide less than intended. Run `flaui-mcp check-redaction-rules <path>` with the new
  version before you restart the server; the message says what to correct.
  - A setting the server does not know, including a misspelt one, one in the wrong case (`"Rules"`), or a `"comment"`.
  - A missing or `null` `rules` list. An explicit `"rules": []` still loads.
  - The same setting written twice.
  - A pattern that contains only spaces.
  - A `processName` that ends in `.exe`, or contains a folder or a wildcard. Write `app`, not `app.exe`,
    `C:\Tools\app` or `app*`.
  - A file in an older encoding that contains letters such as `é`. Save it as UTF-8.

  If the server refuses to start, the reason is in `%LOCALAPPDATA%\flaui-mcp\startup-errors.log`.

### Fixed

- **A redaction rule with spaces around its `processName` now works, and a blank one is rejected.** Both used to load
  without a warning and never match, so the text they were meant to hide was not redacted. **A rules file that
  contains a blank `processName` no longer loads**; give the rule a process name or `"global": true`.
- **A blank `automationId` in a redaction rule now counts as not set.** Next to a pattern it used to switch the rule
  off for every element that has an automation id, without a warning. **A rule whose only condition is a blank
  `automationId` no longer loads.**
- **A `null` entry in a redaction rules file is reported with its position.** It used to crash
  `check-redaction-rules`, and the server's refusal to start blamed a locked file.
- **Messages about a redaction rules file name the rule and the setting to correct**, including a value of the wrong
  type, a missing `version` and an invalid pattern. A file held open by another program no longer crashes
  `check-redaction-rules`.
- **A malformed key chord is refused instead of guessed.** `Ctrl++S`, `S+`, `F 5` and `F05` used to press a key; they now
  return `InvalidArguments`, as documented.
- **A refused paste, and any input refused while the overlay is on, now appears in the server log** as `input.decision`.
- **A drag into another window now also counts against that window's limit of 60 actions a minute.** Only the window it
  started in was counted. With the overlay on, a drag refused because of where it ends no longer flashes first.
- **A call on a window that has just closed is now logged as sensitive.** Its UI-text arguments, such as names and
  selectors, were written in plain text even when the window belonged to a password manager.
- **A window whose process cannot be identified is no longer taken for a harmless one.** Windows can give its process
  number as 0, for example when it has just closed. Input, `desktop_watch` and the wake tools now refuse it, and
  `check-redaction-rules --window` hides its names if there are rules for one process.
- **`desktop_key` without a target is refused when the focused element's process cannot be identified.** It used to go
  by the window around that element.
- **`check-redaction-rules --window` marks an element it could not check as `[unreadable]` and hides its name.** It used
  to print the name next to an empty `[rule:]`.
- **Actions on the window returned by `desktop_get_focused_element` no longer fail in apps such as Calculator.** Their
  window belongs to one program and its content to another; the handle was recorded with the wrong one and reported as
  recycled. The returned `pid` is now that of the window's owner.
- **A window that was closing when its handle was made is now reported as `WindowHandleStale`.** It used to end in an
  internal error.
- **A damaged lease file with a repeated key now reads as locked.** It used to cause an unexpected error; input was
  blocked either way.

## [1.2.0] - 2026-11-10

### Added

- **Structured server log for post-mortem diagnosis.** A JSONL log of every tool call and the decisions behind it
  (window binding, focus, refs, selectors, capture, input), on by default and off with `--no-log`. A tool error
  carries `log: "<cid> in <path>"` to find its records. No user content is written to disk: typed, pasted and
  clipboard text, captured text and images never appear, and sensitive UI text is hashed.

### Fixed

- **The release cut confirmation now states its final step.** `"... bump versions, $finalStep? [y/N]"` expanded a
  variable named `finalStep?`, so the prompt read `bump versions,  [y/N]` and never said whether the release would
  push. Found by PSScriptAnalyzer; pinned by a test on the prompt's AST.

### Changed

- **Scripts are gated on PSScriptAnalyzer Warnings, not only Errors.** Zero diagnostics across every tracked `.ps1`,
  under a committed profile (`PSScriptAnalyzerSettings.psd1`) whose five exclusions each carry a rationale. The
  analyzer version is pinned in CI, a missing analyzer fails CI instead of passing, and a sentinel proves the profile
  still reports. `just lint-scripts` runs the gate alone.

## [1.1.0] - 2026-11-06

### Added

- **System tray as a driveable surface (ROADMAP B2).** Three tools: `desktop_open_tray` (a handle for the taskbar,
  optionally the hidden-icons overflow), `desktop_list_tray_icons` (`name` + `location` visible/system/hidden) and
  `desktop_tray_action` (`left_click` via UIA Invoke, `right_click` under the input lease: lists the menu or selects
  `menuItem`, for WinForms/WPF menus, classic Win32 menus and OneDrive-style windows alike). Icons are matched by
  tooltip substring; every reply echoes `matchedIcon`. Tray handles refuse close/minimize/resize. Right-click settles
  and re-verifies the icon before it clicks, because overflow icons animate and a stale point can land on a neighbouring
  app. Icon tooltips are redacted like other content, and the three tools run behind one process-wide tray lock. Measured
  on Windows 11 (`NotifyIconOverflowWindow` no longer exists; the overflow is `TopLevelWindowForOverflowXamlIsland`,
  shown only while open).

- **Deny-list and read-only checks for tray actions.** Tray actions that would hit a blocked target are refused, and tray actions are blocked under `--read-only-mode`. Tray windows cannot be closed or transformed through the window tools, so the tray cannot be torn down by accident.

### Changed

- **Warnings now fail the build.** The repository's 0-warning gate previously relied on an incremental `dotnet build`, which does not re-report warnings for projects it considers up to date. A warning introduced by one commit could therefore pass every later gate. Warnings are now errors, so a failed project is recompiled and reported on the next build.

### Fixed

- **`desktop_get_grid_cell` reports the grid's dimensions on success.** Previously a successful lookup returned only the cell, so a caller could not tell how large the grid was without a second call.

- **A hidden tray-overflow window counts as closed.** Its handle now goes stale when the window is hidden, rather than continuing to resolve to a window the user can no longer see.

- **Tray overflow no longer toggles open when it has already auto-closed.** Closing the overflow after it had auto-closed used to reopen it late. Overflow is also restored correctly when a read fails partway through.

- **The popup context-menu tests no longer flake.** The intermittent failure came from foreground ownership, and the test setup now handles it directly (ROADMAP item 16).

- **Tool argument validation is stricter.** Malformed arguments are rejected earlier and with clearer errors.

- **The pre-push hook no longer exits 127 after a green gate.**

### Internal

- **Release tooling.** `scripts/release.ps1` gains `-NoPush`, so a version can be stamped locally (gate, changelog, version bump, commit, tag) without publishing. The release scripts have Pester coverage, and `-WhatIf` is supported across the PowerShell scripts.

- **Commit and CI hygiene.** A commit-msg hook checks message format, a build-lock preflight guards against concurrent builds, the Desktop suite runs on a schedule, and Dependabot updates are auto-merged for patch and minor versions. License headers are applied through `addlicense` recipes in the justfile.

- **Community files.** Added `SECURITY.md`, `CODE_OF_CONDUCT.md`, `SUPPORT.md`, `AUTHORS.md`, `TODO.md`, and issue templates.

- **Design and planning docs.** The B2 system tray design spec and its implementation plan are in `docs/superpowers/`, with measured results recorded against each open question. Agent-contract docs now include retry and recovery guidance, and some incorrect error and parameter names were corrected.

## [1.0.1] - 2026-09-09

### Changed

- **Every tool description now states its own lease and read-only posture.** An agent reading the tool
  catalog can tell, without going to the docs, whether a call needs `flaui-mcp unlock` and whether it is
  blocked under `--read-only-mode`. All 23 descriptions were traced against the code that enforces them:
  17 need no lease, 6 do. Confirmed on the wire, not only by unit test.

- **The shipped `driving-flaui-mcp` skill carries substantially more field-measured guidance.** Each of
  these came from driving a real desktop, not from inference:
  - Win11 context-menu items **are** reachable through UIA. A plain snapshot shows one empty `PopupHost`
    pane only because the popup's ancestors are zero-bounds and get culled as off-screen;
    `desktop_find controlType:MenuItem` returns every item at default settings, with real automation ids.
  - `desktop_get_grid_cell` indexes a virtualized list's **realized** rows, not the backing list, so an
    absolute row number returns a plausible wrong row with no error. Probing at row 0 falsely confirms the
    old behaviour, because absolute and realized index coincide there.
  - `foregroundGained:true` does not mean a window is usable: focus succeeds on a **minimized** window,
    whose tree is 7 chrome nodes with no content rather than the single node previously documented.
  - A Windows Terminal tab title is informative under `cmd.exe`, which rewrites it per child process, and
    uninformative under PowerShell, which does not — so only the latter can hide a running program.
  - A watch's first `drain_events` can come back empty while the tree has already changed, and heavy
    coalescing never appears in `droppedCount`.
  - `desktop_launch_app` on Win11 Notepad does not hand you a blank editor: session restore reopens the
    user's unsaved tabs, so a launch/type/close sequence can destroy real work.

### Fixed

- **Coalescing is not dropping (`docs/agent-contract.md`, `docs/architecture-and-safety.md`).**
  `droppedCount` counts evictions only and stays `0` through a large coalesced burst, so it cannot be used
  to detect that events were merged; the surviving aggregate names the ROOT window rather than the subtree
  that changed. The docs previously placed those two facts side by side in a way that implied a link.

- **Internal:** a new headless gate asserts that guidance retired as measurably wrong cannot reappear in
  the shipped skill or the live docs. The existing twin check proves the skill's two copies match, never
  what they say, so two identically-wrong copies passed it.

## [1.0.0] - 2026-08-23

### BREAKING

- **`desktop_snapshot_stats.redacted` is now `osPasswordCount`.** It always counted OS-flagged password
  nodes only, never the rule-redacted ones — `redactedCount` is the total and is unchanged. Two same-rooted
  names for two different quantities mislead by default, and this was the last moment to fix it for free.
  This break is LOUD: a consumer reading `redacted` gets a missing field immediately. No alias is kept,
  because an alias would preserve exactly the ambiguity being removed.

- **`desktop_get_focused_element`'s `window.title` changed MEANING, and this break is SILENT.** It used to
  carry the focused ELEMENT's name; it now carries the owning WINDOW's title, which is what the field name
  always claimed. Unlike the rename above, this sails through deserialization and simply returns different
  data — an agent waiting on `window.title == "Submit"` does not fail, it waits forever. The field name was
  kept deliberately: `title` is the correct name for a window title, and renaming it would surrender the
  right name permanently just to manufacture a compile-time break. **If you have a script keyed on the old
  value, change it now.** The element's name is still available, through `descriptor` (rendered classified)
  and through `ref` + `desktop_get_text`.

- **The restore marker is now `version: 2`. An older build can no longer restore a marker written by this
  one.** It fails visibly, not silently: the older build reports that the file came from a newer
  flaui-mcp, leaves it untouched, and names every plugin still disabled together with the exact
  `claude plugin enable` command for each. Running this build again fixes it completely.

  The cost is real and was chosen deliberately. v0.20.0 shipped a marker writer that is lossy by
  construction — it serializes three fields and drops the rest on every rewrite. Keeping `version: 1`
  would have let that build silently strip the marketplace field, destroying the one piece of data the
  new restore depends on. A visible failure beats a silent one.

### Security

- **The screenshot mask no longer fails open.** A redacted element whose `BoundingRectangle` could not be
  read contributed no mask rect and its pixels were captured — the same fail-open shape as DEF-1, on the
  other half of the same line, and it survived the SP3 fix. The mask now escalates to an ancestor, and
  REFUSES the capture (`RedactionUnmaskable`) when no usable ancestor remains. Refusing beats returning a
  successful all-black image, which an agent would hallucinate contents for or loop on.
  The refusal reaches all three pixel paths, including full-desktop capture and the `desktop_find_text` OCR
  path, both of which previously swallowed it.

- **`desktop_get_focused_element` no longer publishes element content as a window title.** See BREAKING
  above; the leak and the contract fix are the same change.

- **A full-desktop capture now says which windows it could not inspect.** A window whose geometry could not
  be resolved — typically an ELEVATED one, unbindable by a non-elevated UIA client — was skipped silently
  and photographed anyway. It is still skipped, because refusing would break any desktop with an admin
  terminal open, but the new `unmaskedProcesses` metadata field names those processes. A non-empty list
  means the image is not fully redacted. UIA could never read those windows' contents, so no redaction ever
  applied to them; this makes that visible rather than implied.

### Added

- **`desktop_screenshot` metadata gains `maskEscalations`, `escalated` and `unmaskedProcesses`**, all three
  always present (0 / empty when nothing happened), because a diagnostic that appears only on failure
  teaches consumers to ignore its absence. `escalated` carries `{automationId, controlType}` and never the
  element's name — that is the identity the mask exists to hide.

- **New error code `RedactionUnmaskable`**, distinct from `CaptureUnavailable` so a script never has to
  scrape message text to tell "the desktop is unavailable" from "this cannot be masked safely".

- **⚠ RETROSPECTIVE DISCLOSURE — DEF-3 was reachable in the DEFAULT configuration of every prior release.**
  Before SP3, a `desktop_find` name query containing the redaction token matched redacted elements, so one
  `contains` query returned the full set of password-field refs and bounds. This needed **no** operator
  redaction rules: the OS `IsPassword` flag alone was enough, which is the shipping default. Every install
  before SP3 was affected, not only adopters of the SP3 rule feature. Fixed in SP3; disclosed here because
  the original note understated the population as rule-adopters only.

- **Occlusion-aware capture.** A window that something else is covering can now be captured through
  `PrintWindow` instead of photographing whatever sits on top of it. `desktop_screenshot` metadata gains
  `captureMethod` (`printWindow` or `screenScrape`) and `captureWarnings`, six codes that each carry their
  own recourse text: `UniformCanvas`, `DesktopCanvasUniform`, `ElementCanvasUniform`, `PopupsNotRendered`,
  `ScrapeFallbackTargetUnresponsive`, `ScrapeFallbackTargetChanging`. Not every framework renders under
  `PrintWindow`, which is exactly what the warnings exist to tell you: a uniform-canvas detector catches
  the blank-surface case, a per-HWND circuit breaker stops retrying an app that never renders, and the
  coordinator falls back to a screen scrape rather than handing back an empty image.

- **The server now states its own operating contract at connect**, so a client that reads MCP server
  instructions gets the framing without any skill installed. The payload is split in two: a
  client-agnostic **Core** carried in `InitializeResult.instructions`, and an addendum with the
  Claude-Code-specific tool-loading recipe delivered separately through the SessionStart hook. The Core
  deliberately names no client's tool-discovery mechanism. `flaui-mcp status` reports it as
  `Server instructions: advertised at connect (N chars)` -- **advertised**, not delivered, because a
  client that drops the field cannot be detected from this side.
  Measured, and worth knowing before relying on it: agy parses `instructions` and does not surface it, so
  for that client the driving skill's frontmatter remains the only channel.

- **`desktop_list_terminal_tabs`** enumerates a Windows Terminal tab strip **without switching tabs** --
  no `Select` call -- so you can find which tab holds what before deciding to read one. Reading a
  background tab still switches to it; listing no longer does.

- **`desktop_wait_for` gains `includeOffscreen`**, which also sharpens `until=gone`: an element UIA reports
  as offscreen satisfies `gone` immediately, while `includeOffscreen:true` keeps such elements in scope so
  the wait holds out for real removal. A timeout on `exists`/`enabled` caused by geometry now explains
  itself rather than just expiring. `desktop_wait_for_stable` can be scoped by `ref`.

- **Internal tooling:** `scripts/release.ps1` gains `-NoPush`, so a version can be stamped locally --
  gate, changelog, version bump, commit and tag -- without publishing. No effect on the shipped server.

### Fixed

- **The installer no longer destroys a conflicting marketplace copy it promised to restore.** If you had
  your own `flaui-mcp@flaui-mcp` plugin installed, `flaui-mcp install` disabled it, recorded it, and
  announced it would be re-enabled on uninstall. An idempotency sweep then ran
  `claude plugin uninstall flaui-mcp` with the BARE plugin name, which matched your copy and removed it.
  MEASURED: exit 0, "Successfully uninstalled", plugin list empty. Both halves were individually correct;
  the defect lived only in their sequence. The sweep is now qualified to
  `flaui-mcp@flaui-mcp-marketplace` and can only ever match our own copy.

- **Uninstall now rebuilds an evicted copy instead of reporting a dead end.** The marker records which
  marketplace a disabled plugin came from. If anything removed the copy in the meantime, uninstall re-adds
  that marketplace and reinstalls the plugin before re-enabling it.

  Two refusals are deliberate. If the alias now points somewhere other than what we recorded, the restore
  stops and names both sources rather than installing whatever sits behind that name — an alias is a local
  name you control, and following it blind would deliver software you did not ask for. And an entry with
  no recorded source is an honest dead end that prints the exact commands to fix it by hand. Neither case
  is ever guessed, and one entry's problem never blocks another's.

- **The repo's 0-warning build gate now enforces something.** `dotnet build` is incremental and does not
  re-report warnings for projects it considers up to date. MEASURED: it printed `0 Warning(s)` on a tree
  where a full rebuild printed 2, so a warning introduced by one commit was invisible to every later gate.
  Warnings are now errors, which fixes this mechanically rather than by discipline — MSBuild never marks a
  failed project up to date, so the next build recompiles it and reports it again.

## [0.20.0] - 2026-07-29

### Added
- **Desktop suite gate (K command) in the cockpit.** The Category=Desktop suite is now the whole of v1.0's v1.0 gate and needs an entry point. K runs both halves (main suite then PopupGrafting), checks preconditions explicitly rather than assuming them (physical console via qwinsta, active input lease, 0 skipped as proof the suite ran), and names what green does NOT mean — all Category=KnownDefect tests are filtered out by design, so the pass count attests to the suite, not to the absence of filed defects.

- **-WhatIf dry-run mode for the cockpit.** Prints the canonical command every action would delegate to and executes nothing, making the review seam (the action table mapping each key to its command) inspectable at runtime. Every delegated command passes through Invoke-Cmd, so one guard there covers all actions. Owner-gates announce themselves but do not prompt under -WhatIf, since confirmation guarding a no-op trains reflexive acceptance of what the gate exists to prevent.

### Fixed
- **Pester test failures were silently passing the cockpit's E and G gates.** Pester 5 does not set a process exit code without -CI or -EnableExit; the gate had the broken form. Fixed by switching to -EnableExit (which sets the exit code without writing result files) and verified against a deliberately failing test. The CI pipeline had the correct form all along; contributors running the cockpit before commit saw false green.

- **-WhatIf overstated its own contract.** It claimed nothing executes "not even read-only probes", while Get-Banner shells out to git and the UIA health check resolves a window. Scoped to actions now — no delegated command and no probe — and names the banner as the single exception, because an unstated exception is how contracts decay.

- **The Desktop gate's summary now qualifies what green means.** Category=KnownDefect tests are filtered out by design, so 109/109 attests to the suite, not to the absence of defects. It points at docs/fix-the-tool-backlog/ and names the command to re-check whether a defect still reproduces.

- **Documentation contradicted itself on RDP and synthetic input.** CONTRIBUTING.md and docs/building.md claimed a physical console is not required, based on a 2026-07-03 API-probe that only measured whether SendInput returns success, not whether events land. Landing does not follow from API success over RDP — events are silently no-opped. Both documents now separate the tiers: UIA-pattern tests run over RDP while connected and unlocked; synthetic-input needs the console. A dated correction makes the inference error visible rather than quietly deleted.

- **The GROWTH region contradicted the hand-authored floor by restatement.** It asserted "SendInput never delivers over RDP", duplicating the floor, and was mid-edit toward outright contradiction. Curated to carry only what the floor does not: secondsRemaining is a precondition, and SESSIONNAME is a per-process snapshot frozen at launch. Points at the floor for the RDP answer.

- **CI pipeline filters were inconsistent across workflows and documentation.** Three files were stale: release.yml and docs/building.md had the weaker Category!=Desktop filter instead of the full three-way exclusion that ci.yml uses; the CONTRIBUTING.md and ci.yml comment blocks published a Desktop command that included KnownDefect tests designed to fail. All now match ci.yml's filter — excluding Desktop, SyntheticInput, and KnownDefect from headless runs — with documentation explaining why and how to run the excluded tests deliberately.

- **AGY-CAPSTONE audit found 21 verified defects across two files, folded over 7 rounds.** The majority were in the Desktop test suite (timing budgets too low for measured walk costs, fixture overflow culling half the tree, fixture teardown leaking process handles, hydration treated as a step rather than a ramp) and the test app fixture (three-column layout overflowing, ListItem queries against wrong field names). Several defects were introduced or exposed by the audit's own fixes and were caught by follow-up rounds before shipping. Key findings: (1) one full tree walk costs ~3.0s, so wait_for_stable's 5000ms budget was unreachable by 2.5x; (2) the fixture was clamped to 788px by the work area, hiding half the tree from snapshot tests; (3) teardown waited on all ambient VS Code instances, not just launched children, adding 2.75 minutes per run on a dev machine; (4) hydration is a ramp (measured 14 opaque, 97 at 2s, 142 by 6s), so a fixed 1500ms delay sampled inside it. All 21 fixed and verified before merge.

- **Test fixture layout and integrity guardrails.** The fixture now uses a three-column layout clamped to a 2-D budget (894 x 432 DIP) derived from the floor machine's work area, and includes a geometric containment guard that asserts every element stays inside the window's bounding rectangle. The guard caught future overflow regressions and is proven able to fail.

- **Documentation and observations curated.** The GROWTH region compressed by 41% by merging parallel findings, and five pending observations were processed: three promoted into refined GROWTH rules, one routed to the fix-the-tool backlog with a concrete issue summary, and one dropped as out of scope. Inbox now empty.

### Changed
- The release pipeline now validates changelog bodies with stricter guards. Delimiter extraction is line-anchored on both open and close (inline mentions of `<changelog>` cannot become delimiters), and unattended resume via `-Yes` requires the body to begin with a section heading. Damaged entries are now refused rather than silently shipped.

- Line endings in the changelog are now preserved through the release cycle. The draft job and release script now normalize to the file's own dominant line ending, preventing spurious diffs on subsequent releases in repos with mixed line endings.

- The changelog's release-section insertion logic and the post-release duplicate guard now share a single CommonMark parser. Disagreement on what is a real section heading (vs. a fence-quoted one) was how a release entry ended up inside a code block; shared logic prevents that recurrence.

## [0.19.1] - 2026-07-28

### Fixed
- **The release pipeline now detects and refuses truncated changelog bodies.** v0.19.0 shipped with a damaged entry — head-truncated mid-sentence and mojibake'd — because every safety gate silently passed it through. All three gates (delimiter extraction, unattended `-Yes` resume, and interactive accept) are now start-anchored and consistent, asserting that a changelog body's FIRST content must be a section heading. Both delimiters are now line-anchored too, so a prose mention of `<changelog>` inside the body itself cannot become the opening marker.

- **Line endings in the changelog file are now preserved.** The draft job returned CRLF while the release script joined with LF, leaving mixed line endings inside new entries. A subsequent release would have rewritten the entire file when that mixed-ending entry was updated, creating a spurious diff — especially on machines with `core.autocrlf = true`. The body's newlines are now normalized once at capture time, and the file's own dominant line ending is restored on write.

- **Body-gate mutations are now caught by EXECUTION, not source-level text.** v0.19.0 kept text-based regex pins while the actual code was silently broken. Mutations like `$validBody = $true -or (...)` and `if ($false) { [Console]::OutputEncoding = ... }` both slipped past every regex. The encoding assignment is now pinned by AST, verifying it is unconditional — no If, Loop, Try, or Switch anywhere in its ancestry. `Invoke-DraftReview` is now called at runtime rather than pattern-matched, so the unattended `-Yes` path is verified to work without hanging.

- **The v0.19.0 changelog entry was manually repaired.** The damaged section was reconstructed from commits in the v0.18.0..v0.19.0 range — the original model output is unrecoverable — and mojibake was replaced with proper em dashes throughout. The published GitHub release notes still carry the original damage and need `gh release edit v0.19.0`.

### Changed
- Delimiter extraction is now symmetrical: only a line-anchored tag (nothing else on its line) opens or closes a body. The old asymmetry — inline-matched open, line-anchored close — was the exact mechanism that shipped v0.19.0 damaged: the body's prose mention of `<changelog>` became the opening marker, slicing the head off mid-sentence. Inline-open and inline-close fallbacks are both removed. There is no backstop for a tail-truncated body (it still passes the start-anchored gate), so both fallbacks cost more than they rescue.

## [0.19.0] - 2026-07-28

### Fixed
- **The changelog draft captured model chatter instead of the changelog.** `--output-format text` returns
  the model's LAST assistant message, and this repo's autotrain `Stop` hook fired inside the headless draft
  run — so the model answered the nudge and that conversational reply became the release body. The body is
  now read from `<changelog>` delimiters and everything outside them is dropped; a body that cannot be
  extracted is a failure, so nothing unvalidated is ever persisted as a resumable draft.
- **`Add-ChangelogSection` could destroy the file it was editing.** A one-line `CHANGELOG.md` was overwritten
  rather than appended to, and a zero-byte one threw mid-release. Both are covered by the suite now.
- **Delimiter extraction guessed when the body mentioned the delimiter itself.** A body that mentions
  `<changelog>` is correctly accepted. Trailing chatter containing a closing tag is still refused — the tag
  legitimately appears on both sides of the real body, and closing at the first line-anchored tag (not a
  mid-line prose mention) disambiguates them.
- **The nudge hook fired unattended and broke release runs.** The `flaui-autotrain curate-nudge` hook stays silent under `FLAUI_MCP_NO_NUDGE` or in CI, so that `--safe-mode` isolation is the only safeguard callers outside this repo depend on.
- **The activation-hook status and documentation claimed effects the plugin cannot guarantee.** `status wired` reported that the hook was loaded into the running client, but `status` observes only files it wrote itself. Claude Code registers plugin hooks only at CLIENT STARTUP; a hook installed or upgraded during the current session stays inert until the client is quit and restarted. The wired message, install output, and operator manual now state this standing rule rather than predicting a future action — the distinction lets `status` stay accurate before and after a restart, and operators can verify the hook works without guessing whether they restarted correctly.

### Changed
- The release pipeline runs with `--safe-mode` to isolate the draft from all modifiers (hooks, plugins, skills, MCP servers) so neither inline chatter nor hook responses are captured.
- `-Yes` resumes a draft only if it still begins with `### ` (a valid changelog header), so a hand-staged body survives but a chatter-contaminated draft is discarded and regenerated.
- The CommonMark fence scan is now one shared function, `Get-ChangelogVersionHeadingIndex`, used by both the duplicate guard and the insert-point logic. Reader and writer disagreeing on what is a real section was exactly how a release section ended up inside a code block; shared logic prevents that recurrence.

## [0.18.0] - 2026-07-27

### Added
- **Activation hook.** The plugin now installs a `SessionStart` hook that injects a short reminder the
  desktop tools exist, plus the one `ToolSearch` call that loads them. It fires on `startup`, `clear` and
  `compact` — the moments an agent has just lost its context. The payload is a compiled-in constant
  emitted by a new `activation-payload` CLI verb; it takes no arguments, reads no stdin, and touches
  nothing. Motivated by a live failure in which a capable agent had the server installed and the recipe
  documented, and still asked a human to look at the screen.
- **`flaui-mcp status` reports activation-hook health.** A new `Activation hook:` line distinguishes
  `wired`, `not staged`, `staged but NOT wired`, `staged but MALFORMED`, and `staged but UNREADABLE`, so
  "why is the hint not appearing?" is answerable without reading hook source. It parses the staged
  `hooks.json` rather than substring-matching it, and degrades to a message on a locked or malformed file
  instead of throwing — status is what an operator runs when something is already wrong.
- **`jq` declared as an optional prerequisite.** The installer now notes when `jq` is absent, and
  `.claude/recommended-tools.json` declares it. Only the autotrain nudge hook needs it; without `jq` that
  hook silently never fires and everything else works.

### Fixed
- **The documented tool-load line matched nothing under plugin registration.** The shipped skill told the
  agent to run `ToolSearch "select:mcp__flaui-mcp__desktop_*"`, but under plugin registration the tools
  are named `mcp__plugin_flaui-mcp_flaui-mcp__*` — so at the one moment an agent did the right thing, the
  recipe returned no tools. The load line now lists both prefix forms for all five orientation tools;
  `select:` ignores names it cannot match, so it resolves correctly under either registration.
- **The plugin shipped no hooks at all.** Plugin generation staged only four files — server config, plugin
  and marketplace manifests, and the driving skill — so every hook mechanism in the repository reached 0%
  of installed users, including the existing curate-nudge `Stop` hook. Generation now also stages
  `hooks/`, `scripts/`, and the `flaui-learn` / `flaui-curate` skills, extracted byte-for-byte from
  resources embedded in the binary.
- **The driving skill activated too late.** Its frontmatter described *driving or dogfooding the server* —
  matching only once an agent had already decided to drive. It is now question-shaped around the decision
  point: what is on screen, whether an app is running or responding, what a background terminal tab shows,
  and clicking or typing in a real GUI.
- **The terminal-tab trap is now stated in the tool descriptions themselves.** `desktop_list_windows` and
  `desktop_read_terminal_tab` say plainly that a tab title names the launcher, not the program — a tab
  titled `cmd.exe` may host a running CLI agent — and to read every candidate before concluding a program
  is absent. Descriptions are the one surface an agent cannot skim, hold stale, or lose to compaction.
- Two em dashes in the 0.17.1 changelog entry were stored as mojibake. Release drafting feeds recent
  entries to the model as a style exemplar, so the corruption was being offered as an example to imitate.

### Changed
- `hooks.json` is now generated at install time rather than extracted verbatim, so its `SessionStart`
  command can carry the installed executable's absolute path — the same value `.mcp.json` already
  receives. The embedded copy still supplies every other hook, and an existing `SessionStart` entry is
  preserved rather than overwritten.
- `*.sh` is pinned to LF via `.gitattributes`, so shipped hook scripts do not depend on the checkout
  machine's `core.autocrlf`.
- The plugin staging directory is derived in exactly one place, shared by `install`, `uninstall` and
  `status`, so they cannot disagree about which directory to write and inspect.

## [0.17.1] - 2026-07-19

### Fixed
- **Status command false-negative for Claude integration.** After the v0.17.0 installer rework migrated
  Claude registration to the plugin model, `flaui-mcp status` still probed the retired `~/.claude/skills/`
  directory to check whether the driving skill was deployed. A correctly plugin-installed machine would
  report "NOT deployed" (because the old skill dir no longer existed), and suggest a re-install that would
  recreate the now-unused directory as a duplicate. Status now uses the same plugin registration oracle
  that `install` does — checking `claude plugin list` for active registration — and reports the legacy
  directory only as a retired aside if it happens to still exist.

## [0.17.0] - 2026-07-18

### Added
- **One-command releases** — `scripts/release.ps1` computes the next version from conventional commits, runs
  the full gate (build/test/version-sync/plugin-drift), drafts the CHANGELOG via `claude -p`, then commits,
  tags, and pushes atomically. `release.yml` now sources the GitHub Release body from `CHANGELOG.md`.
- **`DevelopersCockpit.ps1`** — an interactive dev menu (build, test, scaffold a tool, gate, release preview,
  push, health check).
- **`docs/docs-spec.md`** — the canonical documentation convention (role-scoped, terse voice).
- A CI Pester job covering the `scripts/` PowerShell suite.

### Changed
- **Installer registration reworked.** The installer registers the MCP server + `driving-flaui-mcp` skill as a
  unified plugin through each agent's own CLI (`claude plugin marketplace add`/`plugin install`,
  `agy plugin install`) instead of hand-writing agent config — so it survives Antigravity's config-path
  migrations. Uninstall deregisters via the CLIs first.
- Human-facing docs rationalized into role-scoped documents (README router → operator-manual, agent-contract,
  architecture-and-safety) in a terse voice, and audited for accuracy against the code.
- Regenerated the shipped `driving-flaui-mcp` plugin skill snapshot to match the current driving rules.

### Fixed
- Unified the headless unit-test filter (`Category!=Desktop&Category!=SyntheticInput&Category!=KnownDefect`)
  across CI, the release gate, and the cockpit, which had drifted apart.

## [0.16.1] - 2026-07-18

### Fixed
- The MCP server wrote .NET host log lines to **stdout**, corrupting the JSON-RPC stream. Strict MCP
  clients (Antigravity / agy) refused to load the server; lenient clients tolerated it, so the bug
  shipped unnoticed. All framework/host logs now route to stderr, leaving stdout as pure JSON-RPC —
  this restores the agy (Antigravity) integration, which had never actually worked over a strict client.

## [0.16.0] - 2026-07-18

### Added
- `desktop_click` accepts `modifiers` (Ctrl/Alt/Shift/Win held for the click) for additive/range
  selection — now actually held at the SendInput layer.
- `desktop_drag` accepts `endWindow` for cross-window drag; each endpoint resolves in its own
  window's [0,1] coordinate space.
- Selection state is now readable: `desktop_snapshot` emits a `selected` token, `desktop_find`
  returns `isSelected`, and `desktop_snapshot_diff` reports selection changes (UIA
  SelectionItemPattern.IsSelected).

### Fixed
- `desktop_scroll_into_view` no longer refuses an off-screen element — the generic off-screen guard
  wrongly blocked the one tool meant to realize off-screen items.

### Changed
- Documentation restructured: `README.md` is now a lean router into role-scoped docs (operator
  manual, agent contract, architecture & safety). Retired the old features-and-safeguards and
  ops-manual pages.
- Documented previously-undocumented surface: `FLAUI_MCP_*` environment variables (path overrides +
  ref-resolution tuning), the full CLI launch-flag set, and tool parameters (`timeoutMs`, `verify`,
  snapshot dials).

## [0.15.0] - 2026-07-17

### Added
- Claude Code now gets the driving skill from the installer, versioned with the binary. It no longer
  has to be installed by hand from the marketplace, and it can no longer drift from your server build.
- `flaui-mcp status` reports the Claude skill and any conflicting plugin the installer disabled.

### Fixed
- The v0.14.0 plugin manifest declared a `hooks` key that Claude Code already auto-loads by
  convention, so the plugin **failed to load entirely**. Everyone who followed the README got no skills.
- Upgrading from v0.14.x no longer leaves two copies of the driving skill loaded at once. The old
  marketplace copy is disabled (reversibly — uninstall re-enables it) and reported in `status`.
- A `claude` CLI that hangs can no longer hang Setup: every invocation is now time-bounded.
- The installer's record of which conflicting plugin it disabled is now crash-safe. An interrupted or
  corrupted record can no longer silently lose track of a disabled plugin or report success when nothing
  was recorded: the marker is written atomically, a corrupt one is preserved rather than clobbered, and a
  record written by a newer flaui-mcp is left untouched. On uninstall the plugin is re-enabled as before,
  or — if the record is unreadable — you get a warning telling you how to re-enable it by hand instead of
  a silent no-op. `flaui-mcp status` now surfaces a corrupt or newer-version record instead of hiding it.

## [0.14.0] - 2026-07-15

### Added

#### Claude Code plugin
- **New optional `flaui-mcp` plugin** (`plugins/flaui-mcp/`) plus a repo-root marketplace manifest,
  installable with `/plugin marketplace add ckir/flauimcp` then `/plugin install flaui-mcp@flaui-mcp`.
  It ships the `driving-flaui-mcp` skill and the `flaui-learn` / `flaui-curate` self-improvement loop.
  The plugin declares **no** `mcpServers` — the installer already registers the MCP server, which
  remains the only thing required to execute tools. The plugin adds skills only.
- **`scripts/build-plugin.ps1`** regenerates the plugin's skills and hook from the `.claude/` sources,
  so the repo copy stays the single authority and the plugin copy is a snapshot of it.

#### agy (Antigravity) parity
- **`flaui-mcp install` now deploys the `driving-flaui-mcp` seed skill to agy** as a static plugin under
  `%USERPROFILE%\.gemini\config\plugins\flaui-mcp\`, and `uninstall` removes it. The skill is an
  embedded resource in the server binary, so deployment does not depend on the repo being present.
  agy receives the seed skill only — not the self-improvement loop — since agy has no plugin hooks.

### Changed
- **Unified the autotrain inbox/queue path to `.claude/flaui-mcp/`** (was `.claude/autotrain/`), and
  `flaui-curate` is now mode-aware: in MAINTAINER mode it edits the skill's learned-growth region
  directly, and it gained an explicit **promote-to-global** step so a rule learned in one project can
  be shared across projects. The `driving-flaui-mcp` skill now loads both project and global growth.

## [0.13.0] - 2026-07-11

### Added

#### Reading a program in a background terminal tab
- **New tool `desktop_read_terminal_tab(window, tabIndex, restoreFocus=true, fromEnd=false, maxLength)`.**
  A composite that reads the scrollback of a program running in a **non-active** Windows Terminal tab —
  the case a background `agy`/CLI peer was previously misdiagnosed as "headless". It selects the target
  tab (`Window→Tab→List→TabItem`), waits for the buffer to settle, reads the sibling `Custom→Text` pane,
  and then restores the originally-active tab (finally-equivalent — restore runs exactly once and never
  throws). Restore identity is title-if-unique-else-ordinal, with a `restored` flag that degrades honestly
  to `false` if the switch-back can't be confirmed. Marked **Destructive** (tab selection visibly mutates
  desktop state), so it is refused in `--read-only-mode`.
- **`desktop_get_text` gains `fromEnd` (bool, default `false`) and a `truncatedFrom` result field.** With
  `fromEnd:true` the last `maxLength` characters are returned instead of the first (surrogate-safe — a cut
  never lands on an unpaired low surrogate); `truncatedFrom` reports which end was dropped. Default
  behavior is unchanged.
- **`desktop_list_windows` now surfaces a multiplexer `Hint`** for `WindowsTerminal`/`WindowsTerminalPreview`
  windows (pure Win32, no UIA, no tab enumeration — the tool's non-blocking guarantee is preserved). The
  hint flags that a window may host multiple background tabs worth reading with `desktop_read_terminal_tab`.

### Changed
- **Rewrote the `driving-flaui-mcp` skill's "reading another agent's TUI" recipe** around the new composite
  tool. The prior recipe wrongly instructed clicking the `TabItem` (needing the shells lease);
  `desktop_select` is the correct, lease-exempt activation primitive.

## [0.12.0] - 2026-07-05

### Added

#### Human-Attention Toolset (SP-A)
- **Enriched `targetNotForeground` result on `desktop_type`/`desktop_key`.** When the target window
  is not the OS foreground, these tools no longer abort with the generic `ElementDisappearedDuringAction`
  for that specific cause — they flash the window and return (via the normal `ToolResponse`, not an
  error) `{ targetNotForeground: { targetWindow, currentForeground:{ handle, process }, recommendedAction:
  "call-wait-for-foreground", recovery } }`. `currentForeground` is leak-safe: only the process name is
  named, with a `title` surfaced only for a modal owned by the exact target window. Clicks
  (`desktop_click`/`desktop_click_at`/`desktop_drag`) are unchanged — a click activates the window, so
  it's already a remedy, not a victim. The generic `ElementDisappearedDuringAction` still fires for a
  genuine mid-send focus steal.
- **`desktop_focus_window` now returns `currentForeground`/`recommendedAction`/`recovery`** when the
  foreground-lock blocks it, alongside the existing `foregroundGained` (additive, backward compatible).
- **New tool `desktop_wait_for_foreground(window, timeoutMs=45000)`.** Flashes the window, then blocks
  until it gains foreground, is closed, or the timeout elapses. Returns `{ foregroundGained, reason:
  "gained"|"timeout"|"window-destroyed", currentForeground }`. `timeoutMs` is server-capped at 45s — on a
  `"timeout"` result, call it again rather than yielding the turn. Lease-exempt (works while input is
  locked); single-waiter.
- **`flaui-mcp autosound on|off` CLI verb** (off by default) — an opt-in spoken cue naming only the
  target app (leak-safe, debounced) when a window needs attention. The intent-overlay flash is always
  on regardless of this setting. Takes effect on the next client reconnect (`/mcp`).
- **Non-destructive multi-flag config merge for `overlay`/`autosound`** — toggling one no longer drops
  the other for the agy and generic MCP targets. **Known limitation:** the `claude` target is configured
  through the opaque `claude mcp` CLI, which cannot read back existing args, so `overlay` and `autosound`
  do **not** coexist there — toggling one re-registers with only that flag.
- **Long input leases now require explicit risk acknowledgment.** `unlock --minutes N` for `N > 60`
  prints an honest warning that the server provides no sandboxing and requires typing `'I understand'`
  interactively, or passing `--accept-risk` (alias `--i-understand`) non-interactively; without a TTY and
  without the flag, a long lease is refused. Leases of 60 minutes or less are unchanged.

#### User-State Presence (SP-B)
- **New read-only, lease-exempt tool `desktop_user_state`.** Returns `{ enabled, activity:
  "active"|"nearby"|"away"|null }` — a coarse presence enum only. Off by default (`{enabled:false,
  activity:null}`) until a human opts in with `flaui-mcp presence on`. Raw idle milliseconds are never
  exposed (privacy). The agent combines the `activity` axis with SP-A's foreground signals
  (`desktop_focus_window`/`desktop_wait_for_foreground`) to derive richer states (e.g. watching, working)
  and to decide how far to escalate its attention signaling — the server itself is a dumb sensor and
  makes no outbound calls.
- **`flaui-mcp presence on|off [--nearby-secs N] [--away-secs N]` CLI verb** (human-only, off by
  default). `on` re-registers the server with `--presence` plus the threshold flags via the same
  non-destructive config merge used by `overlay`/`autosound`, so it coexists with both; `away-secs` must
  exceed `nearby-secs` or the command is refused. Defaults: `nearby-secs=60`, `away-secs=300`. Both `on`
  and `off` take effect immediately through a live state file — no `/mcp` reconnect required — while the
  merged launch flags become the default for the next reconnect/relaunch.

## [0.11.2] - 2026-07-05

### Fixed
- **`desktop_window_transform minimize` no longer orphans the keyboard** when it minimizes the
  foreground window. Like closing the foreground window (fixed in 0.11.1), minimizing it left keyboard
  focus nowhere under the background-process foreground-lock; it now restores foreground to the next
  visible top-level window. The close healer was generalized so close and minimize share it.

### Added
- **`desktop_focus_window` now returns `foregroundGained`** — whether it actually acquired the OS
  foreground (a background process's request can silently no-op under the foreground-lock), so the agent
  sees the ceiling instead of assuming success.

## [0.11.1] - 2026-07-05

### Fixed
- **Keyboard focus is no longer orphaned after closing a focused window.** Closing the OS-foreground
  window (e.g. `desktop_type` into a field, then `desktop_close_window`) previously left keyboard focus
  nowhere — because the server is a background process, Windows' foreground-lock made the OS's normal
  auto-activation of the next window unreliable, so the user's physical keystrokes landed nowhere until
  they clicked a window. `desktop_close_window` now restores foreground to the next visible top-level
  window (Alt+Tab parity) when it closes the foreground window, waiting for the closed window to actually
  be destroyed (which releases the foreground-lock) before claiming foreground. Best-effort: a successful
  close never fails because of focus restoration.

## [0.11.0] - 2026-07-04

### Added
- **`flaui-mcp overlay on|off`** — a one-command toggle that enables/disables the intent overlay by
  re-registering the `flaui-mcp` server with (or without) `--overlay --overlay-ms=800` across every detected
  client config (`claude mcp` for Claude Code; the JSON writers for agy/generic). Off by default.
- **Overlay discoverability** — the post-install message and the README now point at `flaui-mcp overlay on`
  instead of leaving users to hand-edit config args.
- **Structured `flaui-mcp --help` / `-h`** — replaces the terse one-line usage with multi-line help: every verb
  with a description, common options, and examples. A no-argument invocation shows it too.
- **Opt-in `desktop_list_windows(includeHandles:true)`** returns a reusable `wN` handle inline on each window,
  so you can snapshot / find / interact directly without a separate `desktop_open_window` round-trip. Handles
  are minted lazily (the list stays pure-Win32 and never blocks on an unresponsive window) and reused across
  polls; the UIA binding is deferred to first use and guarded by a HWND-recycle pid-reverify (on both the read
  and the write path) so a recycled handle fails `WindowHandleStale` rather than acting on a different process.

### Changed
- `flaui-mcp install` for Claude Code now re-registers idempotently (remove-then-add), so re-running install or
  toggling the overlay never fails on a duplicate server name.

## [0.10.1] - 2026-07-04

### Added
- **Element-identity audit trace for synthetic input** — when a mutative action resolves a `selector`
  targeting, the input audit line now names the resolved element's stable identity: an allow-listed set
  of `RuntimeId`, `AutomationId`, `ClassName`, `ControlType`, and bounds ONLY (never `Name`, `Value`,
  `HelpText`, or any content-bearing property). The trace is strictly omitted when no element resolves
  (selector targeting failed), so pre-0.10.1 log parsers still read the unchanged window-level audit fields.
- **Intent overlay (`--overlay` / `--overlay-ms=N`)** — opt-in visual feedback. When enabled (per-tool via
  parameter or globally via CLI flag; default off), draws a red rectangle on the target element
  (or a crosshair at a coordinate pair) for ~500 ms (configurable; `0` disables) BEFORE each mutative
  action, so a human watching the screen sees what the agent is about to touch. It is a *visibility aid
  for debugging, not an authorization gate*; the lease/deny-list/read-only-mode safety foundation is
  unchanged.

## [0.10.0] - 2026-07-04

### Added
- **First-class `selector` targeting on 17 interaction/input/content tools** — alongside the
  existing `@ref` param, an optional `selector` (`{automationId?, name?, nameMatch?, controlType?,
  scope?, ignoreCase?}`) lets you target a control by stable identity, resolved atomically at
  action time — eliminating the `eN` re-snapshot churn (every `desktop_snapshot` renumbers refs, so
  a held `eN` can die `RefNotFound`). **Exactly one of `{ref | selector}`** is required on
  `desktop_invoke`, `desktop_set_focus`, `desktop_set_value`, `desktop_toggle`, `desktop_expand`,
  `desktop_select`, `desktop_scroll`, `desktop_scroll_into_view`, `desktop_set_caret`,
  `desktop_select_text_range`, `desktop_type`, `desktop_paste_text`, `desktop_click`,
  `desktop_get_text`, `desktop_get_grid_cell`, and `desktop_grid_select`; `desktop_key` takes **at
  most one** (omitting both targets the current foreground window). Coordinate-only
  (`desktop_click_at`/`desktop_drag`) and window-level (`desktop_window_transform`) tools were not
  changed. Resolution requires **exactly one live match**: 0 → `SelectorNoMatch`, >1 →
  `AmbiguousMatch` (refine with a more specific `controlType`/`automationId`, a `scope`, or
  `ignoreCase:false`) — never a silent pick. A successful selector call returns
  `resolvedElement:"eN"`, a freshly minted ref for the resolved element — like any ref, it dies on
  the next re-walk/snapshot, so reuse it only for an immediate follow-up. An over-broad selector
  (e.g. bare `controlType` on a huge tree) fails `InvalidArguments` ("selector too broad") rather
  than walking unbounded. **Honest limitation:** the payoff scales with `automationId` coverage — a
  control with no `automationId` and a non-unique `name` still degrades to `AmbiguousMatch`, same as
  duplicate-name `desktop_find`; fall back to a `desktop_snapshot` ref for those.
- **`desktop_find` gains `ignoreCase`** (default `false`, back-compat) — case-insensitive `name`
  matching (both `eq` and `contains`), useful to preview how a `selector` (which defaults
  `ignoreCase:true`) will match before committing to it.

### Deferred
- Element-identity audit trace (recording a resolved selector target's RuntimeId/AutomationId/
  bounds in the input audit log, redaction-safe) was scoped but deferred to a 0.10.1 fast-follow —
  it's a wire-shape change to the existing window-level audit log, not required for the selector
  feature to be fully functional.

## [0.9.0] - 2026-07-03

### Added
- **`desktop_wake_accessibility` / `desktop_release_accessibility` / `desktop_list_wakes`** — vision
  prong A: activate and **HOLD** an opaque Chromium/Electron window's native UIA tree so
  `desktop_snapshot` / `desktop_find` / interaction tools can see and target its contents with full
  precision instead of falling back to coordinates. `desktop_wake_accessibility(window)` returns
  `{wakeId, window, alreadyAwake}` — idempotent per window (re-waking an already-awake window returns
  the existing `wakeId`), and auto-releases when the window closes. `desktop_release_accessibility
  (wakeId)` returns `{ok, wakeId}` and is idempotent (an unknown/already-released `wakeId` still
  returns `ok:true`); NOTE Chromium re-collapses the tree **lazily** once idle, not necessarily
  immediately (spike-confirmed). `desktop_list_wakes()` returns `{wakes:[{wakeId, window}]}` to
  recover active wakes after a context loss. All three are `ReadOnly` and lease-exempt. Capped at 32
  wakes/session (`TooManyWatches`). `desktop_snapshot` also now surfaces a `wakeable:true` hint when
  it detects an opaque Chromium/Electron window (Chromium Win32 class with a collapsed tree) that
  would benefit from waking.
- **`desktop_find_text` / `desktop_wait_for_text`** — vision prong B: on-box OCR
  (`Windows.Media.Ocr`, no external dependency) text targeting for opaque/canvas/game surfaces or an
  editor's text body where UIA can't see the text. `desktop_find_text(query, window, region?,
  matchMode?, all?)` returns `{matches:[{text, confidence, bounds:[x,y,w,h] (physical screen px),
  center:[x,y] (screen px), xPct, yPct (window fractions for `desktop_click_at`)}]}`, best match
  first; fuzzy match by default (OCR mis-reads UI text), `region` optionally scopes the capture to a
  window-relative fraction rectangle `[xPct,yPct,wPct,hPct]`. `desktop_wait_for_text(query, window,
  region?, timeoutMs?)` polls (throttled to ≥750ms between OCR passes) and returns `{satisfied:false}`
  on timeout (data, not an error) or `{satisfied:true, match:{...}}` on success. Both are `ReadOnly`
  and lease-exempt; `OcrUnavailable` if no Windows OCR language pack is installed. **OCR here is
  targeting, not reading** — it resolves visible text to click coordinates; the model already reads
  the screenshot. A fuzzy query can match inside body text, so verify each match's text/bounds before
  `desktop_click_at`. An editor's document text body may remain behind a screen-reader gate even
  after `desktop_wake_accessibility` — `desktop_find_text` is the fallback for that residual case.

### Notes
- **Raised minimum supported Windows to build 19041 (Windows 10, version 2004, May 2020).** The
  built-in WinRT OCR projection (`Windows.Media.Ocr`) behind `desktop_find_text`/
  `desktop_wait_for_text` moved the TFM to `net10.0-windows10.0.19041.0`; older Windows 10 builds are
  no longer supported.

## [0.8.0] - 2026-07-03

### Added
- **`desktop_watch` / `desktop_unwatch` / `desktop_list_watches` / `desktop_drain_events`** — push perception:
  subscribe to UIA events (`window_opened`, `window_closed`, `focus_changed`, `structure_changed`) and receive
  them as MCP server→client notifications (`notifications/flaui/desktop_event`) over the existing **stdio** pipe —
  no HTTP/SSE. Because some hosts (including Claude Code) do not surface unsolicited notifications to the model,
  each event is ALSO buffered server-side and retrievable via **`desktop_drain_events`** (push+drain: use drain
  in hosts that don't surface push). All four tools are ReadOnly and lease-exempt. Events carry a freshly-minted
  (bounded, evictable) `ref`, `controlType`, INV-5-redacted `name`, `bounds`, and a `coalescedCount`.
  `structure_changed` is coalesced + debounced; focus/window events are process-filtered to the subscribed
  window. Subscriptions auto-evict when their window closes (reuses the Phase-6 `WindowInvalidated` chokepoint).
  Caps: 5 watches/window, 20/session. Event `ref`s are ephemeral (bounded pool) — re-`desktop_snapshot` for a
  durable ref if a drained/notified ref returns `REF_NOT_FOUND`.

## [0.7.7] - 2026-07-03

### Added
- **`desktop_paste_text`** — atomic clipboard-preserving paste for reactive editors (new Win11
  Notepad, Chromium `contenteditable`) that garble `desktop_type` keystrokes. Session-state safe:
  ALL input gates (lease / deny-list / budget / session-state) are checked BEFORE the clipboard is
  borrowed, so a paste that will be refused never clobbers the clipboard. The prior clipboard is
  restored only when the paste is confirmed to have landed (else `clipboardRestored:"abandoned"`,
  leaving your text on the clipboard — expected in reactive editors that transform pasted text, and
  whenever `verify=false`). A non-text clipboard (image/files) is refused with
  `ClipboardHoldsNonText` unless `forceOverwriteClipboard=true`; mixed text+rich clipboards restore
  as plain text (`clipboardRestored:"text-degraded"`).

### Changed
- `desktop_type` verify remedy now recommends `desktop_paste_text` (instead of the manual
  `desktop_clipboard_set` + `desktop_key` two-step) for no-writable-ValuePattern targets.

## [0.7.6] - 2026-07-03

### Fixed
- **RefRegistry no longer leaks a closed window's refs.** Over a long, exploration-heavy session that
  launches/closes many windows (or issues many additive `desktop_find`s), the per-window ref maps —
  each potentially pinning a cached UIA/COM element — accumulated for every window ever seen and were
  never reclaimed. Closing a window now evicts its ref state (refs + counter + snapshot seq),
  releasing the pinned COM elements to the GC. Two paths feed the single `Invalidate` chokepoint: a
  push signal (process exit / `desktop_close_window`) via a new `WindowInvalidated` event, and an
  on-access liveness sweep (Win32 `IsWindow`) at the entry of `desktop_snapshot`, `desktop_find`, and
  `desktop_list_windows` that catches windows closed by the user/app without a process exit. Purely
  internal memory reclamation — no wire-contract, tool, or error-code change; a ref used after its
  window is gone yields the existing `REF_NOT_FOUND` (→ take a fresh snapshot), now surfaced sooner.

## [0.7.5] - 2026-07-02

### Changed
- `desktop_type` verify: on a mismatch, the recovery remedy is now chosen by the target's
  ValuePattern write-capability. The result carries a new `canSetValue` fact and the
  `recommendedFallbackTool` points to `desktop_clipboard_set` (clipboard-paste path) when the
  element has no writable ValuePattern (e.g. an Electron `contenteditable`) instead of always
  advising `desktop_set_value` (which returns `PatternUnsupported` there). The `remedy` prose now
  lists both strategies. Additive/backward-compatible; `verify` still never throws.

## [0.7.4] - 2026-07-02

### Fixed
- **`desktop_find nameMatch=contains` no longer crashes.** A UIA element with a null `Name` (unnamed
  containers — Panes/Groups, present in nearly every window) made the `contains` post-filter call
  `string.Contains` on a null reference and throw, surfacing as an `INTERNAL` error — so `contains`
  matching failed on essentially every real window in v0.7.3 (`eq` was unaffected). The element name is
  now coalesced to empty at the source and the post-filter predicate is total. This also hardens the
  `desktop_find` result wire contract: `name` and `automationId` are always present as empty strings,
  never null. (Caught by live smoke-testing of v0.7.3; fenced by a null-Name invariant unit test across
  every name matcher.)

## [0.7.3] - 2026-07-02

### Added
- **`desktop_find`.** Query a window for element refs (by automationId / name eq|contains / controlType / enabledOnly, optional subtree `scope`) without walking the whole tree. Returns matches with bounds + isEnabled/hasFocus + `totalMatches`/`isTruncated`. Read-only; honors the perception deny-list and password redaction (INV-5 — password fields are not findable by name). Refs are additive (a find does not supersede snapshot refs).
- **Scoped `desktop_snapshot_diff`.** Gains `scope=<ref>` to diff only a subtree (re-roots the current walk; slices the cached baseline in-memory).

### Security
- **`--read-only-mode` now blocks window tools (INV).** `desktop_launch_app`, `desktop_focus_window`, and
  `desktop_close_window` were state-changing but not gated by `--read-only-mode` (they used the non-guarding
  path); they now short-circuit to `WriteBlockedReadOnly` like every other mutating tool, and are marked
  `destructive` in their MCP annotations.
- **Password-name redaction in diff (INV-5).** `desktop_snapshot_diff` now renders an IsPassword element's
  `Name` as `[REDACTED]` in added/removed/changed output, matching `desktop_snapshot` — a scoped or
  whole-tree diff can no longer surface a password element's name (name-oracle). Identity matching keeps the
  raw name internally (never serialized), so a password node still matches itself across baseline/current.
- **Fail-closed password detection at snapshot build (INV-5).** The `IsPassword` bit is now read via the
  fail-closed helper (redact on a COM read failure) instead of defaulting to non-password — so a flaky
  `IsPassword` read can no longer leak a password element's raw `Name` through `desktop_snapshot` or
  `desktop_snapshot_diff`.
- **Ref-resolution hardening (INV-8).** State-changing ref tools now resolve a ref **strictly** — they
  require the exact element by live UIA RuntimeId and refuse (`REF_STALE_UNRESOLVABLE`) rather than
  silently retarget a recycled/duplicate `AutomationId` (the destructive-action-on-the-wrong-control
  hazard under virtualization). Lenient reads accumulate across roots + ancestors, dedup by RuntimeId,
  and **fail closed** — `AMBIGUOUS_MATCH` on duplicates, `REF_STALE_UNRESOLVABLE` on lost identity —
  with no positional/whole-window fallback. Error messages carry `AutomationId` for triage but never
  `Name` (potential user content).
- **Break-glass switch** `FLAUI_MCP_REF_STRICT=off` forces lenient resolution globally (disables INV-8)
  for apps with too-volatile UIA identity; `FLAUI_MCP_REF_MAXSCOPES` tunes the ancestor fan-out cap
  (default 512). Both are read at process start.

## [0.7.2] - 2026-07-01
- Typed-text soft-advisory verification (`desktop_type` reads back via TextPattern; soft `verify` on mismatch).

## [0.7.1] - 2026-07-01
- **Paced typing.** `desktop_type` keystrokes are paced by default (`interKeyDelayMs=15`) so slow/async
  consumers keep up; the foreground is re-verified before *each* key, so a mid-type focus-steal still
  aborts. `interKeyDelayMs=0` restores the single atomic blast.

## [0.7.0] - 2026-07-01
### Added
- **Synthetic input (Phase 4b).** Real `SendInput`-backed mouse/keyboard tools go live on the Phase 4a
  safety foundation: `desktop_type`, `desktop_key`, `desktop_click`, `desktop_click_at`, `desktop_drag`,
  `desktop_input_status` (read-only), and `desktop_set_caret` / `desktop_select_text_range` (UIA
  `TextPattern`, lease-exempt).
### Security
- Every `SendInput` tool requires a live out-of-band human lease (`flaui-mcp unlock`); it fires into a
  locked/RDP-disconnected desktop with `InputDesktopUnavailable` rather than dropping keystrokes.
  Elevation stays hard-refused unless `--unsafe-allow-elevation`. Ref targets re-verify the foreground
  and hit-test before acting, aborting on a focus-steal.

## [0.6.0] - 2026-06-30
### Added
- **Input safety foundation (Phase 4a)** — the guardrails shipped *before* any input tool. Three
  injectable seam interfaces (`ISyntheticInput`, `IPlatformEnvironment`, `ILeaseProvider`); the
  `InputGuard` pipeline (deny-list, per-window action budget, event-only audit log); the time-lease
  dead-man's switch (`flaui-mcp unlock --minutes N [--allow-shells]` / `flaui-mcp lock`); and an
  elevation hard-fail (`--unsafe-allow-elevation`, upgrading the earlier warn-only). No mouse/keyboard
  tool shipped in this release.

## [0.5.0] - 2026-06-30
### Added
- **Structured content & clipboard tools.** `desktop_get_grid_cell`, `desktop_get_text` (both
  read-only), `desktop_grid_select`, `desktop_clipboard_get` (read-only), and `desktop_clipboard_set`.
- The credential-store denylist and `IsPassword` `[REDACTED]` masking now cover grid cells and text
  reads. The clipboard layer cannot redact (documented exfil caveat).

## [0.4.0] - 2026-06-27
### Added
- **Perception-completion tools (read-only).** `desktop_screenshot`, `desktop_get_bounds`,
  `desktop_snapshot_stats`, `desktop_snapshot_diff`, `desktop_wait_for`, `desktop_wait_for_stable`,
  and `desktop_get_focused_element`.
### Security
- Password fields are painted over in captured pixels (not only in the tree); a full-desktop screenshot
  is refused when a credential-store window is visible; screenshots of a dead/locked session return
  `CaptureUnavailable` instead of a black image.

## [0.3.0] - 2026-06-26
### Added
- **Pattern-based interaction tools (Phase 3a).** `desktop_invoke`, `desktop_set_value`,
  `desktop_toggle`, `desktop_expand`, `desktop_select`, `desktop_scroll`, `desktop_scroll_into_view`,
  `desktop_set_focus`, and `desktop_window_transform`. These drive the app's own UIA control patterns
  (not synthetic input), so they work over RDP and never move the real cursor.

<!-- Releases before 0.3.0 (window management + the perception/snapshot foundation) predate this
changelog; see the tagged history and ROADMAP.md for that lineage. -->
