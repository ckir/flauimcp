# AGY-CAPSTONE ledger

One row per capstone run, recorded before the plan or implementation is declared complete. Evidence must
be independently checkable — the fold commits, or the review transcript. `none` is not a permitted value:
a clean first round still produces a transcript.

| date | range | rounds | verdict | evidence |
|---|---|---|---|---|
| 2026-08-23 | `92e6f35..6e3f95e` (`release.ps1` `-NoPush`) | 6 | GREEN — human-adjudicated | fold commits `cca1cc5`, `a336086`, `638723e`, `2f0890a`, `a3c4dbf`, `6e3f95e`; seam briefs (one per round) at `.clavity/seams/release-nopush-capstone.md`; measurement probes at `.clavity/scratch/release-nopush/` |
| 2026-08-23 | `125473c..0970c90` (`release.ps1` changelog-prompt budget) | 5 | GREEN — human-adjudicated | fold commits `9cddaaa`, `dd5e99c`, `e278a07`, `6f393fa`, `0970c90`; seam briefs (one per round) at `.clavity/seams/release-prompt-budget-capstone.md`; measurement probes at `.clavity/scratch/release-nopush/` |
| 2026-08-23 | `aa62813..0f93bf9` (adopt Pester 6.1.0) | 4 | WAIVED — round-cap, operator adjudicated “merge” | fold commits `a9b745a`, `aebf5a8`, `4a979d7`, `0f93bf9`; seam briefs at `.clavity/seams/pester6-capstone*.md` (rounds 2-4 run via `qwen -p`); mutation probes at `.clavity/scratch/pester6/` |

## 2026-08-23 — `-NoPush` on the release orchestrator

**16 findings folded, 1 rejected by measurement, 7 mutations that survived the suite and now do not.**
Suite 101 → 108 tests. Every finding verified by measurement before folding; every gate proved with a
logic mutant, red at its own assertion.

The method that produced the best findings, and the reason this ran to six rounds:

> **Ask the peer for a mutation the suite SURVIVES, not for an opinion about coverage.** A seat given
> *"state an exact edit that changes real behaviour and that all N tests survive; I will apply it"*
> returned a confirmed survivor in **all three rounds it was seated**. The peer generates coverage
> hypotheses well and judges coverage facts badly, because it cannot run the suite — so ask for the
> falsifiable artefact and run it yourself.

The three worst, each measured rather than reasoned:

- **R4 — polarity.** `if ($NoPush)` → `if (-not $NoPush)` survived all 104 tests, on *both* guards. That
  inverts the safety switch: `-NoPush` would publish and an ordinary run would not. Every assertion
  checked that the condition *mentions* `$NoPush`, and `-not $NoPush` contains `$NoPush`.
- **R6 — termination.** `exit 0` → `return` survived all 106 tests. `return` only leaves the function, so
  control falls back into the script body and cuts a **new release on top of the half-finished one**.
- **R1 — the adjacent path.** `-NoPush` governed only one of the script's two push sites; the other still
  offered `[P]ush the existing commit+tag now` on a run invoked with `-NoPush`.

Recurring lessons worth carrying to the next capstone:

- **A green verdict is not the whole report.** Round 3's seats all returned "clean, stop" while the real
  defect sat in the BELOW-FLOOR list. Read the lens answers and the below-floor list first.
- **A fold spawns the next defect.** Rounds 2-6 each found something created by the previous round's fix.
  Round 6's was caught by the driver's own gates rather than the peer.
- **When a gate fires on a benign change, fix what the gate MEANS.** Round 6's `-WhatIf` fix added a
  second `if ($NoPush)`; the gates were right to fire and wrong in what they said, and were re-aimed at
  "an `if ($NoPush)` that GOVERNS A PUSH" rather than loosened.
- **The peer's line numbers were wrong in every round that produced one**, while the content was right.
  Keep the direction, re-derive the specifics.

## 2026-08-23 — the changelog-prompt budget (`release.ps1`)

**15 findings folded, 2 refuted by measurement, 5 mutations that survived the suite and now do not.**
Suite 108 → 133 tests. Ran because cutting v1.0.0 was impossible: `claude -p` refused the draft at
~236,523 tokens against a 200,000 limit. Same range now measures ~17,730 and the drafter returns a body
that the extractor accepts.

**The defect class that dominated, and how it finally closed.** Four of the five rounds found the same
shape — *a guard applied to one member of a category, with the category never enumerated*:

- the stat was bounded; the commit list and style exemplar were not (round 3);
- the three budgets this branch added were validated; the two original thresholds were not (round 4);
- the diff and commit list were named as untrusted; the exemplar, equally repo-derived, was not (round 4);
- the surrogate-safe cut existed twice and only one copy was asserted (round 5).

Rounds 3 and 4 fixed instances. Round 5 fixed it structurally by extracting one `Limit-TextToBudget` and
gating that the implementation stays unique — **there is no longer a set to enumerate.** Deriving each
round's seats from the previous round's defect class, rather than rotating generic personas, is what found
it three times running.

**Two lessons about the reviewer's own tests, both earned the hard way:**

- **Five gates were vacuous, every one caught by a mutant rather than by reading:** `Should -Throw` alone
  where the buggy path also throws · `Find` where `FindAll` was needed to count · block text whose
  COMMENTS named the token it forbade · a fixed 400-character window that matched a heading outside its
  subject · an attribute's PRESENCE instead of the range it enforces.
- **A mutant that fails to apply reports "survived" having changed nothing.** It happened twice — a stale
  anchor, then a `\r\n` literal that had `\n → \r\n` applied to it. The runner now verifies the apply
  succeeded before believing a survivor.

**What the review uncovered that was bigger than the branch:** the drafter is an **agent with filesystem
access**, not a text completion (`claude -p --safe-mode` read `ROADMAP.md` on request; a prompt of 4,000
synthetic commit subjects produced a changelog describing the real work). Filed as **ROADMAP 26** — a fork
for the operator, not a fix. It also invalidated a qwen-versus-claude comparison run earlier the same day.
| 2026-08-23 | `4c69d52..a3fd8e4` (tool descriptions state their lease posture) | 2 | ROUND 1 GREEN after one fold; **round 2 peer half SKIPPED-UNREACHABLE (quota)** — merged on operator adjudication | fold commit `a3fd8e4`; briefs at `.clavity/seams/lease-posture-capstone.md` and `-r2.md`; mutation probes at `.clavity/scratch/lease-posture/`; skip logged in `.clavity/agy-marks/skipped.log` |

## 2026-08-23 — adopting Pester 6.1.0 (WAIVED, not GREEN)

**Do not cite this row as capstone-green.** Four rounds ran; every one found a real defect and every
finding was folded, but the operator adjudicated **merge** rather than a fifth round. Round 4's fix,
`0f93bf9`, was therefore **never seen by a peer** — it is verified by driver measurement only (both scans
share the stripper, the false positives are gone, all three real defects are still caught, `total=140`
checked deliberately rather than inferred).

**All four findings were one defect class: the safety net's model of what the text SAYS never matched what
the text IS**, differently each round.

| round | what the scan could not see |
|---|---|
| 1 | anything after a **quoted argument** — the arg scraper stopped at the first quote |
| 2 | any version reference that was not `-RequiredVersion` — 4 **bare** mentions were invisible |
| 3 | **comments**, in the version scan — read as pins, so ordinary prose failed the gate |
| 4 | **comments, in the SWITCH scan** — the sibling scan, eight lines away, still read raw text |

**Round 4 is the sharpest lesson, and it is sharper than it first looked: fixing one scan and not its
sibling IN THE SAME FILE is how the class survives a fix — and round 4's own fix did exactly that,
in the opposite direction.**

⚠⚠ **CORRECTION, 2026-08-23, after this row was first written.** The sentence that stood here said
*"both now read through one shared stripper."* **That was FALSE.** Round 3 (`4a979d7`) added
comment-stripping to the VERSION scan; round 4 (`0f93bf9`) added it to the SWITCH scan and, in the same
edit, **took it back off the version scan** — leaving a correct stripper that the version scan no longer
called. The suite stayed green through all of it, because none of the three scanned files happened to
name another version in a comment.

It was caught by a mutant, not by reading: adding a fourth scanned file (`justfile`) and planting a
version in a COMMENT turned the gate red when it should have stayed green. Fixed by extracting one
`Get-PesterVersionsNamed` that both the live scan and its own unit tests call, plus a **wiring contract**
— every raw read of a live file must pass through something that strips comments — which is the only
guard that would have caught this. Proven by a mutant that reproduces the regression exactly.

**The lesson to carry: a fold that MOVES a fix is indistinguishable from one that ADDS it, if the only
evidence is a green suite.**

**What the adoption itself turned up, and what a naive pin bump would have shipped:** Pester 6 **removed
`-EnableExit`**. Both cockpit gates used it, and it was **measured** to make a *passing* suite exit 1 —
red on green. The gates now set `Run.Exit` on a configuration object rather than `-CI`, which would also
have written `testResults.xml` into the tree. The suite itself needed no changes.

**A failure mode worth remembering past this branch:** comment-based help containing the block-comment
closing delimiter made `pester-pin.Tests.ps1` un-parseable. Three tests vanished and the run reported
**“137 passed, 0 failed”**. Measured afterwards: the **gate is fine** — `Run.Exit` still returns 1 — but
**`FailedCount` is what lies**. Check the file and test counts, not just the failure count.

**Rounds 2-4 were run through `qwen -p`, not the usual peer**, and it found real defects the usual peer
missed. Its verdicts still require measurement before folding — see the reviewer evaluation: recall 2/2 on
a planted defect, precision 0/2 on the clean one.

## 2026-08-23 — tool descriptions must state their own lease posture

**Not a full green: round 1 was clean after one fold, round 2's peer half never ran** — agy's quota was
exhausted, which is logged as `SKIPPED-UNREACHABLE` with **no completion marker**, so the gate re-arms.
The operator adjudicated merge on round 1 plus the second reviewer's round 2. Do not cite this as
capstone-green.

**The one real finding was one I could not have found by reading my own work.** The invariant I added
required a description to *contain the word* "lease". `desktop_click` satisfied it while ending with a
dangling **"Same lease/deny-list/session gates."** — same as what? — and `desktop_key` delegated its
posture to `desktop_type`. Both passed the gate and told a caller nothing. **A gate that accepts a
MENTION does not enforce KNOWLEDGE.** It matters more than it looks because tool schemas are DEFERRED: a
subagent routinely loads one tool without its neighbours, so a cross-reference to another tool's
description is not an answer. Folded by making both explicit and by tightening the gate to match one of
two canonical postures, proven with a mutant that restores agy's exact wording.

**The other finding was refuted, and the refutation is worth keeping.** agy read `desktop_set_caret`'s
*"needs NO input lease"* as a lie, because `CheckTarget` consults the lease for the `shells` capability on
interlocked sinks. But that description already names the carve-out verbatim — *"interlocked shells need
the 'shells' lease cap"* — and `CheckTarget` consults no lease at all for a non-interlocked target. **agy
quoted the clause that resolved the contradiction it was alleging.**

**My own scoping was the weakest instrument in the exercise.** A regex sweep over source found 9 tools
lacking a posture; the reflected test then found **8 more** that my sweep had structurally excluded,
because it only flagged tools missing BOTH clauses and every tool that named `--read-only-mode` while
omitting its lease posture was invisible to it. **A regex over source is not an oracle.** Final split,
measured: 17 no-lease / 6 lease-requiring, all 23 traced to their code path.

**Proven on the wire, not only by unit test.** With the server restarted, `ToolSearch` on
`desktop_toggle`, `desktop_click` and `desktop_close_window` returned descriptions carrying the new
posture verbatim — loading a tool BY NAME now carries its rules with it, with no server instructions
involved, which is exactly the subagent path this work exists to serve.

**Second-reviewer note (3rd consecutive datapoint).** The second reviewer returned "nothing above the
floor" both rounds. In round 1 its lens answer contained agy's real finding — *"a description could game
the gate by including the word 'lease' with the wrong meaning"* — and dismissed it as out of scope. In
round 2 it reached the correct conclusion through a wrong premise, reporting the split as 15/8 and placing
`desktop_set_caret` and `desktop_select_text_range` in the "requires a lease" bucket when both claim the
opposite. **Read its reasoning; never its verdict.**

## 2026-11-06 — B2 system tray (`desktop_open_tray` / `desktop_list_tray_icons` / `desktop_tray_action`)

| date | range | rounds | verdict | evidence |
|---|---|---|---|---|
| 2026-11-06 | `6995a09..de10217` (B2 system tray, `src` + `test`) | 3 | GREEN — human-adjudicated (`de10217` reviewed) | round 1 `FINDINGS-4`, folded in `1f6d24d` (Escape gated on the owning process and never sent after a selection; `OverflowRestore.Report` measures the real end state; merged `dismissed` flag; two vacuous test assertions); round 2 `ALIGNED` with an empty json but three real points in the throwaway prose, two folded in `de10217` (bounded `MN_GETHMENU` send; `overflowLeftOpen` only when true, spec line 63 and contract), one REJECTED by measurement; round 3 `ALIGNED`, empty json, Fold Auditor and a 12-step furthest-point walk reached the end; seam briefs `.clavity/seams/b2-tray-capstone-r1.md`, `-r2.md`, `-r3.md` |
| 2026-11-06 | `de10217..724049c` (B2 delta after the test-audit fold: `RefuseIfDenied` extract + `TrayManagerGuardTests`) | 1 | GREEN — human-adjudicated (`724049c` reviewed) | round 4 `ALIGNED`, empty json; Fold Auditor confirmed the extract is behaviour-preserving and the call at `TrayManager.cs:299` precedes every menu-text read; seam brief `.clavity/seams/b2-tray-capstone-r4.md` |
| 2026-11-07 | `4a87cee..8430842` (PSSA Warning gate: scripts, settings, gate tests, CI pin, justfile, docs; plan/spec docs excluded) | 1 | GREEN — human-adjudicated (`8430842` reviewed) | round 1 `ALIGNED`, empty json, agy cascade `bc50a396`, seam brief `.clavity/seams/pssa-gate-capstone-r1.md`; driver evidence: `scripts/` 210 passed / 0 failed on Pester 6.1.0, 10 logic mutants red as planned (plan Task 6 Step 4), code-quality review approved (comment fold `8430842`). Discarded below floor by the peer: redundant `\\`-to-`/` normalization of `git ls-files` output; `-ErrorAction SilentlyContinue` on the pinned import (null is handled by `Test-AnalyzerReady`). Unmeasured: the analyzer on the `windows-latest` image (first CI run). |
| 2026-11-07 | `c999303..4186322` (structured server log: Core vocabulary + events, Server logging stack, tool-parameter classification, Program wiring, tests, docs; spec/plan docs excluded) | 1 | GREEN — human-adjudicated (`4186322` reviewed) | round 1 `ALIGNED`, empty json, agy cascade `bc50a396`, seam brief `.clavity/seams/logging-capstone-r1.md`; driver evidence: headless 1230 passed / 0 failed, Desktop `ServerLogProcessTests`+`StdioProtocolCleanlinessTests` 3/3, Release build 0 warnings, NoContentOnDisk mutants (classifier default, maskMsgForContent) 4/4 red; driver probes: field serialization total (`JsonlRecordSerializer.ToNode` default ToString), `action.blocked` masked by `fgProcess` (null fails closed), filter runs `next()` once on every path, no server error message quotes a content value. Folded during execution, not review: provider never disposed at shutdown (`78e461f`). Discarded below floor: `InputGuard.EmitDecision` evaluates `budgetLeft` outside `Emit`'s guard, but `ActionBudget.Remaining` (`ActionBudget.cs:72-80`) cannot throw. Peer reply echoed the brief tail without backticks (driver flagged ECHO MISSING; content complete). |

**Dispositions.** FOLDED: the four round-1 findings; round-2 `HmenuOf` hang under the tray lock and the `overflowLeftOpen` contradiction (the driver's first rejection cited spec line 63 and had not read line 76; the peer was right). REJECTED by measurement: "deleting the visible-icon loop in `TrayIconReader.ReadTaskbar` leaves the suite green" — with a valid lease that mutation turns `TrayRightClickTests.Right_click_on_a_VISIBLE_icon_lists_the_menu` red (Failed 1, Passed 18, Skipped 1); it survives only with no lease. DISCARDED-BELOW-FLOOR: HWND recycling retaining a tracked menu HWND (re-validated through `IsWindowVisible`, bounded by `timeoutMs` under the tray lock); Explorer crash mid-operation (external fault; the target is re-found by runtime id in `RefreshTargetAsync` and the call fails with a `ToolException`, never a stale click).

**Anti-sweep (top below-floor items).** (1) Explorer restart between `ReadAllAsync` and cleanup leaves `read.TrayPid` stale. (2) Virtual-desktop switching may affect `GetForegroundRoot`; named by the peer as its least-examined area, not a finding.

**Found by the Desktop tests, not by review.** Three defects that no pre-execution review could see, all fixed with measurement: the overflow window persists HIDDEN on Windows 11 (`3825847`); overflow icons animate for ~500 ms so a right-click landed on a neighbouring app's icon (`31f8b25`); the chevron toggle can re-open an overflow that auto-closed (`197e207`); plus a leftover-open overflow cascading into later tests (`598899b`).

**Known, documented, not fixed.** Classic Win32 menu text bypasses the redaction rules (deny-list still applies); the Win32 classic-menu path is not uniquely pinned (mutation `hasHmenu=false` survives because UIA also reads the classic menu); mixed-DPI multi-monitor and non-bottom taskbars were not measured.

## 2027-01-01 — Linux support, Stage 1 (shared safety rules)

| date | range | rounds | verdict | evidence |
|---|---|---|---|---|
| 2027-01-01 | `2f1cb44..c3eef00` (safety rules moved to `src/FlaUI.Mcp.Shared`, one app policy, strict redaction rules file, shared tests on Ubuntu and Windows; spec/plan docs and `ROADMAP.md` excluded) | 6 | GREEN — human-adjudicated (`c3eef00` reviewed) | round 6 `ALIGNED`, empty json, agy cascade `91569f40`; commits since round 1 `3def1df`, `c5a0c58`, `c1d9d9c`, `aee8d23`, `fa706b3`, `f94ea6d`, `738add0`, `c5b5bd6`, `71dc0ef`, `8ce61f5`, `c3eef00`; seam briefs `.clavity/seams/stage1-shared-rules-capstone-r1.md` to `-r6.md`; driver evidence: CI run 53057375027 green on all five jobs at `c3eef00`, shared tests 248/248 on Linux, every behaviour fix pinned by a test that fails when the fix is removed, except those listed as unpinned below |
| 2027-01-02 | `2f1cb44..8569eaf` (same work after the test audit: input checks and startup code moved to where tests reach them, process 0 counted as unidentified everywhere, window handles; spec/plan docs and `ROADMAP.md` excluded) | 11 (rounds 7 to 11 new) | GREEN — human-adjudicated (`8569eaf` reviewed) | round 11 `ALIGNED`, empty json, agy cascade `91569f40`; commits since round 6 `5a2fe8a`, `ed0d8d7`, `8ea0587`, `45d5c31`, `a5673f1`, `c17053d`, `761002e`, `c1197b7`, `8569eaf`; seam briefs `.clavity/seams/stage1-shared-rules-capstone-r7.md` to `-r11.md`; driver evidence: CI green on all five jobs at `8569eaf`, shared tests 320/320 on Linux |

**Dispositions.** FOLDED: every confirmed defect of rounds 1 to 5, old Windows faults included, each of those with the owner's approval. REJECTED by measurement: round 2 MG-2 (equivalent mutant, a blank name is still denied on the next line) and FA-1 (a global rule with an empty `processName` loads and matches as global). Parallel input calls became ROADMAP B10, by owner ruling.

**Anti-sweep (top below-floor items).** (1) A rules file with `"version": 1` then `"version": 2` is reported as unsupported version 2; it is still refused and the message names the setting. (2) "Retry in ~0s" when a new unlock lands while a refusal is being written; the budget really is free by then.

**Shared context, recorded.** The rules file loader and the drag limit were reviewed in the same agy conversation that advised on their design. The owner was told before approving.

**Not proven here.** The Windows Desktop tests, the overlay, real input and the installer were not run on Windows for this range; they must be before a merge. Unpinned at this point, handed to the test audit: the preflight call in `InputTools.PreviewSyntheticAsync`, the error paths of `FileLeaseProvider.Read`, and the fail-closed catch in `RedactionRule.IsMatch`.

**Rounds 7 to 11, dispositions.** FOLDED: round 7 TS-1 to TS-3; round 8 CCT-1, CCT-2, SH-1, RH-1, TS-1, PP-1; round 9 FA-1 (watch subscription) and FA-2; round 10 HLA-1, HLA-2 and PP-1. Two of the round 8 findings were mistakes in the previous fix (`a5673f1`). The event-callback half of FA-1 is ROADMAP item 32. Older Windows faults were fixed with the owner's approval, and the owner confirmed that `desktop_key` without a target refuses when the focused element's process is unknown.

**Rounds 7 to 11, anti-sweep.** (1) `ResolveWindow` returns a cached handle without the owner check (`WindowManager.cs:192`); actions still check it. (2) `TryWatchProcessExit` attaches its handler after enabling events (`WindowManager.cs:414-417`), so an exit in between is missed; `PruneClosedWindows` reclaims the handle.

**Rounds 7 to 11, shared context.** agy advised on the restructuring and on several fixes in the same conversation that reviewed them; the owner was told before approving. Still not run on Windows for this range: Desktop tests, overlay, real input, installer, and the focused-window fix in an app such as Calculator.
