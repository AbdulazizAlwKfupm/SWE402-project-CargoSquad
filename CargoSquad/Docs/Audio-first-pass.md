# Cargo Squad audio handoff

**Final pass (2026-12-06):** all four survivors, all three monsters, the helicopter and the industrial environment now have integrated presentation audio in the seeded final mission. See [Final pass](#final-pass--survivors-monsters-helicopter-and-environment) below. Earlier sections remain accurate for the approved weapon, reload, footstep, cargo and success audio.

The approved shotgun reloads insert individual shells. Medic now uses the user-approved original energy discharge and electrical recharge previews. Mission success has a brief electronic completion cue; all other sounds are preserved.

## Behavior and tuning

- Medic audio only: the approved original procedural previews are applied byte-for-byte to `StunFire.wav` (0.48-second energy discharge) and `StunReload.wav` (exactly 1.30 seconds, ready snap at 1.17). No sampled audio or Call of Duty recordings were used. Fire/reload peaks are −9/−12 dBFS; volume remains 0.28. Existing fire/reload callbacks, ammo timing, GUIDs, gameplay and approved Heavy audio are unchanged.

- Shotgun: each committed shell adds 1 to magazine, removes 1 from reserve and plays one insertion cue in the same frame. Only missing shells are loaded. Full magazine or empty reserve does nothing. The finishing/rack cue plays once after the final insertion. The legacy fixed reload clip is excluded from the commit; shotgun reloads reference only the insertion and rack clips.
- `HeavyShotgun.asset` controls `shellInsertInterval` (0.65 seconds), `shellInsertClip` and `reloadFinishClip`. There is an initial insertion delay, one interval per inserted shell, then time for the last insertion and rack. Approximate totals: empty 0/5 → 5 inserts, 4.42 seconds; 2/5 → 3 inserts, 3.12 seconds; 0/5 with 2 reserve → 2 inserts, 2.47 seconds.
- Repeated reload requests cannot overlap. Fire with a loaded shell, explicit `CancelReload`, disable, focus loss, pause, death or scene unload cancels pending insertions and rack audio; already committed shells remain. Other weapons retain their timed magazine reload. Reload sounds never emit AI `GameplayNoise`.
- Existing character controllers have no reload animation/state/parameters, so there is no supported animation to synchronize. Character assets and controllers are unchanged. `ReloadCuePlayed` exposes the exact ammo/cue moment for future animation integration.
- `MissionSuccessAudio` subscribes to the existing `ResultFinalized` event. Only `CargoRecovered` plays, once per scene. Entering extraction without cargo, cargo-loss escape and death remain silent. The 1.3-second cue plays independently of gameplay time/listener pause, without delaying or changing the result screen or mission logic.
- Player audio settings remain in `Audio/Resources/CargoSquadPlayerAudio.asset`: success volume 0.25, footsteps 0.22, cargo 0.30. Weapon volume remains 0.28. Footsteps still require resolved grounded movement; cargo uses one pickup/drop/slip voice. The optional local Configure First Pass helper is excluded from the commit; all required references are serialized in the weapon/settings assets.

## Credits and source records

| Original creator and source | Selected audio |
| --- | --- |
| [zer0_sol — Shotgun Reload Sound effects](https://opengameart.org/content/shotgun-reload-sound-effects) | `Subsequent Shells.mp3` for individual insertions and `Rack.mp3` for finishing. Trimmed, faded and level-balanced; insertion tempo 1.25× without pitch change. |
| [SnakeF8 — SECOND Authentic Gun Sounds](https://f8studios.itch.io/snakes-second-authentic-gun-sounds-pack) | Shotgun/rifle/pistol fire, dry fire and other mechanical reload cues. |
| [Kenney — Impact Sounds](https://kenney.nl/assets/impact-sounds) | Concrete footsteps; light/heavy wood for cargo pickup/drop/slip. |
| Original procedural synthesis — CC0 | Approved Medic fire/reload, synthesized from scratch without input audio. `MedicEnergy-CC0.txt` retains the grant and preview origin. |
| [Kenney — Sci-fi Sounds](https://kenney.nl/assets/sci-fi-sounds) | Success cue derived from `forceField_002.ogg` as three ascending pitched accents with soft fades, capped at −12 dBFS. This is a designed electronic cue, not a pre-existing victory jingle. |

All source audio is CC0. Licenses, creator permission records and source links are retained in `Audio/Licenses`; the gun ZIPs contain no standalone licenses, so their public CC0 declarations are documented there. `SelectedClips.json` records original archive members, SHA-256 hashes and edits. Original ZIPs remain outside Assets. [CC0 permits modification and public redistribution of the audio files](https://creativecommons.org/publicdomain/zero/1.0/).

## Validation and listening

Medic approved-preview application: all 3 targeted Unity 6000.3.22f1 Play Mode tests passed in the isolated copy. Tests verified nonzero fire and reload DSP output (including the late recharge), 48 kHz source playback, exact 0.48/1.30-second clip lengths, ammo staying unchanged before 1.3 seconds and refilling at the original reload boundary. All-weapon audio and non-shotgun magazine reload regressions passed. Both WAVs match the approved previews byte-for-byte; all other sounds, gameplay, GUIDs and existing local work are unchanged. The CC0 grant is retained. Checks were programmatic; the owner approved the previews by listening.

Earlier full-suite validation:
Unity 6000.3.22f1: all 12 focused Play Mode tests passed with audio enabled in an isolated project copy; the owner's open editor was untouched. Cases verified 0/5 → 5 insertion sounds, 2/5 → 3, full → 0, 0/5 with 2 reserve → 2, no reserve → 0, and 4/5 with 1 reserve → 1; each successful reload finishes once. Tests cover repeated R, API and real mouse fire interruption, cancellation, disable/focus/pause/equip, death before/after an insertion, and scene unload. Other weapons retain timed magazine reloads. Success produced nonzero DSP output while the result panel and listener were paused, played once on cargo recovery, and stayed silent for other outcomes. Existing footstep/cargo checks also passed. No perceptual listening has been performed. In IndustrialDistrict, compare 0/5, 2/5, full and low-reserve reloads; interrupt loading; then deliver cargo and listen over the paused report. Confirm the insertion count matches ammo and the finishing cue plays once.

Manual commit scope: 18 active WAVs and their metas, CC0/source records, the audio settings asset, four weapon assets, runtime scripts, two Play Mode test files and this handoff. Exclude the unused `ShotgunReload.wav`/meta, optional `AudioFirstPassSetup.cs`/meta, preview/source recordings, caches, the Medic material and old asphalt files. Existing tracked parent/assembly/meta dependencies are already in main.

Commit-candidate validation: Unity 6000.3.22f1 passed all 12 focused Play Mode tests from HEAD plus exactly the 73-file audio whitelist, with the optional setup helper and retired fixed shotgun clip absent. The smoke test checks the active shotgun insert/rack clips; non-shotgun timer assertions allow 1 ms for float timestamp subtraction. This preparation does not change approved audio or runtime behavior.

## Final pass — survivors, monsters, helicopter and environment

Everything here is presentation-only. It subscribes to existing events (`Health.HitReceived`/`Died`, `CargoExtraction.ResultFinalized` through the mission result, the review visuals' shown hit/death) or reads existing public state (`CharacterAbility.CooldownRemaining`/`IsCharging`, `CharacterSelection.HasStarted`, `ScoutCargoScanner.Active`, `NavySoldierReviewInput.Unlimited`). Nothing emits `GameplayNoise`, and no damage, balance, ammo, reload timing, AI, movement, cargo, extraction or mission-outcome rule changed. Approved Heavy, Medic, Navy, Scout pistol and dry-fire clips are byte-identical (SHA-256 checked by `FinalMissionAssetTests`).

### Survivors

| Survivor | Fire / reload / dry fire | Footsteps | Ability | Hurt / death |
| --- | --- | --- | --- | --- |
| Heavy (mission) | Approved shotgun fire, shell-by-shell insert + one rack, dry fire (unchanged) | Shared concrete steps (unchanged) | Shoulder-bash whoosh on activation; impact thud when the bash stops early against a wall or target | Shared hurt / death |
| Medic (mission) | Approved electrical fire and 1.30 s recharge (byte-identical) | Shared | Rising "second wind" energy cue | Shared |
| Scout (review scene) | **Fixed:** every committed round now plays the referenced pistol fire clip in the same frame its ammo is spent; reload and dry fire unchanged | Shared, from real displacement | Recon-scan sonar ping when the scan starts | Shared, when the hit/death reaction is shown |
| Navy (review scene) | Approved rifle fire/reload/dry fire (unchanged) | Shared | Overdrive (unlimited-ammo) charge cue | Shared |

- **Scout mismatch:** the burst review weapon called itself "SMG" but referenced the production `ScoutPistol` (PISTOL, 18°). It now references `ScoutReviewSMG.asset`, an exact copy of the pistol's damage, range, magazine/reserve, reload, volume and clips, named "SMG" with the 20° cone the review already used. Its status label now comes from that definition. Production `ScoutPistol.asset` is untouched, so balance is unchanged.
- Hurt has one voice and a 0.35 s unscaled throttle. A burst of hits plays once, and the killing blow plays death instead of hurt. Death plays once per life. All voices are on the survivor and stop with the scene, so nothing plays after unload or restart.
- The Heavy impact is inferred from the existing behaviour: the ability zeroes its remaining distance on contact, so the bash travels clearly less than its full 3 m. Death, cargo pickup and disable cancellations stay silent.
- Scout and Navy are still review-scene characters. Main-mission selection still offers Heavy and Medic only (teammate-owned, unchanged). `ReviewSurvivorAudio` is added once by each review driver. `ScoutReconVisual` gained two presentation-only events (`HitPresented`, `DeathPresented`) that fire exactly when those reactions are shown.
- Settings: `Audio/Resources/CargoSquadPlayerAudio.asset` — hurt 0.30, death 0.34, ability 0.30; existing footstep/cargo/success values unchanged.

### Monsters

Audit result: `EnemyAudio` already covers movement footsteps, every implemented attack event (wolf bite contact; armored swipe and ground smash contacts; spitter acid launch and claw swipe), hurt (one per volley) and detached death voices for the Mutated Wolf, Armored Creature and Acid Spitter. All three profiles are verified on the seeded mission's real enemies, and the existing attack-trigger test still passes. No architecture, timing or AI change was needed. **No acid-impact cue was added:** `AcidGlob` exposes no impact/collision event, and adding one would change projectile code. The monster clips were supplied by a teammate in commit 95cb00a. This pass did not modify them or add a provenance record, which remains with that owner.

**Manual-review rebalance (2026-12-07):** the monsters were too loud. A three-monster stack (all cues at once, at the listener) peaked at about −2.4 dBFS, louder than any weapon. Only the per-cue volumes in each `EnemyAudio` profile changed. Every cue in one profile is scaled by the same factor, so the relative importance within a monster is preserved, and each monster's loudest cue now peaks near −20 dBFS at the listener. Clips, attack `startAt` timing, the 31→52 m attenuation, events, AI, damage, detection, GameplayNoise and combat are unchanged.

| Profile (`.../Audio/Resources/EnemyAudio/`) | Footsteps | Primary attack | Secondary attack | Hurt | Death |
| --- | --- | --- | --- | --- | --- |
| ArmoredCreature | 0.45 → 0.054 | 0.75 → 0.089 | 0.85 → 0.101 | 0.60 → 0.071 | 0.85 → 0.101 |
| MutatedWolf | 0.30 → 0.049 | 0.75 → 0.123 | 0.70 → 0.115 | 0.60 → 0.098 | 0.80 → 0.131 |
| AcidSpitter | 0.32 → 0.052 | 0.65 → 0.105 | 0.60 → 0.097 | 0.55 → 0.089 | 0.75 → 0.122 |

Measured mix capture (Play Mode, real listener, three monsters within range) for the attack, secondary, hurt and death stacks: before −2.4 / −3.3 / −3.6 / −2.3 dBFS, after −19.2 / −21.9 / −22.3 / −19.0 dBFS. For comparison, the shotgun peaks at −23.1 dBFS. Several monsters together therefore stay within a few dB of a weapon shot and far from clipping. Guarded by `FinalMissionAssetTests.MonsterCuesAreRebalancedBelowWeaponsWithoutChangingTimingOrAttenuation` and `FinalAudioIntegrationTests.MixCaptureKeepsAmbienceCleanAndLocalAndMonsterStackBelowClipping`.

### Helicopter and environment

`IndustrialSoundscape` (one object in the seeded mission scene) owns a quiet 2D stereo outdoor bed. In `Start` (after `SeededMapGenerator` has placed modules at −500), it attaches looping 3D emitters as children of matching `EnvironmentModule` instances, found by **stable catalogue ID**, not scene-object name:

| Voice | Module ID | Level / attenuation |
| --- | --- | --- |
| Helicopter rotor/turbine loop | `industrial.helicopter.v1` | 0.30, linear 26→40 m (local to the helipad/extraction side; silent at deployment and map centre) |
| Power-room transformer hum | `industrial.power-room.v1` | 0.24, linear 26→36 m (local only) |
| Maintenance machinery / pump | `industrial.maintenance-area.v1` (also `industrial.service.v1` if placed) | 0.20 / 0.22, linear 26→36 m (local only) |
| Outdoor yard bed | scene (2D) | 0.08 |

The values above are after the 2026-12-07 manual-review fix (before: helicopter 32→80 m; power room 0.32, 30→44 m; machinery 0.26–0.28, 30→42–44 m; bed 0.09). The listener sits about 31 m from the ground under the top-down camera, which sets the minimum distances. Emitters are module children, so they follow every seeded pose. Identical loops start at different offsets, have doppler disabled and use voice priority 200, so weapons, enemies, footsteps, cargo and the success cue win any voice contention.

| Phase | Helicopter | Bed and machinery |
| --- | --- | --- |
| Character selection (paused) | Silent | 55 % |
| Mission active | Fades in over 3 s | 100 % |
| Mission result (paused) | Fades out over 2 s | Duck to 35 %, keep playing under the report |
| Scene unload / restart / redeploy | Stops with the scene | Stops with the scene |

Fades use unscaled time, so they run through both pauses. The helicopter has already faded out when the report is shown. At restart, the remaining 35 % beds stop with the scene, because no object survives the reload to fade them. A redeployment builds exactly one new set. A repeated `Build()` call and module re-enables never duplicate voices. No music, voices, alarms or continuous high-frequency content. The helicopter stays visual-only.

**Background "static" — source and fix (2026-12-07).** Solo captures at the real listener identified the source. The main source was the helicopter rotor loop: its chop is noise-based, with most of its energy above 500 Hz. The old 32→80 m range made it audible across the whole map, at −44.3 dB of the −43.7 dB total at deployment and −37.4 dB at the map centre. The second source was the first-pass yard bed, which was built from broadband 35–900 Hz noise. The fix has three parts:

- The helicopter now attenuates over 26→40 m. It is silent at deployment and the map centre, and about −42 dB near extraction/the helipad.
- `IndustrialAmbienceLoop.wav` was regenerated in place, keeping its GUID and import settings, as a clean original drone: a 55 Hz fundamental with slowly beating partials, plus a rumble below 160 Hz. It has nothing above about 400 Hz and no noise layer.
- The machinery loops were tightened so they are heard only near their modules.

Total deployment ambience fell from −43.7 to −50.7 dB, and weapons and cues sit well above it. The bed's brightness (RMS of sample differences ÷ RMS) fell from 0.039 to 0.010. Guarded by `FinalMissionAssetTests.AmbienceBedIsCleanLowAndSeamlessAndLocalLoopsStayLocal` and the mix-capture Play Mode test.

### New clips and sources

| Destination | Source | Length / format | Peak / RMS |
| --- | --- | --- | --- |
| `Audio/Clips/SurvivorHurt.wav` | Kenney Impact `impactPunch_medium_001` (CC0) | 0.40 s mono | −12 / −27.7 dBFS |
| `Audio/Clips/SurvivorDeath.wav` | Kenney Impact `impactPunch_heavy_000` + `impactSoft_heavy_001` (CC0), non-vocal body fall | 0.73 s mono | −11 / −26.7 |
| `Heavy/Audio/HeavyBashWhoosh.wav` | Original synthesis (CC0) | 0.46 s mono | −13 / −28.3 |
| `Heavy/Audio/HeavyBashImpact.wav` | Kenney Impact `impactPunch_heavy_003` (CC0) | 0.47 s mono | −11 / −27.3 |
| `Medic/Audio/MedicSecondWind.wav` | Original synthesis (CC0) | 0.95 s mono | −12 / −20.9 |
| `Scout/Audio/ScoutReconScan.wav` | Original synthesis (CC0) | 1.10 s mono | −14 / −30.9 |
| `NavySoldier/Audio/NavyOverdrive.wav` | Original synthesis (CC0) | 0.72 s mono | −12 / −18.3 |
| `Environment/IndustrialExpansion/Audio/HelicopterRotorLoop.wav` | Original synthesis (CC0) | 6.0 s mono loop | −6 / −21.8 |
| `.../IndustrialAmbienceLoop.wav` | Original synthesis (CC0), regenerated 2026-12-07 | 16.0 s stereo loop | −18.3 / −30 |
| `.../PowerHumLoop.wav` | Original synthesis (CC0) | 8.0 s mono loop | −11.1 / −20.0 |
| `.../ServiceMachineryLoop.wav` | Original synthesis (CC0) | 8.0 s mono loop | −8.7 / −21.0 |

All are 44.1 kHz 16-bit PCM with zero DC offset and no clipped samples, imported without Unity normalisation so the conservative levels hold. Every loop is built from integer-periodic components, so the end-to-start seam step is no larger than the largest step inside the loop (verified per file). One-shots have no lead-in silence over 1 ms beyond natural tails.

`Audio/Licenses/FinalPassAudio-CC0.txt` holds the CC0 grant and the Kenney derivation notes. `FinalPassAudio-Synthesis.py` reproduces every clip byte-for-byte (fixed NumPy seed; reproduction checked). The regenerated bed uses its own seed 402202616 (`industrial_bed()`), so the other ten clips are unchanged. The retired noise bed (`industrial_bed_v1()`) is kept only to preserve the shared random stream and is not written. `SelectedClips.json` has an entry per clip with destination, output SHA-256, archive and member names, source SHA-256, processing, duration, channels, sample rate, peak, RMS, DC offset and loop-seam data. Only the three selected Kenney members were decoded; the ZIP stays outside Assets. No YouTube, commercial game or unclear-license audio was used.

**Perceptual approval is pending:** all checks above are programmatic. Listen in the final build to the hurt/death weight, the bash whoosh/impact, the three ability cues, the helicopter near the pad (it is intentionally silent at deployment), the power-room hum while walking past it, the monster level against weapons, and the yard bed for any remaining static.

## Global ambience removal — December 7, 2026

Manual review rejected the continuous noise. The earlier low-bed approach is superseded: there is now no runtime global ambience source. `IndustrialAmbienceLoop.wav` remains an unused historical asset, its settings reference is null, its configured volume is zero, and `IndustrialSoundscape.Build()` never creates a bed. Loading an older settings reference cannot recreate one; the environmental emitter rejects non-spatial/bed initialization.

The before-change standalone audit identified all four loops in the actual seeded mission, with no unidentified loops:

| Source / clip | Prior configuration | Measured at deployment / centre | Cause |
| --- | --- | --- | --- |
| `Industrial Soundscape/Industrial Ambience Bed` / `IndustrialAmbienceLoop` | volume .08, blend 0, min 1 / max 2 m | −51.1 / −51.7 dBFS solo | A 2D source ignores distance, so its drone/rumble plays everywhere, including selection and all three rooms. |
| `Phase 1 Fixed Modules/power-room/Machinery Audio (industrial.power-room.v1)` / `PowerHumLoop` | volume .24, blend 1, min 26 / max 36 m | −43.7 / −35.9 dBFS solo | The clip mixed a fan-noise layer into the electrical hum; the oversized range reaches deployment and rooms. |
| `Phase 1 Fixed Modules/south-machinery/Machinery Audio (industrial.maintenance-area.v1)` / `ServiceMachineryLoop` | volume .20, blend 1, min 26 / max 36 m | −42.0 / −38.8 dBFS solo | Noise rumble, airflow and repeating 1.5 Hz pump strokes produce the train/fan-like layer over a large area. |
| `Phase 1 Fixed Modules/Modular Extraction Zone/extraction-helicopter/Helicopter Rotor Audio` / `HelicopterRotorLoop` | volume .30, blend 1, min 26 / max 40 m | silent / −46.8 dBFS solo | Chopped noise, rumble and tail noise remain audible at centre and one warehouse. |

Combined environmental output before removal was **−38.4 dBFS at deployment**, **−34.3 dBFS at centre**, and **−46.4 dBFS during selection**. These were actual stereo listener DSP recordings in the standalone app on debug seed 101, not estimates from AudioSource settings.

The three local clips are replaced in place, retaining their GUIDs. `LocalEnvironment-Synthesis.py` generates only periodic harmonic tones: an 11 Hz rotor pulse on 110/220/330 Hz tones, a 100/200/300 Hz electrical hum, and a 120/240/360 Hz service hum. There are no random/broadband noise, airflow, pump or noise-rumble layers. The existing survivor/weapon/cargo/success/monster PCM and audio configuration are unchanged. The old broad-noise generator is retained as historical source; the clip records now identify the replacement generator and current hashes.

The helicopter uses **8–12 m** 3D attenuation and preserves its mission-result fade. Machinery uses **1.2–4.5 m**. The existing camera listener is left untouched: each environmental anchor has an invisible `Local Spatial Voice` child that projects its source-to-survivor displacement around that listener. This makes the short 3D ranges correspond to the survivor, preserving spatial panning without changing the listener or any approved gameplay sound's attenuation. Beyond max distance the source volume is zero and playback stops. All environmental voices are stopped during character selection and fade/stop on the result screen. Restart creates one helicopter and the two matching local machinery sources, with no bed.

The complete before/after source inventory, probe positions, per-source and combined listener measurements, unnormalised stereo WAV captures, test results, clean-build log and standalone restart report are in `ValidationResults/LocalAudioSilence/`. The inventory's `configured_volume` column is the full active-phase source setting; distant and selection-time live volumes are zero. Each source has its own deployment, centre and three-room audibility columns. Near-source recordings are positive DSP controls, so an inactive audio device cannot make the silence checks pass.

Final standalone results (seeds 101, 202, 303 and one normal Restart):

| Remaining loop | Full active volume | Spatial blend | Min / max | Deployment | Centre | All three rooms |
| --- | --- | --- | --- | --- | --- | --- |
| HelicopterRotorLoop | .30 | 1 (fully 3D) | 8 / 12 m | silent | silent | silent |
| PowerHumLoop | .24 | 1 (fully 3D) | 1.2 / 4.5 m | silent | silent | silent |
| ServiceMachineryLoop | .20 | 1 (fully 3D) | 1.2 / 4.5 m | silent | silent | silent |

Their exact AudioSource GameObject paths are:

- `Phase 1 Fixed Modules/Modular Extraction Zone/extraction-helicopter/Helicopter Rotor Audio/Local Spatial Voice`
- `Phase 1 Fixed Modules/power-room/Machinery Audio (industrial.power-room.v1)/Local Spatial Voice`
- `Phase 1 Fixed Modules/south-machinery/Machinery Audio (industrial.maintenance-area.v1)/Local Spatial Voice`

Every quiet probe recorded digital zero in the real listener stream (RMS and peak reported as −180 dBFS, the reporting floor). Near-source positive controls measured approximately **−37.5 dBFS helicopter**, **−53.4 dBFS power**, and **−56.5 dBFS service**. Walking away stopped the relevant source and restored digital silence. All four deployments contained exactly three identified spatial loops, one of them helicopter, with no global bed or unidentified loop. Restart created exactly one new deployment without duplicate sources. The standalone helicopter played before the result, faded gradually after the result, and stopped; selection remained silent.

Validation: **16/16 focused Edit Mode**, **19/19 Play Mode audio regressions with actual DSP output and no skips**, plus the complete standalone audit **PASS**. The Play Mode run includes environmental silence/proximity across all three seeds and restart, approved Heavy/Medic/Scout/Navy cues, weapon/reload/success/cargo audio and enemy audio checks. Map, route, wall-fade, cargo, extraction, layout, survivor/weapon and monster assets/scripts were checked against the start-of-pass hashes and remain unchanged (919 protected files verified).

The clean Apple Silicon arm64 development app built successfully with zero errors; the single build warning is the existing unavailable Unity Cloud Diagnostics symbol upload. Its production `CargoSquad.Runtime.dll` is byte-identical to the audited build; the separate audit driver is absent from the clean app. The updated review app is `/Users/omaralshehri/All/Visual projects/SWE402-CargoSquad-FinalReviewBuild/CargoSquad.app`, separately launched without errors. The procedural audit isolates environmental loops by muting one-shot voices and holding the survivor at documented probe positions in its validation-only build; these changes are not present in the clean app. Gameplay sound output is tested separately by the regression suite.

Evidence: `ValidationResults/LocalAudioSilence/after/loop-inventory.csv`, `after/measurements.csv`, `after/probe-positions.csv`, `after/report.txt`, corresponding `before/` measurements, unnormalised WAV captures, clip hash/seam analysis, test XML/logs and clean-build log. `changed-this-pass.txt` lists the exact files edited/added for this request. Nothing was staged, committed or pushed; no stash operation or attribution was added.
