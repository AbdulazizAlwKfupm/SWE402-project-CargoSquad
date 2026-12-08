# Cargo Squad development handoff

This snapshot records the workspace after Animation Task 3. Start with the working tree as delivered. Animation Task 4 is the next planned animation task and needs a fresh visual check before implementation.

## 1. Current project state

- Repository: `C:/kfupm/T261/SWE402/SWE402-project-CargoSquad`
- Unity project: `CargoSquad/`. Unity 6.3 LTS (`6000.3.22f1`), URP 17.3.0.
- Production scene: `CargoSquad/Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity`.
- Branch: `main`. HEAD and the local `origin/main` tracking ref are both `7be1d38ab6f292082356ad7c7e4af5f05a272b3c`. The remote was last fetched during the verified integration. This handoff did not fetch.
- At the start of this handoff, Git reported 55 modified tracked files, 218 untracked entries, no staged changes, and no conflicts. This report adds one documentation file. Counts include local review and tooling files.
- `6c6ebd4` is the earlier pushed survivor integration and VFX commit. The working tree also contains completed work from later tasks. Keep it intact.
- The latest teammate commit, `7be1d38` (`Polish industrial rooms and survivor audio`), adds Scout and Navy Q audio and occupied-room roof/wall fading.
- The teammate updated the Warehouse, Storage Shed, and Air Operations (`ExtractionSupport.prefab`), retaining authored collisions, placement contracts, and existing gameplay. See [EnvironmentAudioPolish.md](../CargoSquad/Docs/EnvironmentAudioPolish.md).

### Recovery

- Verified backup: `C:/kfupm/T261/SWE402/CargoSquad_Backups/CargoSquad_20261208_161352_759719`.
- The backup records 2,758 SHA-256-verified source files, Git state, binary diffs, and recovery instructions in `RECOVERY.txt`. After fast-forwarding, all 2,750 non-incoming files covered by the comparison matched it.
- This backup predates Animation Task 3. The latest recoil changes and captures are in the current working tree.
- Previous backups and stashes remain available. The fast-forward to `7be1d38` required no stash or conflict resolution.

## 2. Completed work

### Production survivors

| Survivor | Weapon and aiming | Q ability |
|---|---|---|
| Heavy | Shotgun, pellet spread, authored weighty shot recoil, shell-by-shell reload | Shoulder Bash with orange streaks and impact dust |
| Medic | Electric stun pistol, one shot per click, 45° cone, 4 m reach | Stamina restore with subtle teal particles only |
| Scout | Suppressed three-round SMG burst, 20° cone, 4.5 m reach | Runtime cargo scan, 20 m radius, 3 m identification, 5 s duration, 15 s cooldown, gold direction arc and resource icons |
| Navy | Automatic rifle, straight aim line, additive recoil | Five-second unlimited ammo, cyan rifle glow, activation and expiry feedback |

- The actual bunker deploys the four pixelated rigs through the existing production player. Heavy and Medic use the approved visual prefabs in the scene. Scout and Navy use gameplay variants.
- Production owns input, movement, health, ammo, cooldowns, and cargo physics. The visual rig owns poses, independent weapon alignment, hand IK, muzzle, and weapon stowing.
- The cargo interaction commits pickup/drop through the existing interactor. The visible pickup stays at the ground during holster and then lifts to the carry socket. Retrieval follows the drop animation.

### Rendering and VFX

- Balanced Cinematic uses the dedicated profile: ACES, +0.10 EV, +12 contrast, −10 saturation, bloom 0.60 intensity / 1.00 threshold / 0.70 scatter.
- The deployed camera uses SMAA High and the shared PC renderer at render scale 1.0. Shared SSAO is unchanged. The red low-health vignette is independent. Fog is disabled.
- Parts 1–3: surface-sensitive impacts, four distinct muzzle effects, and survivor Q presentation.
- Parts 4–5: wolf, armored, and acid-spitter attack, hit, and death effects wired to the dynamic encounter prefabs.
- Part 6: pixel survivor damage flashes, contact particles, red direction arc, and controlled heavy-hit feedback.
- Part 7: successful cargo pickup/drop dust and delivery ring, scan pulse, and particles.
- Part 8: grounded helicopter downwash, seeded steam, sparks, dust, and debris. Downwash uses the existing mission-active rotor signal. The helicopter has no landing/takeoff animation states.
- Part 9: matching 1080p Editor render snapshots for seeds 101 and 202. Approved effects averaged 13.42 ms and 11.70 ms respectively. Some frames exceeded 16.67 ms. Standalone performance and live combat spikes were outside that measurement.

### Cargo damage and animation Tasks 1–3

- Acid glob impacts use the existing `CargoInteractor.ApplyCarriedImpact` path when the hit lowers survivor health. `Cargo Acid Damage` is 8 on the glob prefab, with zero grip loss. The existing 14 HP unarmored hit and visual-only stain remain intact.
- Task 1 keeps both hands on the crate during the carry flinch. Transfer hits use a head-only flinch. The transfer state and weapon attachment continue without restarting.
- Task 2 preserves normalized Walk/Run phase and uses a controlled Walk backpedal while aiming. Carry cadence starts at 0.80×, caps normal loaded walking at 2.75 cycles/s, and applies another 4% reduction for heavy cargo. Foot placement extends the existing steps. Gameplay speeds are unchanged.
- Task 3 uses one additive pulse per real Scout/Navy shot while keeping the aim pose. Heavy and Medic retain their authored one-shot clips. The rapid-fire offset is removed before IK evaluation and cleared at holster, death, or disable/reset.

## 3. Code and assets

Paths in this section are repository-relative.

### Production wiring and shared rig

- `CargoSquad/Assets/_CargoSquad/Characters/Shared/Visuals/ScoutReconVisual.cs` — shared driver for all four rigs. Start here for locomotion, cargo transfer phases, hand/foot IK, hit flinch, and recoil.
- `CargoSquad/Assets/_CargoSquad/Characters/Shared/Visuals/SurvivorVisual.cs` — production visual wrapper and legacy fallback.
- `CargoSquad/Assets/_CargoSquad/UI/Scripts/CharacterSelection.cs` and `CargoSquad/Assets/_CargoSquad/UI/Scripts/BaseCharacterSelection.cs` — selection and visual deployment.
- `CargoSquad/Assets/_CargoSquad/Missions/Scripts/Bunker/BunkerSession.cs` — bunker state and deployment lifecycle.
- `CargoSquad/Assets/_CargoSquad/Characters/Shared/Player/PlayerController.cs` and `CargoSquad/Assets/_CargoSquad/Characters/Shared/Player/PlayerAudio.cs` — actual movement and audio integration.

### Survivor prefabs, rigs, controllers, and clips

| Survivor | Review prefab | Rig with imported animation clips | Animator controller |
|---|---|---|---|
| Heavy | `CargoSquad/Assets/_CargoSquad/Characters/Survivors/Heavy/Prefabs/HeavySoldier_Review.prefab` | `CargoSquad/Assets/_CargoSquad/Characters/Survivors/Heavy/Models/HeavySoldier_Review.fbx` | `CargoSquad/Assets/_CargoSquad/Characters/Survivors/Heavy/Animations/HeavySoldier_Review.controller` |
| Medic | `CargoSquad/Assets/_CargoSquad/Characters/Survivors/Medic/Prefabs/FieldMedic_Review.prefab` | `CargoSquad/Assets/_CargoSquad/Characters/Survivors/Medic/Models/FieldMedic_Review.fbx` | `CargoSquad/Assets/_CargoSquad/Characters/Survivors/Medic/Animations/FieldMedic_Review.controller` |
| Scout | `CargoSquad/Assets/_CargoSquad/Characters/Survivors/Scout/Prefabs/Scout_Recon_Review.prefab` | `CargoSquad/Assets/_CargoSquad/Characters/Survivors/Scout/Models/Scout_Recon.fbx` | `CargoSquad/Assets/_CargoSquad/Characters/Survivors/Scout/Animations/Scout_Recon.controller` |
| Navy | `CargoSquad/Assets/_CargoSquad/Characters/Survivors/NavySoldier/Prefabs/NavySoldier_Review.prefab` | `CargoSquad/Assets/_CargoSquad/Characters/Survivors/NavySoldier/Models/NavySoldier_Review.fbx` | `CargoSquad/Assets/_CargoSquad/Characters/Survivors/NavySoldier/Animations/NavySoldier_Review.controller` |

- Production variants: `CargoSquad/Assets/_CargoSquad/Characters/Survivors/Scout/Prefabs/Scout_Gameplay.prefab` and `CargoSquad/Assets/_CargoSquad/Characters/Survivors/NavySoldier/Prefabs/NavySoldier_Gameplay.prefab`.
- Review scenes are `HeavySoldier_Review.unity`, `FieldMedic_Review.unity`, `Scout_Recon_Review.unity`, and `NavySoldier_Review.unity`, all under `CargoSquad/Assets/_CargoSquad/Scenes/Preview/Survivors/`.
- Clip subassets are in the FBXs. Inspect each adjacent `.fbx.meta` for import ranges and loop flags, and the controller for layer assignments. Keep the existing GUIDs and clip IDs.
- Blender sources:
  - `ArtSource/Characters/Survivors/Heavy/Blender/HeavySoldier_Review.blend`
  - `ArtSource/Characters/Survivors/Medic/Blender/FieldMedic_Review.blend`
  - `ArtSource/Characters/Survivors/Scout/Blender/Scout_Recon.blend`
  - `ArtSource/Characters/Survivors/NavySoldier/Blender/NavySoldier_Review.blend`

### Weapons, Q, cargo, and environment

- `CargoSquad/Assets/_CargoSquad/Combat/Scripts/PlayerWeapon.cs` — authoritative firing, burst cadence, ammo, reload, muzzle origin, hit resolution, and successful-shot event.
- `CargoSquad/Assets/_CargoSquad/Combat/Scripts/WeaponDefinition.cs` — weapon balance data schema. The production definitions live under each survivor’s `Weapons/` folder.
- `CargoSquad/Assets/_CargoSquad/Characters/Shared/Player/CharacterAbility.cs` — production Q input, cooldowns, and ability routing.
- `CargoSquad/Assets/_CargoSquad/UI/Scripts/CargoScannerDisplay.cs` — production scanner HUD. Review input and effects are separate from production ownership.
- `CargoSquad/Assets/_CargoSquad/Characters/Shared/Visuals/ReviewMuzzleFlash.cs`, `ReviewAbilityEffects.cs`, and `PixelSurvivorDamageFeedback.cs` in the same folder — reused visual components despite their legacy review names.
- `CargoSquad/Assets/_CargoSquad/Cargo/Scripts/CargoInteractor.cs`, `CargoCarrySocket.cs`, `CargoItem.cs`, and `CargoCondition.cs` in the same folder — authoritative item, condition, and obstruction state.
- `CargoSquad/Assets/_CargoSquad/Missions/Scripts/CargoExtraction.cs` and `CargoSquad/Assets/_CargoSquad/Missions/Scripts/ExtractionMarker.cs` — delivery resolution and presentation.
- `CargoSquad/Assets/_CargoSquad/Environment/IndustrialExpansion/Scripts/SeededMapGenerator.cs`, `RoomWallOcclusion.cs`, `IndustrialAtmosphereVfx.cs`, and `IndustrialSoundscape.cs` in the same folder — layout and environmental presentation.
- `CargoSquad/Assets/_CargoSquad/Settings/PostProcessing/CargoSquad_Cinematic_Industrial.asset` — approved profile.

### Monster architecture and future AI investigation

- `CargoSquad/Assets/_CargoSquad/Characters/Shared/AI/EnemySpawnDirector.cs` — dynamic encounter spawning. `EnemyNavigation.cs` in the same folder initializes navigation.
- The director uses `WolfEncounter.prefab`, `ArmoredEncounter.prefab`, and `SpitterEncounter.prefab` under `CargoSquad/Assets/_CargoSquad/Characters/Shared/AI/Encounters/`. Inspect these instances when investigating production behavior.
- `CargoSquad/Assets/_CargoSquad/Characters/Enemies/MutatedWolf/Scripts/MutatedWolfAI.cs` — chase, bite state, and contact timing.
- `CargoSquad/Assets/_CargoSquad/Characters/Enemies/ArmoredCreature/Scripts/ArmoredCreatureAI.cs` — pursuit, swipe, smash, and state-to-Animator routing.
- `CargoSquad/Assets/_CargoSquad/Characters/Enemies/AcidSpitter/Scripts/AcidSpitterAI.cs` and `AcidGlob.cs` in the same folder — ranged/melee state, projectile launch, and projectile contact. Projectile prefab: `CargoSquad/Assets/_CargoSquad/Art/PixelAcidSpitter_CC0/AcidGlob.prefab`.
- `CargoSquad/Assets/_CargoSquad/Characters/Shared/AI/MonsterAttackEffects.cs` — listens to attack cues. Wolf effects confirm damage at the bite frame before drawing the slash.
- Future AI work is an investigation backlog. Observe pursuit, target visibility, navigation around enclosed rooms, attack approach/spacing, transitions between pursuit and attacks, and seeded encounter placement before proposing changes.
- Compare actual speed with Animator playback, and compare VFX/audio contact timing with damage and miss behavior. The current evidence does not establish failures in these areas.

## 4. Remaining animation work

1. **Task 4 — Natural turning and foot repositioning.** Inspect stationary turns, reversals, and turning with cargo from the normal gameplay camera. Check the existing yaw and foot solver before changing either.
2. **Task 5 — Medic, Scout, and Navy reload/Q animations.** Audit existing layers and production events. Add visual timing only where there is a confirmed gap. Heavy’s shell reload and Bash handling are references.
3. **Task 6 — Wolf chase and bite animation.** Review chase-to-bite blending and mouth contact from the current encounter prefab. Preserve approved combat timing, bite spacing, and the 0.31-second hit effect.
4. **Task 7 — Monster movement animation synchronization.** Compare observed gait with actual agent velocity across starts, stops, turns, and state changes before tuning playback.
5. **Task 8 — Optional legacy animation cleanup.** Inventory actual dependencies before proposing removals. Review scenes, production fallbacks, tooling, and tests may still use legacy controllers.

## 5. Verification and focused test workflow

- The post-integration checks passed for district VFX on seeds 101/202, four-survivor ability and weapon audio, all-four locomotion/carry, acid cargo damage, all three encounter spawns, and pickup/drop/extraction. Logs are in `state/post-integration/` inside the verified backup.
- Animation Task 1 passed damage checks in carry and all four transfer stages for all four survivors. Task 2 passed production phase, backward movement, light/heavy carry, grip, and travel-speed checks. Task 3 passed four-survivor recoil, fire events, one muzzle emitter, firing audio, dry fire, and Navy holster cancellation.
- Earlier production rendering verification confirmed a matched post-off/on image change and attack/hit/death cleanup for all dynamic encounters. The combined integration preserved the scene’s profile and no-fog settings.
- Limitations: no standalone 60 FPS claim, no live-combat allocation benchmark, no exhaustive uneven-terrain foot-placement or rapid aim-angle review, and no zero-condition acid destruction run. The recoil task did not rerun the full cargo-hit and locomotion suites.
- The teammate documented pre-existing broad Edit Mode expectation failures in `CargoSquad/Docs/EnvironmentAudioPolish.md`. Use that baseline before interpreting a broad run.

### Focused Play Mode fixtures

All files below are under `CargoSquad/Assets/_CargoSquad/Tests/PlayMode/`.

| Fixture | Coverage |
|---|---|
| `ProductionSurvivorSmokeTests.cs` | Bunker deployment, weapons and Q for all four, representative cargo/extraction |
| `CargoHitAnimationSmokeTests.cs` | Hand grips and hits during holster, pickup, carry, drop, and retrieval |
| `LocomotionCarrySmokeTests.cs` | Gait phase, backpedal, load-weight cadence, speed and carry-hit IK |
| `ProductionRecoilSmokeTests.cs` | All four weapons, additive pulses, empty trigger and holster cleanup |
| `AcidCarriedCargoSmokeTests.cs` | All four survivors, one condition loss per hit, misses, cover, and extraction |
| `ProductionRenderingSmokeTests.cs` | Matched camera OFF/ON and dynamic monster attack/hit/death |
| `LivingDistrictSmokeTests.cs` | Part 8 on seeds 101 and 202 |
| `TacticalCargoVfxTests.cs` | Spawn references and pickup/drop/delivery cues |
| `FinalAudioIntegrationTests.cs` | Actual audio output, Q, weapons, footsteps, and monster/environment routing |
| `EnclosedRoomTests.cs`, `SeededLayoutPlayTests.cs`, `EncounterSpawningTests.cs` | Room occlusion, navigation, deterministic layouts, and spawn eligibility |
| `ProductionVfxPerformanceTests.cs` | Controlled 1080p Editor A/B snapshots |

### Run only what changed

- In Unity, use **Window > General > Test Runner > PlayMode** and run the relevant fixture or case.
- The existing Editor bridge can run one exact fixture prefix or method without starting the full suite. Run from the repository root while Unity is open and outside Play Mode:

```powershell
Set-Content CargoSquad/Temp/CharacterArt/command.txt 'handoffRecoil RunTests PlayMode CargoSquad.Tests.ProductionRecoilSmokeTests' -Encoding ascii
```

- Read `CargoSquad/Temp/CharacterArt/result_handoffRecoil.txt` for command acknowledgement and `CargoSquad/Temp/CharacterArt/tests.txt` for the completed run. Use a unique command token and check that the test log timestamp is newer than the request.
- Bridge code: `CargoSquad/Assets/_CargoSquad/Editor/CharacterArtPipeline.cs` and `CargoSquad/Assets/_CargoSquad/Tests/EditMode/CharacterArtTestBridge.cs`.
- Several fixtures write screenshots when their `Temp/CharacterArt/*-record` flags are present. Inspect flags and fixture code first if a rerun should avoid writing evidence.
- Existing evidence: `ArtSource/Survivors/CargoHitReview/`, `LocomotionCarryReview/`, `RecoilReview/`, and `AcidCargoReview/` under the same survivor evidence root. Environmental captures and the 1080p comparison CSV are under `ArtSource/PostProcessing/Reviews/`.

## 6. Safety rules

- Preserve all uncommitted, untracked, and ignored work. Check Git status and inspect the current diff before edits.
- Preserve teammate audio, room fading, bunker, seeded map, dynamic encounters, loot, and HUD. Keep fog disabled and retain the approved post-processing profile.
- Keep gameplay values, collider behavior, damage, speeds, ammo, cooldowns, and cargo mechanics intact unless a change is explicitly approved.
- Prefer changes in the shared visual driver or the specific monster presentation path. Keep Unity `.meta` files and serialized references intact.
- Keep the recovery backups and all existing stashes. Do not commit or push without explicit approval.
