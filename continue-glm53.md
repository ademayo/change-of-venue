You are taking over **Change of Venue** (`/home/gus/Projects/Code/change-of-venue`) — a Godot 4.8 Mono (C#) + Rust 3D live music-stage showcase with P2P show streaming (`cov-net` over `iroh`).

Read `continue.md` first for historical context, then treat **this document as the authoritative roadmap and execution spec**. Execute **Phase 1 strictly in order** first. Do NOT jump into Phases 2–5 until Phase 1 is verified complete and the user greenlights the next phase.

---

## 0. Overall Project Architecture & North Star

**Product goal**: Performers configure lineups/venues and broadcast live audio over P2P (`iroh` QUIC + relays + LAN mDNS) while viewers walk around, proximity-chat (voice + text), and watch tempo-synced 3D performances — running smoothly on **mid-to-low-end hardware** (baseline target: integrated GPUs like Intel UHD 620 / Vega 8, 4-core laptop CPUs, 8 GB RAM, modest home upload links).

**Language & Engine Split (Target End State)**:
- **Rust GDExtension (`gdext` / `godot-rust`)**: Everything performance-critical, real-time, DSP/audio, networking, spatial math, or GC-sensitive that does NOT need C#.
- **C# (Godot Mono)**: UI/HUD orchestration, menus, character customizer, wardrobe/appearance catalogs, high-level game-mode state machine (`StageController.cs`, `CharacterCustomizer.cs`, `scripts/Appearance/*`).

---

## 1. Phase 1 — Finish & Ship `cov-net` MVP (EXECUTE NOW)

### Definition of Done (Phase 1)
1. **`.gitignore` fixed**: Add `net/target/` to `.gitignore` so Rust build artifacts do not pollute `git status` (currently ~2,600 untracked files).
2. **4 verified bugs in `scripts/NetAudio.cs` fixed** (discovered during E2E testing):
   - **Bug 1 — Infinite loop / 137% CPU freeze** (`scripts/NetAudio.cs:93-105`, `PollEvents()`): `while (ev != null)` never calls `ev = CovNet.PollEvent();` inside the loop, wedging the main thread on the first event (`peer_joined` / `joined`). Fix: re-poll at end of loop (`while (CovNet.PollEvent() is { } ev)`).
   - **Bug 2 — Half-speed / dropped audio frames** (`scripts/NetAudio.cs:223-233`, `Downmix()`): `AudioEffectCapture.GetBuffer()` returns `Vector2[]` where **each element is one stereo frame** (`X`=L, `Y`=R), NOT interleaved pairs (compare `StageController.PollAudio()` at line 1768). Fix: iterate `for (var i = 0; i < buffer.Length; i++) _mono[i] = 0.5f * (buffer[i].X + buffer[i].Y); return buffer.Length;`.
   - **Bug 3 — `InvalidCastException` for 3D peer audio** (`scripts/NetAudio.cs:149`): casts `((AudioStreamPlayer)player).GetStreamPlayback()` even when `player` is `AudioStreamPlayer3D`. Fix: pattern-match both `AudioStreamPlayer` and `AudioStreamPlayer3D` to get `AudioStreamGeneratorPlayback`.
   - **Bug 4 — `InvalidCastException` in `Leave()`** (`scripts/NetAudio.cs:52`): `foreach (AudioStreamPlayer p in _players.Values)` fails when any `AudioStreamPlayer3D` is present. Fix: `foreach (Node p in _players.Values) p.QueueFree();`.
3. **Clean baseline builds**:
   - `cargo build --release --manifest-path net/Cargo.toml`
   - `cargo test --manifest-path net/Cargo.toml --release`
   - `dotnet build ChangeOfVenue.csproj`
4. **Two-instance E2E audio + tempo sync verified (BEFORE removing Rust debug prints)**:
   - Game A (`godot-mono`) broadcasts (`BROADCAST`) and plays a looping tone on `"Music"` bus; Game B joins via `godot-mono --path . -- --join <ticket>`.
   - Verify concrete log proof: Game A `[cov-net] hb: pushed` increments with `peers 1`; Game B logs `[net] auto-joined show` + `[cov-net] rx: sources ... total <N>` (`N > 0`, increasing); Game B `AudioStreamGeneratorPlayback` feeds `"Music"` bus and `StageController.PollAudio()` / `AudioTempo` receives non-zero frames.
5. **Rust debug instrumentation stripped**:
   - Remove temporary debug statics and `eprintln!` blocks from `net/src/lib.rs`, rebuild `--release`, re-run `cargo test --manifest-path net/Cargo.toml --release` (0 errors, 0 new warnings).
6. **Broadcast ticket visible in HUD**:
   - In `scripts/StageController.cs`, show the active broadcast ticket in a read-only/copyable field in the HUD net panel (cleared/hidden on stop) alongside clipboard copy; verify `dotnet build ChangeOfVenue.csproj` exits `0`.
7. **Commit-ready tree**: Audit `git status --short` and pause for user confirmation before committing.

### Phase 1 Verified Ground Truth
- **Rust (`net/`)**: `net/src/lib.rs`, `net/src/bin/cov_viewer.rs`, `net/Cargo.toml`.
- **C#**: `scripts/CovNet.cs` (+ `.uid`, loads `res://net/target/release/libcov_net.so`, override `COV_NET_LIB`), `scripts/NetAudio.cs` (+ `.uid`), `scripts/StageController.cs`.
- **Runtime**: Binary is `godot-mono` (`godot` is absent). MCP server on Game A listens on `127.0.0.1:9090` (newline JSON; helper `/tmp/mcpshot.py`). Game B failing to bind `9090` is expected.
- **Exact Rust debug items to remove in Step 3 (`net/src/lib.rs`)**:
  - Statics (~L27–30): `dbg`, `dbg_last_print`, `rx_total`, `rx_last_print`
  - Temporary `[cov-net]` `eprintln!` + counter blocks (~L241, 244, 249, 285, 305–311, 501–507, 621, 630): `setup_conn`, `conns now`, `open_bi failed`, `conn closed event`, `rx:`, `hb: pushed`, `cov_net_host called`, `TICKET`. Review L625/L643 (`cov_net_host: {e}`, `cov_net_join: {e}`).

### Phase 1 Hard Constraints & Traps
1. **Order is mandatory**: Fix `NetAudio.cs` bugs and run E2E **BEFORE** stripping Rust debug prints (`TICKET`, `hb: pushed`, `rx:`).
2. **No local mDNS**: Multicast loopback fails between two local processes on this machine. Always test joins via ticket / `--join <ticket>`.
3. **Never share `AudioEffectCapture`**: `NetAudio` keeps its own capture at the END of `"Music"`; `StageController` keeps its own for tempo.
4. **Avoid MCP `eval` hang on `load("res://net/test_tone.wav")`**: Generate a looping `AudioStreamWAV` in GDScript (using newline/tab indentation, never C-style braces) or test with explicit 15s MCP / 30s process timeouts, and kill only the `godot-mono` PIDs you launched.
5. **Rebuild `.so` after every Rust edit**: Godot loads `net/target/release/libcov_net.so`.
6. **Scope**: Do NOT touch `docs/UI_DESIGN.md`. Do NOT stage `continue.md`, `continue-glm53.md`, or `assets/ui/candidates/*.import`.

### Phase 1 Step-by-Step Gates
Print exact command + decisive output before advancing each gate:
- **Step 1.1**: Add `net/target/` to `.gitignore`; fix the 4 bugs in `scripts/NetAudio.cs`; run `cargo build --release`, `cargo test --release`, and `dotnet build ChangeOfVenue.csproj`. Gate: all exit `0`.
- **Step 1.2 (E2E)**: Launch Game A (`>/tmp/cov_host.log 2>&1 &`), start show + `BROADCAST` via MCP `eval` on `/root/Main/StageController`, start looping programmatic `AudioStreamWAV` on `"Music"`, launch Game B (`godot-mono --path . -- --join <ticket> >/tmp/cov_viewer.log 2>&1 &`), wait 5–8s. Confirm `hb: pushed` with `peers 1` on A, `[net] auto-joined show` + `[cov-net] rx: ... total > 0` on B, and Music-bus playback/tempo path working. Kill launched PIDs. Gate: both RX and tempo verified.
- **Step 1.3 (Rust cleanup)**: Strip debug statics/`eprintln!` from `net/src/lib.rs`, rebuild `--release`, pass `cargo test --release` with 0 errors and 0 new warnings.
- **Step 1.4 (HUD ticket)**: Wire active broadcast ticket into `StageController.cs` net panel (matching `StyleField`/`BodyLabel`), verify `dotnet build ChangeOfVenue.csproj` exits `0`.
- **Step 1.5 (Audit)**: Inspect `git status --short` (confirm `net/target/` ignored), confirm with user whether to keep `net/test_tone.wav` (+ `.import`), re-run `cargo test --release` + `dotnet build`, list exact files ready to stage (`net/`, `scripts/CovNet.cs*`, `scripts/NetAudio.cs*`, `scripts/StageController.cs`, `.gitignore`). Ask before committing.

---

## 2. Phase 2 — Live Show & Viewer Experience (After Phase 1)

1. **Compressed Audio Transport (Opus over QUIC)**:
   - Currently `cov-net` streams raw `f32` PCM (~1.54 Mbps *per peer* at 48 kHz mono), which saturates consumer upload bandwidth with >3–5 viewers.
   - Encode show audio (64–96 kbps Opus, 20 ms frames) and voice (24–32 kbps Opus, DTX/VAD silence suppression) in Rust — ~15–50× bandwidth reduction + jitter buffer + packet-loss concealment (PLC).
2. **Viewer Mode & Proximity Voice**:
   - Listener-only viewer stage screen (no performer-setup chrome when watching a show).
   - Viewer walk-around movement + updating `AudioStreamPlayer3D` positions from peer transform updates.
   - Host-side distance gating / spatial interest management (do not relay voice packets to viewers outside hearing radius).
   - Route show audio cleanly through spatialized stage PA speakers (`AudioStreamPlayer3D`) while still tapping clean audio for `AudioTempo`.
3. **Host Music Source & Onboarding UX**:
   - In-game audio input / backing-track selector (system loopback / mic / local audio file) so broadcasting works out-of-the-box without external routing hacks.
   - Short-code / QR share option alongside raw iroh ticket.

---

## 3. Phase 3 — Mid-to-Low-End Hardware Optimization Plan

**Target hardware floor**: Intel UHD 620 / AMD Vega 8 integrated GPU, 4-core CPU, 8 GB RAM, 1280×720–1920×1080 display.
**Target frame budget**: ≤16.6 ms (60 FPS) on Medium, ≥30–60 FPS on Low with zero GC hitching.
**Rule**: Measure first (Godot Profiler / `RenderingServer` stats / frame-time CSV on UHD 620), then optimize highest-cost bottlenecks in order.

### 3A. Renderer & GPU Budget (Biggest win on UHD 620)
- **Renderer backend**: `project.godot` currently defaults to **Vulkan Forward+** (heavy on Intel UHD 620). Evaluate switching default or providing a launch/preset path for **Forward Mobile** (or **Compatibility / GLES3** fallback for older drivers lacking Vulkan 1.3+).
- **Graphics Quality Presets (`Low` / `Medium` / `High`, persisted in user config)**:
  - **Shadows**: Cap active shadow-casting lights to 1 directional key light on Medium, 0 or blob/baked shadows on Low; drop shadow atlas size (`2048` → `1024` Low / `2048` Med) and disable soft shadow filter cascades on Low. Audit `CharacterCustomizer.cs` (3 `DirectionalLight3D`s) and `StageController.cs` venue lights.
  - **Post-processing**: Disable SSAO, SSIL, SSR, SDFGI, volumetric fog, and glow on Low; keep glow/tonemap lightweight on Medium.
  - **Resolution & AA**: Expose 3D viewport resolution scaling (`0.67x` / `0.75x` / `1.0x`, FSR 1.0 or bilinear) and FXAA/Off vs MSAA (MSAA is expensive on integrated GPUs).
  - **Shaders** (`assets/shaders/`): Audit garment, hair, and instrument tint shaders for branchless math, minimal texture fetches, and no unnecessary alpha-blending overdraw.

### 3B. Asset, VRAM & Scene-Load Budget
- **Character GLBs are currently 18–19 MB each** (`assets/characters/{male,female}_{thin,built,big}.glb` ≈ 111 MB total; total `assets/characters/` = 200 MB, `assets/instruments/` = 63 MB, `assets/venues/` = 11 MB):
  - Generate **LOD0 / LOD1 / LOD2** meshes (and enable Godot auto-LOD / `visibility_range`) in the `blender/` pipeline so 6 performers + audience render minimal triangles at stage distance.
  - **Share & cache loaded resources**: Cache `PackedScene`, `Mesh`, `Texture2D`, and base `ShaderMaterial` instances across performers instead of duplicating textures/meshes per performer.
  - **Free unused garment meshes** on instantiated performers instead of merely hiding them (`Visible = false` still occupies scene/skeleton skinning overhead if left attached).
  - **Texture budgets**: Use VRAM compression (`VRAM Compressed` / BC7 / ETC2 / S3TC via `.import` settings, mipmaps enabled), cap character/instrument textures to 1024×1024 (512×512 on Low) and normal maps (currently 1.9 MB PNGs per outfit) to compressed formats.
  - **Audience / props**: Use `MultiMeshInstance3D` for crowd members, chairs, stage trusses, and lights to keep draw calls low (<150–250 draw calls/frame on Low/Med).

### 3C. CPU, Audio & Zero-GC Budget
- **Eliminate per-frame C# heap allocations** (eliminates .NET Gen0/Gen1 frame spikes):
  - `StageController.PollAudio()` (`scripts/StageController.cs:1767`): reuse a preallocated `float[]` buffer instead of `new float[data.Length]` every frame.
  - `NetAudio.SyncSources()` (`scripts/NetAudio.cs:110,164,168`): reuse `_alive`, `_popBuf`, `_stereoBuf` instead of allocating `new HashSet<int>()`, `new float[room]`, `new Vector2[n]` every frame per source; pass `(float[], int len)` to `CovNet.PushAudio`/`PushVoice` instead of slicing `_mono[..frames]` (which allocates a new array every call).
- **Performer animation scaling**: Profile `InstrumentPerformance.cs` (2,873 lines) across 6 active performers; add distance/LOD update throttling (e.g., 30 Hz bone updates for background/distant performers or audience) on Low preset.
- **Dev-only autoload gating**: Gate `mcp_interaction_server.gd` (TCP 9090 autoload) behind `OS.HasFeature("editor")` or an explicit `--mcp` CLI flag so release/low-end builds incur zero polling/socket overhead.

---

## 4. Phase 4 — Rust GDExtension (`godot-rust` / `gdext`) Architecture

Replace the raw C-ABI `cdylib` + C# `DllImport` bridge (`scripts/CovNet.cs` + `scripts/NetAudio.cs` hot loops) with a **native Rust GDExtension** for systems that do not require C# or benefit from zero-GC native execution.

### 4A. Rust GDExtension vs C# Boundary

| Subsystem | Target | Rationale |
|---|---|---|
| `cov-net` P2P (`iroh`, mDNS, framing, relay, room state) | **Rust GDExtension** (`CovNetNode`) | Eliminates C-ABI string/JSON marshaling and `CovNet.cs` P/Invoke glue; exposes typed Godot signals (`peer_joined`, `peer_left`, `chat_received`, `show_found`). |
| Audio streaming I/O + Opus codec + jitter/ring buffers | **Rust GDExtension** (`CovAudioStream` / `AudioStreamPlayback`) | Direct audio-thread pull/push with zero C# per-frame allocations, lock-free ring buffers (`ringbuf`/`rtrb`), native Opus encode/decode + PLC. |
| Tempo / Beat / Onset DSP (`scripts/AudioTempo.cs`) | **Rust GDExtension** (`AudioTempoAnalyzer`) | Runs FFT / spectral flux / autocorrelation off the main thread or zero-alloc on the Rust audio ring; exposes `bpm`, `confidence`, `beat_phase` properties/signals. |
| Spatial proximity gating & crowd `MultiMesh` updates | **Rust GDExtension** (`CrowdSim` / `ProximityRouter`) | Fast SIMD/contiguous-memory transforms and distance culling for large audiences on low-end CPUs. |
| Procedural instrument bone/IK math (`InstrumentPerformance.cs`, 2,873 LOC) | **Profile-gated** (C# now → Rust kernel only if profiling proves CPU bottleneck) | Avoid premature rewrite; port only hot kinematic/oscillator solvers if 6-performer frame time exceeds ~2–3 ms on target 4-core laptop. |
| HUD, menus, stage setup, chat UI (`StageController.cs` UI) | **Keep in C#** | Rapid UI iteration, low CPU cost, tightly coupled to Godot Control tree. |
| Character customizer & wardrobe catalogs (`CharacterCustomizer.cs`, `scripts/Appearance/*`) | **Keep in C#** | Event-driven (not hot-loop), easy to maintain and extend. |

### 4B. Crate & Godot 4.8 Integration Strategy
- **Workspace layout**: Convert `net/` into a Cargo workspace (or add a `rust/` workspace with crates `cov-net-core` [pure Rust, testable via `cargo test` without Godot], `cov-dsp` [tempo/Opus/ringbuf, pure Rust unit-tested], and `cov-gdext` [`cdylib` exposing Godot classes via `gdext`]).
- **Godot 4.8 compatibility check (CRITICAL)**: This project runs **Godot 4.8 stable Mono** (`Godot Engine v4.8.stable.mono`). Before writing `gdext` bindings:
  1. Check the latest `godot` (`gdext`) crate supported API level.
  2. If `api-4-8` is not yet built into `gdext`, use `gdext`'s `custom-json` feature against `godot-mono --headless --dump-extension-api` (or pin the closest compatible API level supported by Godot 4.8's backward-compatible GDExtension ABI) and verify loading via a `.gdextension` file at repo root.
- **Migration sequence (incremental, never big-bang)**:
  1. Keep `cov-net-core` + `cov-dsp` pure Rust with fast `cargo test --release` suites.
  2. Stand up minimal `cov-gdext` crate + `cov.gdextension` manifest and verify `godot-mono --headless` loads it cleanly with zero errors.
  3. Migrate `AudioTempoAnalyzer` first (smallest surface area, pure math, easy A/B test against `AudioTempo.cs`), then delete `scripts/AudioTempo.cs`.
  4. Migrate `CovNetNode` + native `AudioStreamPlayback` + Opus, rewire `StageController.cs` to Godot signals, then retire `scripts/CovNet.cs` and `scripts/NetAudio.cs`.
  5. Add `ProximityRouter` / `CrowdSim` as Phase 2/3 features land.

---

## 5. Phase 5 — Cross-Platform Packaging & Verification

- Build/release pipeline for Linux (`x86_64`), Windows (`x86_64`), and macOS (`arm64`/`x86_64`) GDExtension libraries mapped in `cov.gdextension`.
- Automated E2E harness (headless or xvfb two-instance join + audio + tempo verification + frame-time benchmark script).
- Real-LAN mDNS discovery test + NAT traversal / relay fallback stress test with multiple concurrent viewers.

---

## 6. Working Rules (Optimized for GLM 5.3 / GLM 5.3 Flash)

- **One phase, one gate at a time**: Never start Phase 2+ work while Phase 1 gates are incomplete.
- **Read targeted line ranges before editing**: Never guess Godot node paths, C# signatures, or Rust struct fields.
- **Bounded failure recovery**: If the same command or test fails twice, stop retrying blindly — inspect exact logs + source lines and state the root cause before making another edit.
- **Profile before optimizing**: In Phases 3 & 4, capture before/after numbers (FPS, frame time ms, draw calls, VRAM MB, bandwidth kbps, GC allocs/frame) for every optimization.
- **Keep `cov-net-core` and `cov-dsp` pure Rust**: Never tangle core protocol/DSP logic with Godot FFI types so `cargo test` stays sub-second and headless.
- **Report concisely**: `command → decisive output → next gate`.
