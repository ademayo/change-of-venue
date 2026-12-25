# DeepSeek V4.1 Flash swarm: electric Rhythm/Lead selection and lead-guitar animation

## Mission

Add **Lead** as a performance mode of the existing **Electric** guitar in this Godot 4 C# project.

The result must have two clearly selectable electric-guitar modes:

- **Rhythm:** the current electric-guitar performance, unchanged in every respect.
- **Lead:** the same electric guitar, body style, tint, strap, character, and tempo system, but with a new procedural lead performance: purposeful picked notes, movement along the fretboard, independent fretting fingers, position changes, restrained vibrato/bends, and natural hand/arm posture.

Add a polished **RHYTHM / LEAD** selector anywhere the electric guitar can be configured, and carry that choice through preview, per-performer editing, lineup setup, and the final stage. Verify both the UI and the animation with actual rendered images and consecutive motion frames. A compiling build or numeric checks alone are not acceptance.

**Lead is not a new instrument model or a new instrument category.** It is a variation of Electric (`kind == 1`). Do not add or regenerate any instrument asset.

## Absolute scope boundary — lead only

**Do not modify rhythm electric, acoustic, bass, drums, singer, keys, DJ, microphones, venues, character appearance, clothing, audio, tempo detection, cameras, lighting, instrument geometry, materials, or accessories.**

In particular:

- Do not retune, “improve,” simplify, rename, reformat, or reuse the current rhythm strum in a way that changes its output.
- Do not touch the acoustic (`kind == 2`) or bass (`kind == 3`) branches of `PoseGuitar`, their timing, their hand poses, or their tests.
- Do not alter shared helper behavior for any existing caller. A shared helper may change only when the new behavior is unreachable except by Lead, or when a transform-for-transform regression proves every existing output identical.
- Do not fix unrelated pre-existing defects. Report them as `PRE_EXISTING` and leave them alone.
- Do not add dependencies, an IK/animation package, audio-note generation, new configuration systems, general-purpose abstractions, or a broad refactor.
- Do not move cameras, crop captures, lower thresholds, or hide geometry to make a defective pose look acceptable.

Allowed edits, only where needed:

- `scripts/InstrumentPerformance.cs`: Lead mode state, a Lead-only dispatch/branch, Lead-specific motion, and strictly Lead-gated setup. Keep the existing Rhythm call path and calculations unchanged.
- `scripts/CharacterCustomizer.cs`: electric-only Rhythm/Lead UI, selection state, preview updates, and edit/apply/cancel plumbing.
- `scripts/StageController.cs`: electric-only Rhythm/Lead UI, per-performer state, refresh, and stage/edit wiring.
- `scripts/StagePerformer.cs`: pass the selected electric performance mode into `InstrumentPerformance`; preserve all constructor defaults for existing callers.
- `tools/PoseCapture.cs`: Lead-only checks/captures and non-regression evidence. Do not change the meaning or thresholds of existing checks.
- `tools/PoseCapture.tscn`: only if an existing capture-rig limitation genuinely requires it.

No other source or asset file should change. Do not add a file when a small addition to an allowed file is sufficient.

## Protect existing work and shared agents

The current working tree, including uncommitted changes and deletions, is the source of truth. Never replace a file with `HEAD`. Existing deleted prompt files are unrelated; do not restore, delete, or edit them.

Every dispatch must include this instruction verbatim:

> You are a subagent sharing a worktree with sibling agents. You MUST NOT run `git stash`, `git reset`, `git checkout -- .`, `git restore`, or any other worktree-global destructive git command. These destroy sibling agents' in-flight work without error.

Also prohibited: `git clean`, committing, pushing, whole-file rewrites from generated output, and formatting sweeps. Start with `git status --short` and `git diff -- <allowed files>`. Before accepting any work, run `git status --short` and `git diff --name-only`; any out-of-scope edit is a failure requiring orchestrator review, not silent cleanup.

## Required behavior

### 1. Rhythm/Lead selection UI

- Use the existing pill-button components, theme, spacing, typography, toggle behavior, and responsive layout. Label the section **PLAYING STYLE** and the choices **RHYTHM** and **LEAD**.
- Show the selector **only when Electric is selected**:
  - in the character customizer;
  - in Performer lineup setup for the currently selected performer.
- Never show it for Acoustic, Bass, Drums, Singer, Keys, DJ, or Viewer mode.
- Default every existing/new electric performer to **Rhythm**, preserving current behavior.
- Make the active choice visually unambiguous in normal, hover, pressed, and keyboard-focus states. Text must remain legible with adequate contrast.
- The selector must fit without clipping, overlap, unexpected horizontal scrolling, or layout jumps that break surrounding controls in either UI.
- Rhythm/Lead is independent of guitar body style and instrument colour. Changing body style or colour must not silently change the mode or reload the wrong guitar.
- Keep mode state per lineup performer. Switching performer cards must show that performer's actual choice; two electric performers must be able to use different modes simultaneously.
- Preserve the choice through Edit Look → Apply and into the stage preview/final stage. Cancel must restore the prior mode along with the other prior edit state.
- Switching away from Electric must hide and disable the control. Returning to Electric must restore that performer's session selection, just as body style is retained.
- Clicking Rhythm after Lead must reproduce the current electric performance, with no leftover Lead pose or state. Rapid mode/instrument/performer switches must not leave stale visibility, bones, attachments, or UI selection.

### 2. Lead performance — musical, fluid, and anatomically plausible

Use the existing procedural skeleton, measured instrument contact geometry, pick, strap, `_poseTime`, and `TempoScale`. Create a Lead-specific path rather than adding conditionals throughout the existing Rhythm/Acoustic/Bass calculations.

Godot performer-space contract: **character left = +X**, **character right = −X**, **up = +Y**, **performer faces +Z**. For the existing right-handed guitar orientation, the character's left hand frets and the character's right hand holds the pick. Verify this against the loaded skeleton and GLB rather than guessing.

The Lead performance must read as lead guitar, not slower strumming and not random joint noise:

- **Right/picking hand:** retain a credible thumb/index pick pinch. Use compact alternate-picking strokes and small, intentional string crossings near the normal picking area. Most notes are individual picked notes or brief double-stops, not continuous full-width six-string strums. The pick should approach, contact/cross the intended string plane, and clear it naturally without buried picks, hovering far above the strings, or large rhythm-style sweeps.
- **Left/fretting hand:** use independent index/middle/ring/pinky articulation for plausible note patterns. Active fingertips meet the fretboard/string plane at credible fret positions; inactive fingers remain relaxed, separated, and clear. Keep the thumb behind the neck rather than wrapped arbitrarily through it.
- **Neck movement:** include controlled shifts between lower and higher fret positions, with smooth anticipation/arrival and no wrist teleportation. The hand must follow the actual angled neck and measured geometry of every electric body style; do not slide the forearm through the guitar body or headstock.
- **Lead vocabulary:** combine short picked runs, held notes, small pauses, subtle vibrato, and restrained bends or bend-like hand/finger motion. Vibrato should be localized and note-shaped, not a constant whole-arm shake. Bends must remain anatomically supported and must not require nonexistent mesh deformation.
- **Phrase structure:** use a deliberate, bounded phrase loop with variation in density and register. Do not drive every joint with unrelated high-frequency sine waves. Avoid frantic “noodling” that looks like twitching.
- **Arms and body:** maintain relaxed bent elbows, plausible wrist flexion, attached shoulders, stable strap contact, and a supported instrument. Subtle torso/head weight shift may follow the existing electric groove only in the Lead path. No elbow pops, wrist flips, rubber limbs, shoulder disconnections, finger interpenetration, hand-through-neck/body clipping, or feet/floor regressions.
- **Timing:** preserve normalized performance at different BPM values through the existing tempo scale. Note attacks, finger changes, picking, and held-note effects must feel causally related even though no audio generation is in scope.
- **Continuity:** no snaps at note boundaries, phrase boundaries, position shifts, or loop wrap. Switching modes must not produce a hybrid Rhythm/Lead skeleton or stale pick/strap state.

Reuse the current guitar and character assets exactly as they are.

## Swarm execution plan

Use **DeepSeek V4.1 Flash for every subagent**. The orchestrator integrates work, enforces scope, and owns the final evidence ledger. Give every agent the full mission, scope boundary, shared-worktree warning, coordinate contract, and exact deliverable; do not assume context is inherited.

### Wave 0 — baseline, before implementation

The orchestrator records the dirty-tree baseline in a fresh timestamped directory under `/tmp`, including:

- `git status --short`, allowed-file diffs, and hashes of the allowed source files;
- a successful baseline build if the current tree builds;
- existing electric, acoustic, bass, and other-instrument numeric results/captures needed for before/after comparison;
- fixed-time transform snapshots and fixed-camera captures for current Electric at every body style, plus the existing non-lead regression suite.

Do not use stale `/tmp/rev2` files as new evidence. Copy/rename baseline outputs before later runs can overwrite them. Never regenerate assets to create a baseline.

### Wave 1 — four read-only scouts in parallel

No scout edits files, regenerates assets, or accepts another scout's conclusions without evidence. Each returns ranked findings with exact `file:line` references and labels each item `CONFIRMED`, `UNVERIFIED`, or `PRE_EXISTING`.

1. **UI/state scout**
   - Trace both selector locations, `RefreshUi`, setup refresh, performer-card switching, Edit Look apply/cancel, constructor defaults, and `StagePerformer` creation.
   - List every caller that new mode plumbing must reach.
   - Identify the smallest per-performer state flow and where accidental cross-performer leakage could occur.

2. **Animation/isolation scout**
   - Trace `InstrumentPerformance.Update`, `PoseGuitar`, `SolveLeftGrip`, contact lookup, pick/strap logic, arm/finger helpers, and instrument changes.
   - List every caller of any shared helper likely to be touched.
   - Recommend the smallest Lead-only branch that leaves Rhythm, Acoustic, and Bass calculations byte-for-byte or behavior-for-behavior untouched.

3. **Lead-motion scout**
   - Inspect measured guitar contact geometry and existing capture tools.
   - Define a compact phrase timeline and concrete visual/numeric acceptance checks for picking, fretting, shifts, vibrato/bends, pauses, continuity, and loop wrap.
   - Flag impossible or merely decorative motion before implementation; do not prescribe random per-joint oscillation.

4. **Visual-QA scout**
   - Inventory the MCP automation server (`127.0.0.1:9090`) commands for `window`, `get_ui_elements`, `click`, `key_press`, and `screenshot`.
   - Plan actual UI screenshots and fixed-camera animation sequences, including how base64 screenshots will be decoded to PNG and opened with an image-viewing tool.
   - Identify how baseline/final non-lead output will be compared. Do not claim visual review from filenames, DOM/UI trees, logs, or numeric checks.

### Wave 2 — one implementation owner

Only this agent edits source. Do not concurrently patch shared files. The owner receives all scout reports and makes the smallest complete change, including every caller, default, edit/cancel path, and Lead-only capture/check entry point.

Preserve existing error handling, validation, cleanup, attachment visibility, and lifecycle behavior. Avoid new per-frame allocations and repeated scene-tree searches in animation hot paths. Add comments only for non-obvious contact geometry, phrase timing, or anatomical reasoning.

If a proposed fix changes a non-lead caller, stop and isolate it. Do not ask the reviewer to accept a broader change merely because it is convenient.

### Wave 3 — strict visual verification and correction loop

Use fresh DeepSeek V4.1 Flash visual reviewers who were not the implementation owner. They must inspect the actual latest PNGs and consecutive frame sequences, not the owner's summary. Each failed visual gate returns exact frame paths, timestamps, visible defect, and smallest Lead-only correction. Any edit invalidates prior approval and requires recapture/review of affected evidence.

If an agent lacks the ability to open images or inspect temporal sequences, mark that category `NOT VERIFIED`; never substitute a textual assurance.

### Wave 4 — independent reviewer, then critic

After all checks pass, a fresh read-only reviewer inspects the latest diff and evidence and returns `APPROVE`, `NEEDS_REVISION`, or `BLOCKED` with exact file/line/frame evidence. Then a fresh critic independently challenges scope isolation, UI state correctness, anatomical plausibility, temporal smoothness, and test blind spots. Both must approve the same final diff. Missing evidence defaults to `NEEDS_REVISION`, not approval.

A report claiming edits without an actual edit is a failed dispatch. Redispatch with exact anchors or have the orchestrator make the small fix; do not wait indefinitely.

## Mandatory verification

### Build and scope

```bash
dotnet build ChangeOfVenue.csproj
git status --short
git diff --name-only
git diff --check
```

Inspect every changed hunk. The diff must contain only Lead implementation, necessary mode plumbing, and Lead/regression validation. No existing instrument asset may have a changed hash.

### Focused Lead capture/checks

Add a focused entry point such as `CAP_ONLY=lead` to the existing capture rig; do not make existing modes depend on Lead:

```bash
CAP_MATRIX=1 CAP_ONLY=lead godot-mono --path . tools/PoseCapture.tscn
```

Run the existing regression matrix before and after when needed to prove isolation:

```bash
CAP_MATRIX=1 godot-mono --path . tools/PoseCapture.tscn
```

Use fresh output directories and report exact commands. Do not weaken an existing test or rename a failure to make it disappear.

Required numeric evidence:

1. **Finite/stable motion:** sample the complete Lead phrase at 120 Hz; all skeleton, instrument, pick, and strap transforms are finite and continuous, including phrase and loop boundaries.
2. **Active contacts:** at authored note events, active fretting fingertip and picking contact meet their intended measured targets within **5 mm**, with no visible penetration. Log enough values to prove checks ran; do not require inactive fingers to touch.
3. **No rhythm strum reuse:** demonstrate that Lead picking consists of compact note/string-selective strokes rather than the Rhythm full-sweep cycle.
4. **Position coverage:** exercise low, middle, and high neck positions and verify the hand follows the neck across all seven electric body styles.
5. **Characters:** both genders × all three body types; include representative outfits that expose wrist, forearm, torso, and guitar clearance problems.
6. **Tempo:** equivalent normalized Lead poses match at 60, 120, and 240 BPM.
7. **Mode/state changes:** Electric Rhythm ↔ Lead, Electric ↔ Acoustic/Bass/Drums, body-style/colour changes, character reattachment, performer switching, Edit Look apply/cancel, and two simultaneous electric performers all preserve correct state and attachments.
8. **Non-lead equivalence:** at identical fixed times, tempo, character, style, and colour, default Electric/Rhythm matches baseline transforms for every guitar style. Acoustic, Bass, Drums, Singer, Keys, and DJ also match their baseline outputs. Any changed output is a blocker, even if it looks better.

Numeric tolerances may supplement but never replace visual inspection.

### Strict UI visual review

Run the real main scene and use the existing MCP server or equivalent automation. Useful JSON commands include:

```json
{"command":"window","params":{"width":1280,"height":800}}
{"command":"get_ui_elements"}
{"command":"click","params":{"x":0,"y":0}}
{"command":"key_press","params":{"key":"TAB"}}
{"command":"screenshot"}
```

Use real element bounds for clicks rather than the placeholder coordinates above. Decode screenshot `data` from base64 into a fresh PNG and actually open it.

Capture and inspect at minimum:

- default **1280×800**, a smaller **960×600** window, and **1920×1080**;
- customizer with Electric/Rhythm and Electric/Lead;
- lineup setup with Electric/Rhythm and Electric/Lead;
- Acoustic, Bass, Drums, Singer, Keys, DJ, and Viewer with the selector absent;
- performer switching with different modes on two electric performers;
- body-style and colour changes under both modes;
- Edit Look before apply, after apply, and after cancel;
- keyboard focus and selected/hover/pressed states;
- final stage with one Lead and one Rhythm electric guitarist visible together.

Fail on clipping, overlap, unreadable text, weak selected state, inconsistent styling, unexpected scrollbar/layout breakage, wrong performer state, or selector visibility on a non-electric instrument. A UI-element tree alone is not visual approval.

### Strict Lead motion visual review

Capture fixed-camera front, three-quarter, side, upper-body, full-body, fretboard front/back/top, and picking-hand close-ups. Keep cameras fixed across each temporal sequence so hand-parented framing cannot hide gaps or jitter.

Inspect consecutive frames at 120 Hz (and a real-time recording or live sequence where available), including:

- individual note attack and release;
- fastest picked run and string crossing;
- low ↔ middle ↔ high position shifts;
- held-note vibrato and bend-like motion;
- pauses and phrase transitions;
- the frames immediately before/after loop wrap;
- Rhythm → Lead → Rhythm switches;
- every electric body style at representative contacts;
- both genders × all three body types, with close-ups for the worst clearance cases.

A still-image contact sheet can support review, but **fluidity must be judged from ordered temporal evidence, not isolated hero frames**. Explicitly inspect for sliding without fretting, floating pick/fingers, string/neck penetration, collapsing wrists, elbow/shoulder pops, synchronized robotic finger motion, excessive shaking, sudden phase resets, and accidental full-strum gestures.

Do not approve with any required category marked `NOT VERIFIED`.

## Completion report

Finish only after build, focused checks, non-lead equivalence, UI visual approval, Lead temporal visual approval, reviewer approval, and critic approval on the latest diff. Report concisely:

1. Files changed and the exact Lead/UI defect or requirement each hunk addresses.
2. How Rhythm/Lead state flows through customizer, lineup, edit apply/cancel, and stage.
3. Lead phrase/motion design and measured contact/continuity results.
4. Exact commands and `PASS` / `FAIL` / `NOT VERIFIED` for every required category.
5. Baseline/final capture directories, temporal sequences, and UI resolutions inspected.
6. Transform/asset evidence proving Rhythm, Acoustic, Bass, Drums, Singer, Keys, DJ, and all other out-of-scope behavior stayed unchanged.
7. Reviewer and critic verdicts on the same final diff.
8. Any remaining limitation or risk, stated plainly.

Do not claim “natural,” “fluid,” “visually verified,” or “done” from code inspection, a build, logs, or still frames alone. Do not commit unless explicitly requested.
