# FlaUI.Mcp Roadmap

Design spec: [`docs/superpowers/specs/2026-06-25-flaui-mcp-server-design.md`](docs/superpowers/specs/2026-06-25-flaui-mcp-server-design.md)

## Status: v1 feature-complete (2026-07-11, v0.13.0) · **Track A complete — the v1.0 gate is met (2026-07-29)**

The full phased v1 plan has shipped — window management, hybrid perception (a11y tree +
screenshot/coordinates), pattern-based interaction, synthetic input behind the safety stack,
ref-resolution hardening, direct `desktop_find`, push event streaming, vision/opaque-app OCR + wake,
first-class `selector` targeting, inline window handles, session-hygiene healing, the human-attention
toolset, coarse presence, and background Windows-Terminal-tab reading. The tool surface an agent needs
to *perceive and drive an arbitrary Windows desktop app* is present and dogfooded.

The roadmap therefore pivots from **"phases toward v1"** to **two forward tracks plus a formal
drop-list.** Track A finishes the road to a stamped **v1.0**; Track B is curated post-v1.0 features.

**Track A closed on 2026-07-29** — A1a delivered, and A1b (unattended runner) and A2 (code signing) were
both dropped rather than deferred. Two consequences worth stating plainly, because they are permanent
stances and not waiting states: **the product ships unsigned**, and **the Desktop suite is gated
locally, not in CI**. Everything below Track A is now post-v1.0 work.

## v1 scope (in the spec)

General agent control of arbitrary Windows desktop apps via FlaUI/UIA3 + the
official MCP C# SDK. Hybrid perception (a11y tree + screenshot/coordinates),
explicit multi-window handles, stdio + HTTP transports, option-C ref engine.

**Resilience cornerstones:** split query/action STA dispatcher (blocking-`Invoke`
can't freeze the server), popup grafting into snapshots, per-snapshot ref
scoping, connection-lifecycle cleanup, DPI-aware coordinate contract.

---

## Track A — v1.0 Release Candidate Path

**Completing Track A is what stamps the official v1.0.** This is a productionization item, not a feature:
it makes the already-complete v1 surface *provably correct*.

### A1 — Continuous interactive CI (Desktop/UIA + synthetic input)

The green CI badge proves only the *headless* half; the `Category=Desktop` suite — UIA + real
`SendInput`, the product's entire reason to exist — is maintainer-run at manual smoke time. **A1a is the
whole of Track A, and therefore the whole of the v1.0 gate.**

#### A1a — Desktop suite reliably green **locally** ✅ **DELIVERED (2026-07-29)**

**Definition of done met: `109 passed / 109`, plus the `PopupGrafting` half `1/1`, `0 skipped`,** run
twice consecutively on a physical console with an ambient VS Code present — so the hermeticity case is
the one that was measured, not a clean-room. Suite time 9.99 min.

> **⚠️ The previous entry here was WRONG, and the error is worth keeping.** It said the remaining work
> was *"only to **validate** it green"*. The first real run measured **6 failed / 102 passed / 108**.
> This was repair work, not validation. A claim that a suite is green because its known blockers were
> fixed is not evidence that it is green — only running it is.

The six, and only one was the flake the entry assumed:

| # | Test | Actual cause |
|---|---|---|
| 1 | `DesktopWakeTests.Waking_hydrates_the_tree_while_held` | Chromium hydration is a **ramp, not a step**; the fixed `Delay(1500)` sampled inside it |
| 2 | `PresenceDesktopTests.Real_idle_source_reports_active_right_after_input` | Asserted a **human** had typed within 60s while synthesising nothing — so it failed whenever nobody had touched the machine, which is the state the suite requires |
| 3 | `WaitForStableTests.Structure_is_stable_despite_a_live_ticker` | **Arithmetic, not flakiness.** One full walk costs ~3.0s, so `wait_for_stable` floors at ~12.5s against a 5000ms budget — unreachable by 2.5× even against a static tree |
| 4,5 | `FindTests` ×2 | The tests confused `AutomationId` with **Name**. A `ListBoxItem`'s UIA Name is its `Content`, so items were `A/B/C/NamedOnly` and `contains "Item"` matched nothing. **Wrong since authored** — Desktop is not a CI job, so nothing caught it |
| 6 | `WaitForTests.Delayed_control_becomes_satisfied_with_a_ref` | The fixture **overflowed its own clamped window**, so the bottom of the UIA tree was spatially culled: the second `DupRow` GroupBox was gone entirely and `Row1Btn`'s text survived on a 2px sliver |

**#6 was the root defect** — one ~890 DIP column in a window the work area clamps. Fixed once, at the
fixture, by a three-column layout against a two-dimensional budget derived from a 1366×768 @150% floor
machine, with the window clamped to `Min(constant, WorkArea)` in both axes. A new
`FixtureIntegrityTests` guard now fails loudly if any descendant escapes the window's bounds again.

**Three defects nobody was looking for** came out alongside: a test that **could not fail** (it asserted
only a timeout under a budget one poll already overran, so it would have passed against a frozen
window); a containment guard that would have **passed vacuously** if its tree walk threw; and teardown
that waited on the developer's **entire VS Code installation** — 4s → 59s per test, ~2.75 min per run.

**AGY-CAPSTONE: GREEN at round 7**, folding **21 verified defects out of two files**. In every round up
to the sixth, the *previous round's fixes* were a main source of the next round's findings. Roughly
three findings were refuted by measurement, and twice a correct finding arrived with a wrong or
incomplete fix — so each proposed fix was traced through its own case matrix before being committed.

**Still true and NOT a defect:** the suite is not in CI and requires a **physical console** (`SendInput`
does not deliver over RDP) plus an **input lease** (`flaui-mcp unlock --minutes N --allow-shells`), and
the operator must step away. `0 skipped` is part of the gate: several tests are `[SkippableFact]`
lease-guarded and xUnit exits 0 on a skip, so a lease-less run reports a clean exit while bypassing
every assertion that matters. Run it from the cockpit (`K`).

**Track A is therefore complete, and the v1.0 gate is met** — stamping v1.0 is a release decision, not a
remaining engineering task.

---

## Track B — curated post-v1.0 features

Genuine feature work, sequenced after v1.0. Each gets its own spec → plan → implementation cycle.

### B1 — SP-C: legitimate foreground raise

The natural completion of the SP-A attention line: a *sanctioned* way to actually bring a window to the
foreground when that is the correct outcome, versus today's flash-and-wait handshake. Specced as the
SP-A follow-on ([`SP-A design`](docs/superpowers/specs/2026-07-05-flaui-mcp-human-attention-toolset-design.md));
backlog only, not yet planned.

### B2 — System tray as a driveable surface (`desktop_open_tray`) — ✅ shipped

Shipped 2026-11-06 (`7290f84`): `desktop_open_tray`, `desktop_list_tray_icons`, `desktop_tray_action`.
Spec: `docs/superpowers/specs/2026-11-06-b2-system-tray-design.md`; plan:
`docs/superpowers/plans/2026-11-06-b2-system-tray.md`. The original text named `NotifyIconOverflowWindow`, which
no longer exists on Windows 11: hidden icons live in a `TopLevelWindowForOverflowXamlIsland` window that is shown only while the overflow is open (it persists hidden afterwards). Out of scope for v1: submenus, double-click, secondary taskbars,
auto-hidden taskbars.

### B3 — OLE/COM file drop (`desktop_drop_files`) — **low**

Synthesize `IDataObject` / `IDropTarget` to drop files into apps (the real need: uploading files into a
UI). Complex, error-prone COM injection; rated **YAGNI-High**. Kept on the list but lowest priority.

### B4 — Reduce the visible-switch cost of WT multi-tab app discovery — ✅ closed by ruling (2026-11-06, YAGNI)

**Ruling (operator, 2026-11-06, after an AGY-FIRST consult that leaned A-first):** do nothing now. The shipped
recipe (`desktop_list_terminal_tabs` + `desktop_read_terminal_tab`, "tab title is a HINT, never a filter") is
sufficient. **Reopen if** an agent has a real need to identify or drive a background WT tab without a visible
switch (not a driver error). **Measured facts to start from** (WT 1.24.12741.0): each tab/pane has its own
`OpenConsole.exe`, the shell and everything it launched sit below it, and full command lines are available, so
"is X running under this WT" needs no tab switch; UIA `TabItem`s expose no PID or session id (`pid` = the WT
process, `AutomationId`/`HelpText`/`ItemStatus` empty), so the tab ordinal cannot be derived from the process
tree. **Design conditions if reopened (agy, verified in-session):** Toolhelp32 rather than WMI; `commandLine` opt-in
and passed through `SensitivityClassifier` plus `PerceptionPolicy.IsDenied` (command lines carry secrets); document
split panes (several `OpenConsole`s per tab), WSL (Linux processes invisible to Win32 walks), elevated tabs (UIPI),
tab reorder/churn between list and read; claim no ordinal.

*Dogfooding note, 2026-07-26 — logged honestly after a driver error, NOT a missing-capability claim.*
The capability to find a CLI app hiding in a **generic-titled** Windows Terminal tab **already ships**
(v0.13.0 `desktop_read_terminal_tab` + the `driving-flaui-mcp` growth recipe *"tab title is a HINT, never
a filter"*). Confirmed live: a consuming agent (Claude, via the clavity-ls ↔ Antigravity pairing) located
the exact `agy` session clavity-ls was driving — in a tab titled bare `C:\WINDOWS\system32\cmd.exe` —
by reading each candidate tab (`PONG-9F2C` diagnostic round-trip). Two agy/Gemini instances were running
in *separate* bare-`cmd.exe` tabs; only a third titled its tab (braille spinner + task). The initial
"can't find it" was a **driver error** — trusting titles instead of reading candidates, the exact trap
the skill's trap-table names — **not a product gap.** No skill change needed; the recipe is correct and
was simply not applied.

**Genuine residual (modest, real-but-hard):** the recipe costs **one visible tab-switch per candidate**
(`read_terminal_tab` selects → reads → restores — `restoreConfidence` even dropped to `reduced` here),
which flickers the human's screen and is O(generic-tabs). A less-disruptive identification path would
remove both the flicker and the N-call cost:
- map each `TabItem` to its **hosted process/pid** (so "the agy tab" is found by process, no buffer read
  or switch at all), and/or
- a single composite that scans **all** tab buffers for a query string and returns the matching
  `tabIndex`.

Both are constrained by WT's UIA model (only the *active* tab's `Custom→Text` buffer is populated, so any
buffer scan must still select each tab). Low priority — the shipped recipe is sufficient; this only trims
disruption. **Driver-side lesson (already in the skill, re-underscored):** read EVERY candidate tab; a
generic launcher title (`cmd.exe`/`PowerShell`) is never proof of a bare shell.

**Recommended approach (for a future brainstorm — not yet decided):**

- **Primary — process-based tab identity, ZERO switch.** WT spawns a ConPTY child process per tab/pane;
  the real program (agy = a `gemini`/node process; `pwsh`; `cmd`; …) is a **descendant of the
  `WindowsTerminal.exe` PID.** Enumerate that descendant tree (Win32 `CreateToolhelp32Snapshot` +
  parent-PID walk, command line via `NtQueryInformationProcess`/WMI) to answer the agent's ACTUAL
  question — *"is app X running under this WT, how many instances, and each one's command line?"* —
  **without selecting a single tab (no flicker).** Expose as e.g.
  `desktop_list_terminal_processes {window} → [{pid, name, commandLine, …}]`. Standalone win even if the
  last mile below is hard.
  - **Hard last mile:** PID → **tab ordinal.** ConPTY doesn't obviously expose which tab hosts which
    child, and UIA `TabItem`s carry no PID. Investigate: correlate the active pane's UIA `ProcessId`
    after a switch (defeats "no switch"), read WT's own session state, or **accept process-level identity
    without the ordinal** and only switch when interaction (not identification) is actually required.
- **Fallback — single composite `desktop_find_terminal_tab {window, query}`** that owns the
  select→read→match→restore loop internally and returns the matching `tabIndex` in ONE call. Does NOT
  remove the flicker (a buffer scan must select each tab), but collapses N agent calls to 1 and
  centralizes the `restoreConfidence` handling. Ship if the ordinal last-mile is infeasible.
- **Cross-tool synergy to weigh:** the clavity driver already knows agy's LS port/PID (it reads
  `cli.log`); if the driver passes that PID, the process-list approach resolves *"which WT hosts agy"*
  directly — the highest-leverage version pairs `desktop_list_terminal_processes` (flaui) with the driver
  supplying the target PID (clavity).
- **Lean going in:** ship `desktop_list_terminal_processes` **first** — a pure, non-disruptive win that
  unblocks "find agy without flicker"; treat the ordinal-precise composite as a follow-on gated on a real
  need to *interact with* (not merely identify) a background tab.

### B5 — Structured log file for the Linux server

The first Linux version (the agent's own desktop, `docs/superpowers/specs/2026-12-31-linux-agent-desktop-design.md`)
ships without the structured server log that Windows has. Its input audit still goes to stderr, so a failed session
can only be diagnosed if the client kept that output.

**What it takes:** the log's file writer, tool-call filter and masking live in the Windows server
(`src/FlaUI.Mcp.Server/Logging/`). Move them into the shared project instead of copying them: a second copy of the
masking could drift and write sensitive content to disk. The Windows log format must not change. Windows side:
`docs/superpowers/specs/2026-11-07-structured-logging-design.md`.

**When:** after the first Linux version works. Requested by the operator 2026-12-31.

### B6 to B9 — Already-open apps on Linux desktops

Step 1 of Linux support gives the agent its own desktop
(`docs/superpowers/specs/2026-12-31-linux-agent-desktop-design.md`). These are steps 2 to 5: letting it work in the
apps the user already has open. Order decided by the operator 2026-12-31. Each gets its own spec → plan →
implementation cycle, starts after the step before it, and is usable by itself.

One rule covers all four: if the server cannot confirm which window will receive a click or keystroke, it refuses to
send it. Some desktops may therefore ship with fewer tools.

#### B6 — X11 (step 2)

MATE, Xfce, Cinnamon and other X11 desktops. X11 lets a program see the window list, the focused window and window
positions, so the check before input should carry over from Windows. Testable on the operator's machine (MATE on X11).

#### B7 — Sway (step 3)

Reuses the most from step 1, which already runs on Sway. Sway's source includes the window-list, virtual input and
screen capture protocols needed. Related desktops such as Hyprland may need small additions; not checked.

#### B8 — KDE Plasma (step 4)

KWin's source restricts its own window-management and fake-input protocols, and no standard window-list protocol was
found in it (checked 2026-12-31). **Open question:** which approved route gives window identity and focus. A small KWin
script is the first candidate; not tested.

#### B9 — GNOME (step 5)

Mutter's source has no window-list or virtual-input protocol for ordinary programs, and GNOME Shell's window-list
service answers only its own portal components (checked 2026-12-31). Probably needs a small GNOME Shell extension the
user installs, plus the desktop portal, which asks the user for permission to send input. Not tested.

### B10 — One input action at a time

Two input calls sent in parallel can mix. Measured 2026-12-31 with a fake input sink: typing `aaaaaaaaaa` and
`bbbbbbbbbb` at once through `InputGuard` arrived as `babababababaabababab`. Clicks, drags and pastes have no
protection against overlapping either. The MCP library starts each incoming message without waiting for the previous
one (`McpSessionHandler.cs:192-206` in ModelContextProtocol 1.4.0), so a client that sends calls in parallel can cause
this. Affects Windows today.

**What it takes:** let one input action finish before the next starts. The whole paste sequence (save the clipboard, set
it, press Ctrl+V, verify, restore) counts as one action. Still to decide: whether the second call waits or is refused,
and how its timeout counts. Needs tests on a real Windows desktop.

**When:** before Stage 4 of the Linux work, when the Linux server starts typing and clicking. Approved by the operator
2027-01-01.

---

## ✅ CLOSED (v0.18.0) — the activation hook was never broken. Claude Code loads plugin hooks only at client startup.

*Opened 2026-07-27 as a 🔴 shipped defect; **closed the same day by the predicted experiment**.
M1 works. M0, M2 and M3 were never in doubt.*

**What looked like a defect:** immediately after releasing 0.18.0, the `SessionStart` activation hook did
not fire — across several new sessions, in a directory with no `.claude/settings.json`. Every gate we own
said green: `status` reported `wired`, `claude plugin list` showed v0.18.0 **enabled**, the cached
`hooks/hooks.json` carried the right entry and matcher, and the command ran standalone to valid JSON.

**What it actually was.** A throwaway control plugin (`hooktest`), built to mirror a known-working
plugin's layout exactly, **also failed to fire**. That killed every structural hypothesis at once and
exposed the real pattern:

| plugin | registered | fired |
|---|---|---|
| `clavity-agy-autotrain` | earlier client lifetime | yes |
| `clavity-dotnet` | earlier client lifetime | yes |
| `flaui-mcp-marketplace` | upgraded during the current lifetime | **no** |
| `hooktest-mp` | minutes earlier, same lifetime | **no** |

**Confirmed by experiment.** After a full client quit-and-relaunch, **both** the `hooktest` control marker
and flaui-mcp's activation payload were present in the model's context — the payload matching
`ActivationPayload.cs` byte-for-byte, delivered by the hook whose command names the installed exe. So:

> **Claude Code registers plugin hooks only at client startup. A hook installed or upgraded during a
> client's lifetime stays inert until that client is quit and relaunched. A new session is not enough.**

Not a product defect. The shipped artifact was correct the whole time.

**The residual defect was ours, and it was false assurance.** Two surfaces told the operator the hook was
live when it was not:

- `flaui-mcp status` printed a bare `wired`. It can only ever inspect a file we just wrote — it has no
  way to ask the running client what it loaded. agy named this precisely: *epistemic overreach*, the
  vocabulary of a live connection describing our own bookkeeping.
- `docs/operator-manual.md` mentioned restarting only inside a conditional branch, and "restart" did not
  distinguish a new session from quitting the client.

**Fixed** — the wording now names the boundary everywhere the claim is made: the `status` success string,
the `install` output, and the operator manual. Retaining `wired` was deliberate: four of the five states
already begin with `staged`, so collapsing the success case into `staged` would have blurred it into the
failure family and dropped the signal that a SessionStart entry actually names our verb.

**Refuted along the way — do not retry:** a missing `.claude-plugin/plugin.json` (added to both the
staging dir and the cache; no change); a malformed command string (runs correctly under `bash` and
`sh`, exit 0); a `hooks` declaration in the manifest (agy-autotrain has none either); marketplace/plugin
root separation (the control replicates it and still did not fire). The `hooktest` control has been
uninstalled and its marketplace removed.

**Also wrong, and shipped — now corrected:** `docs/operator-manual.md` stated *"Claude references the
staging dir in place; it does not copy it."* It copies it —
`~/.claude/plugins/installed_plugins.json` records
`installPath: ~/.claude/plugins/cache/flaui-mcp-marketplace/flaui-mcp/<version>`. Editing the staging dir
has no effect until reinstall. A pre-existing claim from the installer rework, repeated unverified.

**Lesson for the gate, not just the bug.** Every test we wrote asserts what the installer *stages*. None
asserts what the client *executes*, and no test can — the boundary is outside our process. That gap is
now handled by **honest wording** rather than a false green: `status` states what it measured and names
what it cannot see. The one check that would have caught this is a real session, and it could not run
until after release.

---

## Agent-adoption reliability — make correct usage the STRUCTURAL default ✅ DELIVERED (2026-07-27)

> **Shipped on `feat/agent-adoption-activation`.** Both AAs are implemented as four mechanisms, plus a
> packaging precondition that turned out to block the whole thing: `PluginArtifactWriter` staged only
> four files, so **the plugin shipped no hooks at all** — every hook mechanism reached 0% of installed
> users. Fixing distribution came first.
>
> | | Mechanism | Result |
> |---|---|---|
> | **M0** | Fix the broken tool-load line | The documented `ToolSearch` line named `mcp__flaui-mcp__*`, but under plugin registration the tools are `mcp__plugin_flaui-mcp_flaui-mcp__*` — it **matched nothing**. Now lists both prefixes; `select:` ignores names it cannot match. |
> | **M1** | `SessionStart` activation hook | Compiled-in payload + `activation-payload` verb + generated `hooks.json`. Fires on `startup\|clear\|compact`. |
> | **M2** | Decision-point frontmatter | Rewritten question-shaped: *what is on screen, is an app responding, what a background terminal shows*. |
> | **M3** | Traps in tool descriptions | The launcher-not-the-program trap stated as an **imperative** in `desktop_list_windows` + `desktop_read_terminal_tab`. |
>
> **The AA2 hypothesis above was half right.** M3 is indeed the cheapest, highest-coverage lever. But
> AA2's other half — the *"read me fresh before driving"* gate — was **rejected as circular**: an agent
> that doesn't read the skill won't read a notice telling it to. M0 also had to come first: without it,
> every other mechanism pointed at a load line that returned nothing.
>
> **Measured, so it stays settled:** the activation hook costs ~0.5 s and blocks the first turn, but that
> is **below the noise floor** of a ~35 s session start. A `cmd /c type` variant (62 ms) and a light Rust
> binary (62 ms) measure identically — the floor is Windows process creation, not the runtime — so the
> hook is **not worth optimising in any language**. See spec §5.2.
>
> ▶ Still open: the observational check (does an agent reach for the tools unprompted?) is a dogfooding
> gate, not a test, and can only be judged in live use.

*Motivated by a live dogfooding failure, 2026-07-26: a capable consuming agent (Claude) had flaui-mcp
available and the recipe documented, yet (a) did NOT reach for the tool — it asked the human to eyeball
agy's console instead — and (b) drove on a **truncated/remembered** copy of the skill, missed the
growth-region recipe, and "gave up" on an already-solved problem (finding a CLI agent in a bare-titled
Windows Terminal tab). Neither is a one-off agent quirk. Both are **activation/discoverability gaps the
product can close.** The current design silently assumes the agent will discover the tool and read the
skill as-is; when that assumption fails, the tool goes unused or misused with no signal. The fix is
structural — don't rely on agent discipline; make the right move the path of least resistance and the
wrong assumption impossible to hold. Each gets its own spec.*

### AA1 — Activation: surface the tool at the DECISION point, not only after the agent commits to driving

The agent under-reaches because the tools are **deferred** (must be `ToolSearch`-loaded → out of sight,
out of mind) and the skill activates on *"driving flaui-mcp"* — i.e. only once the agent has ALREADY
decided to drive. The moment that actually matters is earlier: *"I need to see/verify on-screen state,
confirm a message reached another app's console, or check whether an app is running."* Investigate:
- Broaden the skill's frontmatter `description` to trigger at that **decision point** (need-to-perceive
  the desktop / verify another app's state), not just the **action point** (already-driving).
- Ship a lightweight **hook** in the flaui-mcp plugin (precedent: agy-autotrain ships reminder hooks)
  that nudges *"verify on-screen state with flaui-mcp instead of asking the human"* when the agent is
  about to ask a human to visually confirm desktop state — plus a SessionStart one-liner that the desktop
  tools exist and when to load them.

### AA2 — Skill-freshness: make a stale/partial skill copy unable to cause the failure

The agent trusted a remembered/truncated skill instead of reading it as-is — and the skill's most
load-bearing trap (*"a WT tab title is a launcher HINT, never a filter — read every candidate"*) lives in
prose + the frequently-updated GROWTH region: exactly the parts most likely to be stale or cut from a
compacted context. Two complementary fixes:
- **A prominent "read me fresh before driving" gate** at the skill top: skills evolve and a context copy
  may be truncated — Read the current file (incl. its growth region) before driving; never rely on a
  remembered version. Optionally a **first-use PreToolUse hook** on the `desktop_*` tools that reminds
  once per session.
- **Hoist the highest-leverage traps into the TOOL DESCRIPTIONS** — the one surface an agent cannot skip
  or hold stale, because descriptions are always in-context whenever the tool is loaded. `desktop_list_windows`
  / `desktop_read_terminal_tab` should say, *in the description itself:* a WT tab title is the launcher,
  not the program — a bare `cmd.exe`/`PowerShell` tab may hide a CLI agent; read every candidate. An agent
  that never opened the skill still can't miss it. (Design tension: description length/noise vs.
  guaranteed visibility — encode only the few genuinely trap-class facts, not the whole skill.)

Both AAs serve one principle: **the failure was structural, not personal** — so close it in the product
(activation + un-skippable placement of load-bearing facts) rather than re-teaching each new agent
session. A future session should measure which lever moves the needle most (the honest hypothesis:
AA2's "traps in tool descriptions" is the cheapest, highest-coverage fix, since it needs neither a hook
nor the agent opening the skill).

---

## Opportunistic hardening (fold in when adjacent)

Not scheduled on their own — pick up when touching the surrounding code. None block anything.

### The post-v0.20.0 defect-elimination decomposition (SP0–SP4) — canonical index

**Written down here on 2026-07-30 because it existed NOWHERE in this repo.** An audit found the item
numbering and the SP→item mapping lived only in one session's local agent-memory file: every SP spec cites
"item 3" or "item 7" without any document defining the list, so losing that memory would have left no way to
reconstruct which bullet is item 4 versus item 8. The numbering below is now the repo's own record.

Scope of the increment: **the 2 filed defects + ALL 8 opportunistic items = 10, plus item 11 added by SP4 and item 12 promoted from a captured anomaly**. Sequence between
subprojects does not matter; what matters is that **`docs/fix-the-tool-backlog/` is EMPTY before v1.0.0 is
stamped** — v1.0.0 ships with no known defects.

| # | Item | SP | Status |
|---|---|---|---|
| 1 | `wait-for-cull-disagrees-with-find` (filed defect) | SP1 | ✅ fixed — backlog file deleted in `7802736` |
| 2 | `launch-starves-on-ambient-single-instance` (filed defect) | SP1 | ✅ fixed — backlog file deleted in `5892ddc` |
| 3 | `wait_for_stable` scope-by-ref | SP2 | ✅ shipped + MEASURED (see the item-3 entry below) |
| 4 | snapshot/diff value-change detection | SP4 | ⬜ not started — **DEFERRED out of v1.0.0** by the operator (2026-08-22): hardening, not a defect |
| 5 | terminal tab ordinal discovery | SP2 | ✅ shipped as the new `desktop_list_terminal_tabs` |
| 6 | JSON-shape tripwires | SP0 | ✅ merged (`015f23c`) |
| 7 | redact descriptor `Name` for `IsPassword` | SP2 | ✅ RETIRED as invalid; the real guarantee is now pinned |
| 8 | occlusion-aware capture (`PrintWindow`) | SP4 | ✅ shipped — merged `ca70770` (`--no-ff`) on 2026-08-22. `desktop_screenshot`'s window and element scopes render the target's OWN pixels via `PrintWindow` instead of photographing a screen rectangle; full-desktop and the OCR path still scrape, deliberately. ⚠ Its capstone was **operator-stopped at round 3, NOT green** — never cite it as capstone-green. Filed debt: items **17**, **18**, **19** (`### 17.`–`### 19.` under **Notes**, below) |
| 9 | per-field redaction | SP3 | ✅ shipped — merged `ef17ed9` (`--no-ff`) |
| 10 | delayed-render clipboard (`WM_RENDERFORMAT`) | SP4 | ⬜ not started — the estimate-blower. **DEFERRED out of v1.0.0** by the operator (2026-08-22): hardening, not a defect |
| 11 | redaction completeness (A1 pixel-mask fail-open · A5 focused-window title · A2 stats rename · A6 token constant) | SP4 | ✅ shipped — merged `079aebd` (`--no-ff`). Capstone GREEN after 7 rounds; test audit complete. 16 accepted boundaries ledgered in `docs/coverage-debt.md` |
| 12 | the repo's 0-warning gate does not enforce itself | — | ✅ shipped — release-tooling subproject. `dotnet build FlaUI.Mcp.slnx -c Release` is INCREMENTAL and does not re-report warnings for up-to-date projects. MEASURED during SP4: it printed `0 Warning(s)` on a tree where `--no-incremental` printed `2 Warning(s)`. Fixed by a new root `Directory.Build.props` setting `TreatWarningsAsErrors` (`54b1dc5`), which fixes it MECHANICALLY rather than by discipline — MSBuild never marks a FAILED project up to date, so an error re-reports on every build. MUTANT PROVEN: an unused local (CS0219) turns `Build succeeded` into `Build FAILED`. `BuildPropertySweepTests` (`f43d546`) forbids any `.csproj` or nested props file from overriding it — nested props MEASURABLY win over the root, so a csproj-only sweep would be trivially bypassable |
| 13 | bare `catch` blocks swallow CRITICAL failures repo-wide | — | ⬜ not started — MEASURED at SP4 capstone round 4: **108** bare catches across 20+ files in `src/` can swallow `OutOfMemoryException`. SP4 filtered every catch on its own pixel path and both `ToolResponse` boundaries; the rest are untouched. Repo-wide refactor across input, watch, session and geometry code. Ledgered as AB-12 |
| 14 | `CollisionMarker.Record()` has no cross-process lock | — | ⬜ not started — `Record()` reads the marker, merges, and rewrites the whole file (`CollisionMarker.cs:62-91`) with no `Mutex` and no file lock. `WriteAtomically` (`:114-121`) prevents a TORN file, not a lost update: two installers that both read the same baseline each write their own entry and the second overwrites the first, so one user's disabled plugin is never restored. CONFIRMED by reading the code during the D1 review (spec `2026-08-20-release-tooling-design.md`, round-2 finding 19). Requires two simultaneous installs, which is why it has never been observed. Pre-existing and deliberately NOT fixed in the D1 subproject — filed here rather than silently widening that scope. |
| 15 | `ClaudeSkillDeployer.Deploy()` is dead production code | — | ✅ shipped — both dead paths deleted on the activation branch (`ClaudeSkillDeployer.Deploy()`, both `AgyConfigWriter.Install()` overloads, `DeploySkill()`) along with the tests that covered only them. `Remove()`, `SkillRoot` and `Uninstall()` are LIVE and survived, so their tests were PRUNED rather than deleted; two `InstallStatus` tests that used the deleted APIs as fixtures now write the files directly. |
| 16 | `PopupRootCoverageTests` ARRANGE step is FLAKY on the full Desktop gate | — | ✅ fixed (test-only) — `016cac5`; console Desktop gate 164/164, 0 skipped (2026-11-05, `artifacts/desktop-runs/desktop-2026-11-05_225201.txt`). OBSERVED 2026-08-20: `A_popup_element_is_returned_exactly_once_across_roots` failed at ARRANGE (menu never opened within 2.5s), then passed in isolation. A first fix (`7169ab4`: raise the TestApp to topmost, then right-click) was WRONG: it passed over RDP and failed 7 of 24 runs on the physical console, because `SetWindowPos(HWND_TOPMOST)` returns TRUE and does nothing while another process holds the foreground. The full chain, all MEASURED: (1) every coordinate right-click fails one of four ways (the click lands on whatever is on top; `FocusAsync` reports gained=True while the TestApp is still covered; UIA's `GetClickablePoint()` on a covered element returns a point OUTSIDE the window; a posted `WM_CONTEXTMENU` is ignored by WPF). (2) The menu's UIA PARENT depends on whether the TestApp owns the FOREGROUND when the menu opens: foreground gives the window-child shape the dedup tests need, anything else gives a desktop-level popup — WPF's `IsActive=True` alone is not enough. (3) Windows grants a newly launched TestApp the foreground only some of the time: in an idle session, one launch route gave every TestApp the foreground, while another stopped granting it ~35-40 s into the run. Once a foreign window holds it, `SetForegroundWindow` fails, with or without `AttachThreadInput`. Fix: the TestApp opens and closes its own menu on a registered window message (no mouse), and the shared `ContextMenuArrange` helper ASSERTS the shape instead of assuming it. For the window-child shape it first sends one zero-distance mouse move through `SendInput` (5 of 5 against 0 of 3 for a plain `SetForegroundWindow`, interleaved), takes the foreground, and proves it before opening. No input lease is involved, so the tests stay `Desktop`, not `SyntheticInput`. The TestApp writes an arrange event log (`%TEMP%laui-testapp-<pid>.log`) that every arrange failure quotes. `ContextMenuArrangeTests` (the topmost-occluder pin of the wrong fix) is retired; the desktop-level shape gets its own tests (`DesktopLevelPopupTests`) |

Also fixed en route, though never one of the ten: `value-and-find-paths-miss-desktop-level-popups`
(deleted in `94e932a`).

**Items 17 and later are not in this table.** They are too long for a row, so each is a numbered `### N.`
section under **Notes** at the end of this file (`grep -n "^### [0-9]" ROADMAP.md`).

⚠ **Items 4, 8, 9 and 10 are HARDENING, not defects.** The "no known defects at v1.0.0" bar is therefore
**not** gated on finishing SP3/SP4 — it is gated on emptying the backlog directory.
✅ **That bar is MET: `docs/fix-the-tool-backlog/` holds no defect files** (only `_template.md`, the blank
filing form the `flaui-curate` skill fills — scaffolding, never delete it).

The bar was briefly UNMET when `install-removes-conflicting-marketplace-copy-and-never-restores-it` was
filed — the installer deregistered a user's conflicting marketplace copy while announcing it would restore
it. Fixed in the release-tooling subproject and its file deleted per the repo convention that fixing a
defect deletes its entry. ⚠ **Its filed diagnosis was WRONG**, and that correction is worth more than the
filing: it blamed the disable/restore machinery, but MEASURED, `claude plugin disable` worked perfectly and
the marker was written correctly. The destroyer was an idempotency sweep in `ClaudePluginRegistrar` running
`claude plugin uninstall` with the BARE plugin name, which matched the user's copy moments after the remedy
had carefully disabled and recorded it. Both subsystems were individually correct; the defect existed only
in their sequence. Before it, `negative-timeout-disables-the-sta-watchdog` was fixed the same way.

- **Phase 3b-1 perception leftovers:** occlusion-aware capture (`PrintWindow`, vs the current
  focus-first screen-scrape); full-desktop *per-field* redaction for non-denied windows (denylist
  whole-window refuse is the floor); snapshot/diff *value*-change detection (needs opt-in per-node value
  reads — omitted from the default walk for STA perf); `desktop_wait_for_stable` scope-by-ref; the
  documented diff-identity limit on anonymous virtualized recycled rows (diff those by value/text).
- **Phase 7.1 clipboard:** delayed-render `WM_RENDERFORMAT` clipboard for a precise paste-consumption
  signal (vs the current best-effort restore-on-confirmed-consumption).
- ~~**v0.13.0 micro follow-ups:** surface each `TabItem`'s `tabIndex` in `desktop_snapshot` (or have
  `desktop_read_terminal_tab` echo the `index→title` map) so ordinal selection isn't hand-counted
  (consumer-UX, from live smoke — design fork, agy-first before implementing).~~ — **DONE (SP2, item
  5).** Both original options were rejected after measurement: a `desktop_snapshot` ordinal is not
  usable as a `tabIndex`, because five filters sit between the raw child array and an emitted
  snapshot node and four of them can drop a `TabItem` (`SnapshotEngine.cs:62` popup dedup, `:65`
  IsOffscreen, `:66-70` CullToWindowBounds, `:101-104` MaxDepth). Shipped a NEW read-only tool
  instead, `desktop_list_terminal_tabs`: lists a Windows Terminal window's tabs as
  `{ tabs: [{ index, title, active }], activeTabIndex }` WITHOUT selecting any (works in
  `--read-only-mode`). `TerminalTabReader.List` shares `EnumerateTabs` with `Run`, so the index
  spaces match **by construction**, not by agreement. `ReadOnly = true`, uses `ToolResponse.Guard`
  (not `GuardWrite`).
- ~~**Tool-level JSON-shape tests**~~ — **DONE (SP0).** `truncatedFrom` (`desktop_get_text`) is pinned
  through the anonymous projection in `ToolProjectionShapeTests`; `Hint` (`desktop_list_windows`) in
  `ListWindowsProjectionShapeTests`. The two surfaces disagree by design and both halves are now pinned:
  the anonymous projections EMIT their nulls (`ToolResponse` sets no `DefaultIgnoreCondition`), while
  `WindowInfo.Hint` carries `WhenWritingNull` and is OMITTED, keeping its PascalCase record name.
- ~~**Micro belt-and-suspenders:** redact descriptor `Name` for `IsPassword` controls.~~ — **RETIRED
  (SP2).** Premise was false: `RefRegistry` falls back to Name+ControlType as the ref identity key when
  `AutomationId` is absent (`RefRegistry.cs:181-182`) and the cached fast path compares the Name (`:334`),
  so redacting the descriptor `Name` would make an `IsPassword` element with no `AutomationId`
  permanently unresolvable — breaking exactly the controls this item targeted. `PerceptionManager.cs:580`
  already documented this. The descriptor `Name` is already never echoed (`RefRegistry.cs:206-209`); that
  guarantee is now pinned by `PasswordRedactionTestsHeadless`.
- **Desktop-level popup coverage is now test-proven.** SP1 routed `find` and `wait_for(valueEquals)`
  through `PopupFinder.SearchRoots`, so both reach popups at either level. Until ROADMAP item 16 the fixture
  could only produce the window-child shape, so that was structural and untested. Item 16 MEASURED that the
  TestApp's own WPF context menu lands at DESKTOP LEVEL whenever the TestApp does not own the foreground when
  it opens. `DesktopLevelPopupTests` arranges exactly that, ASSERTS the desktop-level shape, and pins `find`
  (exactly once), `valueEquals` and the `[Active Overlays]` graft (exactly once) against it.
  `PopupRootCoverageTests` keeps the window-child shape and its cross-root dedup.
- **A genuinely hung window still consumes an action slot permanently — KNOWN, BY DESIGN, and NOT what the
  timeout guard fixes.** Stated here because the two are easy to conflate. The `timeoutMs` guard
  (`AutomationDispatcher.ClampActionTimeout`) closes the *caller-input* vector: no argument can now make the
  watchdog wait forever. It cannot reclaim a slot lost to a REAL COM/UIA block — the worker thread blocks
  inside the native call, so its `finally { Interlocked.Decrement(...) }` never runs, and five such calls
  exhaust `MaxPendingActions` for the life of the process. That is inherent to abandoning a blocked STA call
  (a thread parked in COM cannot be killed safely), and the class docstring already flags it as bounded "until
  Phase 4's full action budget". Surfaced by the AGY-CAPSTONE Boundary Smuggler seat, which confirmed the
  input vector IS closed. Not filed as a defect: it needs a genuinely unresponsive window, not attacker-
  controlled input.
- **`wait_for_stable` scope-by-ref (`scopeRef`) — SHIPPED in SP2, and MEASURED. The poll got ~8x cheaper;
  the tool did NOT get usable at its default budget.** Measured on the WPF TestApp window (95 whole-window
  nodes, scoped to a depth-4 subtree), driving `WaitCoordinator` directly:
  · unscoped poll **~3956 ms/poll** · scoped poll **~479 ms/poll** ⇒ **~8.3x** off the polling phase.
  · a **settled** scoped wait (quietMs 400, pollIntervalMs 100) finished in **5704 ms** over 6 walks —
    **over the 5000 ms default budget.**
  **The honest negative, which is the useful part:** rooting the poll does not make a settled scoped wait
  fit the default budget, because the settle path takes a final **whole-window** snapshot using the static
  `PollOptions` (`WaitCoordinator.cs:160`, `RootRef` null), so one full walk (~3956 ms ≈ **80% of the
  5000 ms budget**) is re-paid at the very end. Two scoped polls on top guarantee the overshoot. So
  `scopeRef`'s real value is the polling phase — a subtree that would never have settled inside the budget
  now can, and large trees benefit most — not end-to-end latency at the default. The remaining lever is the
  `CacheRequest` work below, **not** more scoping. (Independently corroborated by an agy consult, which
  reached the same reading from the same lines.)
  **Known sharp edge, PRE-EXISTING and not introduced here:** a settled `wait_for_stable` has always ended
  with a durable snapshot, and `BeginSnapshot` clears a window's refs (`RefRegistry.cs:36`, class docstring
  `:8`), so the caller's own `scopeRef` is dead after a successful call — a second identical call throws
  `RefNotFound`. This is the standing ref-lifetime contract (`docs/agent-contract.md`: refs are bound to a
  snapshot, "Take a fresh snapshot"), now visible on a new parameter. Verified pre-existing: the final
  settle snapshot is byte-identical at `2bdb609:142`, before item 3.
  **NOT A DEFECT, because the recovery path already ships and is cheap:** `desktop_find` re-acquires a usable
  ref for the same element WITHOUT a whole-window walk — it runs a targeted UIA query and registers the match
  **additively**, deliberately not superseding held snapshot refs (`PerceptionManager.cs:478` docstring,
  `:623` "ADDITIVE, cached"). So the idiom is wait → find, and the two tools compose. The only real hazard was
  that nothing SAID so; `desktop_wait_for_stable`'s description now does.
  **Returning a re-resolved `newScopeRef` from `wait_for_stable` was considered and REJECTED** (agy proposed
  it, then withdrew it on reading `FindAsync`): it would duplicate `desktop_find`'s job inside a wait tool and
  conflate two orthogonal responsibilities, to save a call that is already cheap.
- **Batch the walk's per-node property reads (`CacheRequest`) — MEASURED, and the single biggest lever
  on this tool's latency.** Attribution on a warm 98-node WPF window: desktop/popup scan 593 ms · single-
  call tree enumeration 421 ms · full build 6098 ms ⇒ **per-node property traffic is ~90%+ of the walk**,
  ~58 ms/node against ~34 cross-process reads per node (22 scalar properties + 12 pattern probes). Caveat
  on that split, stated because it is easy to over-read: the engine walks with per-parent
  `FindAllChildren`, so the delta also contains ~100–200 ms of enumeration-shape difference, not property
  reads alone. This settles an attribution that had been argued both ways — the desktop scan is ~10%, not
  the dominant term.
  Approach (agy-consulted): one `CacheRequest` carrying all 22 properties + 12 patterns, `Activate()`d
  **tightly** around a per-parent `FindAll(TreeScope.Children)`, elements in `AutomationElementMode.Full`,
  and the engine reading **Cached** accessors — keeping the mid-walk cull so a hidden 10k-item list is
  never fetched. Hazards, all first-class: a single missed `.Current`/`.Value` accessor silently falls
  back to a live cross-process read and quietly restores the cost (detect by asserting walk time drops to
  the ~100 ms order, not 1–2 s); `AutomationElementMode.None` would break the promise that refs stay
  resolvable after the walk; `TreeScope.Descendants` + cache defeats culling; parallelising the walk
  deadlocks providers serialized on their own UI thread. Precedent + the known trap already live in
  `Watch/Uia3EventSource.cs:69-90` — `CacheRequest.Activate()` is thread-local, scope it tight.
  Not free: cached values are captured at fetch time, so this trades a little staleness for a large
  latency win — weigh it against `wait_for`'s "never report a wrong belief" contract before adopting.
- **`desktop_find` pays a RuntimeId read per element while a popup is open.** Cross-root dedup needs an
  identity for every candidate, and a RuntimeId read measured ~1.0 ms/node on this host — so a find over
  a large window with a menu open costs seconds it would not otherwise. Already gated to the multi-root
  case, which is the cheap half of the fix. The cheaper remaining idea, not attempted because it changes
  `PopupFinder`'s contract: it finds popups by two paths, and Path-2 popups are *window children* whose
  elements the window enumeration already returned — so if `SearchRoots` said which path found each root,
  find could skip Path-2 roots outright and drop the dedup entirely. Verify that claim before relying on
  it; the trade is correctness (a duplicated ref) against latency, and correctness won.
- **Item 9 — GATES GREEN at `a23c08e`.** Headless **848/0/0** (Release, 0 warnings) · Desktop **150/0/0** ·
  PopupGrafting **1/0/0**, both Desktop halves with **0 skipped**, on a physical console under a lease.
  Against the 140/0/0 Desktop baseline that is +10 facts from SP3; Task 13's three measurement classes are
  excluded from the routine gate by `Category=Measurement` and run on demand. This pass was also the FIRST
  execution of `fa71796` (the `Legacy` `selected` gap fix, committed at Task 5 and never run until now) —
  green, as expected: it closes a hole for the future rather than changing behaviour today, because nothing
  in the WPF fixture is ever `Selected`.
- **Item 9 (per-field redaction, SP3) — MEASURED, three ways (Task 13).** Spec §4.4's "zero-cost default
  path" **survives** contact with a measurement. Process homogeneity **does not** — it is recorded below as
  an unproven assumption, not as a result. Common conditions for every figure: WPF TestApp, whole-window
  walk, default `SnapshotOptions`, **79 nodes**, median of 12 samples after 3 warm-ups, one RDP-attached
  machine. ⚠ The plan says "the 95-node walk", the item-3 entry above says 95, the `CacheRequest` entry
  says 98. At default options it measures **79** — the measured number is recorded, not the inherited one.

  **(a) Default path vs the PRE-SP3 baseline.** Baseline = the branch point `3b0ab8d`, built in a throwaway
  worktree running an identical harness. Verified comparable first: `git diff 3b0ab8d..HEAD --
  test/FlaUI.Mcp.TestApp/` is **empty**, so both trees walk the same UI, and both reported 79 nodes.
  · pre-SP3 **median 2536.3 ms** (min 2502.2 · max 2960.2)
  · SP3, no rules **median 2565.4 ms** (min 2474.9 · max 3058.6)
  ⇒ **+29.1 ms (+1.1%) at the median, but −27.3 ms at the MINIMUM.** The sign flips with the statistic, and
  no systematic cost can make the best-case sample *faster* — so this is run-to-run noise. **No measurable
  regression on the default path.**

  **(b) Worst-case rule set.** 64 **global** rules built deliberately **not to match** — that is the
  ceiling, not a lenient case: `Classify` returns on the first match, so a matching set exits early and
  would flatter the figure. Both arms interleaved in one process so drift cancels.
  · no rules **median 2593.0 ms** · 64 rules **median 2614.0 ms** ⇒ **+21.0 ms · 1.008x.**
  The delta sits *inside* the 64-rule arm's own spread (min 2539.5, max 3382.7). Consistent with the
  `CacheRequest` entry above: the walk is ~90% cross-process property traffic, so rule evaluation is not a
  visible term even at the ceiling.

  ⚠ **Method note, learned the hard way.** The first (a) comparison read **+57 ms** and looked like a real
  regression. It was the **harness shape** — the SP3 arm was interleaved with 64-rule walks and inherited
  their allocation state, while the baseline ran back-to-back. Re-running the SP3 arm in the baseline's
  exact shape removed it. Two rules fall out: measure the two arms in the *same* shape, and report median
  **with** min/max — a lone mean would have let one 3382.7 ms outlier inflate (b) roughly fourfold.

  **(c) Process homogeneity — SUPPORTED, NOT PROVEN. Tracked below as standing risk H1.** Measured twice
  (2026-08-04 and 2026-08-17), 13 and 7 live windows, including a woken Chromium at 160 nodes:
  **0 name-heterogeneous windows.** Measured by process **NAME**, not PID — both mechanisms that depend on
  this key on the name, so PID heterogeneity alone proves nothing (a Chromium window spans several PIDs
  that are all `msedge`, and both mechanisms stay correct there). Pinned by
  `test/FlaUI.Mcp.Tests/Perception/ProcessHomogeneityMeasurementTests.cs`, which measures and asserts no
  policy.
- **H1 — the whole-window denylist and SP3's per-walk `processName` hoist rest on ONE unproven assumption.**
  Promoted from a captured anomaly on 2026-08-17; owner **SP4 / post-v1.0 hardening**. Both mechanisms
  decide from the **root** window's process: `PerceptionPolicy.IsDenied(procName)` refuses a whole window,
  and SP3 reads `processName` once per walk and applies it to every node. If a window's nodes are **not**
  all the root's process, content owned by a **denied** process embedded in an **allowed** window is served.
  ⚠ **This predates SP3** — it is a property of the shipped denylist, not of the redaction feature.
  The measurement above did not find heterogeneity, but **could not reach the two shapes that would produce
  it**, so it is not evidence of absence: no WebView2 host was installed (`msedgewebview2` content inside a
  differently-named host app), and the UWP `ApplicationFrameHost` / `SecHealthUI` windows exposed **0 nodes**
  even after `desktop_wake_accessibility`, because they were suspended. A future embedded-host change
  therefore breaks **both** mechanisms at once. To settle it, measure on a machine with a WebView2 host or a
  running UWP app; if heterogeneous, fix the denylist in its own commit and resolve `processName` per HWND
  boundary.
  **Unchanged by SP4 (spec §2, explicitly out of scope).** A5 makes the window-title surface consistent with
  `desktop_list_windows`, which is what allows "should window titles be redactable" (`titlePattern`) to be
  asked once, coherently, later — but neither touches the homogeneity assumption.

---

## Formally dropped

Cut to keep scope honest. Dropping these clarifies **what this tool is not** — an automation *bridge*,
not a window manager, a security sandbox, or a multi-tenant remoting server.

| Dropped | Why |
| --- | --- |
| **Phase 10 #3** (third consumer-ergonomics change) | The Phase-10 spec itself calls it a likely-drop, "revisit after #2." #1 and #2 shipped; #3 never earned a plan. |
| **Native AOT / exe shrink** | Blocked by FlaUI's runtime COM interop + the MCP SDK's reflection tool discovery + STJ reflection serialization (would need source-gen JSON + source-gen tool registration first). Low value for a once-installed dev tool. |
| **Window arrangement** (`desktop_arrange_windows` tile/cascade) | Cosmetic scope creep; `desktop_window_transform` + `desktop_list_windows includeBounds` cover the real needs. Not a window manager. |
| **Shell / system integration** (shell execute, taskbar pinning) | Scope creep beyond UI automation. Clipboard — the high-value piece — already shipped. |
| **Raw window messaging** (`SendMessage`/`PostMessage`) | Brittle footgun; MSAA is surfaced via `LegacyIAccessiblePattern` and the vision/coordinate path is the zero-UIA fallback. |
| **Elevated-app automation** (higher-integrity broker + IPC) | Security-sensitive; needs an elevated helper. v1 documents `ACCESS_DENIED_INTEGRITY` instead. Not a privilege-escalation surface. |
| **App allow/deny guardrails** | General control is the goal; per-app guardrails are an opt-in hardening posture, not core. |
| **HTTP/SSE remote reachability** | A multi-connection server driving one physical mouse/keyboard is a focus-steal mirage (agy-first, 2026-07-03). Push event streaming — the one thing that seemed to need it — was decoupled onto stdio in Phase 8. Remains only about driving a remote/headless box; not pursued. |
| **Recording / codegen** of action sequences | Convenience layer, not core capability. |

Still genuinely deferred (not dropped): **Full DPI × OS × integrity test matrix in CI** (manual gate
today — CI runners are single-DPI/non-elevated).

---

## Shipped (v1) — provenance

Kept as the historical record; each line is one shipped increment. Full semantics live in the design
spec and the per-phase specs under `docs/superpowers/specs/`.

**Core surface (Phases 1–10):**

- **Phase 1 — Foundation** ✅ v0.1.x — window/session management, split query/action STA dispatcher,
  option-C ref engine, 5 window tools.
- **Phase 2 — Perception** ✅ v0.2.0 — `desktop_snapshot` (a11y tree + popup grafting), perception-security
  floor (credential denylist, always-on `IsPassword` redaction, off-screen cull, never-elevated warn).
- **Phase 3a — Pattern interaction** ✅ v0.3.0 — 9 core pattern actions + `desktop_set_focus`, cross-STA
  ref resolution, `--read-only-mode` flag.
- **Phase 3b-1 — Perception completion (read-only)** ✅ v0.4.0 — `desktop_screenshot`, `desktop_get_bounds`,
  `desktop_snapshot_stats`/`_diff`, `desktop_wait_for`/`_stable`, `desktop_get_focused_element`,
  `desktop_list_windows includeBounds`/`zOrder`.
- **Phase 3b-2 — Structured patterns + clipboard** ✅ v0.5.0 — `desktop_get_grid_cell`/`grid_select`,
  `desktop_get_text`, `desktop_clipboard_get`/`set`.
- **Phase 4a — Input safety foundation** ✅ v0.6.0 — 3-seam set, `InputGuard` (deny-list + per-window
  budget + audit), file-backed time-lease CLI (`unlock`/`lock`), elevation hard-fail. No input tools yet.
- **Phase 4b — Synthetic input** ✅ v0.7.0 — `desktop_type`/`key`/`click`/`click_at`/`drag`,
  `desktop_input_status`, `desktop_set_caret`/`select_text_range` (real Win32 `SendInput`, spike-validated).
- **Phase 4b.1–4b.3 — Typing robustness** ✅ v0.7.1 / v0.7.2 / v0.7.5 — inter-key pacing; typed-text
  `verify`; ValuePattern-aware verify remedy (`canSetValue` + `recommendedFallbackTool`).
- **Phase 5a — Ref hardening (INV-8)** ✅ v0.7.3a — strict RuntimeId-only writes, fail-closed lenient
  reads, break-glass `FLAUI_MCP_REF_STRICT=off`.
- **Phase 5b — `desktop_find` + scoped diff** ✅ v0.7.3 (+ v0.7.4 null-Name hotfix) — direct element query
  without a full walk; `desktop_snapshot_diff scope=<ref>`.
- **Phase 6 — RefRegistry eviction on close** ✅ v0.7.6 — `WindowInvalidated` push + on-access liveness sweep.
- **Phase 7 — `desktop_paste_text`** ✅ v0.7.7 — atomic clipboard-preserving Ctrl+V for reactive editors.
- **Phase 8 — `desktop_watch`** ✅ v0.8.0 — UIA event streaming over stdio MCP notifications (+ `desktop_drain_events`
  buffered fallback); no HTTP/SSE.
- **Phase 9 — Vision & opaque-app access** ✅ v0.9.0 — `desktop_wake_accessibility`/`release`/`list_wakes`
  (Chromium/Electron UIA wake) + `desktop_find_text`/`wait_for_text` (on-box OCR targeting).
- **Phase 10 — Consumer ergonomics** ✅ — first-class `selector` targeting (v0.10.0); audit trace + GDI
  intent overlay (v0.10.1); opt-in inline window handles `includeHandles` (v0.11.0). (#3 dropped, above.)
- **Consumer-lens capstone** ✅ v0.7.3 — read-only enforcement as a structural invariant
  (`ToolReadOnlyInvariantTests` asserts every `[McpServerTool]` declares exactly one of
  `ReadOnly`/`Destructive` and every `Destructive` tool short-circuits to `WriteBlockedReadOnly`).

**Session hygiene (SP1–SP4):** *no tool leaves the human's session worse than it found it.*

- **SP1 — Audit + invariant** ✅ — found exactly one live gap (`window_transform minimize` orphan) + one
  low-severity observability gap.
- **SP2 — Harden the gap** ✅ v0.11.2 — shared `RestoreForegroundAfterCollapse` for close + minimize;
  `desktop_focus_window` `foregroundGained` signal.
- **SP3 — Chaos harness** ⏸ shelved (YAGNI — its trigger, a *second* hygiene gap, never fired; design on record).
- **SP4 — Session Sentinel** 🚫 retired — a 100× spike observed zero async re-orphans; a lease-less healer
  isn't justified. Known blind spot on record: apps taking >500 ms to close can outrun SP2's spin-wait (SP4 spec §6).

**Human-attention + presence:**

- **SP-A — Foreground-lock legibility** ✅ v0.12.0 — enriched `targetNotForeground`, `desktop_wait_for_foreground`,
  attention flash + opt-in `autosound`, long-lease risk gate.
  ([spec](docs/superpowers/specs/2026-07-05-flaui-mcp-human-attention-toolset-design.md))
- **SP-B — User-state presence** ✅ v0.12.0 — read-only, opt-in `desktop_user_state` (coarse
  active/nearby/away; never raw idle-ms); `flaui-mcp presence on|off`.
  ([spec](docs/superpowers/specs/2026-07-05-flaui-mcp-user-state-presence-design.md))

**Background-tab terminal reading:**

- **WT tab reading** ✅ v0.13.0 — `desktop_read_terminal_tab` composite (select → settle → read sibling
  `Custom→Text` buffer → restore active tab; Destructive, read-only-gated); `desktop_get_text`
  `fromEnd`/`truncatedFrom`; `desktop_list_windows` multiplexer `Hint`; `driving-flaui-mcp` recipe rewrite.
  Incident-driven (a background agy CLI misdiagnosed as "headless").
  ([spec](docs/superpowers/specs/2026-07-10-windows-terminal-tab-reading-design.md))

**Tooling:** the `driving-flaui-mcp` dogfood skill ✅ — teaches an agent to inspect/drive the desktop via
the installed server, empirically grounded and extended each phase.

---

## Perception — known limitations (documented, not bugs)

Surfaced by the Phase 2 adversarial review; the perception security floors are defense-in-depth, not an
injection cure. These are stable, documented behaviors — reference, not backlog.

- **Denylist is process-coarse.** Matches by process name, so it misses *browser-embedded* password
  managers (`chrome://settings/passwords` is process `chrome`) and *UWP* apps whose PID resolves to
  `ApplicationFrameHost.exe`. Always-on `IsPassword` redaction is the field-level backstop; a full
  allowlist remains an opt-in hardened posture (deliberately not default).
- **"Reveal password" defeats redaction.** When an app swaps a password field to plaintext (`IsPassword`
  toggles false), the value is — by the app's own declaration — no longer a secret; nothing at our layer
  can re-mask it.
- **Electron/Chromium a11y is off by default.** Chromium exposes its full UIA tree only when a screen
  reader is detected or it's launched with `--force-renderer-accessibility`; otherwise a snapshot is one
  large `Document` node. `desktop_wake_accessibility` hydrates it on demand (Phase 9), as a RAMP rather than a
  step — poll until the count crosses a threshold. Typed text into
  Chromium editors garbles like the new Notepad — `desktop_paste_text` is the reliable path. WinUI 3 /
  WPF / Qt expose proper UIA and are unaffected.
- **Popup detection is class-name-based.** `FindOwnerPopups` recognizes Win32 (`#32768`), WPF
  (`HwndWrapper*`/`Popup`), and `Menu`; it misses WinForms/Qt/Electron overlay classes.
- **No occlusion awareness.** UIA reports `IsOffscreen` but not "visible-but-covered by another window"
  — see the Phase 3b-1 occlusion-aware-capture item in Opportunistic hardening.

## Notes

- Items originally marked "Both reviews" were independently flagged by both external reviewers
  (Grok + a second architect pass), raising confidence they were real.
- The v1 line was drawn to reach a **working, resilient server fast**, then add reactive/perception
  superpowers once the core was proven. With v1 feature-complete, the emphasis shifts to
  *provable correctness* (Track A) before new surface (Track B).

### 17. A hung-window `PrintWindow` capture leaks for as long as the target lives — the containments bound the multiplier, nothing reclaims

`PrintWindow` sends `WM_PRINT` synchronously to the target, so a target whose message loop is blocked
blocks the call, and a blocked Win32 call cannot be cancelled. Item 8 ships two CONTAINMENTS — a dedicated
background thread so the leak is a thread rather than a CLR threadpool slot, and a per-HWND circuit
breaker so N captures of a hung window cost one leak rather than N. **Neither reclaims anything in
process:** the blocked call keeps its thread, its HDC, its GDI bitmap and its managed bitmap for as long
as the **target** process stays alive and wedged.

MEASURED in Phase 0: three abandoned calls took GDI from 0 to 9 with no ceiling, and everything was
released on either exit — the target's message loop resuming, or the target process being killed
(within **130 ms**, GDI back to `0`). Treat it as unbounded anyway: neither event is under this server's
control. The heading of this item previously said "leaks permanently", which the same measurement
refuted.

⚠ **AND THE BREAKER BOUNDS THE MULTIPLIER, NOT THE TOTAL — the cross-window sum is UNBOUNDED.** It is
keyed **per-HWND**, so it makes N captures of one hung window cost one leak instead of N. Across **M
distinct** hung windows the server still pays M concurrent leaks, and a per-HWND breaker is blind to
that sum. In a server built to run for weeks, that is the accumulation nothing contains. *(AGY-AFTER
panel, round 1, Cascade Analyst — confirmed against the plan's own text, not a hypothetical. The panel
also asserted "20 hung windows = ~660 MB"; that figure was never measured by anyone and is deliberately
NOT repeated here — the structural finding stands without it.)*

The fix that DOES reclaim is running the acquisition in a sacrificial out-of-process worker terminated on
timeout, letting the OS take the handles back. It costs IPC, bitmap serialization across a process
boundary, child-process lifetime management, and a second DPI-aware CLR process that must be on the right
desktop and session. Deliberately not built in item 8 — see that spec's ratification item 3, where the
operator accepted the containments and staged this.

Build it if the containments prove insufficient in practice.

### 18. The OCR path scrapes without the denylist guard — same hole item 8 closed on its own fallbacks

`desktop_find_text` and `desktop_wait_for_text` capture via `ScreenCapture.CaptureRectangle`
(`FindTextTools.cs:62`, `:110`) with a mask set walked for the TARGET WINDOW ONLY. If a denylisted
credential window overlaps the target, its pixels land in the scrape completely unmasked — **and this path
then OCRs them, returning the text in the response.** `ScreenshotTools.cs:38` refuses a full-desktop
capture outright when any denylisted window is visible; that guard sits inside the full-desktop branch and
has never covered this path.

**Pre-existing** — item 8 did not create it. Item 8 closed the identical hole on its OWN new fallback
paths (`WindowCaptureCoordinator.ScrapeAsync`), which is what made the omission here visible.

**Deliberately not fixed in item 8**, for a stated cost reason rather than scope discipline:
`desktop_wait_for_text` re-resolves geometry on every poll at a 750ms cadence, so adding a
`DenylistedWindowsVisibleAsync()` call — a full window enumeration — to that path would run it several
times a second for the whole wait. Closing this needs a cheaper predicate (a cached denylist snapshot with
a short TTL, or a check hoisted out of the poll loop), which is its own small design.

Found by the AGY-AFTER panel over the item-8 plan, round 5, Guard-Consistency Auditor.

### 19. The OCR path has no bookend walk, so a mask can be stale in CONTENT rather than position

`desktop_find_text` / `desktop_wait_for_text` take mask rects from a UIA walk and pixels from
`CaptureRectangle` afterwards. Item 8 gave that path two cheap guards — a degenerate-window refusal and a
`WindowSizeChanged` resize check — but both look at the WINDOW. They do not detect a redact-worthy
ELEMENT whose own rectangle changed while the window's did not: an auto-sizing control that grew, or an
element that reflowed within a constant window size. The mask is then correctly positioned for the old
extent and too small for the new one, and **this path OCRs what it captures**, so the newly-exposed text
is returned as a string.

**The screenshot path does not have this gap.** §2.5's bookend validation walk re-walks after the capture
and compares the mask set as `(X, Y, W, H)` normalised to the window origin, so a grown or moved element
rect trips it and forces a retry. The OCR path has no equivalent.

**Deliberately not fixed in item 8, for a stated cost reason rather than scope discipline:** the bookend is
a second full geometry walk, and `desktop_wait_for_text` re-resolves geometry on every poll at a 750ms
cadence. Adding a walk per poll would roughly double the cost of the polling loop. Closing this needs
either a cheaper element-level freshness check or a bookend applied only to `desktop_find_text`'s
single-shot path, which is its own small design.

Found by the AGY-AFTER panel over the item-8 plan, round 12, Leak Hunter. ⚠ The same finding also claimed
the WINDOW-scope `printWindow` path leaks this way; that half was **refuted by trace** — the bookend
catches it.

### 20. `Uninstall_removes_both_and_preserves_other_permissions` is a SECOND flaky test on the headless gate

OBSERVED 2026-08-21 during item 8 execution: this installer-permissions test failed once inside a full
headless run, then passed 3/3 in isolation, and the full suite was green (1021/1021) both before and after
the observation. The run that caught it had an unrelated capture-coordinator mutant applied, which cannot
plausibly reach the installer permissions path — so the mutant is not the cause, it is just what was
running at the time.

That makes it a sibling of item 16 (the `PopupRootCoverage` ARRANGE flake) rather than a product defect:
two independent tests now produce false failures on a gate a release is judged on. Item 16's root cause
has since been MEASURED: it was foreground ownership, which Windows grants unreliably depending on the
launch route and timing, not test order. This one is still unpinned. Before suspecting order, check whether
anything here depends on which window holds the foreground.

Worth fixing for the same reason as item 16 — not because the product is wrong, but because a gate that
cries wolf gets overridden. Fix direction: run the installer-permissions suite repeatedly under a full-suite
ordering to reproduce, rather than relaxing the assertion.

Filed from a captured anomaly at triage, 2026-08-22.

### 21. `uninstall --agent agy` destroys a same-named MCP registration the plugin never created

MEASURED 2026-08-22. The user had `flaui-mcp` registered in agy's `mcp_config.json` with
`"disabled": true` — a deliberate configuration, made through `agy mcp add`/`disable`, entirely separate
from the plugin. Running `agy plugin uninstall flaui-mcp` **deleted that entry.** It was restored from a
backup taken minutes earlier; without the backup the user's deliberate choice was simply gone.

The path is reachable from the product: `CliRouter.cs:301` calls `AgyPluginRegistrar.Unregister()` on the
`uninstall --agent agy` branch, and that is what invokes agy's plugin uninstall. agy matches by NAME, not
by provenance, so any MCP entry sharing the plugin's name is collateral — whether or not the plugin
created it.

⚠ **This is the same defect shape as the release-tooling destroyer recorded above in item 12's neighbour
entry** — an idempotency/uninstall sweep running a package manager's uninstall with a BARE plugin name,
which matched a copy the user owned. Both subsystems were individually correct; the damage lived in the
name collision. That one cost a user's disabled plugin. This is its agy twin, and it is unfixed.

Fix direction: before unregistering, record whether the MCP entry pre-existed our install (the installer
already keeps a state dir for exactly this kind of restore marker), and restore it afterwards — or scope
the uninstall so it cannot reach an entry we did not write.

### 22. `FLAUI_MCP_AGY_PLUGINS_DIR` does not isolate a real agy install, though its name says it does

MEASURED 2026-08-22. An `install --agent agy` run with `FLAUI_MCP_AGY_PLUGINS_DIR` pointed at an empty
scratch directory left that directory **empty** and created `~/.gemini/config/plugins/flaui-mcp` in the
user's real profile.

The variable is not doing what its name implies. `ResolvePaths` (`CliRouter.cs:263`) still resolves it, but
on the modern path it only feeds the two LEGACY migration sweeps — `AgyConfigWriter.Uninstall()` and
`RemoveStrayAgyPluginMcpJson`. Where the plugin actually lands is decided by
`AgyPluginRegistrar.Register(stagingDir)` (`:300`), which shells out to the real `agy` CLI; agy copies the
staged directory into its own plugins dir and ignores our variable entirely.

The unit tests are not exposed, because they stub the invoker (`FLAUI_MCP_FAKE_AGY_PRESENT`) and never
reach the real CLI. The exposure is a human or agent running the shipped binary and believing the
`FLAUI_MCP_*` family sandboxes it — the sibling comment on `FLAUI_MCP_DATA_DIR` says that family exists
"so tests never touch the real `~/.flaui-mcp`", which reads as a general isolation guarantee it no longer
provides here.

Found while trying to measure `DeploySkill()` in a sandbox for the activation-instructions spec; the
"sandboxed" run mutated the real agy profile and had to be reverted by hand.

Fix direction: either honour the variable on the modern path (stage and register into it) or rename/retire
it and make the install refuse to run against a real agy when an isolation variable is set.

### 23. A synced plugin directory activates the driving skill on a machine where the tools cannot exist

The generated plugin declares **no platform constraint** — `publish/plugin/plugin.json` carries only
`name`/`version`/`description`, `.claude-plugin/marketplace.json` carries none — and there is no runtime OS
guard. A plugin directory copied or dotfile-synced to macOS or Linux therefore still loads
`skills/driving-flaui-mcp/SKILL.md`, whose `description:` tells the agent to look at the Windows screen with
the `desktop_*` tools **and not to ask the user to observe their desktop for it**. On a machine where the
MCP server cannot start and not one of those tools exists, that framing is worse than silence: the agent is
told to do something impossible and forbidden from asking for help.

**Not reachable via the shipped path** — the only released artifact is `flaui-mcp-setup.exe`, and
`publish/` is uncommitted. It is reachable via a synced `~/.claude/plugins` or `~/.gemini/config/plugins`,
which is an ordinary way to carry an agent config between machines.

MITIGATING, and checked rather than assumed: the description does say *"what is on the **Windows**
screen"*, and `ActivationPayload.Core` opens with *"you can see and operate this **Windows** desktop"*, so
an agent gets a platform clue rather than none. The activation branch pinned the word `Windows` in
`SkillLoadLineTests.The_description_carries_the_activation_behavioural_core` so a reword cannot silently
drop it. **Neither tells the agent what to do when the tools are simply absent.**

UNVERIFIED: whether the Claude Code plugin schema supports a platform/OS field at all. Establish that
first — if it does, declaring it is the whole fix.

Fix direction: declare a platform constraint in the manifest if the schema allows one; otherwise add an
explicit "if these tools are absent, say so and stop" clause to the skill description, and consider having
the installer refuse a non-Windows target.

Found during the activation-instructions panel, when the operator asked what happens on a non-Windows
install. Filed from `.clavity/local-anomalies.md` at triage.

### 24. ~~The changelog drafter cannot cut a large release~~ — FIXED

**FIXED.** Kept because the correction below matters: the first version of this item stated the cause
wrongly, and it was filed that way for about an hour.

MEASURED cutting v1.0.0, with 403 commits since `v0.20.0`. `claude -p` refused the draft outright:
*"the request is ~260,934 tokens (limit 200,000)"*, so the release could not be cut at all.

**The prompt was 827,829 chars / ~236,523 tokens. Its actual composition, measured by building the real
prompt rather than reasoning about it:**

| part | chars | ~tokens | share |
|---|---|---|---|
| `git log --stat` | 779,976 | 222,850 | **94.2%** |
| commit SUBJECT list | 31,401 | 8,972 | 3.8% |
| style exemplar | 15,381 | 4,395 | 1.9% |

⚠ **CORRECTION.** This item originally blamed an "unbounded commit-message list of ~171,000 tokens". That
was wrong. `Get-ChangelogPrompt` builds its list as `($_ -split "\n")[0]` — **subject lines only** — so the
full commit bodies never enter the prompt at all. The ~171,000-token figure measured `%B` output that is
passed to the function and then discarded by it. The mistake came from reading the caller and inferring the
callee instead of building the artifact and measuring it. **The stat was 94.2% of the problem and the
commit list was a rounding error.**

**ROOT CAUSE:** the caller passed `git log --stat`, which repeats an entire file list *once per commit* —
403 times over this range. `git diff --stat` across the same range is one cumulative block.

| candidate | chars | ~tokens |
|---|---|---|
| `git log --stat` (per-commit ×403) | 779,976 | 222,850 |
| `git diff --stat` (cumulative) | **13,978** | **3,994** |

**THE FIX, in two parts:**
1. The caller sends the cumulative `git diff --stat <lastTag>..HEAD`, falling back to the per-commit form
   only when there is no previous tag to diff from (a first release, necessarily small). This is also the
   better artifact for a changelog — *"221 files changed, 45,113 insertions(+)"* rather than 403
   repetitions of per-commit noise.
2. `Get-ChangelogPrompt` gained `-StatBudgetBytes` (default 20,000) as a backstop for a release large
   enough that even the cumulative stat does not fit — and it **tells the drafter it truncated**, because a
   model handed a silently-shortened file list writes as though it saw everything.

**MEASURED AFTER, on the same 403-commit range: ~236,523 → ~17,666 tokens, 13.4x smaller, no truncation
needed.** Five tests, three logic mutants each red at its own assertion.

### 25. Cutting a release never consumes `## [Unreleased]`

`Add-ChangelogSection` deliberately excludes `## [Unreleased]` from the version-heading index it uses to
find the insert point (`Get-ChangelogVersionHeadingIndex`), so a new `## [X.Y.Z]` section is inserted
BELOW it. In a repository that maintains an Unreleased section — as this one does — cutting the release
therefore leaves the same notes in two places, one of them still labelled unreleased.

MEASURED at v1.0.0: 6,716 characters of hand-written notes (3 BREAKING, 3 Security, 3 Added, 3 Fixed
bullets) were stranded above the release that contained them, and were cleared by hand in `40a28c1` after
verifying all 72 content lines were present in the new section first.

The exclusion itself is CORRECT and must stay — `Get-TopChangelogSection` has a test pinning that
`[Unreleased]` is never published as a release body. What is missing is the promotion step: on a cut,
`[Unreleased]`'s body should become the seed of the new section (or be emptied once the new section is
written), rather than being ignored by both halves.

Note the interaction with the drafter: if `[Unreleased]` were promoted, item 24 would matter far less for
a repository that keeps its notes current — the body would already exist and the LLM call would be a
top-up rather than the whole job.

### 26. The changelog drafter is an AGENT WITH FILESYSTEM ACCESS, not a text completion

MEASURED 2026-08-23 while designing a probe for something else entirely, and it reframes what
`Get-ChangelogPrompt` is for.

**The direct test.** `claude -p --safe-mode --model haiku`, the exact invocation `release.ps1` uses, was
asked to read `ROADMAP.md` and echo its first line. It replied:

    FILESYSTEM: # FlaUI.Mcp Roadmap

**The accidental discovery that prompted it.** A probe fed the drafter a prompt whose commit list was
4,000 synthetic subjects (`fix(ui): adjust button colour ... iteration N`), a 11-character diff and a
one-line stat — 1,787 characters in total. The changelog it returned described **the real release-tooling
work**, including the figures `~236,523` and `~17,666`. Verified: the strings `236,523`, `17,666`,
`ValidateRange`, `surrogate` and `diff --stat` appear **nowhere in that prompt**. It read the repository.

**What this means, and none of it is hypothetical:**

- **The prompt is not the drafter's only input.** Every design decision in `Get-ChangelogPrompt` assumes
  the model sees what we send it and nothing else. It does not.
- **The output is not reproducible from the prompt.** Two runs against the same range can differ because
  the WORKING TREE differed, not because the model did.
- **The `UNTRUSTED DATA` framing is weaker than it reads.** The prompt carefully labels the commit list
  and diff as untrusted and tells the model to take no instruction from them — while the model can open
  those same files directly, outside that frame.
- **`--safe-mode` does not close this.** It disables customizations (CLAUDE.md, hooks, skills, extensions,
  MCP servers). It does not disable file tools; the probe above ran under it.

**It also invalidates a comparison.** A qwen-versus-claude trial on the identical prompt showed claude
producing an accurate draft and qwen fabricating one. That was not a like-for-like test of judgement: one
of them was reading the repository. Re-run any model comparison with tool access equalised.

**NOT A DEFECT WITH AN OBVIOUS FIX — it is a fork the operator should decide:**
- **Lean in:** accept that the drafter is an agent, and prompt it to read the range itself. The prompt
  budget work (ROADMAP 24) then matters much less, and the honest job of the prompt becomes instruction
  and voice rather than evidence.
- **Constrain:** run the draft with tools disabled, so the prompt genuinely is the whole input and the
  output is reproducible. Establish first whether the CLI can do that — UNVERIFIED.

⚠ UNVERIFIED, and it decides which branch is even available: whether `claude -p` exposes a flag that
disables file tools while keeping the model. Establish that before choosing.

### 27. The build/test gate cannot run while the repo dogfoods its own server — and killing your own server is not enough

MEASURED 2026-08-23, twice, on two different branches. This is an operational blocker, not a code defect:
it makes a mandated pre-commit test gate **unsatisfiable in-session**, so the driver silently falls back
to weaker verification exactly when a skill says not to.

**The mechanism.** A live `flaui-mcp.exe` holds
`src/FlaUI.Mcp.Server/bin/Release/net10.0-windows10.0.19041.0/win-x64/flaui-mcp.exe` open, so any
`dotnet test` that rebuilds the Server project dies at **MSB3027 "Exceeded retry count of 10"** before a
single test runs. Measured on a markdown-only change to an `EmbeddedResource` SKILL.md — the change could
not possibly have broken a test, and the gate still could not run.

**The part that makes it hard to diagnose, and the reason this is one item and not two.** Disabling the
plugin in your OWN session does not free the build. The Claude Code background-job daemon keeps
**pre-warmed spare workers**: the roster showed worker `060a2564` with `source=spare`, `mode=prompt`,
`restoresTranscript=false` and an **empty** `seed.intent` — no task assigned, nothing in the UI showing it
exists — and it had already spawned its own `flaui-mcp` (pid 1160) plus `clavity-ls` and `serena`, and
burned 35 CPU seconds. An idle worker nobody started held 36 locked modules. Renaming the running exe is
also insufficient: Windows permits the rename, but the loaded .NET assemblies stay locked.

**Why it matters beyond the annoyance:** the honest options today are to kill every server (which kills
the session's own `desktop_*` tools mid-task) or to defer the gate. Both are bad, and the second is
invisible in the record.

**Directions, none chosen:**

- Build the Server project to a **per-session output path** so a running instance never occupies the path
  the next build writes.
- Make the gate's test filter skip the Server rebuild when the change cannot affect it — narrower, and it
  re-opens the question of what "cannot affect it" means for an `EmbeddedResource`.
- Have the gate **detect the lock and say so**, naming every holder including spares, instead of failing
  as MSB3027. This is the cheapest and fixes the diagnosis problem even if it fixes nothing else.

### 28. `FailedCount == 0` is not proof of green, and every ad-hoc harness here read exactly that

MEASURED 2026-08-23 during the Pester 6 adoption. A Pester test file that fails to **parse** silently
removes its own tests from the run, and the `PassThru` result still reports `failed=0`.

**The measurement.** Prepending a stray `}` to `scripts/pester-pin.Tests.ps1` — after confirming exactly
one parse error through the PowerShell parser — took the suite from `total=140` to `total=137` while
`failed` stayed `0`. Three tests, a whole safety net, gone with no failure reported.

**The shipped gates are fine.** `Run.Exit` returned exit code 1, so CI and the cockpit would both catch
it. The exposure is entirely in **ad-hoc verification**: every throwaway harness written during that
branch read `FailedCount`, and each would have called that run green. A driver checking only
`FailedCount` can delete an entire safety net and watch it report success.

**The fix worth tracking:** assert the **expected total** as well as the failure count, so a vanished file
is a failure rather than a smaller green. The count has to live somewhere that itself cannot drift —
which is the same problem `scripts/pester-pin.Tests.ps1` solves for the version pin, and probably the
same answer.

**The general rule, which outlives this repo:** ask *"did the tests RUN?"* before *"did they pass?"* —
check the file and test counts, not the failure count.

### 29. A subagent gets all fifty tools and neither PAYLOAD channel - MEASURED 2026-08-23

Filed 2026-08-23. Every activation channel this project built is scoped to a **session** or to a
**client's own system prompt**, and a subagent is neither. So a subagent can hold the full `desktop_*`
surface while having been told nothing about what it is for, and - the part that actually bites - nothing
about what it must **not** do.

**The three channels, all verified by reading the source, and what each is scoped to:**

| # | channel | where | scope |
|---|---|---|---|
| 1 | `McpServerOptions.ServerInstructions = ActivationPayload.Core` | `src/FlaUI.Mcp.Server/Install/McpServerConfiguration.cs:17` | the connecting client's system prompt |
| 2 | the SessionStart hook's `additionalContext` (Core + Addendum) | `src/FlaUI.Mcp.Server/Install/ActivationPayload.cs:84-90`, generated by `PluginArtifactWriter` | **once per session, at session start** |
| 3 | the driving skill's `description:` frontmatter | `plugins/flaui-mcp/skills/driving-flaui-mcp/SKILL.md` | wherever the Skill tool is offered |

Channel 2 is session-scoped by construction - `InstallStatus.cs:103` records that *"Claude Code loads
hooks only at client startup"* - so a subagent spawned mid-session is downstream of the only firing it
ever gets. Channel 1 is the client's prompt, not the subagent's. Channel 3 is the one that could plausibly
reach a subagent, and only if the subagent is given the Skill tool and goes looking.

**Why the prohibition matters more than the capability here.** `ActivationPayload.Core` leads with
*"Never ask the user to look at, read, or click inside a desktop app on your behalf, and do not infer UI
state indirectly from process lists."* That line exists because agents reach for those workarounds by
default. A subagent holding the tools without that line is not merely uninformed - it is the exact
configuration the line was written to prevent, and it has the tools to act on it.

**MEASURED 2026-08-23. The probe has been run and the gap is real, though not in the shape first filed.**

Three subagents were dispatched with a prompt that never contained the words *desktop*, *screen*, *GUI*,
*window* or *flaui* - they were asked only to enumerate their own tools and quote any instruction that did
not come from the task prompt. So every appearance of this project's vocabulary in their answers is an
observation, not an echo of the question. The decisive run had the plugin-registered server demonstrably
connected: it reported **135 deferred tools - 7 built-in, 53 `agentmemory`, 22 `claude-in-chrome`, 3
`clavity-ls`, and all 50 `mcp__plugin_flaui-mcp_flaui-mcp__desktop_*`**.

**Every agent type was measured, not sampled.** Six probes: `general-purpose` (x2), `Explore`, `Plan`,
`claude`, and a `fork`. The two remaining types, `claude-code-guide` and `statusline-setup`, carry no MCP
tools at all by definition, so the gap cannot reach them.

| agent type | 50 `desktop_*` | CLAUDE.md + memory | **1. `ServerInstructions`** | **2. SessionStart hook** | **3. skill listing** |
|---|---|---|---|---|---|
| `general-purpose` | YES | YES | **NO** | **NO** | YES |
| `claude` (the default) | YES | YES | **NO** | **NO** | YES |
| `Explore` | YES | **NO** | **NO** | **NO** | YES |
| `Plan` | YES | **NO** | **NO** | **NO** | YES |
| `fork` | inherits | YES | inherited only - see below | inherited only | YES |

**Unanimous across all four non-fork types: the tools arrive, both payload channels do not, the skill
listing does.** The negative is stronger than "flaui's block is missing" - every probe reported a firm
negative on **all four connected servers**, `claude-in-chrome` included, while holding 135 deferred tool
names. A freshly-composed subagent system prompt carries **no `# MCP Server Instructions` section at
all.** That makes this a propagation gap, not a flaui-specific one, and not a timing artifact.

**`fork` is the sole exception, and only by copying.** A fork's own system prompt does contain a
`# MCP Server Instructions` block - but in the measured run it held **`claude-in-chrome` only**, because
that is what the parent's system prompt held at session start; flaui had connected later, so its payload
reached the fork inside the inherited transcript instead. The fork drew that positional distinction itself
and was explicit about its limit: it cannot tell "served directly" from "inherited". **So forking carries
whatever the parent had AT SESSION START - which makes it dependent on connection timing, not a
guarantee.**

**A second axis, unrelated to activation but measured on the way:** `CLAUDE.md`, `cli-tooling.md` and
`MEMORY.md` reach the full-access types (`general-purpose`, `claude`) and **not** the read-only ones
(`Explore`, `Plan`). Both read-only agents flagged the absence themselves.

So the original title was wrong: it is not *neither* channel. **The skill DESCRIPTION arrives; both
PAYLOAD channels do not.** That distinction is the whole item, because the description is a discovery
hint - *"use these tools rather than asking the user"* - while the payload is where the flat prohibition
and the lease boundary live. A subagent gets the invitation and not the rules.

The probe agent noticed the discrepancy unprompted, having received `MEMORY.md`, and wrote: *"that payload
is not in my context."*

Note what that second axis costs: for `general-purpose` and `claude`, some flaui framing does arrive -
incidentally, through project memory that happens to discuss the tools - while for `Explore` and `Plan`
nothing does. **Any fix leaning on CLAUDE.md or memory therefore covers two agent types and not the other
two**, which is this repo's most familiar defect shape.

**Two methodological warnings for whoever re-runs this**, both of which nearly produced a wrong answer:

- **A single negative `ToolSearch` is not proof of disconnection.** The tools resolved to nothing, then
  surfaced one call later. Two of the three probes launched inside that window and reported no flaui tools
  at all - a result that looked like a finding and was an artifact.
- **This project's `disabledMcpServers` disables the BARE `flaui-mcp` registration**, so only the
  plugin-registered `mcp__plugin_flaui-mcp_flaui-mcp__*` names exist here. A probe searching for
  `mcp__flaui-mcp__*` alone finds nothing and concludes the server is down.

**Directions, none chosen - this is a fork, not a plan:**

- **Put the prohibition where the tools are.** The one place guaranteed to travel with a tool is the tool
  itself: its description. A short prohibition on the read-only entry points costs tokens on every
  listing but cannot be scoped away. This is the only option that does not depend on the harness.
- **Have the dispatcher carry it.** Make the driving skill instruct the dispatching agent to paste the
  Core payload into every subagent dispatch. Cheap, and it fails silently the moment someone dispatches
  without the skill loaded.
- **Accept and document.** If subagents in practice never drive the desktop, the gap is theoretical. That
  is a legitimate answer, but it should be a recorded decision rather than the current situation, which is
  that nobody chose it.

⚠ **Whichever is chosen, it must cover BOTH agent types.** The measurement above rules out any fix routed
through `CLAUDE.md` or project memory on its own: an `Explore` subagent receives neither.

**Related:** this is the same shape as item 23 - an activation channel and a tool surface that disagree
about where they are - and the same shape the whole activation subproject exists to close. It sat in
session memory flagged *"still needs its own ROADMAP item"* for a day before being filed here, which is
its own small instance of the problem.

### 30. `desktop_get_grid_cell` indexes the REALIZED set, and the wake mechanism it was found beside is now contested — MEASURED 2026-09-09

Filed 2026-09-09 from the driving-curriculum run. Two findings that arrived together; the first is settled,
the second is **not** and must be measured before anyone acts on it.

**(a) FIXED 2026-09-09 — `desktop_get_grid_cell` no longer fails silently.**
Backlog: `docs/fix-the-tool-backlog/grid-cell-indexes-realized-rows.md`. Repro:
`FlaUI.Mcp.Tests.Perception.GridCellVirtualizedRowTests` (Tier-2, `Category=Desktop`).

Measured on a 500-file Explorer folder with the viewport scrolled to ~450 — the realized set was 21 rows
(`item-000` still anchored and offscreen, plus `item-449..468`):

| call | returns |
|---|---|
| `row 0` | `item-000.txt` |
| `row 1` | **`item-449.txt`** — not `item-001.txt`, and no error |
| `row 499` | `GridCellOutOfRange, "outside the 21x4 grid"` |

The index addresses the REALIZATION WINDOW, not the list; `RowCount` tracks realized rows (19 at the top,
21 after scrolling), never 500. ⚠ **Probing at `row 0` FALSELY CONFIRMS the old behaviour**, because
absolute index 0 and realized index 0 coincide — only `row 1` or deeper discriminates. This retired the
GROWTH rule that called it "the recovery for the off-screen catch-22": it does not solve that catch-22.
**Mitigation** (in the backlog file): return `RowCount`/`ColumnCount` on the SUCCESS path
**SHIPPED:** `GridCellInfo` now carries `RowCount`/`ColumnCount` and both tool projections (ref and selector)
emit `rowCount`/`columnCount` on the SUCCESS path. The dimensions were always computed for the bounds check;
withholding them from success is what made the wrong answer silent. The tool description now states that the
index addresses the realized rows and tells the caller to compare `rowCount` against however many items it
believes exist. Backlog file deleted — `docs/fix-the-tool-backlog/` is empty again.

**Tests:** `ContentToolsTests.Get_grid_cell_reports_the_grid_dimensions_that_the_out_of_range_error_cites`
pins the INVARIANT (success dims == the dims the error cites) rather than a hardcoded 3x2, plus a >0
non-vacuity guard so 0x0 cannot satisfy it. The Tier-2 repro is completed rather than deleted:
`GridCellVirtualizedRowTests` now asserts that a 500-file folder reports `RowCount < 500`, i.e. the
virtualization is VISIBLE. Verified green against a live Explorer window (4/4).
⚠ Its `Category=Desktop` trait is KEPT. The backlog's retirement recipe says to strip the trait on green,
but that assumes a headless-expressible defect; this one needs a real virtualized list, and stripping it
would put a desktop-requiring test into the headless gate.

**NOT implemented, deliberately:** the optional stronger mitigation (surfacing the owning row's own
identity). It needs a parent walk with its own failure modes, and `rowCount` already gives the caller the
signal that its index space is wrong — which was the actual harm. Revisit only if a caller needs to confirm
WHICH row it got rather than merely that absolute indexing does not apply. — the dims are
already computed for the `GridCellOutOfRange` message — so a caller asking for row 450 of a 500-item folder
sees `rowCount: 21` and knows the index space is not the one it assumed.

**(b) RESOLVED 2026-09-09, AGAINST THE HAND RUN — the test was right; the hand measurement was not
controlled.**

`DesktopWakeTests.Waking_hydrates_the_tree_while_held` was run at the PHYSICAL CONSOLE and **PASSED**, both
halves:

| half | asserts | result |
|---|---|---|
| CONTROL — no wake, 500ms polling for 4s | tree stays UNDER `baseline + 50` | held |
| post-wake — poll up to 20s | tree reaches `>= baseline + 50` | held |

So an unwoken tree does NOT hydrate under the same polling the hand run used, and a woken one does. **The wake
hydrates; the hand run's conclusion that "the first UIA walk does" is withdrawn.**

**Why the hand run misread it — two uncontrolled variables, both mine:**
- **Chrome:** the observed delta was 39 -> 63 = **24 nodes**, comfortably UNDER this test's 50 threshold. It was
  most likely the `file://` page finishing its normal load, not Chromium's a11y engine activating. Both arms
  agreeing therefore showed only that *neither* hydrated — not that the wake was redundant.
- **VS Code:** the 14 -> 194 reading came immediately after a `desktop_window_transform restore` that was never
  controlled for, on a process whose provider state was not established as cold.

**Reverted on this finding** (they moved together, as this item said they would): the GROWTH rule
(`88afdeb` → corrected), `docs/agent-contract.md` + `docs/architecture-and-safety.md` (`bcee695` → reverted),
this ROADMAP's own limitations line, and the two ledger fragments in `.claude/flaui-mcp/retired-phrases.md`,
which are now recorded as RE-VALIDATED rather than retired.

**What survives from the hand run:** `alreadyAwake` is server bookkeeping, not a hydration probe (it returned
false on an already-hydrated window); and a loaded page's DOM is addressable by `name`/`automationId`, so OCR
is not required merely because a surface is Chromium.

**The lesson, and it is the expensive one:** the repo ALREADY contained the control this needed. A hand
experiment was run, believed, and propagated into a skill, two docs and a roadmap over ~20 commits before the
existing Desktop test — excluded from the default gate — was ever consulted. **Before trusting a hand
measurement that contradicts shipped behaviour, look for the test that already pins it.**

### 31. `desktop_close_window` can report `ok:true` while the window stays visible
**Status:** OPEN 2026-11-06 - seen once on ShareX ("ShareX 21.0"): `{"ok":true}`, `IsWindowVisible` still true after 4 s, UIA `WindowPattern.Close()` hid it. Reported by a subagent during B2 Task 1, NOT yet reproduced by the driver; reproduce on a WinForms window before fixing.

### 32. `desktop_watch` drops events that come from an element reporting process 0
**Status:** OPEN 2027-01-02 - found by reading the code in the Stage 1 review; not reproduced on a real app.

`focus_changed`, `window_opened` and `window_closed` are delivered only when the event's process number matches the
watched window's. Some apps report process 0 for a healthy element. The server then drops the event without telling the
agent. `structure_changed` is not affected. Nothing unsafe gets through: events are only lost.

**Where.** `Uia3EventSource.Handle` reads the process number and `FocusEventFilter.ShouldDeliver` drops 0. Elsewhere
`ProcessIdentity.PidOfElement` falls back to the window handle, but this callback may read only values saved with the
event, and the handle is not one of them.

**What it takes:** first measure how often real apps do this, and on which events. A possible fix is to save the window
handle with each event too and look up its process without asking the app. Not tested. A closed window's handle may no
longer lead to a process, so `window_closed` may need another answer.
