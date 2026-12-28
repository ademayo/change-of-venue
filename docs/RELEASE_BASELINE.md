# Release Baseline — Phase 0 Inventory, Budgets, and Briefs

Evidence for RELEASE_PLAN.md Phase 0 (0.1–0.3) and the Phase 1.2 build baseline.
Proposed budgets in §2 need owner sign-off before venue, audio, and network tests
enforce them.

## 1. Experience Inventory (0.1)

Core path: launch → `PERFORMER OR VIEWER` → setup/viewer pane → join or
broadcast → stage or first-person venue → audio + chat + proximity voice →
leave.

| Area | Current state | Path / entry point | Decision |
|---|---|---|---|
| App shell | Godot 4.8 C#, 1280×800 viewport, canvas-items stretch, expand aspect. No `application/config/version`, no export presets in repo. | `project.godot`, `Main.tscn` | Repair: add version stamp and export presets in 8.3. |
| Screens | One script owns the whole app flow: Modes, Setup, Stage, Viewer, Edit Look, plus Settings overlay. | `scripts/StageController.cs` (`Screen` enum, `BuildUi`), `scripts/SettingsScreen.cs` | Repair: split into design system + per-flow packages (2.1–2.4). |
| Character editor | Separate scene controller reuses duplicated styling helpers (`StyleField`, `StylePrimaryButton`, etc.). | `scripts/CharacterCustomizer.cs`, `scripts/Appearance/` | Repair: fold styling into shared tokens (2.1). |
| Transport (Rust) | iroh QUIC P2P mesh, Opus Music bus, raw PCM voice, chat, position, mDNS LAN discovery, direct peer links. | `net/src/lib.rs`, C ABI via `scripts/CovNet.cs` | Retain; instrument in 1.4, relay in 5.4, quality in 4.1. |
| NetAudio bridge | Four verified fixes are in the tree (PollEvents re-poll, per-frame stereo downmix, 2D/3D playback pattern match, Node-safe `Leave`). | `scripts/NetAudio.cs`, pinned by `tests/test_netaudio_fixes.py` | Retain (package 1.1 already satisfied). |
| Audio capture/playback | `AudioEffectCapture` on `Music` bus (show) and `CovMic` bus (mic); generator playback per source; PTT key. | `NetAudio.cs`, `StageController.EnsureAudioBus/PollAudio` | Repair: two capture effects on the Music bus already intentional; harden in 4.1. |
| Audio tempo | `AudioTempo.cs` consumes captured frames from a Music-bus capture. | `scripts/AudioTempo.cs`, `StageController.PollAudio` | Repair: drive from shared audio clock (4.2–4.4), replace fixed BPM assumptions. |
| Venues | Five GLB sets: Dive Bar, Club, Theater, Arena, Festival, with procedural shell/lights/signs and per-venue scale arrays. | `assets/venues/*.glb`, `StageController.BuildShell/BuildStageLights/SpawnVenueSet` | Replace/rebuild per venue detail for 3.2–3.4; keep Arena/Festival as non-release scope. |
| Interactions | No environment interaction contract; viewer is walk-only with chat/PTT. | `StageController.BuildViewerController` | New in 3.5 / 5.2. |
| Proximity voice | Distance squared falloff, 3D player, per-peer position at 5 Hz, voice-activity meter. | `NetAudio.SyncSources`, `StageController` crowd panel | Retain; harden per-user mute/volume/zones in 5.1. |
| Ticketing/join | Show code (ticket string) paste, LAN discovery list, error categories, clipboard copy. | `StageController.BuildViewerPanel`, `CovNet.Join` | Repair: show list/details model in 2.2 and signed tickets later. |
| Settings | Persisted `user://settings.json`, device pickers, mic meter, quality presets via `--quality`. | `scripts/SettingsScreen.cs`, `SettingsData` | Retain; accessibility/onboarding pass in 2.4. |
| Automation/E2E | MCP TCP JSON server on `127.0.0.1:9090`; headless host/join flags; `tools/e2e.sh` two-instance check; settings self-test. | `mcp_interaction_server.gd`, `tools/e2e.sh` | Retain; extend for 2-instance proof and degraded transport. |
| Diagnostics | A few `GD.Print` lines plus four `[cov-net] announce failed` prints; no counters or structured events. | `net/src/lib.rs`, `NetAudio.cs`, `StageController.cs` | Replace with counters/structured events in 1.4. |
| Website | None in repo. | — | New in Phase 6. |
| DAW plugin | nih-plug CLAP/VST3 streamer, 48 kHz resample, reconnect. | `plugin/` | Retain; admission ticket in 5.3 (plan). |
| Docs | Release checklist, notes, third-party notices, UI design tokens. | `docs/` | Retain; expand for 8.5. |
| CI | Linux + Windows build, net/plugin tests, Godot import/selftest, two-instance E2E. | `.github/workflows/ci.yml` | Retain; add package/manifest checks in Phase 6/8. |

No retained feature is left without a package; the old `.swarm/plan.md`
monetization/control-plane phases map to non-blocking Phase 7 seams.

## 2. Release Targets and Budgets (0.2) — Proposed

| Item | Proposed budget |
|---|---|
| Supported desktop platforms | Linux x86_64 (Ubuntu 22.04+ class), Windows 10/11 x86_64. macOS and others unadvertised. |
| Minimum hardware | 4-core CPU, integrated GPU with Vulkan, 8 GB RAM, stereo 48 kHz output. |
| Resolution / UI scale | 1280×720 and 1920×1080 at 100% and 150% UI scale; one 21:9 sample at 100%. |
| Participants | 8 concurrent in direct P2P for release tests; larger counts only after soak evidence. |
| Frame time | 60 fps target, p95 frame time ≤ 20 ms (16.7 ms budget + 3.3 ms headroom) on minimum hardware, worst-case venue view. |
| Memory | ≤ 4 GB RSS per instance at 8 participants. |
| Download size | ≤ 500 MB packaged desktop build including assets and Rust library. |
| Audio sync | p95 cue-to-audio error ≤ 120 ms under standard impairment; ≤ 50 ms cumulative drift over 10 minutes clean. |
| Network profiles | Clean (LAN/loopback); standard impairment: 80 ms RTT, 20 ms jitter, 1% loss; severe: 200 ms RTT, 60 ms jitter, 5% loss, 5 s disconnect. |
| Reconnect | Session visible again within 15 s after a 5 s disconnect; no permanent silence or duplicate player. |
| Jitter buffer | ≤ 250 ms target depth, never grows without bound across a 10-minute run. |

## 3. Design Briefs (0.3)

### Visual identity
"House Lights": gig-poster roadhouse / supper club. Deep bottle-green ink
(#0F211C), cream type (#F2E9D8), tomato stage gel (#F47049) and chalk-blue spot
gel (#8FC7E8), paper grain, slab display type (Alfa Slab One) over Fira Sans.
Motif: marquee bulbs, ticket stubs, and stage-light framing applied sparingly.
No neon gradients, no glass everywhere, no dashboard clutter. Tokens and copy
rules live in `docs/UI_DESIGN.md`; 2.1 turns them into code.

### Venue themes
- **Dive bar — The Rusty Tap:** intimate worn room, small stage, bar with
  stools, booths, pool/dart corner, practical amber lights, cables and wall
  wear. Tight proximity voice, short sightlines.
- **Theater — The Orpheum:** formal stage framing, velvet curtains, seating rows
  with clear aisles, foyer cue, controlled architectural lighting.
  Front-of-house vs back-of-house hierarchy.
- **Club — The Blue Room:** larger high-energy room, DJ/live focal point, dance
  floor, booth/bar zones, controlled dynamic lighting and haze within budget.
  Reactive effects follow the shared audio timeline, never a fixed BPM.

### Audio behavior
Show audio is a stereo Music bus streamed with Opus at a negotiated fixed
sample rate; each remote source has its own generator on its own bus. Audience
voice is 3D, distance-attenuated, and distinct from stage audio. Animation and
lighting schedule against the shared audio clock, with early/on-time/late/
missed event policies; cosmetic load never blocks audio. No assumption of a
constant BPM: beat-reactive motion requires explicit cues or confident tempo
estimation, else falls back to energy/envelope motion.

### Accessibility
Keyboard focus rings visible on every control (2 px #8FC7E8), full keyboard
operation of join/settings/leave, readable contrast per UI_DESIGN.md, UI scale
up to 150%, captions/textual announcements for important state, error text that
names the cause and next step, no reliance on color alone.

### Copy tone
Plain, functional venue language. Titles name the screen; descriptions say what
the control does. No slogan pairs, rhetorical questions, or roadmap promises in
the product UI. Errors are short, specific, and actionable (e.g. "Join failed:
host unreachable — check the show code or the host's connection").

## 4. Phase 1.2 Baseline Evidence

Run on 2026-12-28 in this checkout, with project-local Rust toolchain
(`RUSTUP_HOME=$PWD/.rustup CARGO_HOME=$PWD/.cargo`) and
`NUGET_PACKAGES=/tmp/nuget-packages`:

| Check | Result |
|---|---|
| `cargo build --release --manifest-path net/Cargo.toml` | Pass, 0 warnings. |
| `cargo test --manifest-path net/Cargo.toml --release` | 9 pass, 1 fail: `tests::discovery_show_lost_after_host_drops` — "browser never discovered host via mDNS". Environment-related (no multicast LAN in this sandbox); reproduced before any change. |
| `dotnet build ChangeOfVenue.csproj` | Pass, 0 errors, 27 warnings (mostly CS8618 in `CharacterCustomizer.cs`). |
| `tests/test_netaudio_fixes.py` (run directly, pytest not installed) | 9/9 pass after fixing a broken assertion in `test_downmix_returns_frame_count_and_clamps_to_mono_capacity` (it asserted `Math.Min` appeared before `cap.GetBuffer(`; the clamp is an argument to `GetBuffer`). |

Not run yet in this environment: plugin crate tests, Godot import/self-test,
two-instance E2E, degraded-network tests. The mDNS test failure is recorded as a
pre-existing environment failure and blocks 1.3 verification until reproduced on
a LAN-capable machine or with the LAN-only mDNS path mocked.
