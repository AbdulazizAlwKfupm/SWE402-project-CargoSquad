# Gameplay completion

Main scene: `Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity` (first build scene). Open with Unity **6000.3.22f1**. The scene filename is retained for existing references; development/task labels are not displayed in the bunker.

## Bunker and survivors

Walk into one of the four head holograms to select **Heavy, Medic, Scout or Navy**. Each head comes from that survivor's actual mesh and keeps its materials. Selection loads the survivor's own definition, weapon, animation driver and saved state. Heavy/Medic use their existing articulated Humanoid setup; Scout/Navy retain their existing Generic skeletons and `ScoutReconVisual` animation driver.

Use the storage shelves to heal, equip armor, replenish ammunition or pack supplies. Look at a nearby hologram to preview that survivor and choose whose storage to use. Visit storage before deploying, then walk into the chosen hologram to deploy directly through its vanish/fade animation. No extra button or field-exit step is required. The marked field exit remains an optional shortcut for the currently selected survivor. Storage drawer fronts and their counts turn toward the bunker camera. Returning from a mission opens the bunker again with damage and equipment preserved.

Each survivor has independent HP, armor, magazine/reserve ammunition and packed supplies. Bunker drawer supplies are shared by all four survivors. First-time profiles initialize from their own CharacterDefinition/WeaponDefinition. Subsequent deployments load saved values; changing survivors does not heal or duplicate equipment. A defeated survivor can use stored healing or open a restart choice by walking into its hologram. **RESET AND PLAY** explicitly restores full health and starting weapon ammunition, sets armor to zero, and clears only that survivor's packed supplies and legacy private stock; shared bunker supplies remain available. **CANCEL** preserves its save. Other survivors and the reward-credit ledger remain unchanged. On death, banked storage remains but carried equipment/supplies are lost. There is no automatic full-heal/reset after failure.

Save: `Application.persistentDataPath/CargoSquad-survivors-v1.json`, written atomically with a backup. The payload is version 2. Existing version 1 private drawer stores migrate once into the shared bank, preserving profile health, armor, ammunition, packed supplies and the extraction reward ledger. Tests redirect saves to unique temporary files and do not overwrite the player's save. Extracted cargo is credited once per round/cargo identifier. Dropping, unlocking, or merely collecting cargo does not credit storage.

## Controls

| Action | Keyboard/mouse | PlayStation controller |
|---|---|---|
| Move | WASD | Left stick |
| Bunker look / gameplay aim | Mouse | Right stick |
| Shoot | Hold left mouse to aim, release to fire; Navy holds to fire automatically | R2 |
| Ability | Q | L1 |
| Cargo / nearby relay / storage | E | Square |
| Sprint | Hold Shift | Hold L2 |
| Reload | R | Triangle |
| Healing / armor / ammunition supply | 4 / 5 / 6, or HUD buttons | Dpad Up / Right / Down |
| UI confirm | Click / Enter | Cross |
| UI back | Esc | Circle |
| Pause gameplay | Esc | Options |

Analog sticks have a radial dead zone of 0.2. Triggers activate at 0.25. Device prompts switch with meaningful device input; controller drift and cursor-lock warps do not steal focus. UI/paused states suppress abilities and weapons; a trigger held across deployment or menu closure must be released before firing. Context interaction is claimed once per frame, so opening the relay cannot simultaneously pick up/drop cargo.

## Existing abilities and weapons

- **Heavy:** existing collision-swept shoulder bash and shotgun. Charge speed, distance, damage and cooldown remain editable on CharacterAbility.
- **Medic:** existing Second Wind restores stamina to 100, capped at maximum; existing stun weapon.
- **Scout:** Cargo Scan highlights nearby active cargo for five seconds; 15-second cooldown, 20m radius. Production SMG uses the existing Scout definition copied to ScoutGameplaySMG, with the existing three-shot burst cadence (0.1 seconds between bullets). The original review weapon asset is preserved. Scout/Navy keep their existing holster/pickup/carry/drop/unholster sequence; firing is blocked while their weapon is stowed or transferring.
- **Navy:** five-second unlimited-ammunition window, 15-second cooldown; existing automatic rifle. Ammunition is not replenished when the effect ends.

HUD bars read Health and PlayerStamina current/max values. Ammo, armor and packed quantities read the existing runtime components. Four distinct ability icons show ready/cooldown state and actual remaining seconds. Health, speeds, stamina and DamageStrength remain editable independently in each survivor's CharacterDefinition asset. Weapon damage and ammunition settings remain in WeaponDefinition assets.

## Enemy encounters

The scene's **EnemySpawnDirector** owns new encounters and reuses the wolf, armored creature and acid spitter AI/audio/damage/death feedback. Prior placed encounters remain preserved but inactive. Configure entries (prefab, role, weight, per-kind cap, clearance and unlock time), spawn interval, first delay, global/difficulty caps, difficulty growth, player distance, bunker exclusion, camera-view avoidance and corpse lifetime in its Inspector.

Placement uses the generated map's NavMesh, complete paths, physical capsule clearance and role checks. Wolves get flanking positions, armored enemies need wider paths, spitters prefer ranged sight lines. When no safe point exists, an interval can produce no enemy. Spawning is blocked in the bunker, while paused, after death and after mission completion. Owned enemies are cleaned up on round end.

## Field supplies and armor

The main scene uses `FieldSupplySpawner`, replacing its old health-only spawner. It places at most **two holograms per supply type** on reachable, clear NavMesh ground and respawns a collected slot after 25 seconds at a new random safe position. Walk near a hologram to collect it: Healing packs one +25 HP use, Armor packs 25 armor points, and Ammo immediately adds 24 rounds to the active weapon reserve. Reload with Triangle / R to use collected weapon ammo. Pickups are claimed once.

Use packed supplies with HUD buttons, keys **4 / 5 / 6**, or **Dpad Up / Right / Down** (heal / armor / ammunition). The ammo-pack action is for ammunition explicitly packed from bunker drawers; field ammo pickups already go straight into the weapon reserve. Healing caps at the survivor's own maximum; armor caps at 100 and absorbs damage before health. The HUD has separate live health, armor and stamina bars in the same compact container. New survivor profiles start with **zero armor**. Existing earned/saved armor is preserved.

Unused packed supplies bank into shared bunker drawers on an alive mission return or the pause menu's Return to Bunker action. HP, equipped armor and weapon ammunition also persist. Death retains banked storage and loses carried supplies/equipment. Banking twice cannot duplicate supplies. Cargo rewards still require extraction.

## Randomized shared extraction rewards

Winning by taking the primary package to the helicopter credits one randomized resource type and quantity to shared bunker drawers: **Ammo 18-60**, **Armor 15-50 points**, or **Healing 1-4 supplies**. These inclusive ranges are Inspector fields on the primary cargo's `RoundCargoResources` component. The roll is chosen once from the round seed; pickup/drop cannot reroll it. Nothing is credited before actual extraction, and the reward ledger prevents duplicates.

In the bunker, look at the character you want to equip, open a drawer with E / Square, and choose Heal, Equip Armor, Replenish Ammunition or Pack Supplies. Every character uses the same shared drawer stock; only the selected character's HP/equipment changes. Armor can use a partial stock below 25 points. Shared stock persists across returns and game restarts, and resetting a defeated survivor does not erase it.

## Reserve cache puzzle: The Lost Access Code

Each newly generated round creates a random **four-digit code**, with numbered fragments **1, 2, 3, 4**. The HUD shows the puzzle title, collection progress and the known digits in their correct slots. Collection order does not matter. For example, fragment 3 showing 7 means the third digit is 7.

Normally fragments are distributed across reachable positions around the map. In 50% of rounds, **fragment 4** is carried by the first spawned enemy. That enemy has a **gold ring and CODE CARRIER / FRAGMENT 4 label**; the HUD also gives its distance. Kill that enemy, then walk over its dropped fragment. If no enemy can be spawned after 24 seconds, or the designated enemy disappears without a drop, the fragment becomes available by the reserve door so the round cannot be blocked by encounter placement.

Find all four fragments, approach the **sealed reserve door**, and interact with **E / Square**. Enter the digits in slot order using the clickable keypad, keyboard numbers and Enter, or controller Dpad navigation and Cross. Delete removes the last digit. The correct code is rejected until all four fragments are found; an incorrect entry clears only the keypad, retaining collected clues. Circle / Esc closes the keypad.

A correct entry slides open the physical, collision-blocking door and enables **one reserve package inside the enclosed package room**. The room has walls, a visible mounted password keypad, and no walk-in bypass while locked. Pick it up using the existing cargo interaction and carry it to extraction for **48 ammunition** in the shared bunker drawers. The primary cargo mission remains separate. Unlocking or merely collecting the package grants no resources. The puzzle and fragments reset each round; banked rewards persist and cannot be credited twice.

## Compact objective map and restart choice

The bottom-right schematic stays outside the central combat view. **S** marks the original start, **P** the live main package location, **H** the helicopter/extraction zone, **K** the password room, and **R** its unlocked reserve package. Gold **1-4** markers locate uncollected code fragments; red **4!** tracks the marked code-carrying enemy. Collected fragment markers disappear and package markers follow carried cargo. Cyan and gold lines are complete NavMesh routes from start to cargo and cargo to helicopter, so the display follows the actual generated layout rather than drawing shortcuts through walls. White marks the player's current position. The map is 220 x 176 reference pixels and does not intercept clicks.

Selecting a zero-health survivor opens a modal restart choice, with Cancel selected by default. Controller Dpad navigation and Cross work, and Circle/Esc cancels. Confirming Reset and Play saves the fresh profile and runs the existing hologram fade into the game. No healing supply is required for this explicit reset.

Triangle reload is shown beside ammunition and in the controller legend; L1 remains the ability button. Device detection refreshes on Input System updates, and a Triangle press reloads directly without relying on the previously displayed input device.

## Settings, controller artwork and credits

**Esc / Options** opens the pause menu in the bunker or active gameplay. Settings contains a master-volume slider, adjustable with mouse or controller left/right and saved in PlayerPrefs (`CargoSquad.MasterVolume`). Controls shows keyboard/mouse and PlayStation bindings together. Circle / Esc returns one page; Options resumes. UI input does not shoot, activate abilities or consume supplies.

HUD and contextual prompts use a local, anti-aliased controller-button sprite atlas (`ControllerButtonSprites`), including L1, Triangle, Square, Cross, Circle, triggers, Dpad directions and Options. No special controller font is required.

Each CharacterDefinition exposes **Shooting Range** (0 = equipped WeaponDefinition range) and **Shot Height Offset** (0 = the capsule/body middle). Edit these per survivor through its visual Inspector's Character Stats section. The shot ray and ground cone use the same body-centred X/Z position; Apply Root Motion and gameplay physics remain unchanged.

The bunker side wall includes a small credits panel: **Created and designed by: Abdulaziz Alwarthan - Omar Alshehri - Ali Aloryd**, with a local holographic cargo-crate logo beside it. Source model materials remain untouched.

## Scene wiring and maintenance

`GameplayCompletionSetup.InstallSpawning`, `.InstallBunker`, `.InstallPuzzle`, `.InstallControls` and `.InstallEventPolish` are editor setup helpers. The resulting scene/prefabs are saved; players do not need to run these methods. Gameplay physics and motion stay on the original PlayerPlaceholder. Apply Root Motion stays disabled. Heavy/Medic import corrections, materials and source asset GUIDs are retained.

New runtime components include EnemySpawnDirector, BunkerSession/BunkerRepository, SurvivorArmor, SurvivorInventory, RoundCargoResources, SecretCargoPuzzle, CargoScannerDisplay, PlayerInputContext and GameplayPauseMenu. No replacement player movement or enemy AI system was introduced.

## Validation

**55 unique Play Mode tests and 7 Edit Mode tests passed** across the executed regression and final targeted runs. Results are retained in ignored `ValidationResults/EventPolish/` (`event-full.xml`, `event-final.xml`, `edit-mode.xml`, `summary.json`). Rendered screenshots are in its `Screenshots/` folder, including the compact HUD at 800x600 and 1280x800, controls reference, keypad and credits/logo. Earlier implementation failures were corrected and rerun.

Coverage includes all four survivors' actual idle/walk/run limb animation and upright facing; contact deployment; saved HP/armor/ammunition and independent storage; supply placement/caps/respawn, use and duplicate-safe banking; existing weapon combat; L1 ability/Triangle reload; volume and controller menu navigation; rendered controller artwork; both code-fragment variants; enemy death drops; wrong/missing/correct keypad entries; keyboard code entry; fallback when no enemy can spawn; one reward and standard extraction. ProjectLayoutTests checks scene/prefab references and missing scripts, BunkerRepositoryTests checks save/backup data, and WeaponSpreadTests checks pellet limits. No new script compilation errors or Console exceptions remained in the final runs.

The gameplay HUD stays at the edges, the central combat view stays clear, and the small top mission notice fades after 4.5 seconds. Modal settings and keypad pages pause gameplay intentionally.

Physical DualShock 4 hardware and a standalone event-machine build remain unverified. Input System gamepad tests use a simulated controller.

Final submission follow-up: **42 Play Mode checks and 8 Edit Mode checks passed** for restart/cancel of all four survivors, isolated profile reset and saved data, physical door collision and code opening, package retrieval/extraction, placement on four seeded layouts, mini-map NavMesh routes and rendered markers, Triangle reload, controller input and existing weapon combat. Rendered map and reset-dialog checks passed as well. Retained results: `ValidationResults/EventPolish/submission-regression.xml`, `submission-render.xml`, `submission-edit.xml` and `submission-summary.json`. Physical controller hardware and a standalone build remain unverified.

Final publishing validation: **75 Play Mode tests and 10 Edit Mode tests passed**, with zero failures. Results: `ValidationResults/EventPolish/publish-play.xml` and `publish-edit.xml`. This regression covers shared-bank migration and cross-character withdrawals, randomized extraction rewards, direct weapon ammo pickups for all four survivors, the separate armor bar, live package/code minimap markers, movement animations, combat, controller input, puzzle doors, spawning and bunker deployment. Shared stock survives individual survivor resets. Physical controller hardware and a standalone build remain unverified.
