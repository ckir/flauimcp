# Linux support, step 1: the agent's own desktop - design

**Status:** approved by the owner 2026-12-31. **Date:** 2026-12-31. **Base:** `2f1cb44`.

"Owner" marks a decision the owner made. "Call" marks a choice made while writing this, open to correction.

## 1. Intent

The owner asked for Wayland support, then widened it to X11 and Wayland on as many desktops as can actually be
built. The work is split into steps, each usable by itself:

1. **The agent's own desktop** (this document)
2. Already-open apps on X11
3. Already-open apps on Sway
4. Already-open apps on KDE
5. Already-open apps on GNOME

Step 1 gives the agent a private Wayland desktop, shown as a window on the user's screen. The user says "open the
text editor and draft this"; the app opens inside that window and the agent clicks and types only there. The user's
mouse, focus and open windows are left alone.

It goes first because it can be built and tested on the owner's machine (Ubuntu 26.04, MATE on X11), does not
depend on which desktop the user runs, and much of it carries over to step 3.

## 2. Goals, non-goals, anti-goals

**Goals**

- An agent can start a Linux app in its own desktop, read it, act on it, and confirm the result.
- The tools keep the names, parameters and result shapes they have on Windows.
- The Windows server's safety rules hold, or the action is refused.
- The Windows server behaves exactly as before.

**Non-goals for step 1**

- Apps already open on the user's main desktop (steps 2 to 5).
- X11-only apps inside the agent's desktop, sound, OCR, system tray, event watching, terminal tabs.
- A Linux installer or distribution package.

**Anti-goals**

- Input reaching the user's main desktop.
- Presenting the separate desktop as a security sandbox. It is not one (section 6).
- A second copy of the safety rules that can drift from the Windows copy.

## 3. Approaches considered

**Where the agent works**

| Option | Trade-off |
|---|---|
| **Agent's own desktop first, open apps later** (Owner) | Works on any host desktop; cannot touch open apps until later steps |
| Open apps first, X11 then Wayland | Useful sooner for existing windows; every Wayland desktop needs separate work |
| Accessibility only, no mouse or keyboard | Simplest; cannot use apps that expose little to accessibility |

**How the code is organised**

| Option | Trade-off |
|---|---|
| **A. Separate Linux server in this repo, sharing the safety rules** (Owner approved the plan containing it) | Little Windows change; some duplicated logic early on |
| B. Split the Windows server into neutral and Windows parts first | Tidiest result; reworks up to about 94 Windows files before anything runs on Linux |
| C. Separate repo | No Windows risk; safety fixes can reach one copy and miss the other |

## 4. What the test showed

Throwaway tests ran on the owner's machine with Sway 1.11, hidden unless stated. None of the code is kept.

| Measured | Result |
|---|---|
| GTK 3 app: read controls, press a button through accessibility | works |
| Window's process id from Sway equals the one from accessibility | yes |
| Mouse clicks through a virtual pointer | 24 of 24 |
| `swaymsg seat - cursor press` with no pointer device | click never arrived |
| Typing with a brand-new virtual keyboard | first letter lost in 7 of 8 |
| Typing after a 300 ms wait, or with a keyboard already attached | 8 of 8 each |
| Screenshot with `grim` | works |
| GTK password field through accessibility | returned bullets |
| Chrome page content, default start | not visible to the agent |
| Chrome page content with `--force-renderer-accessibility` | visible |
| Second Chrome on a profile already in use | no window appeared in the new desktop |
| Main desktop's windows and focus after a hidden run | unchanged |
| Visible window on MATE: read, press, 24 clicks | works |
| Main desktop's focus with the visible window | taken once, when the window opened; after focus was given back, a new app, clicks and typing did not take it |
| NotepadNext (Qt 6): open a file, type, Ctrl+S | text saved to disk; menus and buttons readable |
| NotepadNext's typed text through accessibility | not readable; visible in a screenshot |
| NotepadNext: open the File menu and click Save by position | file saved; the menu is readable but is not in Sway's window list |
| Same menu item closed, open, then dismissed | accessibility reports it as showing only while open |
| Closing the visible outer window | the app kept running and stayed readable; a new outer window showed it again |
| Firefox (snap), own profile | window opens; page content not readable, even with accessibility switched on for the session |
| Chrome with accessibility switched on for the session, but no Chrome option | page content not readable |
| VS Code (Electron), own profile | window opens; still loading when checked, so inconclusive |
| Chrome inside a bubblewrap wrapper | refuses to start |
| Building the Windows projects on Linux (`-p:EnableWindowsTargeting=true`) | succeeds, no errors |

**Not tested:** Flatpak apps, other snaps, display scaling, apps that draw their own title bars, the visible window on
a Wayland host, text in other alphabets, and any of this from .NET. The plan must test .NET access, apps that draw
their own title bars, and other alphabets first, before work that depends on them.

## 5. How it behaves

**Starting.** The desktop starts the first time the agent launches an app. Listing windows before then returns an
empty list. There is at most one agent desktop per user.

**Visible or hidden.** Visible by default, as a window titled so the user can tell it belongs to the agent. With
`--hidden-desktop`, or when no main display is available, it runs hidden. (Call: the owner was told it "opens as a
window on your screen, so you can watch, or it can run hidden".) The user can click and type in the visible window;
the server does not try to stop them. Opening the window may take focus once, as any new window does; after that the
agent's actions must not take it.

If the user clicks inside the desktop while the agent is typing, the agent must not keep typing into the wrong window.
Long text is sent in pieces with the target checked before each one, and a stop reports how much was sent. Moving the
mouse over a window must not change which one is focused; Sway does that by default and it must be turned off.

**Layout.** One app window fills the desktop at a time, dialogs appear above it, and the desktop starts at the same size
visible or hidden, at a fixed scale of 1. If the user resizes the outer window, positions are read again before use.
Dragging from one app's window to another is refused in step 1, because both are never in view. (Call.)

**Launching an app.** The app runs as the user, with the user's files and settings (Owner: "All my files").

- Chrome and Chromium get their own profile, kept between runs. It starts signed out; anything the user or agent signs
  in to there stays signed in, protected less strongly than in the normal profile because there is no keyring. Their
  normal profile cannot be shared while in use. `flaui-mcp desktop reset-browser` deletes the agent's profile. (Call.)
- They start with `--force-renderer-accessibility`, the Wayland option, and a password store that does not wait for a
  keyring. All their usual command names are covered.
- Electron apps such as VS Code get the same options but keep the user's profile, so launching one that is already open
  on the main desktop fails with the error below. Settings that point apps at the main session are not passed on.
- Firefox is refused at launch in step 1, with an error suggesting Chrome, because its pages cannot be read and so
  cannot be redacted. Snap and Flatpak apps are not promised until tested.
- Accessibility is switched on for the session and for Qt apps, because some apps stay unreadable without it.
- Apps do not get the user's keyring, SSH or GPG agents, or sound, because those live in the main session. Apps that
  store logins there will ask again.
- If no window appears within the tool's existing `timeoutMs` (default 10 seconds, as on Windows), the launch fails. The
  error says the app may still be starting, may already be running on the main desktop (and may have opened its window
  there), may need X11, or may have exited. It never reports success without a window.
- The new window may belong to a different process from the one launched, as with Chrome and VS Code. Any new window of
  that app counts.
- Known password managers are refused at launch.

**Ending.** The desktop is not tied to the life of one server, because agent sessions restart often and must not take
unsaved work with them. (Call.)

- A small separate process looks after the desktop. It must survive the agent program killing the server and
  everything the server started, and it carries out the rules below even if the server never shuts down cleanly. How
  the owner's agent program ends its servers must be checked, not assumed.
- When the server stops, a visible desktop with windows still open stays open. The next server picks it up on its first
  desktop call, and the agent sees the same windows.
- A visible desktop with no windows ends when the server stops.
- A hidden desktop asks each app to close when the server stops, waits 10 seconds, then ends. Unsaved work in a hidden
  desktop can be lost; the documentation must say so.
- A server started with `--hidden-desktop` never takes over a visible desktop. It refuses and says one is open.
- If a second server starts while the first is still using the desktop, every tool that needs the desktop fails with an
  error saying another agent session has it. Only one server can hold it, even if two start at the same moment. A
  record left by a crashed desktop is detected and cleared, never trusted.
- Closing the outer window means the user is finished: the server is disconnected so the agent cannot answer dialogs,
  and every app is asked to close. If any app stays open, for example to ask about saving, the outer window comes back
  once so the user can answer. Closing it a second time ends the desktop and everything in it.
- `flaui-mcp desktop stop` does the same from a terminal, for visible and hidden desktops; `--force` ends it at once.
  `flaui-mcp desktop status` shows whether a desktop is running, visible or hidden, which server holds it, and its
  windows.
- When the desktop ends, everything started for it ends too, including background helpers and apps with no window, and
  its private folder is removed.
- Handle and reference names are never reused, including after a crash, so an old name is refused and never points at a
  different window.

**If the desktop crashes.** Every handle and element reference becomes invalid, tools return an error saying the
agent's desktop ended, and the next launch starts a new one.

## 6. Safety

**Rules carried over**

- **Lease.** Typing, clicking, dragging and pasting still need `flaui-mcp unlock --minutes N` from the human. (Call:
  the main desktop is protected by separation, but these actions can still change the user's real files.)
- **Rate limit, audit and `--read-only-mode`** apply as on Windows. Running as root is treated like running elevated.
- **Denied apps.** Known password managers cannot be read or operated. A window whose process cannot be identified
  is denied. The check uses the process name, the program file and the window's app name, and any match
  denies, because some apps run under a general name such as `electron` or start through a script.
- **Terminals** need the `shells` permission in the lease. The Windows list has no Linux terminals, so the Linux
  server needs its own. A terminal inside another app, such as VS Code, is not detected, as on Windows; the
  documentation must say so.
- **Password fields** are redacted by their accessibility role. In screenshots they are covered; if their position
  cannot be determined, the screenshot is refused.
- **Unmarked password fields.** GTK 4 reports password fields as ordinary text boxes (measured). So a text box whose
  whole content is masking dots counts as a password for as long as it exists, even if it is revealed later, and the
  agent cannot click or press the control that reveals it. One gap remains and must be documented: a password already
  showing the first time the agent looks cannot be recognised. (Owner, 2026-12-31.)
- **Screenshots** show whatever is on top, so the rules apply to every visible window in the picture, checked before
  and after it is taken. A denied window in view, or its title, means refusal. If the target is not in front the
  screenshot is refused and the agent is told to focus the window first; taking a screenshot never changes the desktop,
  so it stays safe in read-only mode. Apps whose contents cannot be read are listed in `unmaskedProcesses`, as on
  Windows.
- **Operator redaction rules** use the same file and match in the same way as on Windows. `automationId` matches the ID
  an app gives the element through accessibility. Many Linux apps give none, so for an app named in an ID rule, a
  window in which no element has an ID cannot be read or captured, and the error suggests a name rule. A window with
  some IDs is matched normally. `check-redaction-rules` warns that ID rules may not match on Linux, and that `global`
  ID rules protect only apps that supply IDs. (Call: hiding every element without an ID was considered and dropped,
  because it would blank most of Chrome.)

**Stricter than Windows.** On Windows, accessibility actions such as setting a value need no lease and are not
checked against the terminal list. On Linux they still need no lease, but they are refused on a terminal unless the
lease grants `shells`. (Call.)

**Checking the target.** Immediately before input is sent, the server asks Sway which window is focused, or which
window is under the point, and refuses if it is not the expected one. A drag checks both ends. Overlapping windows are
resolved in the order Sway draws them. A small gap remains between the check and the send. It is confined to the
agent's desktop.

Pop-up menus are missing from Sway's list, so a menu is treated as part of the window that opened it. Clicking a menu
item is allowed when that window is focused, the item belongs to the same process, and accessibility reports the item
as showing at that moment. A menu that hangs over a different app's window is refused.

**What the separation does and does not do**

- The agent's input devices exist only in its own desktop, so clicks and keys cannot land on the main one.
- Apps get a private message bus and a private runtime folder, and are not told about the main display or bus. This
  prevents accidental crossing only: a program that deliberately looks for either can still connect.
- Stronger blocking was tried and dropped. A bubblewrap wrapper stopped Chrome from starting, and the main X server
  stayed reachable anyway because it accepts any program run by the user. Only a separate network namespace blocked
  it, which would normally cut the apps off from the internet.
- As on Windows, `launch_app` can start any program with any arguments and needs no lease. With the user's files
  available, that means an agent can run commands or change files, including the lease file, without using the input
  tools. The lease limits typing and clicking; it does not contain a determined agent. `--read-only-mode` blocks
  launching.
- Because apps have the user's files, a wrong action can change or delete real files, and apps can read saved keys.

The documentation must state all of these points plainly.

## 7. Tools

**Included (31).** Same names and contracts as Windows:

- Windows: `list_windows`, `open_window`, `launch_app`, `focus_window`, `close_window`
- Reading: `snapshot`, `snapshot_diff`, `snapshot_stats`, `find`, `wait_for`, `wait_for_stable`,
  `get_focused_element`, `get_text`, `get_bounds`, `screenshot`
- Accessibility actions: `invoke`, `set_focus`, `set_value`, `toggle`, `expand`, `select`, `scroll_into_view`
- Input: `input_status`, `type`, `paste_text`, `key`, `click`, `click_at`, `drag`
- Clipboard: `clipboard_get`, `clipboard_set`, using the agent desktop's clipboard and never the user's

All carry the `desktop_` prefix.

**Left out (22).** `scroll`, `window_transform`, `set_caret`, `select_text_range`, `get_grid_cell`, `grid_select`,
`find_text`, `wait_for_text`, `wait_for_foreground`, `user_state`, the 2 terminal-tab tools, 3 tray tools, 3 wake
tools and 4 watch tools.

Some editors do not expose their text to accessibility (NotepadNext, for example). There the agent confirms its work
from a screenshot. Text search in screenshots needs OCR and waits for a later step.

Tools left out are not offered to the agent at all. (Call: a missing tool is clearer than one that always fails.)

Element types use the same names as on Windows (`Button`, `Edit`, `MenuItem`), translated from the Linux roles, so
selectors work the same way. A role with no match is reported as `Custom`.
`automationId` is the app's accessibility ID, or an empty string.

Where a Windows result has a field with no Linux equivalent, it takes the value the Windows contract already uses for
"absent", so no field changes type. Coordinates are pixels on the agent's desktop. The server's own instructions to the agent must say that it operates a separate Linux desktop
and cannot see the user's open windows.

## 8. Structure

- **`src/FlaUI.Mcp.Shared`** (`net10.0`): the lease format, rate limit, audit, input decision pipeline, app policy,
  redaction rules, error codes and log events. Moved from the Windows projects, not copied.
  A text search found no direct Windows calls in most of these files; the plan must confirm it by building. Moves
  must not change Windows behaviour or any namespace. Lists that differ by system (terminals, password managers) are
  supplied by each server; the rules that use them are shared. The code holding those lists cannot take them from
  outside today, so it needs a small change with tests proving Windows gets the same answers as before.
- The peer reviewer (agy) advised proving Linux in isolation and extracting shared code later. This design shares the safety rules from the start and nothing else, so there is never a second
  copy of them. (Call.)
- **`src/FlaUI.Mcp.Linux`** (`net10.0`, linux-x64): the Linux server, also producing a `flaui-mcp` command.
- The Windows projects reference the shared one and are otherwise unchanged.
- The tool response code stays in the Windows server, which finds its tools through that code's location. The Linux
  server has its own, and one shared set of expected examples tests both.
- Step 1 has no structured log file. The input audit still goes to stderr. Sharing the log means moving its masking
  rules too, which is a separate change. (Call.)

Inside the Linux server, four parts with separate jobs:

| Part | Job |
|---|---|
| Desktop session | Start, reconnect to, watch and stop Sway, its private bus and folder; launch apps |
| Window control | List, focus, close and hit-test windows through Sway |
| Accessibility | Read elements and perform actions over the accessibility bus (AT-SPI) |
| Input and capture | Keep one virtual pointer and one virtual keyboard attached while connected, and send nothing until apps have had time to notice them, including after a reconnect; take screenshots |

Steps 2 to 5 should be able to replace window control and input without touching accessibility or the tools. Do not
build anything for those steps now.

**Needs on the machine:** Sway, `grim`, `wl-clipboard` and the accessibility service. If one is missing,
the first launch fails and names the package to install.

**Click position:** the window's position from Sway, plus its content offset, plus the element's position within the
window. Ignoring the title bar offset sent test clicks to the wrong control. The same calculation places the covers
over password fields, so it must be proven for apps that draw their own title bars.

## 9. Testing

- Unit tests for the shared rules run on both Windows and Linux.
- A new Linux CI job runs the real server against a small test app in a hidden desktop: launch, read, press, type,
  click, screenshot, and each refusal in section 6. If the CI image cannot run it, it stays a required local check.
- Typing tests include accented letters and a non-Latin alphabet.
- Typing and clicking tests repeat at least 20 times, because the failures found in the test were intermittent.
- A test starts and stops the desktop repeatedly and confirms no processes or folders are left behind.
- Tests kill the server without warning, with the desktop visible and hidden, and check the rules in section 5.
- A test confirms the host's windows and focus are unchanged after a run.
- The existing Windows CI must pass. The Windows Desktop suite cannot run on the owner's Linux machine and must be
  run on Windows before merging, because the shared files move.

## 10. Done when

On the owner's machine, from a real agent session:

1. "Open NotepadNext, write a paragraph and save it in my Documents" works, with the desktop visible, while the
   user keeps typing in another window undisturbed.
2. The agent opens Chrome, reads a page and clicks a link.
3. Without a lease, typing is refused. A password manager is refused. A password field is hidden in both text and
   screenshots.
4. Windows CI and the Windows Desktop suite pass.
5. The documentation covers installing on Linux, the 31 tools, and the limits in section 6.

## 11. Left to the builder

- The .NET libraries for the accessibility bus and Wayland, or a small client written here.
- The test app, the test layout, and the exact window title.
- Sway's configuration, provided windows cannot run Sway's own shortcuts or commands by accident.
- The Linux terminal list and Linux names for password managers, erring towards refusing.
- How the lease identifies the user on Linux, provided an unknown user is refused as on Windows and only that user can
  read or write the lease and the desktop's control files.
- How long the server waits for an app that has stopped answering, provided one stuck app cannot freeze the others.

## 12. Stand-downs

- `REJECTED`: "process names are cut to 15 characters, so password managers slip past the list." Measured: .NET
  returned `bitwarden-desktop` in full where `/proc/<pid>/comm` showed `bitwarden-deskt`.
- `REJECTED`: "dismissed menus cannot be detected." Measured: accessibility stops reporting the item as showing.
- `REJECTED`: "closing the outer window kills the apps." Measured: the app survived (section 4).
- `DISCARDED-BELOW-FLOOR`: "reconnecting resets the rate limit." The limit is kept in memory
  (`src/FlaUI.Mcp.Core/Interaction/ActionBudget.cs`), so restarting the server resets it on Windows too, and input
  still needs a valid lease.
