# Roadmap

Where the game is going, and how the work is split up so contributors don't step on each other.

The live list of tasks is the [issue tracker](https://github.com/Nokoff/Not-Starcraft-3/issues). Filter by `area:` label to see one workstream, and by `status: ready` to see what can be picked up now.

## Milestones

| Milestone | Goal | Status |
|---|---|---|
| **0.1 Prototype** | One faction, one map, AI opponent, single player. | Done (December 2026) |
| **0.2 Solid skirmish** | A full 1v1 against the AI that feels fair and finished: AI plays a real economy, every unit and building has a model and animation, no placeholder sounds, basic options menu, tests and CI. | Next |
| **0.3 Identity** | The game's own setting: factions, lore and names decided; a second faction designed and started; a second map. | Needs design |
| **0.4 Play together** | Multiplayer (lockstep or relay) and a browser (WebGL) build. | Deferred until 0.2 is done |

Big design questions (factions, lore, multiplayer architecture) are decided in issues labelled `type: design` before anyone builds them.

## Workstreams

Each workstream is an `area:` label and a set of folders. Most issues sit in one area. A pull request that edits files owned by another area should keep that part small and say why.

| Area label | What it covers | Main files |
|---|---|---|
| `area: economy` | Crystal gathering, workers, supply, costs, income | `Scripts/Economy/`, worker logic in `Scripts/Units/Unit.cs`, `Data/GameConfig.asset` (economy fields) |
| `area: combat` | Unit behaviour, weapons, projectiles, balance of units and buildings | `Scripts/Units/`, `Scripts/Core/Projectile.cs`, `Data/Unit_*.asset`, `Data/Building_*.asset` |
| `area: buildings` | Construction, placement, tech tree, training queues | `Scripts/Buildings/` |
| `area: ai` | Enemy AI: build orders, expansion, attacks, difficulty | `Scripts/AI/`, `MatchSettings.cs`, `GameConfig.asset` (enemy fields) |
| `area: maps` | Terrain, map layout, expansions, new maps | `Scripts/Editor/PrototypeSceneBuilder.Map.cs`, `Art/Environment/` |
| `area: ui` | HUD, menus, minimap, controls, camera, selection | `Scripts/UI/`, `Scripts/Control/` |
| `area: visuals` | Fog of war, effects, shaders, lighting, rendering | `Scripts/Core/FogOfWar.cs`, `Effects.cs`, `RingTint.cs`, `Assets/_Game/Shaders/` |
| `area: art` | Models, rigs, animations, textures | `Assets/_Game/Art/`, `Scripts/Editor/ModelImportSetup.cs`, `Tools/` |
| `area: audio` | Sound effects and music | `Scripts/Core/SoundFX.cs`, future `Assets/_Game/Audio/` |
| `area: netcode` | Multiplayer, determinism, WebGL build | New code; blocked on design |
| `area: tooling` | Tests, CI, build scripts, editor tools, repo hygiene | `Scripts/Editor/PrototypeSceneBuilder.cs`, `.github/`, `Tools/` |
| `area: design` | Factions, lore, names, game rules | `Docs/design/` (new) |
| `area: docs` | README, guides, screenshots | `*.md`, `Docs/` |

### Shared hotspots

A few files are touched by almost every feature. To avoid merge conflicts:

- **`Assets/Scenes/Prototype.unity`** is generated. Don't commit a regenerated scene unless the issue needs it, and rebase right before merging if you do.
- **`PrototypeSceneBuilder.cs`** (tech tree, materials, data assets) and **`HUD.cs`** are large. Keep edits localised; don't reorganise them as part of a feature.
- **`GameConfig.cs` / `GameConfig.asset`**: add new fields at the end of the relevant header section.

### Area leads

When an area has a regular contributor who knows it well, they can become its lead: they triage `area:` issues, mark them `status: ready`, and review pull requests in that area. Leads are listed in `.github/CODEOWNERS`. Until then, the maintainer (@Nokoff) covers every area.

## Known gaps (0.2 backlog)

The starter issues for these are drafted in [`Docs/backlog/starter-issues.md`](Docs/backlog/starter-issues.md).

- The AI stops at 8 workers, so its expansions never get mined properly (two per deposit would need about 16 per base).
- The AI's difficulty comes from income multipliers rather than better play.
- The Worker has no rig or animation (Tripo auto-rig failed). Atlas Walker, Siege Wyrm and Sanctum Strider use procedural motion only.
- Barracks, Foundry and Supply Depot are still built from primitives.
- All sounds are synthesised placeholders and there is no music.
- No options menu (volume, key bindings, graphics).
- No automated tests or CI.
- Factions, lore and the setting are undecided.
- Multiplayer and a WebGL build are deferred.
