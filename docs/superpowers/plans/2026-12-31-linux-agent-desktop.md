# Build plan: the agent's own Linux desktop (step 1)

**Goal:** an agent can open, read and operate Linux apps in its own Sway desktop, with the Windows safety rules kept.
**Design:** `docs/superpowers/specs/2026-12-31-linux-agent-desktop-design.md` (approved 2026-12-31)
**Branch:** `feat/linux-agent-desktop`. Every stage ends with passing tests and a commit.

Stages 0 and 1 can start now. Each later stage gets exact files, names and tests just before it starts, because it builds on code that doesn't exist yet.

## Stage 0: prove the risky parts from .NET (throwaway)
- Read an app, press a button, click a menu item and type, all from .NET.
- Type accented and Greek text, 20 runs each with no lost letters.
- Click correctly in an app that draws its own title bar.
- Check that the desktop survives when Claude Code ends its server.
- **Stop point:** if any of these fails, I bring you the result and a design change before building further.

## Stage 1: share the safety rules
- Create `src/FlaUI.Mcp.Shared` (`net10.0`). Move the lease, rate limit, audit, input checks, app policy, redaction rules, error codes and log events out of `FlaUI.Mcp.Core`, keeping their namespaces.
- First write tests that record today's Windows answers for `ActionPolicy` and `PerceptionPolicy`. Then let each server supply its own app lists.
- Detailed tasks: `2026-12-31-linux-stage1-shared-rules.md`. The tests that scan source folders need no change (rehearsed 2026-12-31).
- Done when: everything builds on Linux with `-p:EnableWindowsTargeting=true`, shared tests pass on Linux, and Windows CI passes.

## Stage 2: the desktop itself
- Create `src/FlaUI.Mcp.Linux`: start Sway visible or hidden, with a private bus and folder, looked after by a separate process.
- Reconnecting, one server at a time, closing the outer window, and `desktop status`, `stop` and `reset-browser`.
- Done when: tests kill the server without warning, nothing is left running afterwards, and your focus and windows are untouched.

## Stage 3: launch and read
- App launching with the Chrome and Electron options; Firefox and password managers refused.
- The window and reading tools, except screenshots, with password and operator redaction.
- First measure real apps: process name, program file, command line and app name, and how often each is missing. Then add program file and app name to the shared rules, and decide list layout and the answer for a missing value.
- The redaction rules file refuses a process name ending in `.exe`, or containing `/`, `\`, `*` or `?`. Check what Windows apps running under Wine report on Linux: if real names look like that, the refusal must be Windows-only.
- `SensitivityClassifier.Classify` alone lets an unidentified process through; the Windows readers add a second check (`CannotEvaluateFor`) and one for unreadable names. Linux reading must go through one place that always does all three.
- Done when: Chrome and NotepadNext can be read, redaction tests pass for each reading tool, and the shared rules check all three values with a test for each. The app name must never go in the window class field, which skips the password manager list.

## Stage 4: act
- Do first: ROADMAP B10, one input action at a time, for Windows and Linux.
- The shared code uses window number 0 for "no window". Sway windows need a real, unique number: if two windows both report 0, the check just before sending input sees no change.
- Found by agy's Stage 1 review, for the shared lease code on Linux: write the lease to a temporary file and rename it, because a read during a write sees an empty file (it then refuses input); create its folder and file for the user only; and translate the parsed keys, which are Windows key codes.
- Also from that review: decide where the lease file lives (the current folder survives a reboot; a lease stays limited by its expiry time), and reword the refusal texts that name Windows things such as UAC.
- `unlock` and `lock` on Linux, accessibility actions, typing, clicking, dragging, clipboard and screenshots.
- Done when: every refusal in section 6 of the design has a test, and typing and clicking pass 20 repeats.

## Stage 5: finish
- Linux CI job, install and safety documentation, and Linux instructions for the agent.
- Run the five "Done when" checks in section 10 of the design from a real agent session.
- **Needs you:** the full Windows desktop tests on a Windows machine before merging.

## Who builds it
- **My suggestion:** I build, and the peer reviews each finished stage. Its reviews found real faults, but it also got facts wrong, which testing caught. Whoever builds, the other should review.
- **If you'd rather the peer builds:** try it on Stage 1, the most clearly defined stage, and I review and test its work.
- **How I'd work:** a fresh helper for each task and a separate check after each one, because mistakes in safety code are costly.

## Decisions
- Owner told Claude to start on 2026-12-31. Claude builds; the peer (agy) reviews each finished stage.
- App lists (2026-12-31, owner, after agy-first and negotiation): one policy object in the shared project, required by the input checks; Windows keeps its static classes as thin wrappers; shared tests get their own project; a missing or empty required list blocks everything. Program file and app name wait for Stage 3.
- Owner allowed pushing this branch so Windows CI runs. No pull request or merge.
- Open: who runs the Windows desktop tests, and when. Needed before merging.

## Stage 0 results (2026-12-31, throwaway .NET 10 code, hidden Sway 1.11)
- Accessibility from .NET works with `Tmds.DBus.Protocol` 0.95.2. Input works with a small Wayland client written for the test.
- Clicks: 20 of 20 in a GTK 3 app and in a GTK 4 app that draws its own title bar, filling the desktop and floating.
- Menu: opened, item clicked, file saved with exact Greek and accented text.
- Typing: Greek, Cyrillic, Japanese, emoji and symbols, 20 of 20 each. 2,290 Greek characters exact, in about 10 seconds.
- Keep one keyboard layout and add characters to it. Changing layout for each text made Ctrl+A fail 20 of 20 times in GTK 3.
- GTK 4 applies input late. Reading back after 80 ms gave 16 of 20; after 400 ms, 20 of 20. Read back with retries.
- GTK 4 merged 5 quick accessibility presses into 1 while reporting success for each. Wait for a press to take effect.
- Reading speed: NotepadNext, 575 elements, 2.6 s one at a time. Stage 3 needs to read in parallel.
- **Problem:** GTK 4 reports a password field as a plain `text box` with no other marker. It returns dots while hidden, but the real password after "Show Text" is clicked. Chrome and GTK 3 do report `password text`.
- Survival: a detached process outlived a kill of its server's whole process group. This Claude Code session runs its servers in its own group, with no separate cgroup. Not yet tested by having Claude Code end a real server; Stage 2 does that.
