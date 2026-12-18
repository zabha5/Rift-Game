using System;
using System.Collections.Generic;
using System.IO;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using RIFT.Audio;
using RIFT.Core;
using RIFT.Multiplayer;
using RIFT.VR;

namespace RIFT.Editor
{
    /// <summary>
    /// Builds the modular VR Multiplayer Arcade mode (Team A Blue vs Team B Red) without disturbing the existing PC single-player game:
    /// - Imports infantry-soldier.glb with Team Blue & Team Red PBR variants
    /// - Builds NetworkPlayer_VR.prefab (NGO NetworkObject + XR Rig + Tracked HK416D + TeamAvatarVisual)
    /// - Builds VR_Lobby.unity (Operator-managed Quest Lobby & Kiosk)
    /// - Builds VR_Arena_PvP.unity (Balanced mirrored 44m x 30m VR two-team industrial combat arena + World-Space Scoreboards)
    /// </summary>
    public static class RiftVrMultiplayerBuilder
    {
        private const string SoldierGlbPath = "Assets/RIFT/VR/SourceModels/infantry-soldier.glb";
        private const string AvatarOutDir = "Assets/RIFT/VR/Avatars/InfantrySoldier";
        private const string VrPrefabsDir = "Assets/RIFT/VR/Prefabs";
        private const string VrLobbyScenePath = "Assets/RIFT/Scenes/VR_Lobby.unity";
        private const string VrArenaScenePath = "Assets/RIFT/Scenes/VR_Arena_PvP.unity";
        private const string PcArenaScenePath = "Assets/RIFT/Scenes/Arena_Main.unity";
        private const string Hk416PrefabPath = "Assets/RIFT/Weapons/Imported/gun_rifle_hk416d/gun_rifle_hk416d_FPSView.prefab";
        private const string ScarPrefabPath = "Assets/RIFT/Weapons/Imported/gun_rifle_scar_l_mk16/gun_rifle_scar_l_mk16_FPSView.prefab";
        private const string F2000PrefabPath = "Assets/RIFT/Weapons/Imported/gun_bullpup_fn_f2000/gun_bullpup_fn_f2000_FPSView.prefab";

        [MenuItem("RIFT/Build Complete PC + VR + Windows Standalone (.exe)")]
        public static void BuildEverythingAndWindowsExe()
        {
            RiftProjectBuilder.BuildAll();
            BuildVrMultiplayer();
            VerifyVrMultiplayerAll();
            RiftGameplayVerifier.VerifyAll();
            RiftProjectBuilder.BuildWindowsStandalone();
        }

        [MenuItem("RIFT/Build VR Multiplayer Arcade & Verify All")]
        public static void BuildVrMultiplayerAndVerify()
        {
            BuildVrMultiplayer();
            VerifyVrMultiplayerAll();
            RiftGameplayVerifier.VerifyAll(); // Confirm existing PC single-player mode remains 100% intact!
        }

        [MenuItem("RIFT/Build VR Multiplayer Scenes & Prefabs")]
        public static void BuildVrMultiplayer()
        {
            Debug.Log("[RIFT VR Builder] Starting VR Multiplayer Arcade build...");

            Directory.CreateDirectory(AvatarOutDir);
            Directory.CreateDirectory(VrPrefabsDir);

            // 1. Import uploaded infantry-soldier.glb with distinct Team Blue & Team Red materials
            var avatarImport = RiftGlbAvatarImporter.ImportSkinnedSoldierGlb(SoldierGlbPath, AvatarOutDir);

            // 2. Create Team Blue & Team Red emissive signage materials
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material teamBlueGlow = CreateTeamGlowMat("Assets/RIFT/Materials/Environment/RIFT_TeamBlue_Glow.mat", urpLit, new Color(0.15f, 0.52f, 1f), new Color(0.30f, 1.45f, 2.80f));
            Material teamRedGlow = CreateTeamGlowMat("Assets/RIFT/Materials/Environment/RIFT_TeamRed_Glow.mat", urpLit, new Color(0.95f, 0.18f, 0.14f), new Color(2.80f, 0.35f, 0.20f));

            // 3. Build NetworkPlayer_VR.prefab & NetworkPrefabsList
            GameObject netPlayerPrefab = BuildNetworkPlayerVrPrefab(avatarImport, teamBlueGlow);
            NetworkPrefabsList prefabsList = BuildNetworkPrefabsList(netPlayerPrefab);

            // 4. Build VR_Lobby.unity (18m x 14m x 5m VR Waiting Room with Soldier Avatars + No-VR Desktop Preview) and VR_Arena_PvP.unity
            BuildVrLobbyScene(netPlayerPrefab, prefabsList, avatarImport, teamBlueGlow, teamRedGlow);
            BuildVrArenaPvpScene(netPlayerPrefab, prefabsList, teamBlueGlow, teamRedGlow);

            // 5. Register PC Single-Player + VR Lobby + VR PvP Arena in Build Settings
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(PcArenaScenePath, true),
                new EditorBuildSettingsScene(VrLobbyScenePath, true),
                new EditorBuildSettingsScene(VrArenaScenePath, true)
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[RIFT VR Builder] VR Multiplayer Arcade built successfully!");
        }

        private static GameObject BuildNetworkPlayerVrPrefab(RiftGlbAvatarImporter.ImportedAvatarResult avatar, Material beaconMat)
        {
            string prefabPath = $"{VrPrefabsDir}/NetworkPlayer_VR.prefab";
            var root = new GameObject("NetworkPlayer_VR");

            root.AddComponent<NetworkObject>();

            var cc = root.AddComponent<CharacterController>();
            cc.height = 1.80f;
            cc.radius = 0.36f;
            cc.center = new Vector3(0f, 0.90f, 0f);

            var hitCol = root.AddComponent<CapsuleCollider>();
            hitCol.height = 1.80f;
            hitCol.radius = 0.38f;
            hitCol.center = new Vector3(0f, 0.90f, 0f);

            // Instantiate rigged infantry-soldier.glb avatar for third-person / teammate / enemy visibility
            GameObject avatarInst = (GameObject)PrefabUtility.InstantiatePrefab(avatar.basePrefab, root.transform);
            avatarInst.name = "SoldierAvatarModel";
            avatarInst.transform.localPosition = Vector3.zero;
            avatarInst.transform.localRotation = Quaternion.identity;

            // Overhead glowing team identification chevron & nameplate
            var beacon = GameObject.CreatePrimitive(PrimitiveType.Cube);
            beacon.name = "TeamBeaconMarker";
            beacon.transform.SetParent(root.transform, false);
            beacon.transform.localPosition = new Vector3(0f, 2.08f, 0f);
            beacon.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            beacon.transform.localScale = new Vector3(0.18f, 0.18f, 0.18f);
            UnityEngine.Object.DestroyImmediate(beacon.GetComponent<Collider>());
            beacon.GetComponent<Renderer>().sharedMaterial = beaconMat;

            var nameCanvasObj = new GameObject("OverheadNameplate");
            nameCanvasObj.transform.SetParent(root.transform, false);
            nameCanvasObj.transform.localPosition = new Vector3(0f, 2.30f, 0f);
            nameCanvasObj.transform.localScale = Vector3.one * 0.005f;
            var nc = nameCanvasObj.AddComponent<Canvas>();
            nc.renderMode = RenderMode.WorldSpace;
            var nameTextObj = new GameObject("NameText");
            nameTextObj.transform.SetParent(nameCanvasObj.transform, false);
            var nRect = nameTextObj.AddComponent<RectTransform>();
            nRect.sizeDelta = new Vector2(420f, 64f);
            var nameText = nameTextObj.AddComponent<Text>();
            nameText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            nameText.text = "[BLUE] SOLDIER";
            nameText.fontSize = 36;
            nameText.fontStyle = FontStyle.Bold;
            nameText.alignment = TextAnchor.MiddleCenter;

            // Locate bones from infantry-soldier.glb
            Transform headBone = FindChildByName(avatarInst.transform, "Head");
            Transform leftHandBone = FindChildByName(avatarInst.transform, "Hand_L");
            Transform rightHandBone = FindChildByName(avatarInst.transform, "Hand_R");

            var teamVisual = root.AddComponent<TeamAvatarVisual>();
            SetField(teamVisual, "bodyRenderer", avatarInst.GetComponentInChildren<SkinnedMeshRenderer>(true));
            SetMaterialArray(teamVisual, "teamBlueMaterials", avatar.teamBlueMaterials);
            SetMaterialArray(teamVisual, "teamRedMaterials", avatar.teamRedMaterials);
            SetField(teamVisual, "headBone", headBone);
            SetField(teamVisual, "leftHandBone", leftHandBone);
            SetField(teamVisual, "rightHandBone", rightHandBone);
            SetField(teamVisual, "teamBeaconRenderer", beacon.GetComponent<Renderer>());
            SetField(teamVisual, "overheadNameText", nameText);
            SetField(teamVisual, "overheadCanvasRoot", nameCanvasObj);

            // Local VR Rig Root (active ONLY for IsOwner)
            var vrRigRoot = new GameObject("LocalVRRig");
            vrRigRoot.transform.SetParent(root.transform, false);

            var headObj = new GameObject("VR_HeadCamera");
            headObj.tag = "MainCamera";
            headObj.transform.SetParent(vrRigRoot.transform, false);
            headObj.transform.localPosition = new Vector3(0f, 1.62f, 0f);
            var cam = headObj.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 160f;
            cam.stereoTargetEye = StereoTargetEyeMask.Both;
            headObj.AddComponent<AudioListener>();
            var uac = headObj.AddComponent<UniversalAdditionalCameraData>();
            uac.renderPostProcessing = true;

            var leftHandObj = new GameObject("VR_LeftHand");
            leftHandObj.transform.SetParent(vrRigRoot.transform, false);
            leftHandObj.transform.localPosition = new Vector3(-0.22f, 1.25f, 0.32f);

            var rightHandObj = new GameObject("VR_RightHand");
            rightHandObj.transform.SetParent(vrRigRoot.transform, false);
            rightHandObj.transform.localPosition = new Vector3(0.22f, 1.25f, 0.35f);

            // Attach real HK416D rifle model to VR right hand (stripped to Default layer for stereo rendering)
            Transform muzzleTf = null;
            GameObject hk416Src = AssetDatabase.LoadAssetAtPath<GameObject>(Hk416PrefabPath);
            if (hk416Src != null)
            {
                GameObject gunInst = UnityEngine.Object.Instantiate(hk416Src, rightHandObj.transform);
                gunInst.name = "VR_HK416D_Rifle";
                gunInst.transform.localPosition = Vector3.zero;
                gunInst.transform.localRotation = Quaternion.identity;
                if (gunInst.TryGetComponent(out RIFT.Weapons.WeaponViewVisual oldView))
                    UnityEngine.Object.DestroyImmediate(oldView);
                SetLayerRecursive(gunInst, 0);
                muzzleTf = FindChildByName(gunInst.transform, "Socket_Muzzle");
            }
            if (muzzleTf == null)
            {
                var m = new GameObject("MuzzlePoint");
                m.transform.SetParent(rightHandObj.transform, false);
                m.transform.localPosition = new Vector3(0f, 0.05f, 0.42f);
                muzzleTf = m.transform;
            }

            var netPlayer = root.AddComponent<NetworkPlayerController>();
            SetField(netPlayer, "avatarVisual", teamVisual);
            SetField(netPlayer, "localVrRigRoot", vrRigRoot);
            SetField(netPlayer, "localHeadTransform", headObj.transform);
            SetField(netPlayer, "localLeftHandTransform", leftHandObj.transform);
            SetField(netPlayer, "localRightHandTransform", rightHandObj.transform);
            SetField(netPlayer, "tracerPrefab", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RIFT/Prefabs/VFX/BulletTracerFX.prefab"));
            SetField(netPlayer, "hitImpactPrefab", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RIFT/Prefabs/VFX/ImpactSparksFX.prefab"));

            var vrWeapon = rightHandObj.AddComponent<VRWeaponHandler>();
            SetField(vrWeapon, "networkPlayer", netPlayer);
            SetField(vrWeapon, "muzzlePoint", muzzleTf);

            var vrRig = root.AddComponent<VRPlayerRig>();
            SetField(vrRig, "headCameraTransform", headObj.transform);
            SetField(vrRig, "leftHandTransform", leftHandObj.transform);
            SetField(vrRig, "rightHandTransform", rightHandObj.transform);
            SetField(vrRig, "weaponHandler", vrWeapon);
            SetField(vrRig, "networkPlayer", netPlayer);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        private static NetworkPrefabsList BuildNetworkPrefabsList(GameObject netPlayerPrefab)
        {
            string path = $"{VrPrefabsDir}/RIFT_NetworkPrefabs.asset";
            if (AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(path) != null)
                AssetDatabase.DeleteAsset(path);

            var list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
            list.Add(new NetworkPrefab { Prefab = netPlayerPrefab });
            AssetDatabase.CreateAsset(list, path);
            EditorUtility.SetDirty(list);
            return list;
        }

        private static void BuildVrLobbyScene(GameObject netPlayerPrefab, NetworkPrefabsList prefabsList, RiftGlbAvatarImporter.ImportedAvatarResult avatarImport, Material teamBlueGlow, Material teamRedGlow)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.24f, 0.30f, 0.38f);
            RenderSettings.ambientEquatorColor = new Color(0.14f, 0.16f, 0.20f);
            RenderSettings.ambientGroundColor = new Color(0.07f, 0.08f, 0.10f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.06f, 0.08f, 0.11f);
            RenderSettings.fogDensity = 0.012f;

            Material floorMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/RIFT/Materials/Environment/RIFT_ConcreteFloor.mat");
            Material grateMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/RIFT/Materials/Environment/RIFT_MetalGrating.mat");
            Material wallMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/RIFT/Materials/Environment/RIFT_IndustrialWall.mat");
            Material darkSteel = AssetDatabase.LoadAssetAtPath<Material>("Assets/RIFT/Materials/Environment/RIFT_DarkSteel.mat");
            Material crateMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/RIFT/Materials/Environment/RIFT_WeaponCrate.mat");
            Material hazardMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/RIFT/Materials/Environment/RIFT_HazardTrim.mat");
            VolumeProfile volProf = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/RIFT/Settings/RIFT_VolumeProfile.asset");

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material holoCyanMat = CreateTeamGlowMat("Assets/RIFT/Materials/Environment/RIFT_HoloCyan_Glow.mat", urpLit, new Color(0.10f, 0.72f, 0.90f), new Color(0.25f, 1.85f, 2.40f));

            if (volProf != null)
            {
                var vObj = new GameObject("GlobalPostProcessVolume");
                var vol = vObj.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = volProf;
            }

            // === 18m x 14m x 5m FUTURISTIC INDUSTRIAL VR WAITING ROOM ===
            var room = new GameObject("VR_WaitingRoom_Environment");
            CreateBox("Floor_Main", room.transform, new Vector3(0f, -0.25f, 0f), new Vector3(18f, 0.5f, 14f), floorMat);
            CreateBox("Floor_CenterGrate", room.transform, new Vector3(0f, 0.012f, 0.2f), new Vector3(7.6f, 0.025f, 7.2f), grateMat, addCollider: false);
            CreateBox("Ceiling_Main", room.transform, new Vector3(0f, 5.25f, 0f), new Vector3(18.6f, 0.5f, 14.6f), darkSteel, addCollider: false);

            CreateBox("Wall_North", room.transform, new Vector3(0f, 2.5f, 7.25f), new Vector3(18.5f, 5.2f, 0.5f), wallMat);
            CreateBox("Wall_South", room.transform, new Vector3(0f, 2.5f, -7.25f), new Vector3(18.5f, 5.2f, 0.5f), wallMat);
            CreateBox("Wall_West_Blue", room.transform, new Vector3(-9.25f, 2.5f, 0f), new Vector3(0.5f, 5.2f, 14.5f), wallMat);
            CreateBox("Wall_East_Red", room.transform, new Vector3(9.25f, 2.5f, 0f), new Vector3(0.5f, 5.2f, 14.5f), wallMat);

            // Overhead ceiling trusses & wall accent strips
            for (int x = -6; x <= 6; x += 4)
                CreateBox($"CeilingTruss_{x}", room.transform, new Vector3(x, 4.78f, 0f), new Vector3(0.45f, 0.45f, 14f), darkSteel, addCollider: false);
            CreateBox("BlueWall_GlowStrip", room.transform, new Vector3(-8.92f, 3.85f, 0f), new Vector3(0.08f, 0.20f, 12.2f), teamBlueGlow, addCollider: false);
            CreateBox("RedWall_GlowStrip", room.transform, new Vector3(8.92f, 3.85f, 0f), new Vector3(0.08f, 0.20f, 12.2f), teamRedGlow, addCollider: false);
            CreateBox("NorthWall_HazardTrim", room.transform, new Vector3(0f, 0.28f, 6.94f), new Vector3(16.8f, 0.55f, 0.12f), hazardMat, addCollider: false);

            // Lighting & Reflection Probe (Quest 3S optimized)
            var lights = new GameObject("WaitingRoom_Lighting");
            lights.transform.SetParent(room.transform, false);
            CreatePointLight(lights.transform, "CenterHoloLight", new Vector3(0f, 4.1f, 0.2f), new Color(0.75f, 0.92f, 1f), 16f, 4.8f);
            CreatePointLight(lights.transform, "BlueSquadLight", new Vector3(-6.2f, 3.8f, 0f), new Color(0.28f, 0.62f, 1f), 12f, 4.0f);
            CreatePointLight(lights.transform, "RedSquadLight", new Vector3(6.2f, 3.8f, 0f), new Color(1f, 0.30f, 0.22f), 12f, 4.0f);

            var probeObj = new GameObject("WaitingRoom_ReflectionProbe");
            probeObj.transform.SetParent(lights.transform, false);
            probeObj.transform.position = new Vector3(0f, 2.4f, 0f);
            var probe = probeObj.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.size = new Vector3(19f, 6f, 15f);
            probe.boxProjection = true;
            probe.resolution = 128;

            // === 8 STANDING VR PLAYER BAYS (4 BLUE WEST + 4 RED EAST) & 8 ARMOR LOCKERS ===
            var baysRoot = new GameObject("VR_Staging_Bays");
            baysRoot.transform.SetParent(room.transform, false);
            float[] bayZ = { -3.9f, -1.3f, 1.3f, 3.9f };
            for (int i = 0; i < 4; i++)
            {
                float z = bayZ[i];
                // Team A (Blue) Bay Pad & Locker
                CreateBox($"BlueBay_Pad_{i + 1}", baysRoot.transform, new Vector3(-5.8f, 0.02f, z), new Vector3(1.8f, 0.04f, 1.8f), darkSteel, addCollider: false);
                CreateBox($"BlueBay_Trim_{i + 1}", baysRoot.transform, new Vector3(-4.85f, 0.03f, z), new Vector3(0.10f, 0.05f, 1.8f), teamBlueGlow, addCollider: false);
                CreateBox($"BlueLocker_{i + 1}", baysRoot.transform, new Vector3(-8.45f, 1.15f, z), new Vector3(0.85f, 2.3f, 1.15f), darkSteel);
                CreateBox($"BlueLocker_Stripe_{i + 1}", baysRoot.transform, new Vector3(-8.00f, 1.95f, z), new Vector3(0.05f, 0.16f, 0.92f), teamBlueGlow, addCollider: false);

                // Team B (Red) Bay Pad & Locker
                CreateBox($"RedBay_Pad_{i + 1}", baysRoot.transform, new Vector3(5.8f, 0.02f, z), new Vector3(1.8f, 0.04f, 1.8f), darkSteel, addCollider: false);
                CreateBox($"RedBay_Trim_{i + 1}", baysRoot.transform, new Vector3(4.85f, 0.03f, z), new Vector3(0.10f, 0.05f, 1.8f), teamRedGlow, addCollider: false);
                CreateBox($"RedLocker_{i + 1}", baysRoot.transform, new Vector3(8.45f, 1.15f, z), new Vector3(0.85f, 2.3f, 1.15f), darkSteel);
                CreateBox($"RedLocker_Stripe_{i + 1}", baysRoot.transform, new Vector3(8.00f, 1.95f, z), new Vector3(0.05f, 0.16f, 0.92f), teamRedGlow, addCollider: false);
            }

            // === CENTRAL HOLOGRAPHIC MISSION TABLE (3.0m x 1.5m) & IDENTIFY BEACON ===
            var holoRoot = new GameObject("Holographic_Mission_Table");
            holoRoot.transform.SetParent(room.transform, false);
            holoRoot.transform.position = new Vector3(0f, 0f, 0.2f);
            CreateBox("Table_Base", holoRoot.transform, new Vector3(0f, 0.44f, 0f), new Vector3(3.0f, 0.88f, 1.5f), darkSteel);
            CreateBox("Table_HoloSurface", holoRoot.transform, new Vector3(0f, 0.90f, 0f), new Vector3(2.75f, 0.04f, 1.25f), holoCyanMat, addCollider: false);
            // Miniature tactical arena hologram projection
            CreateBox("Holo_CenterPillar", holoRoot.transform, new Vector3(0f, 1.12f, 0f), new Vector3(0.22f, 0.34f, 0.22f), holoCyanMat, addCollider: false);
            CreateBox("Holo_BlueBase", holoRoot.transform, new Vector3(-0.95f, 1.05f, 0f), new Vector3(0.32f, 0.18f, 0.85f), teamBlueGlow, addCollider: false);
            CreateBox("Holo_RedBase", holoRoot.transform, new Vector3(0.95f, 1.05f, 0f), new Vector3(0.32f, 0.18f, 0.85f), teamRedGlow, addCollider: false);

            var beacon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beacon.name = "IdentifyBeaconRing";
            beacon.transform.SetParent(room.transform, false);
            beacon.transform.position = new Vector3(0f, 0.025f, -2.5f);
            beacon.transform.localScale = new Vector3(2.2f, 0.03f, 2.2f);
            UnityEngine.Object.DestroyImmediate(beacon.GetComponent<Collider>());
            beacon.GetComponent<Renderer>().sharedMaterial = holoCyanMat;

            // === 3 TACTICAL WEAPON DISPLAY RACKS (Real Imported Arsenal 128 Rifles) ===
            var racksRoot = new GameObject("Weapon_Display_Racks");
            racksRoot.transform.SetParent(room.transform, false);
            BuildWaitingRoomWeaponRack(racksRoot.transform, "WeaponRack_HK416D", new Vector3(-4.2f, 0f, -6.35f), Quaternion.identity, Hk416PrefabPath, darkSteel, holoCyanMat);
            BuildWaitingRoomWeaponRack(racksRoot.transform, "WeaponRack_SCAR_L", new Vector3(0f, 0f, -6.35f), Quaternion.identity, ScarPrefabPath, darkSteel, holoCyanMat);
            BuildWaitingRoomWeaponRack(racksRoot.transform, "WeaponRack_F2000", new Vector3(4.2f, 0f, -6.35f), Quaternion.identity, F2000PrefabPath, darkSteel, holoCyanMat);

            // Tactical benches & equipment crates
            CreateBox("SquadBench_Blue", room.transform, new Vector3(-3.3f, 0.25f, 4.9f), new Vector3(2.4f, 0.5f, 0.65f), crateMat);
            CreateBox("SquadBench_Red", room.transform, new Vector3(3.3f, 0.25f, 4.9f), new Vector3(2.4f, 0.5f, 0.65f), crateMat);
            CreateBox("SupplyCrate_SW", room.transform, new Vector3(-7.4f, 0.45f, -5.8f), new Vector3(1.4f, 0.9f, 1.0f), crateMat);
            CreateBox("SupplyCrate_SE", room.transform, new Vector3(7.4f, 0.45f, -5.8f), new Vector3(1.4f, 0.9f, 1.0f), crateMat);

            // === LIVE UPLOADED SOLDIER AVATARS STANDING IN BLUE & RED WAITING ROOM BAYS ===
            if (avatarImport.basePrefab != null)
            {
                var squadRoot = new GameObject("WaitingRoom_SquadAvatars");
                squadRoot.transform.SetParent(room.transform, false);
                SpawnWaitingRoomSoldier(squadRoot.transform, "BlueSquad_Bay1_Soldier", new Vector3(-5.8f, 0.04f, -1.3f), Quaternion.Euler(0f, 82f, 0f), avatarImport.basePrefab, avatarImport.teamBlueMaterials);
                SpawnWaitingRoomSoldier(squadRoot.transform, "BlueSquad_Bay2_Soldier", new Vector3(-5.8f, 0.04f, 1.3f), Quaternion.Euler(0f, 98f, 0f), avatarImport.basePrefab, avatarImport.teamBlueMaterials);
                SpawnWaitingRoomSoldier(squadRoot.transform, "RedSquad_Bay1_Soldier", new Vector3(5.8f, 0.04f, -1.3f), Quaternion.Euler(0f, -82f, 0f), avatarImport.basePrefab, avatarImport.teamRedMaterials);
                SpawnWaitingRoomSoldier(squadRoot.transform, "RedSquad_Bay2_Soldier", new Vector3(5.8f, 0.04f, 1.3f), Quaternion.Euler(0f, -98f, 0f), avatarImport.basePrefab, avatarImport.teamRedMaterials);
            }

            // VR Waiting Room Camera (works both in VR headset AND standalone PC walkthrough without VR!)
            var camObj = new GameObject("LobbyCamera");
            camObj.tag = "MainCamera";
            camObj.transform.position = new Vector3(0f, 1.75f, -4.6f);
            camObj.transform.rotation = Quaternion.Euler(6f, 0f, 0f);
            var cam = camObj.AddComponent<Camera>();
            cam.backgroundColor = new Color(0.05f, 0.07f, 0.10f);
            camObj.AddComponent<AudioListener>();
            camObj.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            camObj.AddComponent<WaitingRoomPreviewController>();

            // === LARGE NORTH WALL MISSION BRIEFING BOARD (Wired to VRLobbyController) ===
            CreateBox("BriefingWall_Frame", room.transform, new Vector3(0f, 2.45f, 6.82f), new Vector3(6.2f, 3.2f, 0.16f), darkSteel, addCollider: false);

            var kioskCanvasObj = new GameObject("VR_Lobby_Kiosk");
            kioskCanvasObj.transform.position = new Vector3(0f, 2.45f, 6.68f);
            kioskCanvasObj.transform.localScale = Vector3.one * 0.0056f;
            var kc = kioskCanvasObj.AddComponent<Canvas>();
            kc.renderMode = RenderMode.WorldSpace;
            var kRect = kioskCanvasObj.GetComponent<RectTransform>();
            kRect.sizeDelta = new Vector2(1040f, 520f);

            var bg = new GameObject("Panel").AddComponent<Image>();
            bg.transform.SetParent(kioskCanvasObj.transform, false);
            bg.color = new Color(0.05f, 0.07f, 0.11f, 0.94f);
            bg.rectTransform.anchorMin = Vector2.zero;
            bg.rectTransform.anchorMax = Vector2.one;
            bg.rectTransform.offsetMin = Vector2.zero;
            bg.rectTransform.offsetMax = Vector2.zero;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            CreateWorldText("Title", bg.transform, font, "RIFT: VR MULTIPLAYER WAITING ROOM", 42, new Color(0.96f, 0.58f, 0.14f), new Vector2(0f, 185f), new Vector2(960f, 64f));
            Text teamText = CreateWorldText("TeamBadge", bg.transform, font, "STANDBY — AWAITING SQUAD ASSIGNMENT", 36, new Color(0.22f, 0.78f, 1f), new Vector2(0f, 100f), new Vector2(940f, 58f));
            Text statusText = CreateWorldText("StatusInfo", bg.transform, font, "Connected to RIFT Operator Command Center.\nStand in your assigned Blue or Red Bay while the operator launches the VR match.", 25, Color.white, new Vector2(0f, -55f), new Vector2(920f, 210f));

            // NetworkManager + OperatorBridge + AudioManager + VRLobbyController
            CreateNetworkAndAudioSystems(netPlayerPrefab, prefabsList, isServerScene: false);

            var lobbyCtrlObj = new GameObject("VRLobbyController");
            var lobbyCtrl = lobbyCtrlObj.AddComponent<VRLobbyController>();
            SetField(lobbyCtrl, "statusText", statusText);
            SetField(lobbyCtrl, "teamBadgeText", teamText);
            SetField(lobbyCtrl, "identifyBeaconRenderer", beacon.GetComponent<Renderer>());

            EditorSceneManager.SaveScene(scene, VrLobbyScenePath);
            Debug.Log($"[RIFT VR Builder] Saved upgraded 18m x 14m VR Waiting Room: {VrLobbyScenePath}");
        }

        private static void BuildWaitingRoomWeaponRack(Transform parent, string rackName, Vector3 pos, Quaternion rot, string weaponPrefabPath, Material steelMat, Material glowMat)
        {
            var rack = new GameObject(rackName);
            rack.transform.SetParent(parent, false);
            rack.transform.SetPositionAndRotation(pos, rot);

            CreateBox("Rack_Base", rack.transform, new Vector3(0f, 0.15f, 0f), new Vector3(2.0f, 0.3f, 0.65f), steelMat);
            CreateBox("Rack_Backboard", rack.transform, new Vector3(0f, 1.25f, -0.25f), new Vector3(1.9f, 2.0f, 0.12f), steelMat);
            CreateBox("Rack_GlowBar", rack.transform, new Vector3(0f, 2.18f, -0.17f), new Vector3(1.75f, 0.08f, 0.06f), glowMat, addCollider: false);

            GameObject wSrc = AssetDatabase.LoadAssetAtPath<GameObject>(weaponPrefabPath);
            if (wSrc != null)
            {
                GameObject wInst = UnityEngine.Object.Instantiate(wSrc, rack.transform);
                wInst.name = $"{rackName}_DisplayRifle";
                wInst.transform.localPosition = new Vector3(0f, 1.25f, 0.05f);
                wInst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                wInst.transform.localScale = Vector3.one * 1.15f;
                if (wInst.TryGetComponent(out RIFT.Weapons.WeaponViewVisual oldView))
                    UnityEngine.Object.DestroyImmediate(oldView);
                foreach (var col in wInst.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(col);
                SetLayerRecursive(wInst, 0);
            }
        }

        private static void SpawnWaitingRoomSoldier(Transform parent, string name, Vector3 pos, Quaternion rot, GameObject basePrefab, Material[] teamMaterials)
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab, parent);
            inst.name = name;
            inst.transform.SetPositionAndRotation(pos, rot);
            var smr = inst.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (smr != null && teamMaterials != null && teamMaterials.Length > 0)
                smr.sharedMaterials = teamMaterials;

            GameObject hkSrc = AssetDatabase.LoadAssetAtPath<GameObject>(Hk416PrefabPath);
            if (hkSrc != null)
            {
                Transform rightHand = FindChildByName(inst.transform, "Hand_R") ?? inst.transform;
                GameObject gun = UnityEngine.Object.Instantiate(hkSrc, rightHand);
                gun.name = $"{name}_HK416D";
                gun.transform.localPosition = new Vector3(0.05f, 0.02f, 0.14f);
                gun.transform.localRotation = Quaternion.identity;
                gun.transform.localScale = Vector3.one * 0.85f;
                if (gun.TryGetComponent(out RIFT.Weapons.WeaponViewVisual oldView))
                    UnityEngine.Object.DestroyImmediate(oldView);
                foreach (var col in gun.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(col);
                SetLayerRecursive(gun, 0);
            }
        }

        private static void BuildVrArenaPvpScene(GameObject netPlayerPrefab, NetworkPrefabsList prefabsList, Material teamBlueGlow, Material teamRedGlow)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.24f, 0.29f, 0.36f);
            RenderSettings.ambientEquatorColor = new Color(0.15f, 0.17f, 0.20f);
            RenderSettings.ambientGroundColor = new Color(0.08f, 0.08f, 0.10f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.07f, 0.09f, 0.12f);
            RenderSettings.fogDensity = 0.011f;

            Material floorMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/RIFT/Materials/Environment/RIFT_ConcreteFloor.mat");
            Material grateMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/RIFT/Materials/Environment/RIFT_MetalGrating.mat");
            Material wallMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/RIFT/Materials/Environment/RIFT_IndustrialWall.mat");
            Material darkSteel = AssetDatabase.LoadAssetAtPath<Material>("Assets/RIFT/Materials/Environment/RIFT_DarkSteel.mat");
            Material crateMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/RIFT/Materials/Environment/RIFT_WeaponCrate.mat");
            Material hazardMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/RIFT/Materials/Environment/RIFT_HazardTrim.mat");
            VolumeProfile volProf = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/RIFT/Settings/RIFT_VolumeProfile.asset");

            if (volProf != null)
            {
                var vObj = new GameObject("GlobalPostProcessVolume");
                var vol = vObj.AddComponent<Volume>();
                vol.isGlobal = true; vol.sharedProfile = volProf;
            }

            // Lighting & Reflection Probe (Quest-optimized)
            var lights = new GameObject("Lighting");
            var dir = new GameObject("DirectionalLight").AddComponent<Light>();
            dir.transform.SetParent(lights.transform);
            dir.transform.rotation = Quaternion.Euler(55f, -32f, 0f);
            dir.type = LightType.Directional; dir.intensity = 1.65f; dir.shadows = LightShadows.Soft;

            CreatePointLight(lights.transform, "BlueSpawnLight", new Vector3(-18.5f, 5.2f, 0f), new Color(0.22f, 0.58f, 1f), 20f, 5.5f);
            CreatePointLight(lights.transform, "RedSpawnLight", new Vector3(18.5f, 5.2f, 0f), new Color(1f, 0.26f, 0.18f), 20f, 5.5f);
            CreatePointLight(lights.transform, "CenterHubLight", new Vector3(0f, 7.2f, 0f), new Color(0.90f, 0.94f, 1f), 26f, 5.0f);

            var probeObj = new GameObject("ArenaReflectionProbe");
            probeObj.transform.SetParent(lights.transform);
            probeObj.transform.position = new Vector3(0f, 3.2f, 0f);
            var probe = probeObj.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.size = new Vector3(46f, 12f, 32f); probe.boxProjection = true; probe.resolution = 128;

            // --- SYMMETRICAL 44m x 30m TWO-TEAM VR ARENA ---
            var arena = new GameObject("VR_Arena_Environment");
            CreateBox("Floor_Main", arena.transform, new Vector3(0f, -0.25f, 0f), new Vector3(44f, 0.5f, 30f), floorMat);
            CreateBox("Center_Grating", arena.transform, new Vector3(0f, 0.015f, 0f), new Vector3(12f, 0.03f, 12f), grateMat, addCollider: false);

            // Outer Arena Boundaries (strict anti-exploit walls + ceiling trusses)
            CreateBox("Wall_North", arena.transform, new Vector3(0f, 4.5f, 15.5f), new Vector3(46f, 9f, 1f), wallMat);
            CreateBox("Wall_South", arena.transform, new Vector3(0f, 4.5f, -15.5f), new Vector3(46f, 9f, 1f), wallMat);
            CreateBox("Wall_West_Blue", arena.transform, new Vector3(-22.5f, 4.5f, 0f), new Vector3(1f, 9f, 30f), wallMat);
            CreateBox("Wall_East_Red", arena.transform, new Vector3(22.5f, 4.5f, 0f), new Vector3(1f, 9f, 30f), wallMat);

            for (int x = -16; x <= 16; x += 8)
                CreateBox($"RoofTruss_{x}", arena.transform, new Vector3(x, 8.6f, 0f), new Vector3(0.6f, 0.6f, 30f), darkSteel, addCollider: false);

            // Protected Team A (Blue, West) & Team B (Red, East) Spawn Bays with anti-spawn-camp baffle walls
            CreateBox("BlueBay_Baffle", arena.transform, new Vector3(-14.5f, 2.0f, 0f), new Vector3(1.1f, 4.0f, 11f), darkSteel);
            CreateBox("BlueBay_Strip", arena.transform, new Vector3(-21.9f, 4.2f, 0f), new Vector3(0.15f, 0.35f, 22f), teamBlueGlow, addCollider: false);
            CreateBox("BlueBay_FloorPad", arena.transform, new Vector3(-18.5f, 0.02f, 0f), new Vector3(5.5f, 0.04f, 16f), teamBlueGlow, addCollider: false);

            CreateBox("RedBay_Baffle", arena.transform, new Vector3(14.5f, 2.0f, 0f), new Vector3(1.1f, 4.0f, 11f), darkSteel);
            CreateBox("RedBay_Strip", arena.transform, new Vector3(21.9f, 4.2f, 0f), new Vector3(0.15f, 0.35f, 22f), teamRedGlow, addCollider: false);
            CreateBox("RedBay_FloorPad", arena.transform, new Vector3(18.5f, 0.02f, 0f), new Vector3(5.5f, 0.04f, 16f), teamRedGlow, addCollider: false);

            // Symmetrical Mid-Field Combat Cover (3 wide VR lanes: North, Center, South)
            CreateBox("CenterCore_Pillar", arena.transform, new Vector3(0f, 2.2f, 0f), new Vector3(2.8f, 4.4f, 2.8f), darkSteel);
            CreateBox("CenterCore_Hazard", arena.transform, new Vector3(0f, 0.3f, 0f), new Vector3(3.1f, 0.6f, 3.1f), hazardMat, addCollider: false);

            // Mirrored cover barriers & weapon crate stacks
            float[] sideX = { -7.5f, 7.5f };
            float[] laneZ = { -8.5f, 0f, 8.5f };
            foreach (float sx in sideX)
            {
                foreach (float lz in laneZ)
                {
                    if (Mathf.Abs(lz) < 0.1f)
                        CreateBox($"MidBarricade_{sx}", arena.transform, new Vector3(sx, 0.85f, 0f), new Vector3(1.1f, 1.7f, 4.2f), crateMat);
                    else
                        CreateBox($"FlankCrate_{sx}_{lz}", arena.transform, new Vector3(sx, 0.9f, lz), new Vector3(2.8f, 1.8f, 1.6f), crateMat);
                }
            }
            CreateBox("NorthMidCover", arena.transform, new Vector3(0f, 0.85f, 10.2f), new Vector3(4.5f, 1.7f, 1.1f), crateMat);
            CreateBox("SouthMidCover", arena.transform, new Vector3(0f, 0.85f, -10.2f), new Vector3(4.5f, 1.7f, 1.1f), crateMat);

            // Protected Team A (Blue) & Team B (Red) Spawn Points (6 each)
            var blueSpawns = new Transform[6];
            var redSpawns = new Transform[6];
            for (int i = 0; i < 6; i++)
            {
                float z = -7.5f + i * 3.0f;
                var bs = new GameObject($"TeamA_Blue_Spawn_{i}");
                bs.transform.SetParent(arena.transform, false);
                bs.transform.SetPositionAndRotation(new Vector3(-18.5f, 0.1f, z), Quaternion.Euler(0f, 90f, 0f));
                blueSpawns[i] = bs.transform;

                var rs = new GameObject($"TeamB_Red_Spawn_{i}");
                rs.transform.SetParent(arena.transform, false);
                rs.transform.SetPositionAndRotation(new Vector3(18.5f, 0.1f, z), Quaternion.Euler(0f, -90f, 0f));
                redSpawns[i] = rs.transform;
            }

            // Two Diegetic World-Space Arena Scoreboards (North & South walls visible across the arena)
            BuildWorldScoreboard(arena.transform, "ArenaScoreboard_North", new Vector3(0f, 6.2f, 14.8f), Quaternion.identity);
            BuildWorldScoreboard(arena.transform, "ArenaScoreboard_South", new Vector3(0f, 6.2f, -14.8f), Quaternion.Euler(0f, 180f, 0f));

            // Core Network Systems + NetworkMatchManager
            CreateNetworkAndAudioSystems(netPlayerPrefab, prefabsList, isServerScene: true);

            var mmObj = new GameObject("NetworkMatchManager");
            mmObj.AddComponent<NetworkObject>();
            var mm = mmObj.AddComponent<NetworkMatchManager>();
            SetTransformArray(mm, "teamASpawnPoints", blueSpawns);
            SetTransformArray(mm, "teamBSpawnPoints", redSpawns);

            // Desktop Spectator Preview Camera (allows inspecting VR_Arena_PvP without a VR headset connected)
            var specCamObj = new GameObject("ArenaSpectatorCamera");
            specCamObj.tag = "MainCamera";
            specCamObj.transform.position = new Vector3(0f, 5.2f, -13.2f);
            specCamObj.transform.rotation = Quaternion.Euler(18f, 0f, 0f);
            var specCam = specCamObj.AddComponent<Camera>();
            specCam.backgroundColor = new Color(0.05f, 0.07f, 0.10f);
            specCamObj.AddComponent<AudioListener>();
            specCamObj.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            var specCtrl = specCamObj.AddComponent<WaitingRoomPreviewController>();
            SetVector3Field(specCtrl, "roomMinBounds", new Vector3(-20.5f, 1.1f, -13.8f));
            SetVector3Field(specCtrl, "roomMaxBounds", new Vector3(20.5f, 7.6f, 13.8f));

            EditorSceneManager.SaveScene(scene, VrArenaScenePath);
            Debug.Log($"[RIFT VR Builder] Saved {VrArenaScenePath}");
        }

        private static void SetVector3Field(UnityEngine.Object target, string fieldName, Vector3 val)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.vector3Value = val;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(target);
            }
        }

        private static void CreateNetworkAndAudioSystems(GameObject netPlayerPrefab, NetworkPrefabsList prefabsList, bool isServerScene)
        {
            var poolObj = new GameObject("ObjectPool");
            poolObj.AddComponent<ObjectPool>();

            var bridgeObj = new GameObject("OperatorBridgeClient");
            var bridge = bridgeObj.AddComponent<OperatorBridgeClient>();
            SetField(bridge, "isMatchServerMode", isServerScene);

            var audioObj = new GameObject("AudioManager");
            var am = audioObj.AddComponent<AudioManager>();
            SetField(am, "soundLibrary", AssetDatabase.LoadAssetAtPath<SoundLibrary>("Assets/RIFT/Audio/RIFT_SoundLibrary.asset"));
            SetField(am, "audioMixer", AssetDatabase.LoadAssetAtPath<UnityEngine.Audio.AudioMixer>("Assets/RIFT/Audio/RIFT_AudioMixer.mixer"));

            var nmObj = new GameObject("NetworkManager");
            var nm = nmObj.AddComponent<NetworkManager>();
            var utp = nmObj.AddComponent<UnityTransport>();
            utp.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");

            nm.NetworkConfig = new NetworkConfig
            {
                PlayerPrefab = netPlayerPrefab,
                NetworkTransport = utp,
                EnableSceneManagement = true
            };
            nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(prefabsList);
        }

        private static void BuildWorldScoreboard(Transform parent, string name, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = Vector3.one * 0.012f;

            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(760f, 180f);

            var bg = new GameObject("BG").AddComponent<Image>();
            bg.transform.SetParent(go.transform, false);
            bg.color = new Color(0.05f, 0.07f, 0.10f, 0.92f);
            bg.rectTransform.anchorMin = Vector2.zero; bg.rectTransform.anchorMax = Vector2.one;
            bg.rectTransform.offsetMin = Vector2.zero; bg.rectTransform.offsetMax = Vector2.zero;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Text blueTxt = CreateWorldText("BlueScore", bg.transform, font, "00", 72, new Color(0.20f, 0.56f, 1f), new Vector2(-240f, 0f), new Vector2(180f, 110f));
            Text redTxt = CreateWorldText("RedScore", bg.transform, font, "00", 72, new Color(0.95f, 0.22f, 0.18f), new Vector2(240f, 0f), new Vector2(180f, 110f));
            Text timerTxt = CreateWorldText("Timer", bg.transform, font, "05:00", 54, new Color(0.96f, 0.58f, 0.14f), new Vector2(0f, 20f), new Vector2(260f, 80f));
            Text statusTxt = CreateWorldText("Status", bg.transform, font, "STANDBY", 22, Color.white, new Vector2(0f, -48f), new Vector2(360f, 36f));

            var hud = go.AddComponent<VRArenaHUD>();
            SetField(hud, "blueScoreText", blueTxt);
            SetField(hud, "redScoreText", redTxt);
            SetField(hud, "timerText", timerTxt);
            SetField(hud, "statusText", statusTxt);
        }

        public static void VerifyVrMultiplayerAll()
        {
            var failures = new List<string>();

            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{VrPrefabsDir}/NetworkPlayer_VR.prefab");
            if (playerPrefab == null) failures.Add("Missing NetworkPlayer_VR.prefab");
            else
            {
                if (playerPrefab.GetComponent<NetworkObject>() == null) failures.Add("NetworkPlayer_VR missing NetworkObject.");
                if (playerPrefab.GetComponent<NetworkPlayerController>() == null) failures.Add("NetworkPlayer_VR missing NetworkPlayerController.");
                if (playerPrefab.GetComponent<TeamAvatarVisual>() == null) failures.Add("NetworkPlayer_VR missing TeamAvatarVisual.");
                if (playerPrefab.GetComponent<VRPlayerRig>() == null) failures.Add("NetworkPlayer_VR missing VRPlayerRig.");
                if (playerPrefab.GetComponentInChildren<SkinnedMeshRenderer>(true) == null) failures.Add("NetworkPlayer_VR missing imported infantry-soldier SkinnedMeshRenderer.");
            }

            foreach (string scenePath in new[] { VrLobbyScenePath, VrArenaScenePath })
            {
                Scene sc = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                if (!sc.IsValid()) { failures.Add($"Failed to open {scenePath}"); continue; }
                foreach (GameObject root in sc.GetRootGameObjects())
                    CheckMissingScripts(root, scenePath, failures);

                if (UnityEngine.Object.FindAnyObjectByType<NetworkManager>() == null)
                    failures.Add($"{scenePath} missing NetworkManager.");
                if (UnityEngine.Object.FindAnyObjectByType<OperatorBridgeClient>() == null)
                    failures.Add($"{scenePath} missing OperatorBridgeClient.");
            }

            // Re-open VR_Arena_PvP and verify NetworkMatchManager & Team Spawns
            EditorSceneManager.OpenScene(VrArenaScenePath, OpenSceneMode.Single);
            var mm = UnityEngine.Object.FindAnyObjectByType<NetworkMatchManager>();
            if (mm == null) failures.Add("VR_Arena_PvP missing NetworkMatchManager.");
            else
            {
                if (mm.GetNextSpawnPoint(TeamId.Blue) == null) failures.Add("VR_Arena_PvP missing Blue spawn points.");
                if (mm.GetNextSpawnPoint(TeamId.Red) == null) failures.Add("VR_Arena_PvP missing Red spawn points.");
            }

            if (failures.Count > 0)
            {
                Debug.LogError($"[RIFT VR Verifier] FAILED ({failures.Count} issues):\n - " + string.Join("\n - ", failures));
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            Debug.Log("[RIFT VR Verifier] RIFT_VR_MULTIPLAYER_VERIFICATION_PASSED: Infantry soldier GLB Team Blue/Red avatars, NetworkPlayer_VR, VR_Lobby, VR_Arena_PvP, NGO NetworkManager + NetworkMatchManager, and OperatorBridgeClient verified with 0 errors!");
        }

        private static void CheckMissingScripts(GameObject go, string ctx, List<string> failures)
        {
            foreach (Component c in go.GetComponents<Component>())
                if (c == null) failures.Add($"Missing script on '{go.name}' in {ctx}");
            foreach (Transform child in go.transform) CheckMissingScripts(child.gameObject, ctx, failures);
        }

        private static Material CreateTeamGlowMat(string path, Shader shader, Color baseCol, Color emitCol)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = shader;
            mat.SetColor("_BaseColor", baseCol);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emitCol);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool addCollider = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            if (!addCollider && go.TryGetComponent(out Collider c)) UnityEngine.Object.DestroyImmediate(c);
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            go.isStatic = true;
            return go;
        }

        private static void CreatePointLight(Transform parent, string name, Vector3 pos, Color col, float range, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = col; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
        }

        private static Text CreateWorldText(string name, Transform parent, Font font, string text, int size, Color color, Vector2 pos, Vector2 dims)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<RectTransform>();
            r.anchoredPosition = pos; r.sizeDelta = dims;
            var t = go.AddComponent<Text>();
            t.font = font; t.text = text; t.fontSize = size; t.fontStyle = FontStyle.Bold;
            t.color = color; t.alignment = TextAnchor.MiddleCenter;
            return t;
        }

        private static Transform FindChildByName(Transform root, string exactOrPartial)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.IndexOf(exactOrPartial, StringComparison.OrdinalIgnoreCase) >= 0) return t;
            return null;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform c in go.transform) SetLayerRecursive(c.gameObject, layer);
        }

        private static void SetField(UnityEngine.Object target, string field, object val)
        {
            if (target == null) return;
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) { Debug.LogWarning($"[RIFT VR Builder] Missing field '{field}' on {target.GetType().Name}"); return; }
            if (val is UnityEngine.Object o) p.objectReferenceValue = o;
            else if (val is bool b) p.boolValue = b;
            else if (val is string s) p.stringValue = s;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }

        private static void SetMaterialArray(UnityEngine.Object target, string field, Material[] mats)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null || mats == null) return;
            p.arraySize = mats.Length;
            for (int i = 0; i < mats.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = mats[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }

        private static void SetTransformArray(UnityEngine.Object target, string field, Transform[] arr)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null || arr == null) return;
            p.arraySize = arr.Length;
            for (int i = 0; i < arr.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = arr[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }
    }
}
