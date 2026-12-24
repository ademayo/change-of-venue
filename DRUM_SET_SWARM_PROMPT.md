# DeepSeek V4.1 Flash swarm: drum-kit layout and drummer animation

## Mission

Work only on the drum kit and the drummer's procedural performance in this Godot 4 C# project. Produce a coherent, natural-looking performance for this deliberately unusual layout, described from the seated drummer's point of view:

- **Left foot:** kick pedal; the kick beater strikes the centered kick drum.
- **Right foot:** hi-hat pedal.
- **Left hand:** snare and floor tom, both on the drummer's left.
- **Right hand:** hi-hat, on the drummer's right.
- The drummer stays seated and anatomically connected. Hands, arms, sticks, legs, feet, pedals, and beater must agree with the kit geometry throughout the performance.

Do not “correct” this into a conventional kit. Do not mirror the whole kit or swap anatomical left/right. Keep the existing groove and tempo system unless a defect directly prevents the required motion.

The current working tree already attempts this arrangement. Treat it as a baseline to inspect, not as a request to move everything again. If the measured kit and animation already agree, preserve them and fix only demonstrated defects.

## Absolute scope boundary

Only drums are in scope. **Do not edit, regenerate, retune, or capture-review guitar, bass, singer, keyboard, DJ, microphones, venues, character appearance, UI, audio, or accessories.**

Allowed edits, only when needed:

- `blender/build_instruments.js`: only `buildDrums`, its drum-specific helpers, and the `which === 'drums'` export path.
- `assets/instruments/DrumSet.glb`: generated output only, and only if the drum generator actually changes. Never hand-edit the binary.
- `scripts/InstrumentPerformance.cs`: only drum state/lookups and the drum section (`PoseDrums`, drum contact/stroke data, `DrumHandFrame`, `AimStick`, `SetPivotRotation`). `AimLeg` may change only if the fix is drum-safe; it currently has drum callers only. Do not alter another instrument's branch or shared behavior.
- `tools/PoseCapture.cs`: only drum-specific captures, measurements, checks, and drum-only test entry points.

Do not add dependencies, animation assets, an IK package, a configuration system, or a general-purpose abstraction. Reuse the existing procedural rig. No broad refactor, formatting sweep, rename, or cleanup. Do not edit the deleted `GUITAR_DRUM_SWARM_PROMPT.md` or restore it.

## Protect existing work and shared agents

The worktree is dirty and is the source of truth. In particular, preserve existing uncommitted work in `scripts/InstrumentPerformance.cs` and `tools/PoseCapture.cs`; do not replace either file with `HEAD`.

Every dispatch must include this instruction verbatim:

> You are a subagent sharing a worktree with sibling agents. You MUST NOT run `git stash`, `git reset`, `git checkout -- .`, `git restore`, or any other worktree-global destructive git command. These destroy sibling agents' in-flight work without error.

Also prohibited: `git clean`, committing, pushing, and overwriting a whole source file from generated output. Start with `git status --short` and `git diff -- <allowed files>`. Before accepting work, run `git status --short` and `git diff --name-only`; any non-drum edit is a failure requiring orchestrator review, not silent cleanup.

## Swarm structure

Use **DeepSeek V4.1 Flash** for every subagent. Keep the orchestrator responsible for integration and scope enforcement. Give every agent the mission, scope boundary, coordinate contract, and its exact deliverable; do not assume a fresh agent inherits another agent's context.

### Wave 1 — three read-only scouts in parallel

No scout may edit files or regenerate assets. Each returns at most 12 findings, ranked by severity, with exact `file:line` evidence and a smallest-fix recommendation. Label each `CONFIRMED`, `UNVERIFIED`, or `PRE_EXISTING`; do not present guesses as defects.

1. **Kit geometry scout**
   - Read `buildDrums` in `blender/build_instruments.js` and inspect/measure `assets/instruments/DrumSet.glb` if tooling permits.
   - Verify kit placement, stands, pedal pivots, head/cymbal strike surfaces, throne, and clearance.
   - Check the Blender-to-Godot axis conversion rather than copying coordinates between spaces.
   - Report whether any geometry edit is actually necessary.

2. **Rig and motion scout**
   - Read `PoseDrums`, drum contact data, `DrumHandFrame`, `AimStick`, `SetPivotRotation`, and `AimLeg` in `scripts/InstrumentPerformance.cs`.
   - Trace anatomical `.L`/`.R` bones to hand targets, ankle targets, pedal nodes, and beater motion.
   - Inspect grip, wrist/elbow/shoulder posture, lift/strike/rebound, snare-to-floor-tom fills, and 12-second wrap.
   - Specifically check the calculated `hhPress`: determine whether right-foot/hi-hat motion is actually wired or is currently unused.

3. **Validation scout**
   - Read only drum-related code in `tools/PoseCapture.cs` plus `tools/PoseCapture.tscn`.
   - Inventory existing drum contact, grip, arm, penetration, continuity, body, outfit, and capture checks.
   - Identify missing measurements for actual foot-to-pedal placement and pedal/beater synchronization.
   - Return exact drum-only commands; do not run the full all-instrument matrix.

### Wave 2 — one implementation owner

Only this agent edits. Do not concurrently patch the shared C# files. The owner receives all scout reports and implements the smallest coherent correction. If no geometry defect is found, leave the generator and GLB unchanged. If geometry moves, update its stands/supports, Godot contact targets, arm/foot targets, pedal pivots, and measurements in the same change.

### Wave 3 — fresh reviewer, then fresh critic

Both are read-only and use DeepSeek V4.1 Flash. They inspect the latest diff and evidence independently, not the implementation owner's conclusions. Default to `UNVERIFIED` or `NEEDS_REVISION` when evidence is missing. Return `APPROVE`, `NEEDS_REVISION`, or `BLOCKED` with exact file/line evidence. Any later edit invalidates approval. The critic runs only after reviewer approval and challenges scope, geometry/animation agreement, anatomical plausibility, and test blind spots.

A report claiming edits but containing no actual edit is a failed dispatch. Redispatch with exact anchors or have the orchestrator make the small fix; do not wait indefinitely.

## Coordinate and placement contract

Use the **character/drummer's anatomical side**, not screen-left/screen-right:

- In Godot performer space, character left is **+X**, character right is **−X**, up is **+Y**, and the drummer faces toward **+Z**.
- Blender's kit authoring coordinates are not identical to Godot coordinates. Verify the exported GLB transform; current assets show the depth conversion that puts, for example, the snare at Godot `z ≈ +0.47` from Blender `y = -0.48`.

Current source anchors, useful for detecting accidental reversals but not substitutes for measuring the GLB:

| Element | Current authoring/runtime anchor |
|---|---|
| Snare | Blender center `x=+0.30, y=-0.48`; Godot strike `(+0.330, 0.6765, +0.470)` |
| Floor tom | Blender center `x=+0.60, y=-0.02`; Godot strike `(+0.600, 0.6065, +0.020)` |
| Hi-hat | Blender center `x=-0.36, y=-0.62`; Godot strike `(-0.300, 0.8705, +0.560)` |
| Kick pedal/beater | Blender/runtime pedal side `x=+0.10`; left ankle target `x=+0.10` |
| Hi-hat pedal | Right side `x<0`; current right ankle target `x=-0.34` |

Required outcome: snare and floor tom remain on **+X**, hi-hat on **−X**, left kick pedal on **+X**, right hi-hat pedal on **−X**. The kick shell itself may stay centered. Preserve sensible reach, seat alignment, stand/foot clearance, and support geometry.

## Implementation requirements

### 1. Geometry first, only if evidence requires it

- Measure actual strike surfaces and pedal/axle locations in the exported asset.
- Keep all parts of a moved assembly together: shell/heads/hoops/lugs, legs/post/basket, cymbals/clutch/rod/pedal, and pedal/beater pivot as applicable.
- Do not move the kick drum merely because its pedal is operated by the left foot.
- Do not rearrange rack tom, crash, ride, or throne without a demonstrated drum-specific clearance or reach defect.
- Preserve `KickPedal` and `KickBeater` node names and valid pivot behavior. If hi-hat animation requires separate nodes, use clear drum-specific names and load/dispose them through the existing kind-4 lifecycle; do not animate a merged mesh around a guessed origin.

To regenerate only drums when justified:

```bash
ba --session drum-config script --root . blender/build_instruments.js --params '{"which":"drums"}'
```

Verify that command's result names `DrumSet.glb`; never run the generator for another `which` value.

### 2. Hands and arms

- Left stick lands on the snare for backbeats and alternates continuously between snare and floor tom during the existing fill.
- Right stick lands on the hi-hat for eighth notes.
- Solve wrist placement from the actual hand/grip offset and stick contact, not by arbitrary wrist offsets.
- Keep a readable matched grip: shaft through the hand, thumb/index fulcrum, remaining fingers wrapped, butt behind the hand.
- Preserve natural wrist flexion, relaxed bent elbows, stable elbow plane, attached shoulders, and reachable targets for every body type.
- Use lift → accelerating downstroke → surface contact → immediate rebound. No hovering, shaking in place, rim hits, buried tips, instantaneous target swaps, or phase pops.
- Keep existing `_poseTime`, `DrumPeriod`, `DrumBeat`, and `TempoScale` timing unless a concrete timing defect requires a local adjustment.

### 3. Legs, feet, pedals, and beater

- Left shoe/foot rests on the left-side kick pedal and follows its footboard with a small, plausible ankle/leg response.
- Kick pedal depression and beater rotation share the same kick phase; the beater reaches the batter head at the authored hit and rebounds without passing through it.
- Right shoe/foot rests on the right-side hi-hat pedal. Wire the hi-hat pressure phase to visible but restrained right-foot/pedal motion if currently absent; do not leave `hhPress` as decorative dead math.
- Right-foot motion must not steal the kick phase or move the right hand's hi-hat strike target.
- Keep hips on the throne, knees naturally separated, limb lengths unchanged, ankles near their pedal targets, and feet out of the floor, stands, and one another.
- Prefer heel/plant stability with limited toe/ankle articulation over lifting the entire leg on every hit.

### 4. Keep the change small

- Fix root causes once in drum-only code; do not tune cameras or tests to hide a bad pose.
- Preserve existing validation, cleanup, visibility, and lifecycle behavior.
- Avoid new per-frame allocations or repeated scene-tree searches in animation hot paths.
- If a shared helper must change, first list every caller and prove non-drum output is unchanged; otherwise place the correction in the drum path.
- Add comments only for non-obvious geometry, phase, or pivot reasoning.

## Verification: drums only

Run the available Godot .NET executable (`godot-mono` here) from the repository root. Preserve baseline and final output in distinct timestamped `/tmp` directories; `/tmp/rev2` is the capture rig's current output root, so do not mistake stale files for new evidence.

Build after focused changes:

```bash
dotnet build ChangeOfVenue.csproj
```

Drum numeric matrix and captures:

```bash
CAP_MATRIX=1 CAP_ONLY=drums godot-mono --path . tools/PoseCapture.tscn
```

Additional existing drum-only modes, as needed:

```bash
CAP_KIND=4 godot-mono --path . tools/PoseCapture.tscn
CAP_MATRIX=1 CAP_ONLY=bodies godot-mono --path . tools/PoseCapture.tscn
CAP_MATRIX=1 CAP_ONLY=outfits godot-mono --path . tools/PoseCapture.tscn
CAP_MATRIX=1 CAP_ONLY=arm godot-mono --path . tools/PoseCapture.tscn
CAP_MATRIX=1 CAP_ONLY=armseq CAP_T0=5.90 CAP_N=10 godot-mono --path . tools/PoseCapture.tscn
```

Do not invoke the full matrix or guitar-only checks. If drum tempo verification is not reachable from a drum-only entry point, expose just that existing drum section; do not call `VerifyTempo`'s guitar portion.

Extend drum checks only where needed. Required evidence:

1. **Layout:** measured snare/floor-tom/hi-hat/pedal positions have the required signs and match the loaded GLB.
2. **Hand contacts:** left snare/floor and right hat tips meet the actual intended surfaces at every authored strike; target maximum error **5 mm**, with no visible penetration.
3. **Grip and arms:** existing grip, butt protrusion, anatomy, arm stability, shoulder attachment, and full-shaft clearance checks remain green.
4. **Feet and pedals:** measure posed foot/sole-to-pedal alignment, not just ankle X signs. Verify left-foot/kick-pedal/beater phase agreement and right-foot/hi-hat motion. Log enough values to prove the checks executed.
5. **Motion:** complete 12-second cycle at 120 Hz has finite transforms, continuous hand/stick/arm/foot motion, real lift/rebound, smooth fills, and a clean loop wrap.
6. **Characters:** both genders × all three body types; run the existing drum outfit coverage when shared limb posing or clothing clearance changes.
7. **Tempo:** equivalent normalized drum performance times match at 60, 120, and 240 BPM.
8. **Visual review:** inspect fixed-camera front, side, top, hand close-up, arm, and foot/pedal views at contacts, mid-lift, rebound, fill transitions, and loop wrap. Numeric tests supplement images; they do not replace them.

Do not weaken an existing threshold merely to pass. If a pre-existing failure is outside drum scope, record it without editing that instrument. If a required visual/numeric check was not run, mark it `NOT VERIFIED`.

## Completion report

The orchestrator finishes only after build, relevant drum checks, visual inspection, reviewer approval, and critic approval. Report concisely:

1. Files changed and the specific drum defect each fixed.
2. Final measured left/right layout and hand/foot assignments.
3. Exact commands and PASS/FAIL/NOT VERIFIED results for each required category.
4. Baseline/final capture paths and the views inspected.
5. Reviewer and critic verdicts on the latest diff.
6. Any remaining limitation or risk, stated plainly.

Do not claim “natural,” “production ready,” or “done” from a compiling build alone. Do not commit unless explicitly requested.
