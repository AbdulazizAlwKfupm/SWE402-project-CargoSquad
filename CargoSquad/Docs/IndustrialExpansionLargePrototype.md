# IndustrialExpansionLargePrototype — the final seeded mission

**Final delivery:** this scene is now the game's playable mission. It is build index 0 in the shared scene list, so the standalone player starts here. It includes survivor, monster, helicopter and industrial environment audio. The file name keeps its original path and GUID; no player-facing text uses "prototype" or "review". See [Final delivery](#final-delivery--production-integration-and-audio).

Open `Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity` in **Unity 6000.3.22f1**, press Play, choose a survivor and deploy. The approved **60 × 48 m** map now generates its modular environment before navigation. This phase adds no art, visual polish or module types: all **31 approved prefabs**, **72 existing placements / 26 active types**, materials, lighting assets and existing GUIDs are retained.

## Deployment and replay

A normal scene deployment chooses one unused mission seed. Restart/retry after a completed or failed mission reloads the prototype, generates a new layout and returns to character selection. Selecting/starting a character, displaying a result, repeated generation calls and repeated restart clicks do not allocate extra seeds. Consecutive normal deployments reject both an identical full layout signature and identical building positions. CargoExtraction remains authoritative for outcomes; MissionResultPanel retains its report and presentation.

`SeededDeploymentFlow` is the mission's restart transport: it replaces only the existing runtime restart callback on this scene's report button. In the editor and the player it reloads this scene with normal SceneManager loading, because the scene is in the build list. The editor also has a Play Mode fallback for unlisted copies. The scene replaced the old `IndustrialExpansion` build entry and moved to index 0 (details under Final delivery).

To replay, select the large layout root's **SeededMapGenerator**, enable **Replay Known Seed**, enter the integer seed and press Play. Disable replay for normal new deployments. Editor/development tooling can alternatively call `DeploymentSeeds.ReplayNextForDebug(seed)` before one scene load. Replay intentionally permits repetition; the API and inspector override are unavailable in release players. Console output writes one `[SeededMap]` line per deployment: scene path, deployment number, full seed, replay state, algorithm version, SHA-256 layout signature, attempt count, fallback status, cargo host and cargo world position, then the world position and yaw of all 16 major modules.

## Placement architecture and guarantees

`SeededMapGenerator` runs at **-500**, before `EnemyNavigation.Awake` at **-200**. It captures the approved authored catalogue, builds and validates the complete plan, applies transforms to existing instances and synchronizes colliders. Navigation then builds from those final colliders. The generator's Start checks native NavMesh samples and complete paths before enemy Start/gameplay deployment.

The local integer **SplitMix64** PRNG never reads or changes Unity's global random state. Millimetre-quantized poses and exact quarter-turn transforms produce canonical SHA-256 signatures. Reproduction requires the same seed, `cargo-layout-v3-indoor-bays` algorithm and approved catalogue fingerprint. The fingerprint includes stable IDs, baseline poses, colliders, footprints, sockets, rotations, clearances, reservations and navigation anchors. Signatures exclude instance identity, so exchanging identical copies without changing geometry does not count as a different layout.

Generation assigns modules to validated **slot groups** (`SeededLayoutSlots`), shuffling each group with the layout's deterministic PRNG:

- **Large buildings** (warehouse-01, warehouse-02, bulk-storage-shed, west-container-corner): centre, north-west, south and west blocks, each with allowed yaws per type.
- **Service buildings** (security office, power room, south machinery, main-yard alley): south-west, south-centre, north-east and east yards.
- **West-wall freight** (west freight row, storage loading dock): west-wall south/north and north wall.
- **Yard props** (freight tower, route cover, cable spools, north storage freight, encounter cover, water tower): 12 validated yard slots.
- **Lights** (four lamps, yard floodlights): 11 slots.
- **Yaw-only:** the enemy container alley and utility pipe bridge keep their positions and can turn 180°.

**Mission cargo** moves with the layout, but only between **prepared indoor cargo bays** (v3, after manual review found cargo beside outdoor containers). Only two module types may author a `cargo` socket: `industrial.warehouse.v1` (warehouse-01 and warehouse-02) and `industrial.storage-shed.v1` (bulk-storage-shed). They are listed in `SeededLayoutCatalog.IndoorCargoBayTypes`, and the catalogue constructor throws if any other host authors one. The west container corner is outdoors, so its cargo socket was removed.

Each bay (built by **Cargo Squad > Maps > Apply Indoor Cargo Bays to Module Prefabs**, `Editor/CargoBaySetup.cs`, idempotent and GUID-preserving) is:

- a 3 × 3 m clear square framed by 0.16 m safety-yellow floor lines, with corner blocks and an orange "CARGO BAY" floor label;
- inside a walled, roofed room. The warehouse uses its existing staging bay at local (0, 0.225, 1.4), entered through the roller-door opening. The shed's open front gained cutaway entry walls with a 4 m doorway, a threshold and a hazard band, with the cargo at local (0, 0.27, 0.8);
- clear of obstacles above it, with doorway clearance for carrying.

There are **three bays, not four**. The fourth large building is the outdoor container corner, and no other approved module has an enclosed room. Adding an outdoor spot just to reach four was rejected. A separate PRNG stream (`seed ^ 0xC4A76015`) orders the hosts, and the first host whose socket passes validation receives the one existing `CargoItem`. The generator sets its world transform before `CargoItem.Awake`, so every `CargoItem`/`CargoInteractor` reference is preserved. Fixed: deployment, extraction trigger and marker, helicopter/pad, checkpoint, perimeter fence, protected corridors and actor/patrol anchors. No player, AI, combat, mission-outcome, camera, HUD, audio, animation or VFX logic changed.

Every candidate checks arena bounds, allowed rotations, 3D collider separation, footprint separation, 0.25 m physical clearance, protected reservation volumes, headroom and passage sockets. A 0.25 m connectivity grid expanded by 0.65 m protects cargo-route, bypass and monster/patrol points. Encounter areas can contain approved cover while their navigation anchors stay clear and connected. The cargo socket must:

- lie inside the arena;
- keep a 3 × 3 m clearance box free of colliders;
- stay outside the deployment and extraction reservations;
- connect to deployment and extraction on the grid;
- sit at least **10 m** from every encounter anchor, so a guarding armored creature cannot body-block the doorway. Intentional fence joins and declared overhead/presentation layering are retained; they are not treated as flat packing conflicts.

Generation tries at most **24 candidates**. If all fail, it deterministically uses one of two certified layouts, selected by seed parity:

- **A:** the authored baseline, with cargo in warehouse-01 at (0, 0.225, 13.4).
- **B:** an explicit slot table, with the bulk-storage shed and its cargo in the south block (warehouse-01 in the centre block, warehouse-02 west, container corner north-west).

Both are validated when the catalogue is constructed. Reserved seeds `0x60000000`–`0x6fffffff` reproduce them directly.

**Visible difference is type-aware:** a major module counts as moved only if no module of the same catalogue type stands within 2 m in the other layout, so exchanging identical warehouses does not count. Consecutive normal deployments and every restart must differ in **≥ 4 of 16** major modules, put the cargo in a **different indoor bay** (host) and move the cargo **≥ 4 m**; the seed session draws another seed otherwise.

Across 400 sampled seeds (v3), no normal seed needed a fallback. Seeds in the reserved range are certified fallbacks by design. Cargo bays were used 126 (warehouse-01) / 137 (warehouse-02) / 137 (shed) times. Across 200 consecutive session deployments, the cargo host never repeated.

**Limitation: two cargo-safe regions.** The fixed armored guard at (−21, 7) has a 6.3 m detection radius and 2.1 m reach. The wolf patrol points (22, 8), (16, 8) and (18, 18), and the spitter at (23, 17), cover the east. The 10 m encounter rule therefore excludes the west, north-west and east blocks for cargo. Indoor bays are used only in the **centre block** (about 67 % of seeds) and the **south block** (about 33 %). The bays rotate between the three rooms, but the cargo's world position can repeat when two identical warehouses take turns in the same block. Invalid authored metadata fails explicitly instead of silently generating an unsafe map.

## Seeded runtime evidence (v3, indoor cargo bays)

**History:** v1 produced only sub-metre jitter. v2 moved buildings and cargo, but its cargo could sit outdoors beside the container corner, for example seed 101 at (6.05, 0.225, −15.1). v3 limits cargo to the indoor bays.

| Seed | Cargo bay (host) | Cargo position | Attempts | Visibly changed vs 101 |
|---|---|---|---|---|
| 101 | warehouse-01 staging bay, centre block | (0, 0.225, 13.4) | 1 | — |
| 202 | bulk-storage-shed room, centre block | (0, 0.27, 11.2) | 1 | 14 / 16 |
| 303 | warehouse-02 staging bay, centre block | (0, 0.225, 13.4) | 4 | 10 / 16 |

Seeds 202 and 303 differ in 9 of 16 major modules. All three verification seeds use three different rooms. **Disclosure:** 101 and 303 put the identical warehouse model in the same centre-block spot, so their cargo world position is the same. Other seeds and restarts also use the south block (see the limitation above). For example, the standalone restarts moved the cargo 28.7 m between warehouse-02 and the shed.

`SeededLayoutPlayTests` writes these files to the gitignored `ValidationResults/SeededLayoutsV3/`:

- full-map captures from one fixed orthographic camera (top-down at y = 80, size 25.5, 1500 × 1200): `seed-101/202/303-full-map.png`;
- top-down room close-ups (size 7, 1000 × 1000, centred on the cargo): `seed-*-cargo-room.png`;
- `seeds-101-202-303-contact-sheet.png` and `seeds-101-202-303-cargo-rooms.png`;
- the transform table (`seed-transforms.md/.csv`) and `runtime-log.txt`.

Standalone smoke reports, captures and the audio mix probes are in the `standalone/` and `audio/` subfolders.

The tests check that every deployed cargo socket:

- belongs to an approved indoor type;
- sits centred inside four floor lines spanning at least 3 × 3 m, with the "CARGO BAY" label;
- has a 3 × 3 m clear volume above it;
- has walls of its own host on the back and both sides;
- has a clear 3 m-wide entrance;
- is reachable on the NavMesh.

The container corner has no socket. Heavy and Medic collect and extract on seeds 101, 202 and 303 in Play Mode.

**Results:**

- Full Edit Mode: **51/51**. This includes the new indoor-bay, monster-rebalance and clean-ambience tests.
- Full Play Mode, with audio (`-forceAudio`): **144/148**. This includes the mix-capture test. The four failures are the same four that fail on a clean HEAD: Scout review motion (`WaitForEndOfFrame` in batch mode), low-health presentation, and two wolf health-bar threshold tests. All four are teammate-owned and unchanged.
- **Instrumented standalone build** (macOS arm64; validation driver kept outside the repository): two launches, each running Heavy extraction, then Restart, then Medic extraction, passed 61/61 checks. Both checks below held in each launch:
  - The cargo sat in a marked indoor bay in every deployment: warehouse-02 then the shed, and the shed then warehouse-02. Restart changed 13 and 12 of 16 major modules and moved the cargo 28.7 m.
  - One `EnemyAudio` per monster, rebalanced profiles, a spatial helicopter, single soundscape loops and no errors.
- **Clean review build** (`SWE402-CargoSquad-FinalReviewBuild/CargoSquad.app`, arm64, no validation code): two launches generated once each with `cargo-layout-v3-indoor-bays`. Cargo went to warehouse-01 in the centre block and then to the shed in the south block, with no errors.
- Perceptual listening (monster level, absence of static, helicopter and machinery) is still the owner's manual check in the review build.

## Preserved routes and controls

- Deployment: **(-24, 1, -17)**.
- Mission cargo: authored at **(0, 0.225, 13.4)**; at runtime it moves to the indoor cargo bay of the warehouse or storage shed selected by the seed.
- Extraction trigger: **(24, 1, -7)**; marker at (24, 0, -7).
- Cargo route: deployment → cargo socket (it varies by seed) → extraction. Pick up with E. Every layout verifies complete NavMesh paths for both legs.
- **4 m** freight/warehouse corridors and western bypass; **3 m** eastern bypass and northern crossing, plus protected deployment access.
- Existing wolf, armored creature and acid spitter spawns/patrol anchors remain connected to the final navigation mesh.

Controls remain WASD, Shift, E cargo, Q ability, hold/release LMB and R. Walk while carrying to preserve grip. Warm pools, cool neutral surroundings, separated floor layers and cyan extraction contrast are preserved.

## Approved catalogue and metadata

Prefabs: `Assets/_CargoSquad/Environment/IndustrialExpansion/Prefabs/`. Every existing prefab retains its EnvironmentModule stable ID, conservative 3D footprint, allowed yaw 0/90/180/270, named sockets/directions/clearances, placement clearance and optional headroom. Scene names remain stable placement IDs. Quarter turns exchange footprint axes.

| Prefab | Stable catalogue ID | X × Z (m) |
| --- | --- | --- |
| CableSpoolPair | `industrial.cable-spools.v1` | 3.00 × 4.20 |
| CargoYard | `industrial.cargo-yard.v1` | 8.00 × 4.00 |
| ContainerAlley | `industrial.container-alley.v1` | 8.50 × 6.00 |
| ContainerCorner | `industrial.container-corner.v1` | 9.00 × 10.00 |
| ContainerStorage | `industrial.container.v1` | 3.00 × 6.00 |
| CoverBarrierCluster | `industrial.cover.v1` | 7.00 × 5.00 |
| CoverCorner | `industrial.cover-corner.v1` | 4.50 × 4.00 |
| CoverZigzag | `industrial.cover-zigzag.v1` | 3.00 × 3.40 |
| DrainTrench | `industrial.drain-trench.v1` | 6.00 × 0.60 |
| ExtractionPresentation | `industrial.extraction-presentation.v1` | 6.00 × 8.00 |
| ExtractionSupport | `industrial.extraction-support.v1` | 8.00 × 6.00 |
| Fence | `industrial.fence.v1` | 6.18 × 0.60 |
| FenceCorner | `industrial.fence-corner.v1` | 2.98 × 2.98 |
| FenceEnd | `industrial.fence-end.v1` | 0.60 × 0.60 |
| FloodlightCluster | `industrial.floodlight-cluster.v1` | 3.00 × 2.00 |
| FreightRow | `industrial.freight-row.v1` | 3.00 × 6.00 |
| FreightTall | `industrial.freight-tall.v1` | 3.00 × 3.00 |
| Gate | `industrial.gate.v1` | 6.20 × 4.55 |
| GateWide | `industrial.gate-wide.v1` | 7.00 × 1.00 |
| HelicopterVisual | `industrial.helicopter.v1` | 10.00 × 12.00 |
| Helipad | `industrial.helipad.v1` | 8.00 × 8.00 |
| Lamp | `industrial.lamp.v1` | 2.00 × 2.00 |
| LoadingDock | `industrial.loading-dock.v1` | 8.00 × 3.40 |
| MaintenanceArea | `industrial.maintenance-area.v1` | 7.00 × 6.00 |
| PipeBridge | `industrial.pipe-bridge.v1` | 8.30 × 2.20 |
| PipeService | `industrial.service.v1` | 4.00 × 2.00 |
| SecurityOffice | `industrial.security-office.v1` | 6.00 × 6.00 |
| StorageShed | `industrial.storage-shed.v1` | 11.00 × 8.00 |
| UtilityPowerRoom | `industrial.power-room.v1` | 6.00 × 6.05 |
| Warehouse | `industrial.warehouse.v1` | 11.00 × 10.00 |
| WaterTank | `industrial.water-tank.v1` | 3.60 × 3.60 |

Sockets identify cargo registration, loading bays, dock transfers, alley/gate passages, bridge ends, maintenance and fence joins. `LargePrototypeLayout` retains six zone IDs, protected deployment/cargo/extraction areas, corridors and route points. No prefab or metadata values were changed for Phase 2.

## Safe setup and rebuild

The delivered prototype is already configured. **Cargo Squad > Maps > Install Seeded Layouts on Large Prototype** only configures existing module bindings and the two prototype-local components. It restricts the target path, refuses a dirty prototype, validates both fallback arrangements before saving, restores the active scene and never rebuilds prefabs or saves other scenes.

The existing **Create Large Fixed Prototype (Phase 1B)** / **Rebuild Large Prototype Only (Phase 1B)** commands now call that same configuration step after creating the approved layout. The established backup/GUID safeguards remain: close the prototype first; output backups are under `Library/LargePrototypeBackups/<timestamp>/`; only the new prototype and its approved prefab destinations may be regenerated. The original IndustrialExpansion is read as a template and neither original scene is saved. Rebuild replaces manual prototype layout edits; use the installer when only seed bindings need refreshing. Phase 2 used the installer, not a prefab rebuild.

Runtime files are in `Environment/IndustrialExpansion/Scripts/`: `SeededLayoutCatalog`, `SeededLayoutPlanner`, `DeploymentSeedSession`, `SeededMapGenerator`, `SeededDeploymentFlow`. Setup is `Editor/SeededLayoutSetup.cs`, with one call added to the existing creator. Focused tests are `Tests/EditMode/SeededLayoutTests.cs` and `Tests/PlayMode/SeededLayoutPlayTests.cs`.

## Validation and actual Unity evidence

> **Historical (v1):** this section records the earlier `cargo-layout-v1` phase, including its signatures and `ValidationResults/SeededLayouts/` captures. The current planner and its evidence are described in [Seeded runtime evidence (v3)](#seeded-runtime-evidence-v3-indoor-cargo-bays).

Validation used an isolated Unity **6000.3.22f1** project copy; the working editor was not driven. The pre-change Edit Mode baseline passed **25/25**. Final full Edit Mode: **33/33 passed**. Final focused Play Mode: ****10/10 passed across the main 9-test run and a 1-test fallback navigation run****. Existing map/enemy integration/startup tests were included alongside seeded tests. An initial run stopped two cargo tests because the fixture reused a removed keyboard; that test-device lifetime issue was fixed before the final run.

Pure generation sampled **53 seeds**, producing **53 distinct full signatures and building-position signatures**; 52 used candidate generation and one used the deterministic fallback. Additional checks cover identical poses/signatures across repeat calls and cultures, immutable returned plans, malformed bounds/rotations/reservations/overlaps, certified fallbacks, 48 consecutive deployments without duplicate seeds/signatures/building positions, and unchanged Unity random state.

Play Mode exercises actual Heavy and Medic input-driven pickup/carry/extraction on **101, 202 and 303** (six runs), complete paths to all route and monster anchors, all three monster agents on navigation, result presentation, successful restart and death/retry with exactly one new seed. No teleport, boosted health, disabled enemy or mission override is used in the cargo regressions. Both certified fallback variants and the naturally exhausted seed -68324 also passed native route/monster-navigation checks.

| Seed | Layout signature (SHA-256) | Actual overview | Normal camera carrying / extraction | Complete pose record |
| --- | --- | --- | --- | --- |
| 101 | `3a1a9716afa2d9eaf6f099b4405642619debe46e5fc13e4252486e1350b317c5` | [Overview](../ValidationResults/SeededLayouts/seed-101-heavy-overview.png) | [Carrying](../ValidationResults/SeededLayouts/seed-101-heavy-carrying.png) / [Completed](../ValidationResults/SeededLayouts/seed-101-heavy-extracted.png) | [JSON](../ValidationResults/SeededLayouts/seed-101-heavy-layout.json) |
| 202 | `8cf06d17a2765dd809447ad8fff76e455fa73868fd13374699cb23e4eb0240f9` | [Overview](../ValidationResults/SeededLayouts/seed-202-heavy-overview.png) | [Carrying](../ValidationResults/SeededLayouts/seed-202-heavy-carrying.png) / [Completed](../ValidationResults/SeededLayouts/seed-202-heavy-extracted.png) | [JSON](../ValidationResults/SeededLayouts/seed-202-heavy-layout.json) |
| 303 | `ef7ee3704dfb65c773308dd8785dd3c9a947034f637897e5e520ea81cdce3ab7` | [Overview](../ValidationResults/SeededLayouts/seed-303-heavy-overview.png) | [Carrying](../ValidationResults/SeededLayouts/seed-303-heavy-carrying.png) / [Completed](../ValidationResults/SeededLayouts/seed-303-heavy-extracted.png) | [JSON](../ValidationResults/SeededLayouts/seed-303-heavy-layout.json) |

Reports and screenshots are in the already-ignored `ValidationResults/SeededLayouts/`: [Edit results](../ValidationResults/SeededLayouts/verified-edit.xml), [Play results](../ValidationResults/SeededLayouts/verified-play.xml), [fallback navigation](../ValidationResults/SeededLayouts/fallback-play.xml), [seed sample](../ValidationResults/SeededLayouts/seed-sample.csv), [three-seed overview comparison](../ValidationResults/SeededLayouts/three-seed-overviews.png), [preservation and transfer hashes](../ValidationResults/SeededLayouts/preservation-and-transfer.json). Each seed also has Medic overview/carrying/approach/completion captures and pose JSON. These are actual Unity renders; overview uses a temporary review camera and the carrying/completion images use the normal gameplay camera. The comparison is ordered 101 / 202 / 303 left to right. Inspected overview, carrying, approach and completion renders retain readable routes, warm warehouse pools and clear cyan extraction presentation; no missing-material magenta was visible. Static captures do not measure temporal flicker; no floor/art changes were made in this phase.

Preservation checks compare every pre-existing Assets/Packages/ProjectSettings file and existing metadata against the pre-Phase-2 snapshot. Only the approved new prototype scene and its creator change among those existing Unity files; new scripts/tests have new metadata. All 31 prefabs, original scenes/GUIDs, teammate sources/assets, ProjectSettings, Packages and Build Profiles remain byte-identical. Git index/HEAD and stash are untouched; nothing was staged, committed or pushed.

## Observations and limits

- **Teammate-owned UI observation only:** HUD CARRYING text wraps at the capture resolution. It is unchanged.
- Existing pre-Play magenta extraction-line artifact and character Avatar Mask naming warnings remain. Play initialization configures the cyan marker. No audio/VFX or character asset was changed.
- The established zero-normal NavMesh ray seam at world origin can occur in the original map and prototype; complete-path, route-volume and real traversal checks remain authoritative. No navigation algorithm was changed.
- Layout variety is constrained by approved modules and safe slots, rather than unrestricted world generation. The deployment, extraction and perimeter deliberately stay fixed. Seeds 101 and 303 use the same large-building block pattern with the two identical warehouses exchanged; the service buildings, freight, props, lights and cargo socket differ. Catalogue/algorithm edits require a new fingerprint/version and renewed validation; the same integer seed across changed content is not a compatibility promise.
- Static building exteriors and the helicopter remain visual modules: no flight or rope gameplay. Helicopter and environment audio were added in the final delivery.

## Final delivery — production integration and audio

### Build and startup

- `ProjectSettings/EditorBuildSettings.asset` now lists **IndustrialExpansionLargePrototype (index 0)**, SampleScene, IndustrialDistrict. The seeded mission replaced the old `IndustrialExpansion` entry and moved to index 0, because a standalone player always launches index 0. The previous index 0 (near-empty SampleScene) gave the standalone build no playable start. SampleScene and IndustrialDistrict keep their relative order. No Build Profile overrides the shared scene list. The original `IndustrialExpansion.unity` and `IndustrialDistrict.unity` assets and GUIDs are unchanged and not deleted.
- In the editor, open the seeded scene and press Play. In the standalone build, the game opens directly in character selection on a fresh seed.
- Seeds: the first load chooses one seed; each Restart/Retry from the report chooses exactly one new seed (verified in editor tests and in the standalone smoke run); an explicit debug seed reproduces the layout; selection, start and results never allocate a seed. Generation runs once at −500, navigation builds afterwards at −200, and the generator's Start verifies navigation readiness before deployment.
- `ExpansionEnemyIntegrationTests` (teammate test) restarted the retired `IndustrialExpansion` entry. It now asserts the seeded replacement is index 0 when that entry is absent. It retains its enemy checks, and its original restart path runs again if the entry is re-added.

### Audio in the seeded mission

One `Industrial Soundscape` object (added by **Cargo Squad > Maps > Install Industrial Soundscape on Seeded Mission**; the seeded installer calls it too) owns the outdoor bed. It attaches the helicopter loop and machinery emitters to modules by stable catalogue ID after generation, so they follow seeded placement. No prefab, catalogue fingerprint, placement or navigation data changed. The helicopter stays visual-only: no flight, boarding, rope or extraction delay. Details, levels and clip sources are in [Audio-first-pass.md](Audio-first-pass.md#final-pass--survivors-monsters-helicopter-and-environment).

### Assignment matrix (Omar)

| Assigned item | Status | Implementation evidence | Test evidence |
| --- | --- | --- | --- |
| Map expansion | Complete | 60 × 48 m seeded mission, six zones, now the startup build scene | `LargePrototypeAssetTests`, `SeededLayoutPlayTests` (Heavy and Medic extract on 101/202/303), `FinalMissionAssetTests` build-entry test, standalone smoke |
| Additional environment assets | Complete (from the earlier phase) | 31 approved modular prefabs with EnvironmentModule metadata; unchanged this phase | `LargePrototypeAssetTests`, catalogue count check in `FinalMissionAssetTests` |
| Seed-based layouts | Complete | `SeededMapGenerator`/`DeploymentSeedSession`; one seed per load, one new seed per retry, debug replay | `SeededLayoutTests`, `SeededLayoutPlayTests`, `FinalAudioIntegrationTests` retry test, standalone smoke (2 deployments, 2 different seeds) |
| Modular asset reuse | Complete | The same 31 prefabs rearranged per seed via validated slots, rotations and offsets; certified fallbacks | `SeededLayoutTests` (distinct signatures, fallbacks), same-seed emitter placement test |
| Four-survivor audio | Complete where each implementation exists | Heavy/Medic: ability, impact, hurt, death added; approved weapons byte-identical. Scout: fire clip fixed, SMG definition mismatch resolved. Scout/Navy reviews: footsteps, ability, hurt, death | `FinalAudioIntegrationTests` (Heavy/Medic cues, Scout review, Navy review), `AudioFirstPassTests`, `ShellReloadAndSuccessAudioTests`, SHA-256 checks |
| Three-monster audio | Verified complete | Existing `EnemyAudio`: footsteps, all attack contacts/launch, hurt, death. Acid impact not added (no `AcidGlob` impact event) | `EnemyAudioTests`, seeded-mission profile test |
| Helicopter audio | Complete | Seamless 6 s 3D rotor loop on the helicopter module; fades in when the mission starts, out on result; single instance across reloads | `FinalAudioIntegrationTests` lifecycle test, standalone smoke |
| Environmental/background audio | Complete | Quiet stereo yard bed plus local power-room and maintenance machinery loops; selection 55 %, active 100 %, result 35 %; no music, voices or alarms | `FinalAudioIntegrationTests` lifecycle and no-duplicate checks, `FinalMissionAssetTests` |

**Teammate-owned and intentionally unchanged:** monster spawning and AI, bunker/resource management, ammo/armor/healing resources, four-survivor selection (the mission still offers Heavy and Medic), secret cargo puzzle, HUD, controller support, animation, VFX/post-processing, mission outcome rules, damage/balance, the monster audio clips, and GameplayNoise. The only teammate files touched are `ExpansionEnemyIntegrationTests.cs` (build-entry adaptation above) and two presentation-only events in `ScoutReconVisual.cs`.

### Final validation (Unity 6000.3.22f1, isolated copy; the working editor was not driven)

- Edit Mode: **47/47 passed** (33 existing + 14 new).
- Play Mode, full suite with audio (`-batchmode -forceAudio`): **140/145**. One failure came from the build-entry change and is fixed; the focused rerun passed **31/31** (ExpansionEnemyIntegration, FinalAudioIntegration, SeededLayout, AudioFirstPass, ShellReloadAndSuccessAudio, EnemyAudio, MissionResult). The other **4 failures are pre-existing**: they fail identically on a baseline copy without this phase's changes. They are `ScoutReviewMotionTests.RestoredWalkAndHandToPackTransfer` (yields `WaitForEndOfFrame`, unsupported in batch mode), `SurvivalPresentationTests.LowHealthFadesToGreyRedAndHealingRestoresView`, and the two wolf health-bar threshold tests in `WeaponCombatTests`. All four are teammate-owned and were left unchanged.
- macOS Apple Silicon (arm64) development build: succeeded, 0 errors. The single warning is Unity Cloud symbol upload being skipped (not signed in). An instrumented copy of the build, adding only a validation driver kept outside the repository, passed every standalone smoke check:
  - the seeded mission opens at build index 0, and generation plus navigation are ready;
  - character selection is paused, then starts Heavy (first deployment) and Medic (after retry);
  - firing, movement, cargo pickup and extraction (CargoRecovered) all work;
  - the report pauses the game, the helicopter fades out and the ambience ducks to 35 %;
  - Restart loads a different seed, with exactly one seed per deployment;
  - one soundscape and 20 AudioSources in both deployments;
  - no errors or exceptions were logged.

  The clean review build was also launched: it opened the seeded mission, generated once, and logged no errors or missing references.
- No Avatar Mask naming warnings appeared in this phase's test or build logs. If they appear on import, they are the existing, known warnings and are unrelated.


## Final map polish — December 7, 2026

This pass extends the existing unstaged implementation. The original scenes, asset GUIDs, approved audio, survivor selection, HUD, AI, damage, detection, GameplayNoise and mission outcome rules are preserved.

- Layout algorithm `cargo-layout-v4-final-polish` requires at least **10 of the existing 16 major modules** to change by at least 2 m or a validated quarter turn between normal deployments. Identical prefab copies exchanged at identical poses do not count. Building arrangements, cargo-room identity and cargo position (at least 4 m) must also change. The extraction group changes between two validated east-side slots 8 m apart. Normal selection rejects repeated signatures; explicit debug replay remains independent of session history.
- Existing module slot groups remain in use. New validated slot groups move the service pipe bridge and the two previously fixed perimeter lamps. All other lamps, freight, cover, storage, service buildings and indoor buildings continue to use their authored constrained slots. Generation tries up to 96 candidates, preserving the certified fallback pair. A separate cargo stream chooses the indoor host before placement retries, so retries cannot silently change the chosen room. Seeds 101, 202 and 303 select warehouse-01, bulk-storage-shed and warehouse-02 respectively.
- Exactly one existing mission cargo moves to an authored indoor socket. The three enclosed, marked 3 × 3 m bays, entrance clearance, cargo condition, carrying and extraction interactions are retained.
- `SeededFloorRoutes` replaces the fixed freight paint at runtime after placement. Dashed safety-yellow paint starts at deployment, follows the protected southern freight spine and reaches the centre of the active H. Three orthogonal branches connect the main route to the precise room thresholds. Each entrance has a rotated `CARGO BAY 01/02/03` label, independent of which room is active. The quarter-metre route solver avoids module footprints except the final authored doorway approach, and validates every segment against body-height solid geometry before a layout is accepted. Paint has no colliders or triggers. Final native navigation checks include all three entrances and the active extraction centre.
- One runtime `Modular Extraction Zone` parents the existing helicopter, helipad/H, landing boundaries, presentation, cyan marker and CargoExtraction trigger. Their horizontal centres align; the helicopter retains its 5.8 m elevation. Its existing spatial audio is still a child of the helicopter and follows the group. There is no flight or boarding mechanic.
- `FadeableWall` tags opt in only warehouse/shed wall sections and their wall caps/jambs/cladding. `RoomWallOcclusion` checks parallel gameplay-camera rays toward the player, feet and carried cargo, supporting multiple overlapping sections. Obstructing walls fade toward **28%** opacity and restore smoothly; the maximum per-frame step is capped to avoid load-frame popping. MaterialPropertyBlocks preserve each material tint. Transparent material variants are cached per source material for the scene, then destroyed on teardown. Original materials, property blocks and shadows restore on disable/unload; death/result restores opacity. Colliders and navigation obstacles never change.

### Final validation and delivery

- Final full Edit Mode: **51/51 passed**; final focused seeded Edit Mode: **10/10 passed**. The sample covers 69 seeds with **zero fallbacks**, all three indoor hosts, and valid geometry/routes. Session tests verify 48 consecutive normal deployments against the stronger transition rule.
- Final focused Play Mode with audio: **31/31 passed**, no skips. Includes six complete Heavy/Medic cargo missions over 101/202/303, world poses, native paths, singleton counts, room entrance branches, aligned extraction, death/retry, smooth wall opacity/restoration with unchanged colliders, approved survivor audio output, soundscape lifecycle/mix, cargo obstruction and character-input regression. The three debug layout pairs changed **13, 14 and 13 of 16** major modules respectively.
- Full Play Mode with audio: **141/149 passed** on the initial full run. Four failures match the previous saved full-run XML: ScoutReviewMotionTests.RestoredWalkAndHandToPackTransfer (WaitForEndOfFrame is unavailable in batch mode), SurvivalPresentationTests.LowHealthFadesToGreyRedAndHealingRestoresView, and WeaponCombatTests.MedicReleaseDamagesStunsAndIndependentWolfBarsUseThresholds / ShotgunAndBashUpdateActualWolfHealthBarAndDeathHidesIt. Those teammate-owned implementations/tests remain unchanged. The other four full-run failures passed in the final 31-test rerun: one character-input timing failure and three outdated test assumptions. The latter now frame the extraction camera from its actual centre, measure the clean ambience bed separately from relocated local machinery and listen beside the actual helipad, and compare delivered cargo condition with the actual condition after active-enemy gameplay rather than assuming pristine cargo. No audio settings or gameplay rules changed. An intervening run affected by simultaneous build/resource contention is superseded by the final 31/31 result. The entire Play Mode suite was not rerun after these test corrections.
- macOS Apple Silicon (Mach-O arm64) clean development build: **succeeded, zero errors**. The one warning is unavailable Unity Cloud Diagnostics symbol-upload credentials. A separate instrumented build passed **Heavy extraction → Restart → Medic extraction**, changing **12/16 major modules**, switching bulk-storage-shed → warehouse-01, moving cargo **30.9 m**, and moving extraction **8 m**. Both deployments retained exactly one extraction system, one cargo, one soundscape and the expected audio sources; audio fades passed and no errors/exceptions were logged. The validation driver exists only in the isolated build copy and is absent from the clean review app. The clean app was separately launched and generated a valid normal deployment without errors.
- Updated clean review app: `/Users/omaralshehri/All/Visual projects/SWE402-CargoSquad-FinalReviewBuild/CargoSquad.app`.
- Evidence: `ValidationResults/FinalMapPolish/`. Includes fixed-camera full-map and room captures for each debug seed, `seeds-101-202-303-contact-sheet.png`, paired `wall-faded-inside.png` / `wall-restored-outside.png`, `extraction-centred-on-H.png`, actual transform CSV/Markdown, seed sample, runtime logs, full/focused test XML/logs, build logs and `standalone/smoke-report.txt` with normal-deployment captures. Wall images use the same camera for the inside/outside comparison.
- New deployment selection continues searching ordinary reproducible seeds when a transition is rejected. It does not get trapped cycling a certified pair incompatible with the previous cargo-room/extraction combination. Certified plans remain available for explicit deterministic replay.
- All approved audio files/settings are byte-identical to the start-of-pass snapshot. No original scene or original GUID changed, no stash operation occurred, nothing was staged/committed/pushed, and no attribution was added.
- Every source/prefab/document changed or added by this pass is listed in `ValidationResults/FinalMapPolish/changed-this-pass.txt`. The full sorted unstaged delivery list is `/Users/omaralshehri/All/Visual projects/SWE402-CargoSquad-FinalReviewBuild/omar-final-staging-list.txt`; a copy is in the evidence folder as `staging-list.txt`. Validation artifacts are ignored by Git and remain available on disk.
