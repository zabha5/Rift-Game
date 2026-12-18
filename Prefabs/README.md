# Prefab Hierarchies — Build exactly like this in Unity
See Documentation/RIFT_Unity_Setup_Document.docx §4-5 for full hierarchies.
ENEMY: Root (feet) > Model (FBX, Animator, LODGroup) + Hitbox_Head/Body + Muzzle + DeathFX_Spawn
WEAPON: Root > Model + Grip_R/AttachTransform + Grip_L + Muzzle + Eject + Moving Parts + XR Grab Interactable + Rigidbody(Kinematic)
WAITING ROOM: Lobby scene > Environment (Static) + WeaponRacks + Lockers + Holograms + SpawnPads x8 + Network (LobbyManager, NetworkManager)
