# Change of Venue

A 3D music-stage showcase game built with Godot and C#.

## Features

- **Two modes** — Performer (build a lineup and stage them) or Viewer.
- **Lineups** — assign performers to SINGER, ELECTRIC, ACOUSTIC, BASS, DRUMS, KEYS, DJ.
- **Venues** — Dive Bar, Club, Theater, Arena, Festival.
- **Character customization** — body/face, skin, hair, outfits, glasses/headphones, instrument tint.
- **Tempo-synced stage animation** — performers follow the beat detected on the "Music" audio bus.
- **MCP interaction server** — local TCP JSON command server for external automation.

## Requirements

- Godot 4.8 (C# / .NET build)
- .NET 10 (`net10.0`)

## Getting Started

Open `project.godot` in the Godot editor and run `Main.tscn` (the main scene), or build from the command line:

```
dotnet build ChangeOfVenue.csproj
```

## Project Layout

```
Main.tscn                  Main scene (runs scripts/CharacterCustomizer.cs)
scripts/                   Gameplay scripts (stage, performers, customization, audio tempo)
scripts/Appearance/        Appearance catalogues and tint helpers
assets/characters/         Character models, textures, garments, skins
assets/instruments/        Instrument models and textures
assets/venues/             Venue models and textures
assets/accessories/        Glasses, headphones, sunglasses
assets/shaders/            Garment, hair, instrument tint shaders
assets/fonts/              UI fonts
blender/                   Blender Python/JS scripts that generate models and textures
mcp_interaction_server.gd  Autoload TCP server (127.0.0.1:9090)
```

## MCP Interaction Server

`mcp_interaction_server.gd` is an autoload that listens on `127.0.0.1:9090` (localhost only) and accepts JSON commands over TCP for automated interaction with the running game.
