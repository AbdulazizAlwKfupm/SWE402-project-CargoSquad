# Cargo Squad

A single-player, top-down industrial extraction slice built in Unity. Choose one of four survivors in the bunker, enter a newly seeded district, recover vulnerable cargo, and reach the helicopter. Recovered supplies are shared across the squad; health, armor and ammunition are saved per survivor.

**Final submission:** [Phase 3 report](docs/phase3/final_report.md) · [Demo plan](docs/phase3/demo_plan.md) · [Stability log](docs/phase3/bug_triage.md) · [Release checklist](docs/phase3/release_checklist.md).

## Play

Download the [Windows release-candidate ZIP](docs/phase3/delivery/CargoSquad-Phase3-Windows-RC.zip). Extract the entire archive, keep `CargoSquad_Data`, `UnityPlayer.dll` and the executable together, and launch `CargoSquad.exe`. Do not run it from inside the ZIP. The build, [fallback video](docs/phase3/delivery/CargoSquad-Phase3-Fallback.mp4), [Heavy gameplay clip](docs/phase3/delivery/Heavy-Gameplay.mp4) and checksums are included under `docs/phase3/delivery/`; test/profiling evidence is under `docs/phase3/evidence/`.

In the first-person bunker, walk into the chosen holographic head to deploy. Open the drawers to use recovered supplies. During deployment, follow **P** on the minimap to the main package, pick it up, and carry it into **H**, the helicopter extraction zone. The result screen returns to the bunker. Losing a survivor preserves the other survivors and shared supplies. Confirming a defeated-survivor restart or Reset All Progress starts a whole new game: all four profiles and shared resources reset. Cancel preserves everything; alive-survivor selection preserves progress. Read the confirmation before resetting.

The optional locked reserve room (**K**) requires four numbered code fragments. Gold markers **1–4** show remaining notes; **4!** identifies a code-carrying enemy when that variant is selected. Read digits by their slot number, not discovery order. Enter all four at the wall keypad. The reserve room is optional; **P → H** remains the main win condition.

## Controls

| Action | Keyboard / mouse | PlayStation-style controller |
|---|---|---|
| Move / bunker movement | WASD | Left stick |
| Aim / bunker look | Mouse / bunker mouse-look | Right stick |
| Fire | Left mouse | R2 |
| Sprint | Left Shift | L2 |
| Pick up / drop / interact | E | Square |
| Ability | Q | L1 |
| Reload | R | Triangle |
| Use packed healing / armor / ammo | 4 / 5 / 6 | Dpad up / right / down |
| Pause / settings | Esc | Options / Start |
| UI confirm / back | Click / Esc | Cross / Circle |

The pause menu contains volume and a controls reference. Controller tests use a simulated Input System device; physical controller verification remains a release check.

| Survivor | Role | Ability |
|---|---|---|
| Heavy | Slower, durable shotgun carrier | Collision-limited shoulder bash |
| Medic | Mobile electric stun weapon | Restore own stamina, capped at maximum |
| Scout | Fast, three-round SMG burst; 16-round production magazine | Timed cargo scan |
| Navy Soldier | Automatic rifle | Timed unlimited-ammunition overdrive |

## Open and build from source

1. Clone this repository once. For later updates use `git pull --ff-only` with a clean working tree.
2. In Unity Hub, open **`CargoSquad/`**, using **Unity 6000.3.22f1** with **Windows Build Support**.
3. Let packages/imports finish. Dependencies are pinned in `Packages/manifest.json` and `packages-lock.json` (URP 17.6.0, Input System 1.20.0, AI Navigation 2.0.15).
4. Open `Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity`, then Play. Preview scenes are for asset review.
5. Reproduce the non-development Windows x64 build from PowerShell:

```powershell
./tools/phase3/Validate-And-Build.ps1 -UnityEditor "C:/Program Files/Unity/Hub/Editor/6000.3.22f1/Editor/Unity.exe"
```

The build helper includes only the production scene and does not rewrite the project build-scene list or modify gameplay settings. Close Unity before command-line validation/building. Logs and generated artifacts stay in ignored directories. Optional `--phase3-audit` executable arguments run isolated QA only; normal launches do not instantiate the audit driver or override the player's save.

The validation script runs all Edit Mode tests and the production release Play Mode fixtures by default. `-FullPlayMode` also includes historical preview fixtures; their remaining test debt is documented in the Phase 3 stability log. Rendered animation fixtures need a normal Editor process, so the script uses batch mode only for Edit Mode/building.

## Team

| Member | Student ID | Main contribution areas (shared integration throughout) |
|---|---|---|
| Abdulaziz Alwarthan | 202160310 | Player/camera, cargo and mission integration; bunker persistence, selection, HUD, loot, puzzle and controller flows |
| Ali Aloryd | 202322750 | Combat, enemy AI/detection/tactics; survivor and monster models, rigs, animation, VFX and integration |
| Omar Alshehri | 202177130 | Modular industrial environment, seeded layout/navigation, lighting, room visibility and audio production/integration |

The Phase 1 visual benchmark is **The Ascent**, scoped to camera, industrial encounter readability and combat feedback. The delivered mission changes several proposal systems; [the report](docs/phase3/final_report.md) records these changes honestly.

## Repository and credits

`CargoSquad/Assets/_CargoSquad/` contains production assets/scripts/tests; `ArtSource/` retains editable art, provenance and review captures; `docs/` contains phase submissions; `CargoSquad/Docs/` contains detailed feature handoffs. See [ProjectLayout.md](CargoSquad/Docs/ProjectLayout.md).

Keep `.meta` files with their assets. Do not add `Library`, `Temp`, generated builds, personal saves, or restricted local art. CC0 enemy provenance is under `ArtSource/Enemies/*/PROVENANCE.md`, and sound licenses under `CargoSquad/Assets/_CargoSquad/Audio/Licenses/`. The ignored Dire Wolf Lite experiment is separate from the shipped CC0 pixel-wolf pipeline.

Use feature branches and a teammate-reviewed pull request for new delivery work. Review the known issues and delivery status before submission. Existing history is preserved; past direct-to-main commits are not represented as reviewed PRs.
