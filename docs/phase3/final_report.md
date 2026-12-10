# Cargo Squad — Phase 3 final build and presentation

**SWE402 · Final Build & Presentation (Advanced Graphics Checkpoint)**
**Team:** Abdulaziz Alwarthan — 202160310; Ali Aloryd — 202322750; Omar Alshehri — 202177130.
**Repository:** [SWE402-project-CargoSquad](https://github.com/AbdulazizAlwKfupm/SWE402-project-CargoSquad).
**Audited gameplay baseline:** `e5019ce` (includes all three contributors' merged work). Finalization was prepared on `codex/phase3-final-delivery` and delivered to `main` at the owner's request.
**Status:** Repository submission package, including the report, measured evidence, downloadable Windows candidate and demo media. Testing limits are recorded honestly below.

This report addresses the [Phase 3 brief](https://github.com/gamedevkfupm/swe402/blob/main/project/Phase3_Final_Build_Description.md) and [project competencies](https://github.com/gamedevkfupm/swe402/blob/main/project/project_description.md). It audits the complete repository rather than only one member's tasks. Source code/assets establish implemented behavior; current test XML and standalone captures establish what was exercised. Earlier handoff claims retain their historical context.

## 1. Final build and playable experience

Cargo Squad is a Windows single-player, top-down industrial extraction slice. The player enters a first-person bunker, chooses one of four rotating holographic survivor heads by walking into it, explores a generated district, fights or avoids three enemy types, retrieves the main package and carries it to the helicopter. Successful extraction credits a random resource quantity to shared bunker drawers. Survivor HP, armor, ammunition and packed supplies persist separately; shared stock can equip another survivor. Death opens a confirmation flow: both a confirmed defeated-survivor restart and Reset All Progress use the same whole-game reset, restoring all four profiles and clearing shared resources/reward history. Cancel changes nothing; alive-survivor selection preserves progress. The older individual-profile reset API remains only for compatibility.

| Deliverable | Location / verification |
|---|---|
| Windows x64 RC | [Download Windows RC ZIP](delivery/CargoSquad-Phase3-Windows-RC.zip); generated build status in [evidence/build-summary.json](evidence/build-summary.json) |
| Fallback video | [CargoSquad-Phase3-Fallback.mp4](delivery/CargoSquad-Phase3-Fallback.mp4); recorded from the first successful RC with identical gameplay/assets; the later build changes only the opt-in capture driver. This is scripted 12fps QA footage, not a continuous unassisted playthrough |
| Integrity | [SHA256SUMS.txt](delivery/SHA256SUMS.txt); archive contains the executable and its entire data/runtime directory |
| Source instructions / controls | [Root README](../../README.md); reproducible [validation/build script](../../tools/phase3/Validate-And-Build.ps1) |
| Repository delivery | Build, fallback and checksums are included in `docs/phase3/delivery/`. A separate GitHub Release/tag has not been created or claimed. |

**Run:** extract the complete ZIP, keep `CargoSquad.exe`, `CargoSquad_Data`, `UnityPlayer.dll` and the other bundled files together, and launch the executable. No Editor is needed. Source requires Unity **6000.3.22f1**, Windows Build Support, and the locked packages (URP **17.6.0**, Input System **1.20.0**, AI Navigation **2.0.15**). The production startup scene is `CargoSquad/Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity`. The build helper includes only that scene; preview/testing scenes remain in source.

**Controls:** WASD / left stick move; mouse / right stick aim; left mouse / R2 shoot; Shift / L2 sprint; E / Square interact and cargo pickup/drop; Q / L1 ability; R / Triangle reload; 4/5/6 / Dpad up/right/down use healing/armor/ammo; Esc / Options pause and settings. Cross confirms and Circle backs out of menus. The in-game controls page and HUD use the same bindings. Volume is adjustable and saved.

| Survivor | Distinct production behavior |
|---|---|
| Heavy | Slower walk/run, durable shotgun/cargo role, per-shell reload; a short shoulder bash sweeps against obstacles and enemies |
| Medic | Electric stun weapon; Second Wind restores selected survivor's stamina, capped at its maximum |
| Scout | Faster three-shot SMG burst; latest production magazine is 16 rounds; timed nearby cargo scan with direction/resource feedback |
| Navy Soldier | Automatic rifle; timed unlimited-ammo overdrive with activation/expiry feedback |

The compact HUD displays actual current/max health and stamina, armor separately, weapon ammunition/reload, ability cooldown/ready state and the correct live head. Mission/code information remains visible at the edges. A small minimap marks start **S**, live main package **P**, extraction **H**, password room **K**, unlocked reserve **R**, numbered notes, and a marked code carrier. Routes are computed from the generated NavMesh rather than drawn through walls.

### Optional puzzle and outcomes

Each deployment generates a four-digit access code. Notes are labeled by digit slot; collect all four, read in slot order, and enter the code at the physical room's wall keypad. In one variant a clearly marked enemy carries the final note and drops it on death. A fallback protects against a no-spawn condition. Guessing the code before collecting the notes does not unlock it. A correct code opens a colliding sliding door and makes reserve cargo reachable. The optional cache does not replace the primary package objective.

The main win is primary cargo delivery with surviving player and nonzero cargo condition. Cargo destruction allows a cargo-lost result; survivor death takes priority over same-frame delivery. Rewards are ledger-protected against double credit. Packed field supplies bank on a surviving return. Ammo pickups enter the equipped weapon's reserve; healing and armor are packed for explicit use. Health restores by 25; armor starts at zero unless carried forward/equipped from storage.

### Proposal changes and benchmark

The [Phase 1 proposal](../phase1/proposal%20%281%29.md) used **The Ascent** as an industrial camera/combat/readability reference. Cargo Squad deliberately keeps a smaller, modular scene and no RPG/multiplayer scope. The final build pursues readable silhouettes, cover, attack telegraphs and event feedback rather than equivalent asset density.

The final experience differs from the proposal: a walkable bunker replaces UI-only briefing; one primary randomized package plus an optional code-locked reserve replaces the A/B/C multi-deployment crate campaign; numbered code notes replace the weight-platform puzzle; disk-persistent survivor/shared supplies replace the proposed session-only memory; Q is an ability and E drops cargo; production carry stows the weapon; seed-based deployments and current encounter tactics replace the proposed persistent sector-disturbance campaign. These are delivered scope decisions, not claims that every proposal feature shipped. Mission 02, a multi-mission campaign, two music states and cross-deployment disturbance/discovery maps are not implemented.

## 2. Visual production pass

**Environment and lighting (Omar, integrated with team systems).** The district is assembled from authored industrial modules with stable IDs, footprints, permitted rotations, entrances and reserved routes. Warehouse, container yards, maintenance/power areas and Air Operations establish readable industrial landmarks. The seeded planner preserves safe floor routes to cargo and extraction; navigation is built after placement. Lighting uses the approved authored state, contrasting functional lights, shadows and material roughness. Room roofs and obstructing walls fade only for the occupied room/camera rays; collision and authored materials are restored when leaving.

**Materials and rendering.** Unity URP's PC asset uses HDR, render scale 1.0, one-sample MSAA (SMAA handles edge antialiasing) and a 50m shadow distance. Production source materials and their GUIDs remain intact. Survivor pixel atlases give each role a consistent palette; emission is selective, emphasizing heads, equipment and ability states. Source/provenance stays with art rather than being flattened into screenshots. This finalization does not replace teammates' models, shaders or material assignments.

**Animation and technical art (Ali, with earlier integration by Abdulaziz).** Four production rigs use their own imported clips/controller and the shared `ScoutReconVisual` presentation driver. Idle/walk/run, backward aiming, carrying, transfer, hit, reload, ability, recoil and death states are connected to actual gameplay events/state. Player physics remains on `PlayerPlaceholder`; the Animator does not move the gameplay root. Cargo holsters the weapon, preserves a ground pickup phase, then attaches to the model's carry socket with hand IK. Hand/back sockets belong to the appropriate model; a foot is not a stow socket. Gait phase/cadence follows actual travel, including loaded walking. The old Heavy/Medic rigid-model diagnosis remains in their historical handoffs; it is not the current production rig architecture.

**VFX.** Distinct muzzle, impact and ability effects differentiate shotgun, electric stun, SMG and rifle. Monster attack/hit/death cues align with state-owned hit events: wolf close pressure, armored telegraph/smash and acid-spitter launch/impact. Pixel damage flashes, directional arcs and restrained hit feedback support threat readability. Cargo pickup/drop/delivery dust and rings confirm successful transitions. Helicopter downwash and seeded steam/sparks/dust provide ambient motion. Effects are presentation subscribers; they do not apply a second hit or own mission rewards.

**Camera and post-processing.** The fixed 45° orthographic camera follows the player and maintains nearby threat visibility. Roof occlusion protects visibility indoors; HUD panels avoid the central fight area. The approved Balanced Cinematic profile uses ACES, modest exposure/contrast, reduced saturation and restrained bloom; camera SMAA High is active. Fog remains disabled to keep navigation and silhouettes clear. Low health smoothly reduces saturation with red feedback independently of the normal grade. See the [rendering comparison](../../ArtSource/PostProcessing/Reviews/Production/Post_Comparison_Seed101.png) and the recorded [district review](../../ArtSource/PostProcessing/Reviews/DistrictLayer/Industrial_101_Comparison.jpg). These teammate images are historical approved-look evidence, not new standalone performance captures.

## 3. Audio production pass

Omar's audio production and Ali's enemy/combat integration are retained. `PlayerAudio`, `PlayerWeapon`, `EnemyAudio`, `MissionSuccessAudio` and `IndustrialSoundscape` subscribe to committed actions or read authoritative state. Footsteps follow real resolved movement; weapon sound coincides with spent rounds; the Heavy inserts one shell sound per real insertion and one completion rack; interrupted reloads do not invent ammunition/sounds. Abilities, hurt/death, pickup/drop/slip and mission success have distinct cues. VFX/audio presentation does not emit extra AI noise.

The mix favors weapon and threat information. The documented earlier rebalance reduced a stacked three-monster peak from roughly −2.4dBFS to about −19dBFS while retaining each profile's relative cue balance. Historical real-listener tests also verified audible local helicopter and silent distant machinery. Current test results are listed separately below; this report does not invent a new perceptual listening session.

Helicopter/machinery are local 3D emitters attached to stable module IDs, following seeded placement, with explicit attenuation and hard-distance silence. Their distance settings account for the elevated listener/camera. Doppler is disabled for static machinery. High-priority combat/action cues take precedence over environment voices. Selection/results duck or silence environmental playback; success audio remains audible over the result pause. The saved master-volume control affects the listener.

**Music decision/limitation:** no global music/ambience bed is created in current production (`IndustrialSoundscape.Bed` is intentionally null). Local machinery, rotor and action cues supply the soundscape; the proposal's two-state music system did not ship. There is no invented soundtrack or claimed music mixer integration. A composed, licensed and ducked score is a future improvement and an explicit gap relative to the brief's music topic. Existing audio licensing/provenance is retained under the Audio/Licenses and art source folders.

## 4. Performance, optimization and stability evidence

The declared presentation target is **1920×1080 at 60FPS** on the measured Windows PC. A 60FPS frame budget is 16.67ms. The evidence determines whether that target is achieved; a build that launches or averages above 60FPS is not sufficient to certify frame pacing.

The standalone audit runs the **non-development Windows executable**, uncapped and windowed, on its actual graphics API. Normal gameplay does not instantiate this audit. Its explicit command-line mode creates a unique disposable bunker save before scene startup. It samples a warm live scene and a firing/enemy-load condition. Screenshot/JPEG/audio capture runs in a separate invocation and is excluded from timing samples. Main/render-thread counters use `ProfilerRecorder`; unsupported counters are recorded as unavailable, never zero-cost. CSV formatting is deferred until sampling ends to avoid per-frame instrumentation-string allocations.

Current results are generated from actual raw files:

- [Hardware and standalone frame distributions](evidence/performance_summary.json), per-frame CSV and hardware JSON alongside it.
- [Measured frame-time figure](evidence/standalone-performance.svg) and actual `standalone*-profile-scene.png` capture(s).
- [Fresh test counts and failure details](evidence/test_summary.json); [Windows build result](evidence/build-summary.json).

The measured result and any bottleneck/optimization comparison are appended below after the runs finish. Loading/scene generation and scripted repositioning are outside steady-state sample windows; the small number of random layouts and local hardware do not establish minimum system requirements. Physical event hardware, long sessions and worst-case combat spikes require additional review.

### Optimizations and their trade-offs

| Technique | Intended benefit | Trade-off / defensible evidence |
|---|---|---|
| Cached required NavMesh connectors during reserve-room placement | Reject unsafe sites without recalculating every route for every candidate; prevent carved rooms blocking objectives | Optional room may move; regression uses the exact formerly blocked seed and random retry |
| Bounded encounters, timed spawning and safe NavMesh checks | Bound agent/animation/physics load; avoid unfair in-view materialization | Caps can reduce encounter density; state/spawn tests and current live sample |
| Single gameplay authority with data-driven role definitions | Prevent duplicate movement/physics/animation ownership and reduce divergent fixes | Shared visual driver is complex and needs regression coverage |
| Local spatial audio and finite effect lifetimes | Limit unnecessary voices/effects and preserve clarity | Long-distance silence is intentional; real-listener tests |
| Modest post-processing, fixed camera, fog off, full-resolution SMAA | Preserve silhouettes and avoid stacking costly or unreadable effects | GPU/post cost remains measurable; do not call the approved grade free |
| Minimap redraw at 10Hz and route refresh at 1Hz | Avoid full path recalculation each rendered frame | Marker/path updates are slightly delayed |
| Atomic save with deferred dirty writes and reward ledger | Prevent repeated synchronous writes and duplicate inventory credit | Persistence still has I/O and version/migration maintenance cost |

Historical `ArtSource/PostProcessing/Reviews/VfxPerformance/Production_1080p_Editor.csv` is an A/B/B/A **frozen Editor-render** comparison on seeds 101/202 (60 frames/pass), not live standalone FPS. It showed a measurable post/effect rendering cost and occasional frames above budget. It is retained as teammate optimization evidence with its limitations; it is not substituted for current release measurements.

### Bug triage and validation interpretation

See [bug_triage.md](bug_triage.md) for severity, root causes, resolutions and release gates. The fresh initial Edit Mode baseline was **52 passed / 5 failed**. All five were obsolete expectations: per-species flash durations, Scout review range, and two authored packages. Tests now validate approved values plus the important shader/reference/authority invariants. The rerun passed **57/57** without changing production damage, ranges, animation assets or mission rules to satisfy old tests.

Play Mode coverage includes modern production rigs, combat, carry/acid impacts, seeded reachability, room fade, audio, tactical AI, controller and persistence/puzzle flows. Final counts come from the XML summary rather than adding overlapping historical runs. Report a timeout, stale legacy assumption or failed case explicitly; do not describe an incomplete full-suite run as passed.

## 5. Engineering competency mapping

| Competency | Concrete implementation and evidence |
|---|---|
| Core gameplay systems | Shared `PlayerController`, role definitions, stamina and input; selection → active deployment → result → bunker, death/confirmed whole-game reset; production smoke/reset tests |
| Physics/collision | One player Rigidbody/capsule, hitscan occlusion and acid projectile, swept Heavy charge, cargo drop obstruction and physical locked door; combat/cargo/puzzle tests |
| AI design | Wolf Idle/Patrol/Investigate/Chase/Attack/Search/Return; armored charge/swipe/smash; spitter windup/ranged/melee; noise/LOS, group roles, nav reliability and capped director |
| Real-time rendering | URP PC settings, industrial modular materials/lights, authored shadow distance, pixel atlases and camera readability; rendering captures/settings |
| Technical art | Model-owned clips/rigs, root-motion separation, additive recoil, carry hand IK, sockets, phase synchronization, muzzle/impact/ability and monster VFX |
| Audio | Event-driven action sounds, per-shell reload, monster mix calibration, positional module emitters and saved master volume; music omission disclosed |
| UI/UX | Contact hologram selection, compact live vitals/armor/ammo/ability HUD, numbered code progress, minimap, controller sprites, explicit whole-game reset confirmations and settings |
| Optimization/debugging | Fresh standalone frame/GC/thread metrics, scoped instrumentation, test baseline repair, severity log and explicit frame-budget limitations |
| Production/collaboration | Preserved three-member Git history and source provenance, feature delivery branch, reproducible build, README, checksum/evidence package, teammate-review/release gates |

“Repeatable” refers to controlled rules and seeded layout contracts. Unity physics, NavMesh timing and real-time player input are not claimed bitwise deterministic between computers.

## 6. Team production and presentation package

| Member | Primary contribution evidence |
|---|---|
| Abdulaziz Alwarthan (202160310) | Player/cargo/mission integration; Heavy/Medic UI and abilities (`841e6f7`); survivor HUD/hologram/health (`eda02cb`); four-role bunker/shared loot, controls, puzzle, map, armor/ammo and reset integration (`77b1816`) |
| Ali Aloryd (202322750) | Enemy/combat foundation (`083919e`), VFX (`f0211c0`), sound integration (`95cb00a`); survivor rigs/animations/abilities (`be503d7`, `6c6ebd4`, `24eaa9a`); reset flow (`73a61dc`), review evidence (`26926f7`), AI tactics/navigation (`8c0c984`), Scout capacity (`e5019ce`) |
| Omar Alshehri (202177130) | Industrial map (`46abafa`), approved audio and shell reload (`a87ecf9`), seeded map/navigation and audio integration (`9e97379`), enclosed-room readability and role ability audio (`7be1d38`) |

Ownership overlaps; these examples establish contributions, not hours or exclusive authorship. The original proposal and all detailed handoffs remain available. Some handoffs describe older states (two survivors, old namespaces or pre-integration values); current source and verified runs take precedence.

The [five-minute demo plan](demo_plan.md) gives sequence, speaking split and fallback procedure. The release package contains a matching executable/video, with scripted footage clearly labeled. Repository cleanup adds the missing entry README and final docs, preserves `.meta`/GUIDs and source licenses, and keeps Unity caches, personal saves, local restricted art and unpacked build output out of Git. The single submission ZIP and compact demo videos are intentionally versioned under `docs/phase3/delivery/`. No unrelated art is deleted to make the repository look clean.

The course workflow requires feature branches, a teammate-reviewed PR, issue/status tracking and a published milestone release. Historical direct commits remain in history and are not retroactively called reviewed PRs. This work was prepared on a feature branch; the owner explicitly requested a direct commit/push to main for the report and evidence. A teammate-reviewed PR or course-channel submission is not claimed. The repository-relative build/video links above are the submission download locations; a separate Release page is optional for this delivery.

## 7. Team postmortem (repository-grounded draft for member confirmation)

**What worked.** A single physics/input/mission authority let four different rigs share one controllable player. Stable module IDs and placement contracts enabled a much larger seeded environment without duplicating game rules. Presentation subscribers connected sound, VFX and animation to committed events; source assets, scripts and captures made handoffs inspectable. Feature tests caught socket, save, controller and reward issues that screenshots alone could not.

**What failed or cost time.** Early assumptions that an Animator swap could animate rigid parts caused rig/pose work. Import orientation and facing ownership competed. Changes to survivor count, reserve packages and balance outpaced old fixtures and handoff text. Broad integration left stale test assumptions and no unified current release/report. The proposal expanded/changed rather than shipping its original campaign, weight puzzle and music plan. Visual review captures alone were not sufficient evidence of stable standalone performance. These are observed integration lessons, not invented private team opinions.

**What we would change.** Freeze per-feature interface contracts earlier (owning object, event, save version, reference pose, inputs and success criteria). Run a small production-scene deployment/cargo/extraction suite on every integration, followed by staged full regressions. Require one teammate review and a release checklist for the final branch; keep historical documents explicitly dated/versioned. Profile the actual target executable earlier, retain raw p95/GC evidence and optimize the measured hot path before adding more effects. Allocate explicit time for normal live-demo rehearsal, accessibility, physical controller and another Windows machine.

**Next steps after this slice.** Address measured frame-time/GC spikes, expand route/AI stress cases, improve accessibility and feedback, consider a restrained licensed score, and decide whether a persistent multi-mission campaign and sector-disturbance system are worth their additional scope. The current submission remains one bounded playable scene.

## 8. Final measured results and submission status

**Windows candidate:** Unity 6000.3.22f1, Windows x64 non-development build; **0 errors, 0 warnings**, 148,388,348 build-reported bytes. The final ZIP passed CRC validation and excludes Unity's DoNotShip debug folders. [Artifact sizes/checksums](evidence/artifacts.json) and the bundled ThirdPartyNotices make the local delivery inspectable. The ZIP, videos and checksums are included in the repository under `docs/phase3/delivery/`; no separate GitHub Release or tag is claimed.

**Fresh tests:** **57/57 Edit Mode** on the final source. **122 unique production Play Mode cases have passing latest results** across the initial 121-case run and targeted reruns, including the new exact-seed room regression. This is deliberately not described as one all-green repository-wide run: the initial production run had 103 passes/18 failures; native HID isolation, current-asset test contracts and the navigation fix resolved those cases. The final 39-case repair run had 38 passes and one recoil-buffer wraparound assertion failure; the corrected per-shot Navy rerun passed. [Latest case-by-case results](evidence/production_latest_cases.json) and [all completed run summaries](evidence/test_summary.json) retain that history. Interrupted exploratory runs and uncertified legacy preview fixtures are listed in the stability log.

**Standalone profiling hardware:** Windows 11 (10.0.26300), Ryzen 7 3700X, GeForce RTX 3070 (8018MB reported VRAM), 16290MB reported system RAM, Direct3D12, 1920×1080, uncapped release executable. The visible-window samples contain 13,747 frames over about 45.12 seconds in total.

| Run / condition | Samples / duration | Mean frame | p95 | p99 | Frames over 16.67ms |
|---|---:|---:|---:|---:|---:|
| Run 1 / live baseline | 4620 / 15.00s | 3.25ms | 4.07ms | 4.62ms | 0.043% |
| Run 1 / stationary firing/enemy load | 2557 / 8.95s | 3.50ms | 4.26ms | 4.76ms | 0.039% |
| Run 2 / live baseline | 4847 / 15.00s | 3.10ms | 3.97ms | 4.37ms | 0% |
| Run 2 / stationary firing/enemy load | 1723 / 6.17s | 3.58ms | 4.43ms | 5.49ms | 0% |

![Measured standalone frame-time distributions](evidence/standalone-performance.svg)

The measured p95 values are comfortably within the 60FPS budget on this PC; three sampled frames exceeded that budget. This does not certify long sessions or every random layout. Both stationary combat samples ended when the survivor died; their durations are reported instead of pretending the planned 20 seconds completed. No invulnerability or damage/balance changes were introduced. Main-thread means were about 3.09–3.58ms; render-thread and GC counters were unavailable in this release, and no current GPU timing was recorded. These data do not establish a precise CPU/GPU/GC bottleneck. Historical Editor A/B evidence and the maintained bounded systems are documented above; no unmeasured visual-quality reduction was applied to inflate FPS.

**Captured results:** the first successful RC capture passed all four contact deployments, model/controller/root-motion checks, real E pickup and primary extraction with **zero runtime errors**. The final candidate's game systems/assets are the same; its opt-in QA driver was subsequently revised for capture cadence/metadata. The delivered fallback uses that valid first 12fps capture, corrected for Direct3D texture orientation and labeled as scripted/repositioned footage. A later randomized capture missed its staging/pickup assertion and is excluded; it is a QA placement limitation, not claimed as a successful run. Further gameplay runs were stopped at the owner's request. The normal standalone bunker and in-game HUD were directly observed rendering correctly.

![Actual bunker and four model-specific heads](evidence/bunker-selection.png)

![Heavy gameplay from the recorded executable](evidence/heavy-gameplay.png)

![Successful extraction from the valid recording](evidence/extraction-result.png)

**Included in this repository:** this report, README, demo plan, bug triage, source/evidence manifests, Windows ZIP, full fallback video and a [short Heavy gameplay clip](delivery/Heavy-Gameplay.mp4). These files are the Phase 3 commit/push delivery authorized by the owner. Raw completed Unity test XML is included under [evidence/test-results](evidence/test-results/); generated caches and private player saves are excluded.

**Testing limits and submission notes:** physical-controller/event-PC rehearsal and subjective teammate review were not performed by this automation; they are not prerequisites for accessing this report or its included evidence. No reviewed PR, separate Release/tag or course-channel submission is claimed. The inactive music score and remaining legacy-preview test debt are explicit limitations. See [delivery status](release_checklist.md).
