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
- Update the two tests that scan source folders, `RefusalSurfaceSweepTests` and `RedactionSurfaceInventoryTests`, so they still cover the moved files.
- Done when: everything builds on Linux with `-p:EnableWindowsTargeting=true`, shared tests pass on Linux, and Windows CI passes.

## Stage 2: the desktop itself
- Create `src/FlaUI.Mcp.Linux`: start Sway visible or hidden, with a private bus and folder, looked after by a separate process.
- Reconnecting, one server at a time, closing the outer window, and `desktop status`, `stop` and `reset-browser`.
- Done when: tests kill the server without warning, nothing is left running afterwards, and your focus and windows are untouched.

## Stage 3: launch and read
- App launching with the Chrome and Electron options; Firefox and password managers refused.
- The window and reading tools, except screenshots, with password and operator redaction.
- Done when: Chrome and NotepadNext can be read, and redaction tests pass for each reading tool.

## Stage 4: act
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
- Open: who runs the Windows desktop tests, and when. Needed before merging.
