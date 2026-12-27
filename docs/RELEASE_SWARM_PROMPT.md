# Change of Venue — Release-Readiness Swarm Prompt

Orchestration prompt for a fleet of small, fast agents (e.g. DeepSeek v4.1 Flash).
Goal: drive the game from current state to a strict, verified release — builds, two-instance
networked E2E, visual/UX review, packaging. The orchestrator feeds each agent the
**Global rules + Project facts + ONE task block**. Nothing else. Small context windows,
zero ambiguity.

---

## Global rules (every agent gets these verbatim)

1. Do exactly what your task block says. No refactors, no extra features, no reformatting,
   no "improvements", no drive-by fixes.
2. Touch ONLY the files listed in your block. If you believe another file must change,
   STOP and report instead.
3. Every `VERIFY` is a command with an expected exit code and/or expected output string.
   Run it. Paste the exact output in your report.
4. If the same command fails twice with the same error: STOP. Report the error verbatim.
   Never attempt a third approach.
5. Never edit, delete, skip, weaken, or mock a test or assertion to make it pass.
6. Never invent APIs, node names, file paths, flags, or MCP commands. If a task references
   something you cannot find with grep/read, STOP and report "REFERENCE NOT FOUND: <thing>".
7. Do not run the full test suite or unrelated test files. Run only the commands in your block.
8. Do not run git commit / push / stash / branch / checkout unless your block says so.
   Never run `git reset` or `git clean`.
9. Kill ONLY processes you launched (record PIDs at launch). Never pkill by broad name.
10. Report format (mandatory, exactly this table):
    `TASK <id> | PASS | FAIL | BLOCKED` then: exact verification output, files touched,
    and (if FAIL/BLOCKED) the error verbatim.

## Project facts (every agent gets these verbatim)

- Godot 4.8 C# (.NET 10), project name "Change of Venue".
- C# build: `dotnet build ChangeOfVenue.csproj` → must exit 0 (pre-existing warnings OK,
  currently 25; count and record them).
- Rust net library: `cargo build --release --manifest-path net/Cargo.toml`;
  tests: `cargo test --manifest-path net/Cargo.toml --release`.
  The C# layer loads `net/target/release/libcov_net.so` (override via `COV_NET_LIB`).
  **After ANY Rust edit, rebuild the .so before testing.**
- DAW plugin crate: `plugin/Cargo.toml` (nih-plug, git dependency). Plain
  `cargo build --release --manifest-path plugin/Cargo.toml` must succeed; bundling
  (VST3/CLAP) uses cargo-nih-plug and is NOT part of these blocks.
- Launch: `godot-mono --path .` ; headless host: `godot-mono --headless --path . -- --host`
  (prints `[host] ticket=...`); joiner: `godot-mono --headless --path . -- --join <ticket>`.
- MCP interaction server: TCP JSON automation on `127.0.0.1:9090`
  (see `mcp_interaction_server.gd` for the exact command list — READ THAT FILE FIRST,
  use only commands it implements).
- Quality presets: `--quality low|medium|high`.
- Known traps (violating these wastes hours):
  1. In local tests, join by ticket string only — mDNS discovery may not fire.
  2. Never share an AudioEffectCapture between buses.
  3. MCP eval of `load("res://net/test_tone.wav")` HANGS — generate a looping
     AudioStreamWAV programmatically via GDScript instead.
  4. GDScript strings sent over MCP eval need `\n` line separators and TAB indentation —
     wrong indentation hangs or errors.
  5. `[cov-net]` / `[net]` debug prints are verification signals. Do NOT remove them
     before the Phase C E2E passes.
  6. Use explicit timeouts (15s MCP / 30s process) on every remote call.

---

## Phase A — static gates (serial; each block = one agent)

### A1 — Rust net
GOAL: net crate builds and tests clean.
FILES: none (read-only).
STEPS: run `cargo build --release --manifest-path net/Cargo.toml`, then
`cargo test --manifest-path net/Cargo.toml --release`.
VERIFY: both exit 0; record error/warning counts. New warnings = FAIL.

### A2 — C# build
GOAL: game compiles.
FILES: none (read-only).
STEPS: `dotnet build ChangeOfVenue.csproj`.
VERIFY: exit 0, 0 errors. Record warning count; if it exceeds 25, FAIL with the diff list.

### A3 — Plugin build
GOAL: plugin crate compiles.
FILES: none (read-only).
STEPS: `cargo build --release --manifest-path plugin/Cargo.toml`.
VERIFY: exit 0. Record warnings; new warnings vs a fresh checkout = FAIL.

### A4 — Hygiene audit
GOAL: tree state known, no secrets, no stray placeholders.
FILES: none (read-only).
STEPS: `git status --short` (record everything); `git diff --stat HEAD`;
`grep -rn "TODO\|FIXME\|HACK" scripts/ plugin/src net/src` (report only, not a fail);
`grep -rniE "(api[_-]?key|secret|password|token)\s*=" scripts/ net/src plugin/src`
  — any hit that is not a Godot Node property is FAIL.
VERIFY: git status shows only expected untracked entries; zero real secret hits.

---

## Phase B — single-instance smoke (headless, MCP-driven)

### B1 — Boot + chat + settings
GOAL: instance boots, MCP answers, chat works, settings persist.
FILES: none (read-only; you may write scratch files under /tmp only).
STEPS: launch `godot-mono --headless --path .` (record PID); connect to 127.0.0.1:9090;
read `mcp_interaction_server.gd` first and use only its commands; send a chat message;
read chat state; change one display setting; quit cleanly.
VERIFY: chat round-trip observed via MCP responses; `~/.local/share/godot/app_userdata/Change of Venue/settings.json`
contains the changed value after quit. Kill your PID.

### B2 — Character customizer smoke
GOAL: customizer changes apply to the appearance model.
FILES: none (read-only).
STEPS: via MCP, open the character customizer, change one parameter, apply, and read back
the character appearance values (use the commands `mcp_interaction_server.gd` exposes;
if it exposes no customizer commands, BLOCKED with "REFERENCE NOT FOUND: customizer MCP command").
VERIFY: changed value visible in readback.

### B3 — Quality presets
GOAL: presets load.
FILES: none (read-only).
STEPS: launch 3× with `--quality low`, `--quality medium`, `--quality high` (headless, quit after boot).
VERIFY: each launch exits 0; if MCP exposes a settings readback, recorded quality matches the flag.

---

## Phase C — two-instance E2E (STRICT; the release gate)

### C1 — Host broadcast
GOAL: host broadcasts with real audio on the Music bus.
FILES: none (read-only).
STEPS: rebuild .so (A1 passed but do it anyway); launch host `godot-mono --headless --path . -- --host`,
capture `[host] ticket=...`; via MCP eval (GDScript, \n + TAB indentation, NO load() of
res://net/test_tone.wav) create a looping programmatic AudioStreamWAV, add it to an
AudioStreamPlayer on the Music bus, and play it.
VERIFY: host log shows `[cov-net] hb: pushed ... peers 1` (or peers 0 before join — record which).
Keep host running.

### C2 — Joiner receives
GOAL: second instance joins and receives audio.
FILES: none (read-only).
STEPS: launch `godot-mono --headless --path . -- --join <ticket>` (record PID).
VERIFY: joiner log shows `[net] auto-joined show` AND `[cov-net] rx: ... total N` with N>0
within 60s; host shows peers 1. If either line is absent, FAIL with both logs attached.

### C3 — Audio actually moves the stage
GOAL: Music bus frames reach the stage controller.
FILES: none (read-only).
STEPS: via MCP on the HOST, read `StageController.PollAudio()` frame count and `AudioTempo`
values (use only commands that exist; if not exposed, BLOCKED with exact need).
VERIFY: frame count > 0 and non-zero tempo detected.

### C4 — Stability + cleanup
GOAL: not flaky, no orphans.
FILES: none (read-only).
STEPS: repeat C1+C2 three times end to end; after each run kill ONLY your recorded PIDs.
VERIFY: all 3 iterations pass C2's criteria; `pgrep -a godot-mono` after cleanup shows only
processes that pre-existed your run.

---

## Phase D — visual & UX review (screenshots + objective checklist)

### D1 — Screenshot harness
GOAL: capture PNGs of live screens.
FILES: /tmp only (no repo writes).
STEPS: verify the user-data dir is `~/.local/share/godot/app_userdata/Change of Venue/`
(read `project.godot` config/name; adjust if different). Launch the game NON-headless
(`godot-mono --path .`, record PID). Via MCP eval, capture:
`get_viewport().get_texture().get_image().save_png("user://shot_<name>.png")`
then copy files to /tmp/cov_shots/. Navigate between screens via the UI commands the
MCP server actually supports (read its command list first; for anything not drivable
via MCP, use the game's own keyboard navigation and take the shot at each stop).
QUIT and kill your PID after capture.
VERIFY: PNGs exist and are >10KB (not black frames — a <10KB PNG is FAIL for that shot).

### D2 — Shot list (minimum)
1. mode-select screen
2. performer: lineup/booking screen
3. performer: stage HUD while broadcasting (ticket field visible)
4. viewer: join/paste-ticket flow
5. character customizer: every tab it has
6. settings screen: every tab it has
7. every venue (Dive Bar through Festival) with one performer staged
8. Festival venue at each quality preset

### D3 — UX checklist (objective, per screenshot; no taste judgments)
- No clipped or overlapping text labels.
- No placeholder text, "MISSING", empty strings, or lorem.
- Every visible button/mode is reachable (UI or keyboard nav) — record any you cannot reach.
- HUD readable: text contrast against the stage background sufficient to read at 1080p.
- Escape/back behaves consistently (opens settings/menu, never soft-locks).
- Ticket string visible and copyable during broadcast.
- No error/warning spam in the log during navigation (record any repeated lines).
VERIFY: a table: shot | criterion | PASS/FAIL + one-line evidence. FAIL items are REPORTED,
never fixed by this agent.

### D4 — UX triage
GOAL: consolidate D3 failures into fix tasks.
FILES: none (read-only).
STEPS: group failures by screen; for each, name the file that owns the screen
(grep the scripts/ for the control names seen in the screenshot flow).
VERIFY: a fix-task list: screen | issue | owning file | suggested minimal fix. NO code changes.

---

## Phase E — packaging

### E1 — README truth pass
GOAL: every documented command actually works.
FILES: none (read-only).
STEPS: run every command in README.md Build/Run sections verbatim in a clean shell.
VERIFY: all exit as documented; any mismatch is FAIL with expected vs actual.

### E2 — Release notes + version
GOAL: notes exist, version consistent.
FILES: `docs/RELEASE_NOTES.md` (create), `project.godot` (only if a version field exists —
if none, do not add one; note it instead).
STEPS: write RELEASE_NOTES.md summarizing: the four NetAudio fixes, P2P broadcast/join flow
(Phases A–C results), known issues from D3, and how to run. No marketing language.
VERIFY: file exists, references only verified results from earlier blocks.

### E3 — License sanity
GOAL: no license surprises.
FILES: none (read-only).
STEPS: `ls LICENSE*`; confirm LICENSE present and matches README claims; confirm no
AGPL/GPL files are bundled into the client distribution (server/ does not exist yet —
if it does by the time you run this, its AGPL headers must be intact).
VERIFY: report only; any mismatch is FAIL.

---

## Orchestration contract (for the driver, not the agents)

- Serial phases: A → B → C → D → E. Within a phase, parallelize only blocks with
  disjoint processes (never two Godot instances outside Phase C).
- Each dispatch = Global rules + Project facts + exactly ONE task block.
- Any BLOCKED report is handled by the orchestrator (fix the reference, re-dispatch).
  Agents never self-escalate beyond rule 4.
- Release-ready definition: A1–A4 PASS, B1–B3 PASS, C1–C4 PASS (all 3 iterations),
  D3 zero FAIL on the objective checklist (or all FAILs triaged into accepted known issues),
  E1–E3 PASS.
- If Phase C fails: the release is NOT ready. Do not proceed to D/E to "gather more data".
  Fix, then re-run C from scratch.
