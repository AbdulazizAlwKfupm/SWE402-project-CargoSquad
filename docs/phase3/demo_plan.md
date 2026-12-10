# Cargo Squad — final demo and fallback

Presenters: Abdulaziz Alwarthan (202160310), Ali Aloryd (202322750), Omar Alshehri (202177130).

## Five-minute live demonstration

| Time | Show | Explain |
|---|---|---|
| 0:00–0:40 | Bunker, four distinct rotating heads, shared drawers; select Heavy by contact | One active survivor; shared supplies and independent persistent loadouts |
| 0:40–1:20 | Walk, sprint, shotgun, shell reload and Q bash against solid cover | Data-driven stats, real limb animation, collision-limited charge, root motion off |
| 1:20–2:00 | Wolf approach, armored telegraph, ranged acid; retreat around cover | State-driven AI, noise/LOS, NavMesh paths and bounded encounter spawning; audio and visual attack cues |
| 2:00–2:40 | Collect a numbered note, show HUD/minimap and reserve-room keypad | Random four-digit code; slot order; possible marked-enemy drop; optional branch |
| 2:40–3:30 | Main package P, carry/weapon stow, occupied-room roof fade, extraction H | Grip/condition, hand/socket alignment, clear sight lines; one committed win |
| 3:30–4:10 | Return to bunker; shared random reward, select Medic/Scout/Navy | Medic restores stamina; Scout scan; Navy timed overdrive; roles retain their own HP/ammo |
| 4:10–5:00 | Settings/controls and report's measured performance chart | Present measured hardware/frame times, known issues and scope changes, then team lessons |

If a random route is lengthy, demonstrate the puzzle separately before the live presentation, or show the fallback clip. Do not enter QA arguments for the live demonstration and do not describe teleport-assisted evidence as a continuous normal playthrough.

## Rehearsal and fallback procedure

1. Extract the RC ZIP to a writable local directory; launch without Unity, a network connection or source folders.
2. Check 1920×1080 and one lower resolution, readable HUD, sound, keyboard and the actual event controller. Keep the entire build folder together.
3. Preserve an existing save unless the team explicitly chooses full reset in the bunker. QA uses a separate disposable file.
4. Complete one normal cargo extraction and one failure/restart before the event. Confirm result and shared stock exactly once.
5. Open `docs/phase3/delivery/CargoSquad-Phase3-Fallback.mp4` before presenting. If the live application fails, switch to it immediately, explain what is recorded, and finish with the report evidence.
6. The generated fallback is real footage from the same release executable, with scripted inputs and repositioning between sequences. It demonstrates selection, four roles, movement/weapons/abilities, pickup/carry and extraction; it is not a replacement for a normal end-to-end rehearsal.

## Suggested speaking split

Abdulaziz: player/cargo/bunker/UI/controller flow and persistence. Ali: combat, AI, rigs, animation and VFX. Omar: seeded environment, room visibility, lighting and sound. Everyone should be able to explain integration boundaries and one measured limitation. This split is based on repository ownership and should be confirmed by the team.

## Questions to prepare

- Why does a visual rig not own the player's Rigidbody or root motion?
- How are attack damage, audio and VFX synchronized without duplicate hits?
- What does the seed reproduce, and what remains nondeterministic in Unity physics/AI timing?
- Which measurements are standalone versus historical Editor captures?
- Why did the final loop and puzzle differ from the Phase 1 proposal?
- What would you optimize next based on p95 frame time rather than average FPS?
