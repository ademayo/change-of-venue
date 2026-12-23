# Task: production-ready guitar and drum hand animation

Correct the guitar fretting/strumming poses and drum grip/strike animation in this Godot 4 C# project. The result must be visually convincing, temporally coherent, and safe to ship in the game.

Work autonomously. Do not stop at a compiling build or a subjective “looks better.” Every required check must pass, or be explicitly reported as NOT VERIFIED.

## 1. Protect the existing work

First run `git status --short` and inspect the current diff.

The current working tree is the source of truth, including uncommitted changes to:
- `scripts/InstrumentPerformance.cs`
- `assets/instruments/contacts.json`
- `tools/PoseCapture.cs`
- `tools/PoseCapture.tscn`
- `tools/measure_contacts.js`

Never reset, clean, stash, checkout over, or replace these files with HEAD. If isolated swarm worktrees would omit these changes, work sequentially in the current tree instead.

## 2. Use a small, controlled swarm

Use exactly this division of labor:

1. **Lead/implementer:** owns all edits. Only this agent may modify code.
2. **Guitar scout, read-only:** inspect guitar posing, contact math, and baseline captures. Return concrete defects and the smallest recommended corrections, with method names.
3. **Drum scout, read-only:** do the same for drum grip, stick placement, strikes, rebounds, and fills.
4. **Independent reviewer, read-only:** after implementation, inspect the diff and independently check the build and visual/numeric evidence.

Run the two scouts in parallel. Do not let multiple agents edit `InstrumentPerformance.cs`; it is a shared 2,004-line file and concurrent patches will conflict.

## 3. Read before changing anything

Read:
- `scripts/InstrumentPerformance.cs`, especially:
  - `Update`
  - `AimArm`, `HandFrame`, `FingerTipOffset`
  - `CurlFinger`, `CurlThumbOpposed`
  - `Contact`
  - `PoseGuitar`
  - `PoseDrums`, `DrumHandFrame`, `AimStick`
- `scripts/StagePerformer.cs`
- `scripts/Appearance/InstrumentCatalog.cs`
- `assets/instruments/contacts.json`
- `tools/PoseCapture.cs`
- `tools/PoseCapture.tscn`

Reuse the existing procedural rig and helpers. Do not replace the system with animation assets, an IK package, a new dependency, or a broad refactor.

Before editing, build and capture the baseline:

```bash
dotnet build ChangeOfVenue.csproj
godot-mono --path . tools/PoseCapture.tscn
```

If the executable has another name, use the installed Godot .NET binary. Preserve the baseline images under `/tmp/pose-before`. Use identical cameras and sample times for after-captures.

## 4. Required visual and motion results

### Guitar: instrument kinds 1 and 2

The character’s LEFT hand frets; the RIGHT hand strums.

**Fretting hand**
- Form a readable, anatomically plausible chord.
- Finger pads meet the strings/fretboard; knuckles, fingertips pointing away from the board, and a palm passing through the neck are failures.
- Thumb opposes the fingers behind the neck.
- Fingers remain separated enough to read as individual fretting fingers.
- Wrist, elbow, and shoulder remain natural, with no inside-out hand, extreme twist, or fully locked arm.
- Fretting motion must not introduce sliding, snapping, or large unexplained hand offsets.

**Strumming hand**
- Pick is visibly pinched between thumb and index finger.
- Pick orientation follows the pinch and points toward the strings.
- Produce continuous alternating down/up strokes across the string plane.
- The pick tip crosses the strings near mid-stroke and clears them at stroke turnarounds; constant hovering or constant deep intersection is a failure.
- Free fingers stay clear of the strings and guitar body.
- Motion comes primarily from a natural wrist/forearm action, not the whole arm jumping.
- No teleportation, phase popping, or visible separation between pick and pinch.

### Drums: instrument kind 4

- Use a convincing matched grip in both hands.
- Each shaft passes through the hand’s grip, with thumb/index forming the fulcrum and remaining fingers wrapped around it.
- The butt protrudes behind the hand; the stick must not merely touch the palm or float beside it.
- LEFT stick plays snare and floor tom; RIGHT stick plays hi-hat.
- At authored contact moments, the stick tip meets the intended head, not empty space, a rim, or inside the drum.
- Use a readable lift → strike → rebound cycle. Strikes must be distinct rather than continuous vibration above the head.
- Travel between snare and floor tom during fills must follow a continuous arc, without swapping positions instantly.
- Hands, sticks, drums, and cymbals must not visibly interpenetrate.
- Preserve the existing pedal/foot behavior unless a defect directly blocks the hand animation.

### Shared requirements

- Animation remains driven by `_poseTime` and existing `TempoScale`; authored timing is 120 BPM.
- Motion must be continuous and periodic, with no NaN/non-finite transforms.
- Do not regress bass plucking, singer, keyboard, DJ, straps, microphones, or accessories.
- Keep changes local to posing/contact code and the dev-only capture rig. Do not modify GLBs or Blender generators unless evidence proves the asset itself is defective.

## 5. Implementation strategy

Make the smallest corrections that satisfy the checks:

1. Fix contact targets and hand frames before tuning decorative motion.
2. Solve wrist placement from the actual fingertip/pick/stick contact offset; do not move the wrist arbitrarily and hope the contact follows.
3. Fix shared helpers only when the same root defect affects multiple callers.
4. Otherwise keep fixes inside `PoseGuitar` or `PoseDrums`.
5. Preserve existing error handling and character-space/global-space conventions.
6. Avoid new per-frame allocations or expensive searches in animation hot paths.
7. Do not hide defects by changing capture cameras. Camera improvements are allowed only to expose contact more clearly.

Build after each focused correction. Capture, inspect, and iterate on one defect class at a time.

## 6. Verification requirements

Extend `tools/PoseCapture.cs` only as needed to automate the matrix and output useful contact measurements. Keep it dev-only.

Verify:

- All seven electric guitar styles and acoustic guitar.
- Electric guitar and acoustic guitar on both genders × all three body types.
- At least one thin and one thick outfit case.
- Full strum cycles, including both string crossings and both turnarounds.
- Drum snare backbeats, hi-hat eighth notes, and the complete snare/floor-tom fill.
- Drums on both genders × all three body types.
- Tempo behavior at 60, 120, and 240 BPM: equivalent normalized performance times must produce equivalent poses.
- Instrument changes and repeated character attachment must not leave stale poses or misplaced props.

Where practical, log numeric contact error. Use 5 mm as the target maximum stick-tip/pick-tip contact error at authored strike samples; small mesh clearance is preferable to visible penetration. Numeric checks supplement visual inspection—they do not replace it.

Inspect front, side, top, fretting-hand close-up, picking-hand close-up, and drum-hand close-up captures. Use fixed cameras when comparing motion phases.

## 7. Independent review and completion

Give the reviewer the diff and evidence, not the implementer’s conclusions. The reviewer must reject:
- Build-only completion claims
- Missing capture coverage
- Contact hidden by camera framing
- Hand or stick intersection
- Stroke/fill discontinuities
- Regressions outside guitar and drums
- Unnecessary rewrites or new dependencies

Address valid findings and repeat the affected checks.

Finish with:
1. Files changed and what each correction fixed.
2. Build command and exact result.
3. Before/after capture locations.
4. PASS/FAIL/NOT VERIFIED for every required matrix category.
5. Any remaining limitation, stated plainly.

Do not claim “perfect” or “game ready” unless all applicable checks actually pass. Do not commit unless explicitly requested.
