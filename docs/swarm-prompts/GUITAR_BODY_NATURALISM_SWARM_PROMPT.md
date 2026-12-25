# deepseek-v4.1-flash swarm: natural electric-guitar bodies without losing the custom designs

## Mission

Visually review and refine the **seven existing Electric guitar body styles** in this Godot 4 C# project so they look like deliberately built, physically credible instruments rather than warped procedural models.

The current hand positioning and overall guitar look are good. Keep them. The reported defect is localized but visible: some body regions near the strap buttons/horn and tail attachments look elongated, stretched, pinched, or otherwise artificial. Inspect the actual rendered meshes and fix the observed causes, not just the reported examples.

The target is **naturalistic geometry with the existing custom shapes intact**. Do not replace the designs with generic guitar silhouettes, make every body rounded, or smooth away the features that distinguish them.

Use the exact model identifier **`deepseek-v4.1-flash` for every subagent**: scouts, implementation owner, visual reviewers, final reviewer, and critic. The orchestrator coordinates, integrates, and owns the evidence ledger.

## Styles in scope

| Style | Source | Asset |
|---|---|---|
| Double Cut | `blender/build_instruments.js` | `assets/instruments/ElectricGuitar.glb` |
| Slab | `blender/build_variants.js` | `assets/instruments/ElectricGuitarSlab.glb` |
| Carved | `blender/build_variants.js` | `assets/instruments/ElectricGuitarCarved.glb` |
| Reverse | `blender/build_variants.js` | `assets/instruments/ElectricGuitarReverse.glb` |
| Arrow | `blender/build_variants.js` | `assets/instruments/ElectricGuitarArrow.glb` |
| Wedge | `blender/build_variants.js` | `assets/instruments/ElectricGuitarWedge.glb` |
| Semi-Hollow | `blender/build_variants.js` | `assets/instruments/ElectricGuitarSemiHollow.glb` |

Inspect all seven even if the first captures make the defect look limited to one style. Similar generator code can produce different artifacts on rounded and sharp outlines.

## What “keep the custom shapes” means

Preserve each style's recognizable design and proportions:

- Double Cut: balanced double-cutaway read, longer bass-side horn, shorter treble horn, full lower bout.
- Slab: its own slab/offset outline and cutaways; do not turn it into Double Cut.
- Carved: compact single-cut/rounded custom outline, waist, horns, and binding character.
- Reverse: asymmetric reverse-body geometry and long angular horn.
- Arrow: symmetric sharp V/arrow silhouette and pointed lower wings.
- Wedge: asymmetric angular Explorer-like wedge and elongated horn.
- Semi-Hollow: larger rounded hollow-body outline, waist, horns, and binding character.

These descriptions guide identity checks; they do not authorize redesign. Retain the existing bout widths, waist placement, cutaway layout, asymmetry or symmetry, horn family, angular versus rounded character, body thickness, scale, neck joint, and hardware layout. Local contour cleanup near a defective attachment is allowed only where the images support it.

**Do not “normalize” the set.** Sharp styles must remain sharp; rounded styles must not become inflated or pill-like; binding must not become a uniform thick outline used to conceal bad topology.

## Absolute scope boundary

Do not modify:

- character meshes, faces, body types, clothes, hands, skeletons, animation, posing, IK, or the recently added Rhythm/Lead behavior;
- necks, fretboards, frets, strings, nuts, scale length, headstocks, tuners, pickups, bridges, knobs, switches, jacks, or pickguards;
- acoustic guitar, bass, drums, singer, keys, DJ, microphones, venues, UI, audio, tempo, gameplay, production cameras, or production lighting;
- instrument tinting, materials, textures, texture UV mapping, body color response, or accessories, except for a narrowly demonstrated geometry/material-assignment fault on a target body;
- `StrapUpper` and `StrapTail` node names, origins, scales, export presence, or their runtime use;
- `assets/instruments/contacts.json`, measured string/nut/body contact values, or any runtime contact fit.

Do not move, rotate, or rescale the whole guitar to make a defect less visible. Do not hide or delete strap buttons. A visible strap-button mesh may be corrected only while preserving its exact attachment origin and strap behavior.

Do not fix unrelated defects. Record them as `PRE_EXISTING` with evidence and leave them alone. Do not add dependencies, download replacement instruments, use AI-generated replacement imagery, or introduce a new modeling pipeline.

## Likely inspection areas, not prescribed fixes

Read the generators and inspect the meshes before changing anything. Relevant code includes:

- `blender/build_instruments.js`: Double Cut body/binding outline and strap-button construction;
- `blender/build_variants.js`: each variant's `outline`, `sharp`, `binding`, `strap`, `buildGuitar`, and export path;
- `blender/instrument_lib.js`: `catmullLoop`, `outlineLoop`, `outlineBody`, `disc`, and `finishJoin`;
- `blender/lib.js`: `extrudeShape`, bevel, joining, UV, and export helpers;
- `scripts/InstrumentPerformance.cs`: read-only verification of anchor loading and strap use;
- `tools/PoseCapture.cs`: existing guitar captures and checks.

Investigate, with rendered evidence:

- spline overshoot or tightly spaced control points that create taffy-like horn/tail stretches;
- abrupt curvature reversals, needle tips, pinching, lopsided transitions, or accidental symmetry;
- bevel width/segments producing stretched highlights, collapsed corners, lumpy rims, or melted transitions;
- bad normals, smoothing, n-gons, self-intersections, or material assignment that only appear at oblique angles;
- body and binding outlines following different curvature, causing binding to pinch, swell, detach, or vary implausibly in width;
- strap buttons appearing as arbitrary discs on the face rather than hardware seated into the correct edge/end;
- flat-cutout appearance caused by geometry rather than the intentionally stylized lighting;
- floating/sunken buttons, exposed seams, z-fighting, slivers, serrated silhouettes, or UV stretching caused by a changed outline.

These are hypotheses. Do not rewrite the spline/bevel system merely because it is shared. Prefer the smallest style-local correction that resolves the visible defect. Do not add decorative bevels, extra hardware, aging, wood grain, or surface noise to disguise geometry problems.

## Allowed edits

Only where required by the demonstrated defects:

- `blender/build_instruments.js` — Double Cut body/binding/visible strap-button geometry;
- `blender/build_variants.js` — the six variant bodies/bindings/visible strap-button geometry;
- `blender/instrument_lib.js` and `blender/lib.js` — only an opt-in target-body fix whose default path is unchanged for every existing caller;
- the seven target Electric GLBs listed above, regenerated through the established source pipeline;
- `tools/PoseCapture.cs` and `tools/PoseCapture.tscn` — capture-only views/checks needed for visual proof, with no change to existing check meanings or thresholds;
- this prompt file if the orchestrator needs to record a clarified constraint.

No other source, asset, scene, project, or configuration file may change. Do not hand-edit a GLB as the sole source of truth. Do not regenerate unrelated instruments. Generated `.godot` caches are not deliverables.

## Protect the shared worktree

The current working tree, including uncommitted changes, deletions, and untracked prompt files, is the source of truth. Never replace a file with `HEAD` or restore unrelated deleted files.

Every dispatch must include this instruction verbatim:

> You are a subagent sharing a worktree with sibling agents. You MUST NOT run `git stash`, `git reset`, `git checkout -- .`, `git restore`, or any other worktree-global destructive git command. These destroy sibling agents' in-flight work without error.

Also prohibited: `git clean`, committing, pushing, whole-file rewrites from generated output, formatting sweeps, and concurrent source edits. Start and finish each dispatch with `git status --short`; finish with `git diff --name-only` and `git diff --check`. Any out-of-scope edit is an orchestrator-review failure, not something to clean up silently.

Do not kill or reuse an existing interactive main-scene Godot process as a controlled capture rig. Start isolated capture processes where needed and stop only processes started by the swarm. Never delete another run's baseline or evidence directories.

## Required visual standard

“Looks better” is not sufficient. Reviewers must be able to explain what changed and why it is more physically credible while remaining the same custom design.

Pass only when all of these hold at actual gameplay scale and in close-up:

1. **Silhouette:** intentional, clean, and style-specific; no unexplained elongation, pinching, spline loops, needle artifacts, or accidental wobble.
2. **Volume:** the body reads as a solid instrument of consistent construction, not a stretched plane, melted extrusion, or inflated shape.
3. **Edges:** bevels and highlights follow the form continuously. Rounded styles are controlled; sharp styles retain crisp designed corners without rendering artifacts.
4. **Attachments:** upper and tail strap buttons look seated and usable, with sensible orientation and no surrounding deformation. The strap still meets the same anchors.
5. **Binding:** where present, it follows the body at a visually consistent width without pumping, splitting, sinking, or covering a damaged rim.
6. **Integration:** pickups, neck, pickguard, bridge, controls, and other unchanged parts still meet the body correctly.
7. **Materials:** existing finishes and all instrument tints remain credible; no new shading streaks, black faces, texture swimming, or specular tricks.
8. **Identity:** a baseline/final overlay shows only the intended local refinements, not a wholesale contour redesign.

A numeric mesh check can support these judgments but cannot replace them.

## Swarm execution plan

### Wave 0 — lock the baseline before editing

The orchestrator creates a fresh timestamped directory under `/tmp`, for example `/tmp/guitar_body_baseline_<timestamp>`, and records:

- `git status --short`, diffs of allowed files, and SHA-256 hashes of every target and out-of-scope instrument asset;
- a baseline `dotnet build ChangeOfVenue.csproj` result;
- the exact existing asset-generation command and version information, discovered from the repository/environment rather than invented;
- fixed-camera renders of all seven styles at neutral/default finish and representative alternate tints;
- existing Rhythm and Lead captures/checks needed to prove contacts and performance remain unchanged.

For every style, capture orthographic front and back silhouettes, left/right three-quarter views, both side/edge views, and close-ups of the upper horn and tail strap-button regions. Include a grazing-angle view that exposes bevel/normal artifacts. Use the same camera, scale, lighting, background, and image size for every later comparison.

Also capture each style on a performer in the existing customizer and representative final-stage framing, in both Rhythm and Lead where visible. These are integration views, not substitutes for isolated mesh inspection.

Copy baseline images and logs somewhere later exports cannot overwrite. Do not use stale `/tmp/rev2` or prior Lead QA images as the new baseline. Never regenerate assets to create the baseline.

### Wave 1 — four read-only scouts in parallel

Every scout opens the actual baseline PNGs. No scout edits source or regenerates an asset. Each returns ranked findings with exact image paths, regions, and `file:line` references, labeled `CONFIRMED`, `UNVERIFIED`, or `PRE_EXISTING`.

1. **Silhouette/contour scout**
   - Compare all seven front/back outlines and strap-region close-ups.
   - Identify stretching, overshoot, pinching, accidental asymmetry, and loss of design identity.
   - Produce a per-style preservation checklist and mark only regions that genuinely need correction.

2. **Volume/shading scout**
   - Inspect side, three-quarter, and grazing-light views for bevel, normal, thickness, binding, and material-assignment defects.
   - Distinguish geometry faults from intentional stylized lighting. Do not recommend production light/camera changes.

3. **Generator/contact scout**
   - Trace each target asset back to its outline, bevel, binding, strap-button, join, and export code.
   - Verify actual `StrapUpper`/`StrapTail` transforms and measured contacts in the loaded GLBs.
   - Recommend the smallest local fix per confirmed defect and list every caller affected by any shared-helper proposal.

4. **Independent art-direction scout**
   - Review the same images without adopting the other scouts' conclusions.
   - Rank the most artificial-looking regions and explain the visible evidence in plain language.
   - Reject fixes that would homogenize the designs or merely hide defects behind cropping, darkness, bloom, or materials.

### Wave 2 — one implementation owner

Only this agent edits generator/capture source and regenerates target assets. Give this agent all scout reports and the full scope constraints.

Make the smallest complete correction for each confirmed defect. Keep a per-style ledger: observed defect, source cause, edited points/parameters, expected visual change, and regions intentionally untouched. Do not apply a global smoothing pass or change every control point by default.

If a shared helper truly must change, preserve its default behavior and gate the correction to the affected target bodies. Prove other callers are unchanged. If that cannot be done, stop and return the evidence instead of broadening scope.

Regenerate only the intended Electric assets. Verify the generator completed and the exported GLBs actually changed; a report claiming edits or exports without them is a failed dispatch. Preserve node names, material/texture references, attachment origins, and asset paths.

### Wave 3 — strict before/after visual correction loop

Use fresh `deepseek-v4.1-flash` visual reviewers who were not the implementation owner. They must open the latest images, compare them with the locked baseline at identical views, and inspect every style. They must not approve from the owner's summary, filenames, logs, mesh statistics, or a successful build.

For each style return a table with:

- `PASS` / `FAIL` for silhouette, volume/edges, upper strap attachment, tail attachment, binding where applicable, unchanged-part integration, material/tint response, and custom-shape preservation;
- exact before/after image paths and the visible reason for every failure;
- the smallest proposed correction, tied to generator source.

Inspect full images and magnified crops, but never approve only a crop while ignoring the whole instrument. Include at least one actual gameplay/customizer view per style so a technically clean close-up cannot hide an implausible game-scale result.

Any edit invalidates approval of affected views. Recapture and review again. Two consecutive clean reviews by fresh reviewers are required after the last geometry edit. If an agent cannot open images, mark the review `NOT VERIFIED` and replace that review with one that can; never convert it into a pass.

### Wave 4 — independent code reviewer, then critic

A fresh read-only reviewer inspects the latest source diff, asset diff, generation logs, and all visual evidence. Return `APPROVE`, `NEEDS_REVISION`, or `BLOCKED`, citing exact file/line/frame evidence.

Then a fresh critic independently tries to reject the result for:

- silhouette drift or homogenized custom designs;
- residual strap-region elongation or implausible button seating;
- bevel/normal/binding artifacts visible only at oblique angles;
- unintended hardware, material, texture, UV, scale, or anchor changes;
- hand/contact/animation or non-Electric regressions;
- selective captures, cherry-picked angles, or visual categories left unverified.

Both must approve the same final diff and captures. Missing evidence means `NEEDS_REVISION`, not approval.

## Mandatory verification

### Scope and build

```bash
dotnet build ChangeOfVenue.csproj
git status --short
git diff --name-only
git diff --check
```

Inspect every changed hunk and every regenerated asset path. Hashes of Acoustic, all Bass, DrumSet, and every other out-of-scope instrument asset must remain identical. No texture or `.import` metadata change is allowed unless the orchestrator identifies an unavoidable importer-generated update and reviews it explicitly.

### Geometry and integration checks

For every target GLB, compare baseline/final:

- asset loads in Godot without import errors;
- finite vertex positions/normals and no newly introduced degenerate visible faces or obvious self-intersections;
- unchanged overall instrument scale, neck/string/nut geometry, hardware placement, material/texture assignments, and UV bounds except directly required local repairs;
- unchanged `StrapUpper` and `StrapTail` local transforms;
- unchanged `contacts.json` values and runtime string-plane/fret/pick contacts;
- no new z-fighting, binding separation, button floating/sinking, or visible texture distortion.

Run the existing focused guitar checks and the full existing regression matrix before and after where available:

```bash
CAP_MATRIX=1 godot-mono --path . tools/PoseCapture.tscn
CAP_MATRIX=1 CAP_ONLY=lead godot-mono --path . tools/PoseCapture.tscn
```

Use fresh output directories and record exact commands. Compare the same check names and fixed-time transforms against baseline. Pre-existing failures remain `PRE_EXISTING`; do not weaken, rename, crop, or remove a check to make it pass. Rhythm and Lead hand/arm/instrument transforms must remain unchanged at equivalent fixed times. Any runtime change caused by the body edit is a blocker unless it is a demonstrated consequence of corrected visible geometry with contacts still exact; animation source itself must not change.

### Visual evidence package

Deliver matched baseline/final image pairs and overlays for:

- all seven styles × front/back/three-quarter/side/upper-strap close-up/tail-strap close-up;
- binding and bevel close-ups for every applicable style;
- default finish plus light, dark, and saturated representative tints;
- customizer/gameplay-scale views of all seven styles;
- at least one final-stage lineup containing different body styles and both Rhythm and Lead performers.

Use identical framing and neutral comparison lighting for before/after diagnostics. Do not alter production lighting or cameras. Keep the untouched baseline beside each result; a final-only beauty shot is not evidence of preservation.

## Completion report

Finish only after the build, asset/contact checks, runtime regression checks, every required visual category, two fresh visual reviews, code reviewer, and critic all pass on the latest diff. Report:

1. Exact source and GLB files changed, with the visual defect each change addresses.
2. Per-style before/after summary and what was deliberately preserved.
3. Confirmed root causes versus rejected hypotheses.
4. Exact generation, build, capture, and regression commands and their `PASS` / `FAIL` / `PRE_EXISTING` results.
5. Baseline/final evidence directories and every camera/category inspected.
6. Proof that attachment anchors, contacts, hand positioning, Rhythm/Lead behavior, tints/materials, and all out-of-scope instruments are unchanged.
7. Both visual approvals plus reviewer and critic verdicts on the same final diff.
8. Any remaining limitation stated plainly.

Do not claim “naturalistic,” “un-AI-y,” “visually verified,” or “done” from code inspection, numeric checks, or filenames. The final decision is a strict visual comparison of the actual rendered instruments. Do not commit or push unless explicitly requested.
