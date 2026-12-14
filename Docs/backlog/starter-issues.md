# Starter backlog (draft)

Draft issues for the first wave of contributors. Once approved, each `##` section becomes one GitHub issue: the heading is the title, the `Labels:` line becomes labels, and the rest is the body. Delete this file after the issues are created; the issue tracker is the source of truth from then on.

Sizes: S is about an evening, M a weekend, L more than a weekend.

---

## AI trains enough workers to mine every base it owns

Labels: area: ai, area: economy, type: bug, size: S, good first issue, status: ready

The enemy AI stops training workers at `GameConfig.enemyTargetWorkers` (8). Deposits take two workers each, so one main base needs about 16, and every expansion the AI builds after 5 minutes sits idle.

**Done when**
- [ ] The AI's worker target scales with its finished Command Halls (for example 2 per deposit near each hall, capped by a config value), instead of a flat 8.
- [ ] Easy can keep a lower cap (say 70%) so it stays beatable.
- [ ] Play a match on Normal for 8 minutes: the AI's natural expansion gets workers.

**Likely files:** `Scripts/AI/EnemyAI.cs`, `Scripts/Data/GameConfig.cs`, `Scripts/Economy/ResourceNode.cs` (deposit count near a hall).

## AI sends workers to a new expansion when it finishes

Labels: area: ai, type: feature, size: S, status: blocked

When a new Command Hall finishes, the AI should move surplus workers from saturated bases to it and rally new workers there. Blocked by "AI trains enough workers to mine every base it owns".

**Done when**
- [ ] Workers beyond 2 per deposit at the main move to the expansion when it completes.
- [ ] New workers from the expansion mine at the expansion.

**Likely files:** `Scripts/AI/EnemyAI.cs`.

## Make the AI harder by playing better, not by extra income

Labels: area: ai, type: design, size: M, status: needs design

Difficulty currently scales enemy income (Easy 0.85x, Hard 1.3x in `MatchSettings.EnemyIncome`) and attack timing. Proposal: Hard should get its edge from tighter build orders, better worker saturation, focus fire and retreating damaged units, with income bonuses only as a last resort. Discuss the approach in this issue before coding.

**Done when**
- [ ] A short written plan in this issue that the maintainer agrees with, split into follow-up issues.

## Check that the AI gets no head start

Labels: area: ai, type: bug, size: S, good first issue, status: needs triage

The enemy may be getting a head start early in the match. The game is paused on the start screen (`GameManager` sets timeScale 0 until the match starts), but `EnemyAI` uses its own timers and might act before or right as the match starts, and Hard gets +30% income from the first second.

**Done when**
- [ ] Compare both sides' crystals, workers and supply at 1:00 and 3:00 on Normal and write the numbers in this issue.
- [ ] If the AI is ahead for a reason other than its difficulty bonus, fix it.

**Likely files:** `Scripts/AI/EnemyAI.cs`, `Scripts/Core/GameManager.cs`, `Scripts/UI/HUD.cs` (`StartMatch`).

## Rig and animate the Worker

Labels: area: art, type: feature, size: M, help wanted, status: ready

Tripo's auto-rig failed on the Worker model (`Assets/_Game/Art/Units/Worker/Worker.fbx`), so it has no idle, walk or work animation. Rig it by hand (for example in Blender) or with any free tool whose licence allows use in a GPLv3 game, and add idle, walk and a mining loop.

**Done when**
- [ ] Worker plays idle, walk and mining animations in game, like Trooper and Ranger do.
- [ ] Animations are imported the same way as the other units (see `Editor/ModelImportSetup.cs` and `Tools/bl_export_anim.py`).
- [ ] The drill attachment (`Unit.UpdateDrill`) still lines up.

## Model the Barracks

Labels: area: art, type: feature, size: M, help wanted, status: ready

The Barracks is still built from primitives (`Building_Barracks.asset` has no `modelPrefab`). Make an original model that fits the style of the Command Hall and units: hard sci-fi, team-colour accents, readable from the RTS camera.

**Done when**
- [ ] A model (fbx or glb, under about 30k triangles) with textures in `Assets/_Game/Art/Buildings/Barracks/`, set as the Barracks' `modelPrefab`.
- [ ] Footprint matches the existing placement size so construction and pathing still work.
- [ ] Screenshot in the pull request. Concept sketches welcome in the issue first.

## Model the Foundry

Labels: area: art, type: feature, size: M, help wanted, status: ready

Same as the Barracks issue, for the Foundry (where walkers are built). Should look heavier and more industrial than the Barracks.

**Done when**
- [ ] Model and textures in `Assets/_Game/Art/Buildings/Foundry/`, set as the Foundry's `modelPrefab`, footprint unchanged, screenshot in the pull request.

## Model the Supply Depot

Labels: area: art, type: feature, size: S, good first issue, help wanted, status: ready

Same as the Barracks issue, for the Supply Depot. Small, simple and repeated a lot, so keep it low-poly and easy to read in groups.

**Done when**
- [ ] Model and textures in `Assets/_Game/Art/Buildings/SupplyDepot/`, set as the Depot's `modelPrefab`, footprint unchanged, screenshot in the pull request.

## Animate the Atlas Walker, Siege Wyrm and Sanctum Strider

Labels: area: art, type: feature, size: L, help wanted, status: ready

These three use procedural motion only. Rig and animate them (idle, walk, attack). Claim one unit at a time; say which in your claim comment, and a maintainer will split this issue.

## Replace placeholder sound effects

Labels: area: audio, type: polish, size: M, help wanted, status: ready

Every sound is synthesised in code by `Core/SoundFX.cs`. Replace the most frequent ones (gunfire, shell impact, beam, unit selected, construction complete, worker drilling) with recorded or designed sounds that are original or CC0. Keep the synthesised fallback for anything not yet replaced.

**Done when**
- [ ] Audio files in `Assets/_Game/Audio/`, with sources and licences listed in the pull request and README credits.
- [ ] `SoundFX` plays the clip when one is assigned, and the synthesised sound otherwise.
- [ ] Volume levels sit well together in a big fight.

## Add music

Labels: area: audio, type: feature, size: M, help wanted, status: needs design

A menu track and one or two in-game tracks, original or CC0/CC-BY. Agree on the mood in this issue first.

## Options menu: volume and graphics

Labels: area: ui, type: feature, size: M, status: ready

The pause menu has no options. Add an Options panel (from the start screen and pause menu) with master, effects and music volume, fullscreen/windowed, resolution and a quality preset, saved with `PlayerPrefs`.

**Likely files:** `Scripts/UI/HUD.cs`, `Scripts/Core/SoundFX.cs`, `Scripts/Core/MatchSettings.cs`.

## Show unit and building tooltips with costs

Labels: area: ui, type: polish, size: S, good first issue, status: ready

Hovering a build or train button should show the name, crystal cost, supply cost, build time, hotkey and a one-line description.

**Likely files:** `Scripts/UI/HUD.cs`, `Scripts/Data/UnitData.cs`, `Scripts/Data/BuildingData.cs`.

## Edit-mode tests for construction and economy rules

Labels: area: tooling, type: feature, size: M, status: ready

There are no automated tests. Add the Unity Test Framework with an EditMode test assembly covering the pure rules: `Construction.CanAfford`, supply cap with unfinished depots, `ResourceNode.Assign` (2 per deposit, 3 when full). Refactor only as much as needed to make them testable.

**Done when**
- [ ] `Assets/_Game/Tests/EditMode` with an asmdef, at least 5 passing tests, and instructions in CONTRIBUTING.md for running them.

## CI: compile check on pull requests

Labels: area: tooling, type: feature, size: M, status: needs design

Run a Unity compile and the EditMode tests on every pull request (for example with GameCI). Needs a Unity licence secret set up by the maintainer, so agree the approach here first. Must not run untrusted fork code with secrets.

## Repo hygiene: remove committed `__pycache__` and make `.mcp.json` portable

Labels: area: tooling, type: polish, size: S, good first issue, status: ready

`Tools/__pycache__/` is committed, and `.mcp.json` points to one machine's paths. Remove the cache, add `__pycache__/` to `.gitignore`, and replace `.mcp.json` with a documented example (`.mcp.example.json`) that each contributor copies.

## Decide the setting, factions and lore

Labels: area: design, type: design, size: L, status: needs design

Names like Trooper, Ranger and Command Hall are placeholders. We need an original setting: who is fighting over the crystal in Shardfall Basin, what the player's faction is called, and what a second faction could be. Pitch ideas in this issue (keep them clearly distinct from existing franchises). The maintainer picks a direction, which then goes into `Docs/design/setting.md` and follow-up renaming issues.

## Design a second faction

Labels: area: design, type: design, size: L, status: blocked

Blocked by "Decide the setting, factions and lore". A one-page design: economy twist, 5 to 6 units, buildings, and what makes it play differently.

## Second 1v1 map

Labels: area: maps, type: feature, size: L, status: needs design

The map builder only makes Shardfall Basin. Propose a second layout (sketch in this issue), then generalise `PrototypeSceneBuilder.Map.cs` so a map is defined by its own height function and expansion list, and add a map choice to the start screen.

## Multiplayer and WebGL: architecture proposal

Labels: area: netcode, type: design, size: L, status: needs design

Multiplayer and a browser build are deferred until the 0.2 skirmish is solid. This issue collects research for later: deterministic lockstep versus server-authoritative, Unity Netcode/Relay versus alternatives, what WebGL needs (no threads, fog render pass, build size). No code yet; a written comparison is the deliverable.

## Add a "How to play" page

Labels: area: docs, type: feature, size: S, good first issue, status: ready

A short `Docs/how-to-play.md` for new players: the economy loop, what each building and unit does, and a basic build order to beat Normal. Link it from the README.
