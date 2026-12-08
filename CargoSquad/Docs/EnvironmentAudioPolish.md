# Enclosed industrial rooms and survivor audio

The starting revision is `6c6ebd4`. AIR OPERATIONS was a sign and prop cluster; Warehouse and Storage Shed had cutaway walls and open roofs. Security Office and Utility Power Room already had closed exteriors and were left intact. Outdoor loading, freight, service and yard modules retain their authored roles.

ExtractionSupport now has industrial side/rear walls, a four metre entrance, an overhead header and a complete roof. Its original sign is mounted above the entrance; all freight, drums, cabinet and lighting remain. Warehouse and Storage Shed receive upper wall infill and roofs. All materials are existing approved project assets. Existing prefab object IDs, asset GUIDs, colliders, module footprints, cargo sockets and seeded placement contracts are preserved.

`FadeableWall` stores the owning module and its local interior bounds, with an explicit roof flag. `RoomWallOcclusion` fades an occupied room's roof to transparent, and only wall sections intersecting the camera rays to the survivor or carried cargo to the existing 28% visibility. Unoccupied rooms restore their original materials and shadows smoothly. Disabling the component restores its material-state flag as well. No collision, navigation or gameplay component is changed by occlusion.

The audio audit found missing production Scout and Navy ability clip selection in `PlayerAudio`. Both now use their existing approved clips through the same cooldown activation detection as Heavy and Medic. Weapon, resolved grounded movement, hurt/death, cargo pickup/drop/slip and mission-success wiring otherwise remains intact. Enemy cues remain subscribed to actual bite/swipe/smash/spit contact events, movement and health events. Clips, volumes, attack timing, AI, GameplayNoise and environment-loop settings are unchanged. No global background layer is enabled; helicopter and machinery keep their existing local 3D ranges and hard distance silence.

The validation fixtures now isolate persistent survivor saves, enumerate the primary and secret packages explicitly, and validate the merged encounter director's approved prefabs instead of assuming fixed enemies exist during selection. Existing seeded checks are retained; Scout/Navy cargo traversal and all-four production weapon/footstep output checks are added. Room tests cover four survivors carrying cargo, four seeds, reachable entrances, occupied/unoccupied roof behavior, restoration and unchanged collider bounds/enabled/trigger state.

## Changed files

Paths are relative to `CargoSquad/`:

- `Assets/_CargoSquad/Characters/Shared/Player/PlayerAudio.cs`
- `Assets/_CargoSquad/Environment/IndustrialExpansion/Prefabs/ExtractionSupport.prefab`
- `Assets/_CargoSquad/Environment/IndustrialExpansion/Prefabs/StorageShed.prefab`
- `Assets/_CargoSquad/Environment/IndustrialExpansion/Prefabs/Warehouse.prefab`
- `Assets/_CargoSquad/Environment/IndustrialExpansion/Scripts/FadeableWall.cs`
- `Assets/_CargoSquad/Environment/IndustrialExpansion/Scripts/RoomWallOcclusion.cs`
- `Assets/_CargoSquad/Editor/EnclosedRoomPolish.cs` and its `.meta`
- `Assets/_CargoSquad/Tests/PlayMode/EnclosedRoomTests.cs` and its `.meta`
- `Assets/_CargoSquad/Tests/PlayMode/FinalAudioIntegrationTests.cs`
- `Assets/_CargoSquad/Tests/PlayMode/SeededLayoutPlayTests.cs`
- `Docs/EnvironmentAudioPolish.md`

## Validation

Final focused PlayMode validation: **48 passed, zero failed, zero skipped**.

- EnclosedRoomTests: 1
- FinalAudioIntegrationTests: 9 (real DSP output enabled)
- SeededLayoutPlayTests: 10
- AudioFirstPassTests: 3
- CargoObstructionTests: 2
- CargoSceneTests: 2
- EnemyAudioTests: 1
- ExpansionEnemyIntegrationTests: 1
- ProductionSurvivorSmokeTests: 4
- SharedLootAndHudTests: 8
- ShellReloadAndSuccessAudioTests: 7

The seeded suite completes cargo collection/extraction for Heavy, Medic, Scout and Navy on seeds 101/202/303, verifies certified fallback seeds, exact replay, navigation, floor routes, extraction alignment, Restart after success/death and the one-generation guard. The room fixture additionally uses seeds 101/202/303/404 while carrying cargo. Fresh deployments contain one occlusion system; Restart retains one soundscape and stable source counts. Real listener capture confirms silent distant environment probes, audible local helicopter output, and three-monster cue-stack peaks around -22 dBFS with existing volumes.

Test XML/logs are outside the delivery: `/tmp/cargo-final-edit.xml`, `/tmp/cargo-final2-play.xml`, `/tmp/cargo-final-companion.xml`. Untouched-starting-revision comparison results are `/tmp/cargo-baseline-edit.xml` and `/tmp/cargo-baseline-play.xml`.

The complete EditMode run has 52 passes and five pre-existing failures. An isolated archive of untouched `6c6ebd4` reproduces exactly the same failures:

- `EnemyHitFlashAssetTests.ImpactPrefabHasSupportedFlashAndOriginalParticleSystems`: Wolf/Armored/Spitter expect 0.12 seconds; approved merged values are 0.09/0.06/0.07 seconds.
- `FinalMissionAssetTests.ApprovedWeaponReferencesAreUnchangedAndScoutReviewMatchesItsData`: expects Scout range 8; merged gameplay range is 4.5.
- `LargePrototypeAssetTests.FixedSceneKeepsOneGameplayAuthorityAndReservedRoutes`: assumes one package; the merged mission contains primary and secret packages.

The initial broad PlayMode run also exposed stale one-package/fixed-enemy assumptions and save-dependent deployment failures. Those assumptions are corrected only in the focused seeded/audio fixtures; production survivor integration, encounter spawning, shared loot, HUD, minimap, VFX, mission rules and selection remain untouched.

AIR OPERATIONS was visually checked in captured gameplay views outside, inside with cargo and after exit. Its roof disappears inside and restores outside; the sign and original props remain visible as expected. Captures, logs, test XML, caches and review builds are excluded from the commit.

The first broad PlayMode run also had an intermittent `CharacterDeploymentTests.AbilitiesAreBlockedByUIHeldStartPressCargoAndDeath` pickup failure; it did not reproduce in the untouched baseline comparison. That unrelated fixture is unchanged. Final four-survivor carry/extraction and ability-audio checks pass in isolated save fixtures.

## Clean review app

`/Users/omaralshehri/All/Visual projects/SWE402-CargoSquad-EnvironmentAudioReview/CargoSquad.app`

The clean non-development macOS build succeeded with zero build errors. The existing warning is unavailable Unity Cloud symbol-upload credentials. The package includes x86_64/arm64 runtime slices; the launched process is verified as native ARM64 on Apple M1. Startup loads build index 0, generates a fresh non-replay layout and logs no runtime errors/exceptions or navigation-readiness failures. The review copy contains no runtime validation driver, and every intended project asset/script matches the delivery source byte for byte. Build/startup logs are `/tmp/cargo-review-build.log` and `/tmp/cargo-review-app.log`.

Only the thirteen listed project/documentation files are delivered. Test-generated material serialization changes and tracked screenshots were restored to the starting revision; generated logs, caches, test results, captures, temporary files and builds are excluded. No Git identity/configuration, stash, remote, hook or existing history was changed.
