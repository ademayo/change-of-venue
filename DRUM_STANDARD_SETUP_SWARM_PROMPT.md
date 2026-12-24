# Task: convert drum kit + drummer animation to standard right-handed setup

This prompt supersedes `DRUM_SET_SWARM_PROMPT.md` (which describes the previous unorthodox layout and is retained for reference only, unedited).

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
2. **Drum scout, read-only:** inspect drum posing, contact math, and baseline captures. Return concrete defects and the smallest recommended corrections, with method names.
3. **Independent reviewer, read-only:** after implementation, inspect the diff and independently check the build and visual/numeric evidence.

Do not let multiple agents edit `InstrumentPerformance.cs`; it is a shared file and concurrent patches will conflict.

Do not edit the deleted GUITAR_DRUM_SWARM_PROMPT.md or restore it.

## 3. Read before changing anything

Read:
- `scripts/InstrumentPerformance.cs`, especially:
  - `Update`, `PoseDrums`, `DrumHandFrame`, `AimStick`
  - `Contact`, `PoseGuitar`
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

## 4. Required results

### Drums: standard right-handed setup (seated drummer's point of view — Godot performer space: character left = +X, character right = −X, up = +Y, drummer faces +Z)

- **Snare:** center, slightly to the drummer's left of centerline (Godot +X). Played by LEFT hand; backbeats on 2 and 4, plus fill strokes.
- **Hi-hat:** drummer's LEFT side (Godot +X), reachable by the RIGHT hand crossed over the left arm — right stick plays eighth notes on the hats. This is the defining silhouette: right hand crossed above the left hand waiting over the snare.
- **Hi-hat pedal:** LEFT foot on the LEFT side (+X). The `hhPress` pressure phase must drive visible but restrained left-foot/hi-hat pedal motion (chick on the beat, open-hat accents). Do not leave `hhPress` as dead math.
- **Kick drum:** stays centered/low (slightly right of center acceptable); kick pedal under RIGHT foot (−X side). Right foot operates kick; beater strikes the batter head at authored kick hits. Keep the existing `DrumPeriod/DrumBeat/TempoScale` timing system; only remap which foot/ankle drives the kick phase.
- **Floor tom:** drummer's RIGHT (Godot −X). Fills travel snare → (rack tom if present) → floor tom — left-to-right across the kit, alternating hands as a real drummer does.
- **Rack tom, crash, ride, throne:** reposition only as needed for reach/clearance of the new core layout (ride typically right, crash upper-left in a standard setup); do not rearrange them beyond demonstrated reach/clearance defects.

### Hand-on-stick constraint

The existing matched grip is already good — the prompt must REQUIRE that grip code (`AimStick` grip mechanics, grip offset, fulcrum, butt protrusion checks in `scripts/InstrumentPerformance.cs`) is left alone; only strike targets, `DrumHandFrame` hand-to-surface assignments, and `PoseDrums` contact/stroke data change. Explicitly forbid "fixing" the grip.

## 5. What must be redone

1. **Drum/cymbal/pedal positions in `buildDrums`** (`blender/build_instruments.js`, `which === 'drums'` export path only) → regenerated `assets/instruments/DrumSet.glb` only if geometry actually changes.
2. **Drum animations in `scripts/InstrumentPerformance.cs` drum section only:**
   - Hand assignments: LEFT → snare, RIGHT → hats crossed over
   - Ankle/pedal targets: RIGHT foot → kick pedal on −X, LEFT foot → hi-hat pedal on +X
   - `hhPress` wiring to the left foot
   - Fill choreography: cross-kit travel instead of the old same-side snare/floor-tom alternation
3. **Drum-only captures/measurements in `tools/PoseCapture.cs`** updated for the new sign checks and foot/pedal agreement.

### Current wrong layout reference table (measured anchors — guidance only)

| Element         | Blender X | Blender Z | Note                    |
|-----------------|-----------|-----------|-------------------------|
| Snare           | +0.30     | −0.48     |                         |
| Floor tom       | +0.60     | −0.02     |                         |
| Hi-hat          | −0.36     | −0.62     |                         |
| Kick pedal x    | +0.10     | (left ankle) |                   |
| Hi-hat pedal x  | −0.34     | (right ankle) |                 |

### NEW target sign table (guidance — require the swarm to measure the GLB rather than guess exact numbers)

| Element          | Godot X (sign) | Godot ankle/foot | Note                      |
|------------------|----------------|------------------|---------------------------|
| Snare            | +X             | —                | left hand / center-left   |
| Hi-hat           | +X             | LEFT foot        | right hand crossed over   |
| Floor tom        | −X             | —                | fills left-to-right across kit |
| Kick pedal       | −X             | RIGHT ankle      | right foot operates kick  |
| Hi-hat pedal     | +X             | LEFT ankle       | left foot on hat pedal    |

> **Values are guidance only.** The swarm must measure the GLB and verify signs before finalizing positions.

## 6. Scope (drums only)

Drums only — never edit/regenerate guitar, bass, singer, keyboard, DJ, mics, venues, character appearance, UI, audio, accessories. Allowed edit surfaces:
- `blender/build_instruments.js` (drum code only, `which === 'drums'` export path)
- `assets/instruments/DrumSet.glb` (generated only, if geometry changes)
- `scripts/InstrumentPerformance.cs` (drum section only; `AimStick` grip mechanics untouchable, strike targets allowed)
- `tools/PoseCapture.cs` (drum-only)

### (a) Shared-worktree safety instruction verbatim block

> You are a subagent sharing a worktree with other agents. The only files you may modify are those explicitly listed in your scope. Do not git commit, git push, git checkout, git stash, or any other git command. Any non-drum edit is a failure requiring orchestrator review.

Prohibited git commands: commit, push, checkout, stash, branch, merge. All git operations require orchestrator approval. Violation of these rules automatic failure.

### (b) Swarm wave structure

3 read-only scouts (kit geometry / rig and motion / validation) → 1 implementation owner → fresh reviewer then fresh critic.

Scouts inspect and report only; no edits. The implementation owner applies fixes. The fresh reviewer inspects the diff before critic review. Concrete inspection bullets adapted to the NEW drum layout:

- Kit geometry scout: verify drum positions, signs, and spacing match the standard right-handed setup
- Rig and motion scout: verify animation playback, hand/foot assignments, and stroke/fill patterns
- Validation scout: verify numeric constraints, contact errors, and temporal alignment

### (c) Drum regen command block

ba --session drum-config script --root . blender/build_instruments.js --params '{"which":"drums"}'

Never run the generator for another which value. The `which` parameter must remain `"drums"` — changing it to any other value (e.g., `"guitar"`) is prohibited without explicit orchestrator re-scope.

### (d) Verification commands

dotnet build ChangeOfVenue.csproj

CAP_MATRIX=1 CAP_ONLY=drums godot-mono --path . tools/PoseCapture.tscn

plus CAP_KIND=4 / CAP_ONLY=bodies / CAP_ONLY=outfits / CAP_ONLY=arm / CAP_ONLY=armseq CAP_T0=5.90 CAP_N=10

Do not invoke the full matrix or guitar-only checks.

### (e) Coordinate contract paragraph

Godot X signs: +X = right, −X = left from drummer's perspective. Godot Z = forward (drummer faces +Z). Blender≠Godot axis conversion: snare Blender y=−0.48 maps to Godot z≈+0.47. All position signs must be verified against the actual GLB rather than guessed.

## 7. Strict visual review (emphasize)

Numeric checks never replace images. Both reviewer and critic must inspect:
- Front/side/top views
- Both-hand close-up
- Arm close-up
- Foot/pedal captures at hat strikes, snare backbeats, kick hits, mid-lift, rebound, fill transitions, and the 12-second loop wrap
- Specifically verify the cross-over silhouette (right arm over left when the right stick is on the hats, uncrossed during fills)
- Left-foot chick motion
- Right-foot pedal/beater phase agreement

Every check not run must be marked NOT VERIFIED.

## 8. Verification requirements

Extend `tools/PoseCapture.cs` only as needed to automate the matrix and output useful contact measurements. Keep it dev-only.

Verify:
- Drum snare backbeats, hi-hat eighth notes (crossed-over right hand), and the complete cross-kit fill
- Drums on both genders × all three body types
- Tempo behavior at 60, 120, and 240 BPM: equivalent normalized performance times must produce equivalent poses
- Where practical, log numeric contact error. Use 5 mm as the target maximum stick-tip contact error at authored strike samples; small mesh clearance is preferable to visible penetration. Numeric checks supplement visual inspection—they do not replace it.

Inspect front, side, top, both-hand close-up, and drum-hand close-up captures. Use fixed cameras when comparing motion phases.

## 9. Independent review and completion

Give the reviewer the diff and evidence, not the implementer's conclusions. The reviewer must reject:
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

Do not claim "perfect" or "game ready" unless all applicable checks actually pass. Do not commit unless explicitly requested.