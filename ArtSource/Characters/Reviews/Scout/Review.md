# Scout recon visual review

Open `CargoSquad/Assets/_CargoSquad/Scenes/Scout_Recon_Review.unity` and press Play. WASD moves, Shift runs, right mouse aims and left mouse fires the visual recoil. C toggles the sample cargo. Q and E turn in 45° steps. V toggles inspection and gameplay scale. H plays Hit, X plays Death and R resets the Scout.

[Watch the restored walk and weapon transfer at normal speed](Scout_restored_walk.gif). The clip uses the review scene’s 45° orthographic camera. Earlier design captures include the [turnaround](Scout_turnaround.png), [gameplay camera](Scout_gameplay_camera.png) and [motion study](Scout_motion.png).

## Current walk approval

The Walk action comes from the Blender snapshot immediately before the last gait rework. Its 1,850 keyframes were restored. All eight meshes and the other twelve actions matched the approved source after reopening the file.

One focused Unity Play Mode test passed. Scout walked at 4.000 m/s and sprinted at 8.000 m/s. The right boot lifted 10.4 cm during swing and moved at most 0.6 mm between sampled planted frames at 60 Hz. The SMG stayed in the right hand during both transfers and on the back socket through pickup, carry and drop. The test also exercised aiming and recoil while walking.

## Assets

| Deliverable | Location |
| --- | --- |
| Editable model, rig, separate SMG, packed atlas and 13 actions | `ArtSource/Characters/Survivors/Scout_Recon.blend` |
| Original Blender construction and export script | `ArtSource/Characters/Scripts/scout_recon.py` |
| In-place refinement and export script | `ArtSource/Characters/Scripts/refine_scout_recon.py` |
| Body, weapon and material | Under `CargoSquad/Assets/_CargoSquad/Art/Characters/Survivors/Scout/` as `Scout_Recon.fbx`, `Scout_Recon_SMG.fbx`, `Recon_FieldAtlas.png` and `Recon_FieldKit.mat` |
| Animator and transform mask | `Scout_Recon.controller` and `Recon_UpperBody.mask` in the same folder |
| Reusable prefab | `CargoSquad/Assets/_CargoSquad/Prefabs/Characters/Scout_Recon_Review.prefab` |
| Visual driver and scene input | `ScoutReconVisual.cs` and `ScoutReconPreview.cs` in `CargoSquad/Assets/_CargoSquad/Scripts/Visuals/` |

The original mesh and 128 × 128 atlas were authored for the supplied concept. The URP Lit material uses the uncompressed, point-filtered atlas. The generic skeleton carries the idle, walking and running weapon pose through an animated socket. A separate weapon pivot adds live aim. Both wrists follow grips on the SMG. Scripts can access `ScoutReconVisual.WeaponPivot`, `MuzzlePoint` (+Z along the bore) and the existing `CargoCarrySocket`.

## Earlier refinement checks

Unity 6000.3.22f1 compiled the Scout scripts and resolved the existing Scout movement definition from the review prefab after reopening the scene. The focused Play Mode review completed with zero errors or exceptions. A separate keyboard-input check exercised the preview through its normal movement controls.

| Change | Observed in the review scene |
| --- | --- |
| Weapon transfer | Holster → Pickup → Carry → Drop → Unholster → Ready. The SMG latched to BackWeaponSocket before pickup. The dominant wrist remained within 0.4 mm of its grip during transfer. Cancellation during holstering and death/reset returned the weapon to MountOrigin. |
| Idle legs | Both boots stayed planted through the sampled idle cycles with zero measurable translation or rotation. Walk and Run transitioned back to Idle. |
| Suppressor | The dark faceted suppressor travels with the separate SMG. MuzzlePoint is at its forward end. Its measured forward-axis error rounded to 0.000°. |
| Close-range aim | A cursor over the body retained the previous aim direction. The sampled strafe stayed within 1° of the aim heading through recoil and recovery. |
| Boots | The reshaped weighted uppers, toe boxes and outsoles retain the original ankle pivots. Maximum sampled stance displacement was 0.4 mm per frame at 60 Hz. The lowest sampled sole vertex was within 0.1 mm of the floor. |
| Sprint | The keyboard check measured 4.500 m/s with W and 8.000 m/s with Shift+W. The sprint clip played 2.315 full gait cycles per second at 8 m/s. Both speeds come from the existing Scout definition. |

The review covers the isolated scene at the 45° orthographic camera angle on level ground. The refined Scout awaits visual approval before deployment.