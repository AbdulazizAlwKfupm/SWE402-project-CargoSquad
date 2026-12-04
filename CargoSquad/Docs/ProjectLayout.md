# Cargo Squad project layout

Open the Unity project at `CargoSquad/`. Gameplay maps are under
`Assets/_CargoSquad/Scenes/Main/`. The character review scenes are standalone
and are outside the main build scene list.

```text
CargoSquad/Assets/
├── _CargoSquad/
│   ├── Characters/
│   │   ├── Survivors/
│   │   │   ├── Scout/
│   │   │   ├── Heavy/
│   │   │   ├── NavySoldier/
│   │   │   └── Medic/
│   │   ├── Enemies/
│   │   │   ├── MutatedWolf/
│   │   │   ├── ArmoredCreature/
│   │   │   └── AcidSpitter/
│   │   └── Shared/ (AI, player systems, visuals, shared materials)
│   ├── Scenes/
│   │   ├── Main/ (IndustrialDistrict, IndustrialExpansion)
│   │   ├── Preview/
│   │   │   ├── Survivors/ (four reviews and two showcases)
│   │   │   └── Enemies/ (SpitterReview, ArmoredCreatureReview)
│   │   └── Testing/ (SampleScene)
│   ├── Cargo/ (scripts, prefabs, materials, data, audio)
│   ├── Combat/ (scripts, prefabs, materials, shared VFX)
│   ├── Missions/ (scripts, prefabs, audio)
│   ├── UI/ (scripts, prefabs)
│   ├── Camera/Scripts/
│   ├── Environment/IndustrialExpansion/
│   ├── Audio/ (shared clips, Resources, licenses)
│   ├── Art/ (existing external and local-only enemy packages)
│   ├── Editor/
│   ├── Scripts/ (runtime assembly definition and shared core)
│   └── Tests/ (EditMode, PlayMode)
└── Unity settings and packages

ArtSource/Characters/
├── Survivors/<character>/Blender/
├── Enemies/<character>/Blender/
├── Scripts/
└── Reviews/
```

Character folders use `Models`, `Animations`, `Materials`, `Prefabs`,
`Weapons`, `Scripts`, `VFX`, `Audio`, `UI`, and `ScriptableObjects`
where applicable. Textures sit with their materials. Scout's production and
review definitions are both in Scout's `ScriptableObjects` folder.

The Blender tools live in `ArtSource/Characters/Scripts/`. Review exporters
write body FBXs to `Models`, weapon FBXs to `Weapons`, and atlases to
`Materials`. Use paths relative to the repository in new tools. The local-only
wolf package retains its existing path and Resources key.

Move Unity assets with the Project window or move the asset and its `.meta`
together. Add scripts to the existing runtime assembly via the feature folder's
`.asmref`. Keep Resources keys stable when relocating their parent folders.
Run `ProjectLayoutTests` after moving scenes or character prefabs.
