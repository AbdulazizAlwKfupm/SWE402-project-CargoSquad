# Navy Soldier visual review

Open `CargoSquad/Assets/_CargoSquad/Scenes/NavySoldier_Review.unity` and enter Play Mode. Use WASD to move, Shift to sprint, RMB to aim and LMB to fire. E picks up or drops the sample cargo. Q rotates the soldier by 45°, V switches between inspection and gameplay scale, H plays a hit, X plays death, and R resets the review.

[Mesh fit in five poses](Navy_mesh_fit.png) · [Eight-direction turnaround](Navy_turnaround.png) · [Gameplay scale](Navy_gameplay.png) · [Rifle and cargo sequence](Navy_cargo.gif)

## Assets

| Deliverable | Location |
| --- | --- |
| Editable rig, five skinned body sections, separate rifle, packed atlas and 13 actions | `ArtSource/Characters/Survivors/NavySoldier_Review.blend` |
| Body, rifle, atlas, URP material and two-layer Animator | `CargoSquad/Assets/_CargoSquad/Art/Characters/Survivors/Navy/` under the names `NavySoldier_Review`, `NavyServiceRifle`, `Navy_DockAtlas`, `Navy_DockKit` and `Navy_UpperBody` |
| Reusable prefab | `CargoSquad/Assets/_CargoSquad/Prefabs/Characters/NavySoldier_Review.prefab` |

The Navy body and rifle total 10,952 triangles. The standing model measures 1.82 m at prefab scale, between Scout (1.74 m) and Heavy (1.94 m). The shared recon driver owns the grip IK, layered recoil, back socket, and cargo transitions. The prefab reads the existing Navy Soldier definition. The review input reads the existing Navy rifle definition for automatic fire cadence.

The orange headset bridge connects the ear cups across the crown. The trousers use a shared crotch seam and blended knee weights. The boots have a shaped last, an integrated welt and a flexible cuff. The gloves, forearm guards and carrier have clearance for bent-arm poses.

## Verification

The isolated Unity Play Mode test exercised all 13 clips at the 45° camera. Walking measured 4.000 m/s and sprinting measured 7.000 m/s. Both boots stayed planted through the sampled idle cycle. The lowest sole vertex stood 1.0 mm above the floor in idle and reached 0.7 mm above it across the sampled idle, walk and sprint frames. Both wrists followed the rifle while strafing and aiming, including with the cursor over the body. The muzzle moved through recoil and stayed aligned with its barrel axis.

The rifle followed the dominant hand through holstering and retrieval. It latched to the backpack before pickup, stayed there through carrying and drop, then returned to its ready socket. Interrupted pickup, death during transfer, and reset all reached valid attachment states.

This review uses a sample parcel and visual gunfire. Mission cargo authority, selection, HUD, audio, and live weapon effects remain outside the isolated test. The current player equip path selects Heavy or Medic weapon definitions. Deploying Navy with the live rifle requires that integration after approval.
