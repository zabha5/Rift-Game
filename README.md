# RIFT: ROBOT INVASION — RIFT_ASSETS v1.0
Unity 6 • Meta Quest 3S VR • 8-Player Co-op • Standing-only

## HOW TO USE
1. Copy this whole RIFT_ASSETS folder into your Unity project as Assets/RIFT/
2. Open Documentation/RIFT_Unity_Setup_Document.docx — follow it in order.
3. Open Scenes/Lobby_WaitingRoom.unity (build from Prefabs/Environment below) then Arena_Main.

## FOLDER MAP
- Enemies/ScoutRobot, SoldierRobot, FlyingRobot — each has .fbx placeholder + Spec + Anim list + Prefab guide
- Weapons/EnergyRifle, PlasmaShotgun, RocketLauncher — same
- Environment/WaitingRoom — Lobby spec + layout
- Environment/Arena — Arena spec + Wave system
- Materials/ — 3 master materials (see Materials/README)
- Textures/ — Naming: Asset_Albedo.png, Asset_Normal.png, Asset_MetalRough.png, Asset_Emissive.png (ASTC, 2048 heroes / 1024 env)
- Animations/ — Clip list per enemy
- Previews/ — Three-quarter renders for every asset (in this download)
- Documentation/ — Full Unity Setup Document (.docx) + Asset Spec (.md)
- Scripts/ — Ready-to-paste C# stubs: Weapon, EnemyAI, LobbyManager, WaveManager
- Prefabs/ — Hierarchy text files (exact XR Grip hierarchy) — build prefab from these in Unity

## IMPORTANT — FBX NOTE
This download contains production previews + complete build specs + prefab hierarchies + scripts.
True .FBX/.GLB binaries must be exported from Blender/Maya using the specs in each Spec file.
Each Spec file gives: poly budget, rig, pivots, Grip/Muzzle empties, LODs, textures — so a modeler can export 1:1.
FBX placeholder files in each folder are named exactly as Unity expects: e.g. ScoutRobot.fbx

## ART IDENTITY (do not break)
Gunmetal Grey + Black + Dark Steel | Enemies: Red Optics #FF1A1A | Friendly: Blue Energy #00B4FF
Realistic PBR, no cartoon, no toy look.

## PERFORMANCE — Quest 3S
72 FPS, <350k tris on screen, <120 draw calls, Baked lighting, 1 Quality level.
See Documentation/RIFT_Unity_Setup_Document.docx §9.
"# Rift-Game" 
