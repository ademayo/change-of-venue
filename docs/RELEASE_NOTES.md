# Change of Venue — Release Notes

Verified on the current tree (headless + non-headless runs on this machine).
Version fields: `net/Cargo.toml` 0.1.0, `plugin/Cargo.toml` 0.1.0.
`project.godot` has no `application/config/version` field, so no app version is
stamped.

## NetAudio fixes

`scripts/NetAudio.cs`, pinned by `tests/test_netaudio_fixes.py`:

1. `PollEvents()` re-polls `CovNet.PollEvent()` as the `while` condition, so
   events are drained to completion instead of reading one event once.
2. `Downmix()` averages each stereo `Vector2` frame (`0.5f * (X + Y)`) and
   returns the frame count clamped to `_mono` capacity; callers guard on
   `frames > 0` / break on `<= 0` (no interleaved-frame misread, no buffer
   overrun, no infinite mic loop).
3. `GetStreamPlayback()` pattern-matches both `AudioStreamPlayer` and
   `AudioStreamPlayer3D`, so 3D voice players no longer throw
   `InvalidCastException`.
4. `Leave()` frees every player through `Node`, so mixed 2D/3D player entries
   do not fail on cast.

## Two-instance vertical slice E2E (plan 1.3)

`tools/e2e.sh` keeps the settings self-test and chat round-trip, and now proves
the ticket-joined two-instance slice from logs and counters:

- Viewer runs through `tests/e2e_probe.gd` (the host owns MCP port 9090), which
  prints bounded `[e2e-probe]` status lines for its own process.
- `tests/e2e_checks.py` asserts ticket-only join (`[net] auto-joined show`,
  `[net] source ... show=True`), host peer discovery (`LIVE · 1 LISTENER`), and
  sustained liveness/heartbeat (host listener and viewer received-frame counter
  keep increasing across a >=1 s window and after chat). `cov-net` has no
  separate heartbeat message; the test treats sustained listener presence plus
  continuous received-frame growth as the liveness proof.
- Received-audio counters on B (`NetAudio.ShowReceivedFrames` /
  `ReceivedFrames`, incremented on nonzero `CovNet.PopAudio`) increase while the
  show source is playing; the host and viewer Music buses stay above -60 dB and
  both report nonzero `CurrentBpm` / `TempoConfidence` from their Music capture.
- `AudioEffectCapture` isolation: host Music bus has two distinct captures
  (tempo + broadcaster), viewer Music bus has one local capture, and no capture
  instance is shared between the two PIDs.
- Both processes are shut down cleanly (host via MCP `get_tree().quit(0)`, viewer
  via `--e2e-stop`), with explicit wait timeouts and a cleanup trap that only
  kills PIDs started by the script; shutdown exit codes and stop logs are
  asserted. `XDG_DATA_HOME` is redirected into the temp dir so settings writes
  are isolated and writable.

`scripts/NetAudio.cs` gained only the public `ReceivedFrames` /
`ShowReceivedFrames` counters (reset in `Leave()`) and one first-burst
`[net] show audio ...` log line; transport behavior is unchanged.

## P2P broadcast / join flow

Phase A (static gates): `net` builds with 0 warnings and 10/10 tests pass; C#
builds with 0 errors; `plugin` builds with 0 warnings; no TODO/FIXME/HACK and
no secrets in the diff.

Phase B (single instance): headless boot + MCP round-trip works; chat message
appears in chat state (`[chat] ...`); toggling V-SYNC persisted to
`user://settings.json`; customizer outfit change saved to
`user://character.cfg`; `--quality low|medium|high` logged
`[quality] preset=<q>` and exited 0.

Phase C (two-instance E2E, 3/3 repeats + initial run): host prints
`[host] ticket=...`; joiner logs `[net] auto-joined show` and
`[net] source slot=0 ... show=True`; host shows 1 listener; host
`StageController` detects show audio (`CurrentBpm` ~86.37,
`TempoConfidence` ~1.0 from a 440 Hz programmatic loop on the Music bus).
`tools/e2e.sh` exits 0.

Note: the `[cov-net] hb: pushed ...` / `[cov-net] rx: ... total N` debug lines
named in the swarm prompt were removed from `net/src/lib.rs` in commit
`5c67237`; this run verified the same facts via the existing `[net]` lines,
MCP HUD readback (`LIVE · 1 LISTENER`) and the host tempo readback.
`StageController.PollAudio()` is private; frame delivery is verified through
`CurrentBpm`/`TempoConfidence` and the public `TempoUpdates` counter, which
increments when stage actors receive a tempo update. The test tone is gated at
2 Hz so periodic onsets keep the tempo estimator's confidence nonzero.

Known waiver (package 1.3): cov-net has no dedicated heartbeat message. Liveness
is verified as sustained listener presence plus continuously increasing viewer
receive frames over a bounded window. Owner: transport; user impact: a stale
peer is detected by connection/source teardown rather than a heartbeat timeout;
fix milestone: Phase 1.4 diagnostics or Phase 4.1 transport hardening.

## Known issues (from the visual/UX review)

- Performer stage HUD: the full show code wraps in the bottom-left net panel
  and its last line is hidden behind the chat row. The code is still copied to
  the clipboard on broadcast (`scripts/StageController.cs`).
- Viewer join screen: the `VIEWER // JOIN A SHOW` panel overlaps the
  `RANDOMISE` / `SAVE CHARACTER` buttons and summary line of the wardrobe
  sidebar (`scripts/StageController.cs`, `scripts/CharacterCustomizer.cs`).
- Viewer stage HUD: host controls (`JOIN`, discovered-show list, `CROWD`,
  `EDIT LINEUP`) remain visible after joining as a viewer; the `JOIN` button has
  its text field hidden and is therefore inert (`scripts/StageController.cs`).
- Performer stage POV: the camera looks out from inside the front audience
  rows, so large dark capsule silhouettes fill the frame and hide the venue
  set (`scripts/StageController.cs`, `SpawnAudience`/`BuildStageScene`).
  Viewer POV renders the venue and performer correctly.
- Customizer: the character is shown from behind in performer look editing
  (`scripts/CharacterCustomizer.cs`).
- Escape only opens Settings on the viewer stage; on the performer stage it
  does nothing (the HUD `SETTINGS` button is available) (`scripts/
  StageController.cs`, `_Input`).
- No error/warning spam was logged during screenshot navigation.

## How to run

```bash
dotnet build ChangeOfVenue.csproj
cargo build --release --manifest-path net/Cargo.toml
godot-mono --path .                              # normal app
godot-mono --headless --path . -- --host         # prints [host] ticket=...
godot-mono --headless --path . -- --join <ticket>
```

Tests:

```bash
cargo test --manifest-path net/Cargo.toml --release                  # 10 passed
CARGO_TARGET_DIR=../net/target cargo test --manifest-path plugin/Cargo.toml --release  # 4 passed
godot-mono --headless --path . --quit
tools/e2e.sh                                                         # exit 0
```

DAW plugin bundling (`cd plugin && CARGO_TARGET_DIR=../net/target
cargo-nih-plug nih-plug bundle cov-plugin --release`) exits 0 and writes
`net/target/bundled/cov-plugin.clap` and `cov-plugin.vst3` (cargo-nih-plug
0.1.0 installed from the pinned nih-plug rev `de42101`). Plain
`cargo build --release --manifest-path plugin/Cargo.toml` also succeeds.

MCP automation listens on `127.0.0.1:9090` (dev/editor builds only).
