# Change of Venue

A 3D music-stage showcase game built with Godot and C#, with peer-to-peer show
broadcasting, proximity voice/chat, a LAN show browser, and a DAW streamer
plugin. Perform a show in Godot, invite viewers over the internet or the local
network, or stream a track from your DAW into the venue.

## Features

- **Two modes** — Performer (build a lineup and stage them) or Viewer.
- **P2P show streaming** — Opus-compressed "Music" bus audio over iroh (QUIC,
  hole-punched, relay fallback), with LAN show discovery over mDNS.
- **Crowd** — proximity voice, global/nearby chat, direct viewer-to-viewer mesh
  links, crowd monitor with minimap and voice-activity meters.
- **DAW plugin** — VST3/CLAP (`plugin/`) that streams a track's mix into a show.
- **Lineups & venues** — singers through DJs, Dive Bar to Festival, tempo-synced
  stage animation, character customization.
- **Settings** — display/audio/network/controls, persisted to `user://settings.json`.
- **MCP interaction server** — local TCP JSON automation on `127.0.0.1:9090`.

## Requirements

- Godot 4.8 (C# / .NET build), e.g. `godot-mono` on PATH
- .NET 10 SDK (`net10.0`)
- Rust stable + Cargo
- Optional: `cargo-nih-plug` for bundling the DAW plugin
- Optional: `python3` for the E2E script's MCP chat check

## Build

```bash
dotnet build ChangeOfVenue.csproj
cargo build --release --manifest-path net/Cargo.toml
```

Build the net library before launching Godot: the C# layer loads
`net/target/release/libcov_net.so` on Linux, `cov_net.dll` on Windows,
`libcov_net.dylib` on macOS (override with `COV_NET_LIB`).

## Run

```bash
godot-mono --path .                      # normal app
godot-mono --headless --path . -- --host # headless host: prints [host] ticket=...
godot-mono --headless --path . -- --join <ticket>
```

In the app: **PERFORMER** to build a lineup and press **BROADCAST** (ticket is
copied to the clipboard); **VIEWER** to paste a show code or use **FIND SHOWS
ON LOCAL NETWORK**. Settings are available from the mode screen, the stage HUD,
or Esc while walking. `--quality low|medium|high` overrides the saved preset.

Debug flags: `--leave` (after auto-joining, disconnect and rejoin once) and
`--settings-selftest` (settings round-trip check, prints `settings ok`).

### DAW plugin

```bash
cd plugin
CARGO_TARGET_DIR=../net/target cargo-nih-plug nih-plug bundle cov-plugin --release
# bundles into net/target/bundled/cov-plugin.clap and cov-plugin.vst3
```

Load the bundled plugin in a VST3/CLAP host, enter the show code and performer
name, enable **Stream**. The plugin worker resamples to 48 kHz, connects,
reconnects if the host restarts, and pushes show audio.

## Tests

```bash
cargo test --manifest-path net/Cargo.toml --release
CARGO_TARGET_DIR=../net/target cargo test --manifest-path plugin/Cargo.toml --release
godot-mono --headless --path . --quit
```

### E2E

```bash
tools/e2e.sh
```

Builds, runs the settings self-test, starts a headless host, joins a headless
viewer, waits for a show audio source (`show=True`), and asserts a chat
round-trip through the MCP `eval` command on port 9090. It only kills the
processes it starts and exits non-zero on failure. The second Godot instance
logs a non-fatal MCP port-in-use error and continues.

## Troubleshooting

- **No microphone input**: `project.godot` sets `audio/driver/enable_input`;
  check the OS grants microphone permission and pick the device in Settings.
- **MCP port already in use**: expected when running two instances (host and
  viewer); the second instance logs an error and continues.
- **Join fails**: the UI shows the category — `bad code`, `host unreachable`,
  `timeout`, or `relay unreachable`. Check the show code or the host's state.
- **LAN discovery finds nothing**: both machines must be on the same LAN with
  multicast enabled; use the copied show code otherwise.

## Project layout

```
Main.tscn                  Main scene (scripts/CharacterCustomizer.cs)
scripts/                   Gameplay scripts (stage, mesh audio, settings, crowd)
scripts/Appearance/        Appearance catalogues and tint helpers
net/                       cov-net Rust crate: iroh session, Opus, C ABI
plugin/                    cov-plugin Rust crate: nih-plug VST3/CLAP streamer
tools/e2e.sh               Headless two-instance E2E
assets/                    Models, textures, shaders, fonts, key art
blender/                   Scripts that generate models and textures
mcp_interaction_server.gd  Autoload TCP server (127.0.0.1:9090)
docs/                      Design docs, handoff/plan logs, release notes
```

## Docs

- `docs/UI_DESIGN.md` — "House Lights" palette, typography and art prompts.
- `docs/RELEASE.md` — release checklist, artifacts, known limitations, smoke test.
- `docs/THIRD_PARTY.md` — dependency and asset licenses.

## License

MIT — see `LICENSE`. Fonts are OFL-1.1 (`assets/fonts/*-OFL.txt`); third-party
dependencies are listed in `docs/THIRD_PARTY.md`.
