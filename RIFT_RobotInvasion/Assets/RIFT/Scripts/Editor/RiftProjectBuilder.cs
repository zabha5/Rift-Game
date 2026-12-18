using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Audio;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using RIFT.Audio;
using RIFT.Core;
using RIFT.Enemies;
using RIFT.Environment;
using RIFT.Input;
using RIFT.Player;
using RIFT.Settings;
using RIFT.Spawning;
using RIFT.UI;
using RIFT.Weapons;

namespace RIFT.Editor
{
    /// <summary>
    /// Builds the upgraded RIFT: ROBOT INVASION project:
    /// - AudioMixer (Master, Weapons, Environment, Music, UI) + CC0 military gunshots & distinct mechanical SFX
    /// - Realistic articulated Arsenal 128 rifles (SCAR-L Mk16 + FN F2000) with URP PBR maps & gloved FP arms
    /// - URP Overlay Weapon Camera (zero wall clipping), muzzle smoke, brass shell casings, upgraded VFX
    /// - Detailed Futuristic Industrial Combat Facility with PBR textures, pipes, trusses, crates, machinery,
    ///   Reflection Probe, ACES/Bloom Global Volume, and baked NavMesh
    /// - Upgraded Robot visual materials, optic sensor lighting, damage sparks, hit-flash, and death explosions
    /// - Industrial HUD (with reload bar) and Menus (with 5-channel AudioMixer volume sliders)
    /// </summary>
    public static class RiftProjectBuilder
    {
        private const string RiftRoot = "Assets/RIFT";
        private const string RobotFbxPath = "Assets/FreeLowPolyRobot/Meshes_and_Animations/ModularRobots.fbx";
        private const string RobotSourcePrefabPath = "Assets/FreeLowPolyRobot/Meshes_and_Animations/RandomModularRobots_Prefab.prefab";
        private const string RobotAtlasTexPath = "Assets/FreeLowPolyRobot/Materials/T_ColorAtlas.png";
        private const string InputActionsPath = "Assets/RIFT/Input/RIFT_InputActions.inputactions";
        private const string ArenaScenePath = "Assets/RIFT/Scenes/Arena_Main.unity";
        private const string VrLobbyScenePath = "Assets/RIFT/Scenes/VR_Lobby.unity";
        private const string VrArenaScenePath = "Assets/RIFT/Scenes/VR_Arena_PvP.unity";
        private const string SoldierGlbPath = "Assets/RIFT/VR/SourceModels/infantry-soldier.glb";
        private const string PortalGlbPath = "Assets/RIFT/VR/SourceModels/enemy-spawn-portal.glb";
        private const string SoldierOutDir = "Assets/RIFT/VR/Avatars/InfantrySoldier";
        private const string PortalOutDir = "Assets/RIFT/Environment/EnemySpawnPortal";
        private const string Hk416PrefabPath = "Assets/RIFT/Weapons/Imported/gun_rifle_hk416d/gun_rifle_hk416d_FPSView.prefab";
        private const string ArsenalRootRelativeToProject = "../RetroFleshed_Arsenal128_v2_GameReady_1024_Lossless";

        [MenuItem("RIFT/Build Complete Project & Verify")]
        public static void BuildAllAndVerify()
        {
            BuildAll();
            RiftGameplayVerifier.VerifyAll();
        }

        [MenuItem("RIFT/Build Windows Standalone (.exe)")]
        public static void BuildWindowsStandalone()
        {
            string buildDir = "Builds/Windows";
            string exePath = $"{buildDir}/RIFT_RobotInvasion.exe";
            if (!Directory.Exists(buildDir))
                Directory.CreateDirectory(buildDir);

            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;

            var buildScenes = new List<string> { ArenaScenePath };
            if (File.Exists(VrLobbyScenePath)) buildScenes.Add(VrLobbyScenePath);
            if (File.Exists(VrArenaScenePath)) buildScenes.Add(VrArenaScenePath);

            var options = new BuildPlayerOptions
            {
                scenes = buildScenes.ToArray(),
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(options);
            UnityEditor.Build.Reporting.BuildSummary summary = report.summary;

            if (summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                Debug.Log($"[RIFT Builder] WINDOWS_BUILD_SUCCEEDED: {exePath} ({summary.totalSize / (1024f * 1024f):0.0} MB, {summary.totalTime.TotalSeconds:0.0}s)");
            }
            else
            {
                Debug.LogError($"[RIFT Builder] WINDOWS_BUILD_FAILED: {summary.result} (errors={summary.totalErrors})");
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
            }
        }

        [MenuItem("RIFT/Rebuild Complete Project")]
        public static void BuildAll()
        {
            Debug.Log("[RIFT Builder] Starting full upgraded FPS project build...");

            EnsureFolders();
            EnsureWeaponViewLayer();

            var mats = BuildPbrMaterials();
            var volumeProfile = BuildPostProcessVolumeProfile();
            var mixerSetup = BuildAudioMixer();
            var soundLibrary = BuildSoundLibrary();
            var robotController = BuildRobotAnimatorController();
            var vfx = BuildVfxPrefabs(mats);

            // Import Realistic Articulated Rifles from Arsenal 128
            string arsenalAbs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ArsenalRootRelativeToProject));
            var hk416Import = RiftGltfWeaponImporter.ImportArsenalWeapon(
                arsenalAbs,
                "firearms_rifles_assault_iconic",
                "gun_rifle_hk416d",
                $"{RiftRoot}/Weapons/Imported",
                mats.fpSleeve,
                mats.fpGlove,
                mats.fpGloveAccent,
                mats.fpCuffMetal);

            var scarImport = RiftGltfWeaponImporter.ImportArsenalWeapon(
                arsenalAbs,
                "firearms_rifles_assault_iconic",
                "gun_rifle_scar_l_mk16",
                $"{RiftRoot}/Weapons/Imported",
                mats.fpSleeve,
                mats.fpGlove,
                mats.fpGloveAccent,
                mats.fpCuffMetal);

            var hk416Data = BuildWeaponData(
                "EnergyRifle_Data",
                "HK416D ASSAULT RIFLE",
                isAuto: true,
                damage: 25f,
                fireRate: 8f,
                magCap: 30,
                startReserve: 120,
                maxReserve: 240,
                reloadDur: 1.95f,
                hipSpread: 0.80f,
                aimSpread: 0.12f,
                recoil: 0.82f,
                shootKey: "RifleShoot",
                hipPos: new Vector3(0.19f, -0.18f, 0.36f),
                aimPos: hk416Import.recommendedAimLocalPos,
                vfx: vfx);

            var scarData = BuildWeaponData(
                "PulseCarbine_Data",
                "SCAR-L MK16 CARBINE",
                isAuto: false,
                damage: 42f,
                fireRate: 4.6f,
                magCap: 24,
                startReserve: 120,
                maxReserve: 240,
                reloadDur: 1.85f,
                hipSpread: 0.55f,
                aimSpread: 0.08f,
                recoil: 1.12f,
                shootKey: "SidearmShoot",
                hipPos: new Vector3(0.19f, -0.18f, 0.36f),
                aimPos: scarImport.recommendedAimLocalPos,
                vfx: vfx);

            var enemyData = BuildEnemyData(vfx.deathFx);
            var enemyPrefab = BuildUpgradedRobotEnemyPrefab(robotController, enemyData, mats);

            BuildIndustrialArenaScene(mats, volumeProfile, mixerSetup, soundLibrary, hk416Data, scarData, hk416Import.prefab, scarImport.prefab, enemyPrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[RIFT Builder] Upgraded RIFT: ROBOT INVASION project built successfully!");
        }

        private static void EnsureFolders()
        {
            string[] folders =
            {
                $"{RiftRoot}/Animations",
                $"{RiftRoot}/Audio",
                $"{RiftRoot}/Audio/Military",
                $"{RiftRoot}/Data",
                $"{RiftRoot}/Input",
                $"{RiftRoot}/Materials",
                $"{RiftRoot}/Materials/Environment",
                $"{RiftRoot}/Materials/Robot",
                $"{RiftRoot}/Materials/Weapons",
                $"{RiftRoot}/Prefabs",
                $"{RiftRoot}/Prefabs/Enemies",
                $"{RiftRoot}/Prefabs/Player",
                $"{RiftRoot}/Prefabs/VFX",
                $"{RiftRoot}/Prefabs/Weapons",
                $"{RiftRoot}/Scenes",
                $"{RiftRoot}/Settings",
                $"{RiftRoot}/Textures/Environment",
                $"{RiftRoot}/Weapons/Imported"
            };

            foreach (string f in folders)
            {
                if (!Directory.Exists(f))
                    Directory.CreateDirectory(f);
            }
            AssetDatabase.Refresh();
        }

        private static void EnsureWeaponViewLayer()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layersProp = tagManager.FindProperty("layers");
            if (layersProp != null && layersProp.arraySize > RiftGltfWeaponImporter.WeaponViewLayer)
            {
                SerializedProperty layer8 = layersProp.GetArrayElementAtIndex(RiftGltfWeaponImporter.WeaponViewLayer);
                if (string.IsNullOrEmpty(layer8.stringValue))
                {
                    layer8.stringValue = "WeaponView";
                    tagManager.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        private class MaterialSet
        {
            public Material concreteFloor;
            public Material gratingFloor;
            public Material industrialWall;
            public Material darkSteel;
            public Material pipeMetal;
            public Material coverCrate;
            public Material hazardTrim;
            public Material blastDoor;
            public Material accentCyan;
            public Material accentOrange;
            public Material warningRed;
            public Material skylightGlass;

            public Material fpSleeve;
            public Material fpGlove;
            public Material fpGloveAccent;
            public Material fpCuffMetal;

            public Material robotArmor;
            public Material robotVisor;

            public Material brassShell;
            public Material tracerWarm;
            public Material muzzleFlashMat;
            public Material muzzleSmokeMat;
            public Material sparkOrange;
            public Material sparkCyan;
            public Material explosionFire;
        }

        private static MaterialSet BuildPbrMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit") ?? urpLit;
            Shader urpParticle = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? urpUnlit;

            string texFolder = $"{RiftRoot}/Textures/Environment";
            var concreteMaps = RiftPbrTextureGenerator.GenerateConcreteFloor(texFolder);
            var wallMaps = RiftPbrTextureGenerator.GenerateIndustrialWall(texFolder);
            var gratingMaps = RiftPbrTextureGenerator.GenerateMetalGrating(texFolder);
            var hazardMaps = RiftPbrTextureGenerator.GenerateHazardStripe(texFolder);
            var crateMaps = RiftPbrTextureGenerator.GenerateCrateArmor(texFolder);
            var multiCamMaps = RiftPbrTextureGenerator.GenerateMultiCamSleeve(texFolder);
            var gloveMaps = RiftPbrTextureGenerator.GenerateTacticalGlove(texFolder);
            var carbonKnuckleMaps = RiftPbrTextureGenerator.GenerateCarbonKnuckle(texFolder);
            Texture2D brushedNormal = RiftPbrTextureGenerator.GenerateBrushedMetalNormal(texFolder);

            var set = new MaterialSet
            {
                concreteFloor = CreateTexturedLitMat("Environment/RIFT_ConcreteFloor", urpLit, concreteMaps, Color.white, new Vector2(8f, 8f)),
                gratingFloor = CreateTexturedLitMat("Environment/RIFT_MetalGrating", urpLit, gratingMaps, Color.white, new Vector2(4f, 4f)),
                industrialWall = CreateTexturedLitMat("Environment/RIFT_IndustrialWall", urpLit, wallMaps, Color.white, new Vector2(6f, 2f)),
                hazardTrim = CreateTexturedLitMat("Environment/RIFT_HazardTrim", urpLit, hazardMaps, Color.white, new Vector2(4f, 1f)),
                coverCrate = CreateTexturedLitMat("Environment/RIFT_WeaponCrate", urpLit, crateMaps, new Color(0.86f, 0.90f, 0.95f), Vector2.one),
                blastDoor = CreateTexturedLitMat("Environment/RIFT_BlastDoor", urpLit, wallMaps, new Color(0.62f, 0.66f, 0.72f), new Vector2(1.5f, 1.5f)),

                darkSteel = CreateLitMatWithNormal("Environment/RIFT_DarkSteel", urpLit, new Color(0.14f, 0.16f, 0.19f), 0.84f, 0.52f, brushedNormal),
                pipeMetal = CreateLitMatWithNormal("Environment/RIFT_PipeSteel", urpLit, new Color(0.24f, 0.27f, 0.31f), 0.88f, 0.62f, brushedNormal),

                // Restrained industrial accents (avoid cartoon oversaturation)
                accentCyan = CreateEmissiveMaterial("Environment/RIFT_AccentCyan", urpLit, new Color(0.10f, 0.62f, 0.82f), new Color(0.25f, 1.55f, 2.10f)),
                accentOrange = CreateEmissiveMaterial("Environment/RIFT_AccentOrange", urpLit, new Color(0.92f, 0.44f, 0.08f), new Color(2.40f, 0.95f, 0.16f)),
                warningRed = CreateEmissiveMaterial("Environment/RIFT_WarningRed", urpLit, new Color(0.88f, 0.14f, 0.10f), new Color(2.45f, 0.24f, 0.14f)),
                skylightGlass = CreateEmissiveMaterial("Environment/RIFT_Skylight", urpLit, new Color(0.65f, 0.78f, 0.92f), new Color(1.50f, 1.75f, 2.05f)),

                // Realistic MultiCam Combat Uniform Sleeves + Coyote Suede Tactical Gloves + Carbon-Fiber Knuckles
                fpSleeve = CreateTexturedLitMat("Weapons/RIFT_FP_Sleeve", urpLit, multiCamMaps, Color.white, new Vector2(1.5f, 1.5f)),
                fpGlove = CreateTexturedLitMat("Weapons/RIFT_FP_Glove", urpLit, gloveMaps, Color.white, new Vector2(2f, 2f)),
                fpGloveAccent = CreateTexturedLitMat("Weapons/RIFT_FP_GloveAccent", urpLit, gloveMaps, new Color(0.74f, 0.72f, 0.66f, 1f), new Vector2(2f, 2f)),
                fpCuffMetal = CreateTexturedLitMat("Weapons/RIFT_FP_CuffMetal", urpLit, carbonKnuckleMaps, Color.white, new Vector2(2f, 2f)),

                // Upgraded Robot PBR Materials (non-destructive copies referencing original atlas texture)
                robotArmor = CreateUpgradedRobotArmorMat(urpLit, brushedNormal),
                robotVisor = CreateUpgradedRobotVisorMat(urpLit),

                // Weapon & Combat VFX Materials
                brassShell = CreateLitMatWithNormal("Weapons/RIFT_BrassShell", urpLit, new Color(0.82f, 0.64f, 0.24f), 0.94f, 0.78f, null),
                tracerWarm = CreateUnlitMaterial("Weapons/RIFT_TracerWarm", urpUnlit, new Color(1.0f, 0.84f, 0.45f, 1f)),
                muzzleFlashMat = CreateParticleMaterial("Weapons/RIFT_MuzzleFlash", urpParticle, new Color(1.0f, 0.78f, 0.36f, 1f), additive: true),
                muzzleSmokeMat = CreateParticleMaterial("Weapons/RIFT_MuzzleSmoke", urpParticle, new Color(0.55f, 0.58f, 0.62f, 0.32f), additive: false),
                sparkOrange = CreateParticleMaterial("Weapons/RIFT_SparkOrange", urpParticle, new Color(1.0f, 0.60f, 0.16f, 1f), additive: true),
                sparkCyan = CreateParticleMaterial("Weapons/RIFT_SparkCyan", urpParticle, new Color(0.25f, 0.86f, 1.0f, 1f), additive: true),
                explosionFire = CreateParticleMaterial("Weapons/RIFT_ExplosionFire", urpParticle, new Color(1.0f, 0.36f, 0.10f, 1f), additive: true)
            };

            return set;
        }

        private static Material CreateUpgradedRobotArmorMat(Shader urpLit, Texture2D microNormal)
        {
            string path = $"{RiftRoot}/Materials/Robot/RIFT_Robot_Armor.mat";
            Material mat = LoadOrCreateMat(path, urpLit);
            Texture2D atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(RobotAtlasTexPath);
            if (atlas != null) mat.SetTexture("_BaseMap", atlas);
            mat.SetColor("_BaseColor", new Color(0.76f, 0.79f, 0.84f, 1f));
            mat.SetFloat("_Metallic", 0.82f);
            mat.SetFloat("_Smoothness", 0.56f);
            if (microNormal != null)
            {
                mat.SetTexture("_BumpMap", microNormal);
                mat.SetFloat("_BumpScale", 0.45f);
                mat.EnableKeyword("_NORMALMAP");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateUpgradedRobotVisorMat(Shader urpLit)
        {
            string path = $"{RiftRoot}/Materials/Robot/RIFT_Robot_Visor.mat";
            Material mat = LoadOrCreateMat(path, urpLit);
            Texture2D atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(RobotAtlasTexPath);
            if (atlas != null)
            {
                mat.SetTexture("_BaseMap", atlas);
                mat.SetTexture("_EmissionMap", atlas);
            }
            mat.SetColor("_BaseColor", new Color(0.95f, 0.35f, 0.20f, 1f));
            mat.SetFloat("_Metallic", 0.25f);
            mat.SetFloat("_Smoothness", 0.85f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(3.2f, 0.55f, 0.18f, 1f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateTexturedLitMat(string relPath, Shader shader, RiftPbrTextureGenerator.PbrMapSet maps, Color tint, Vector2 tiling)
        {
            Material mat = LoadOrCreateMat($"{RiftRoot}/Materials/{relPath}.mat", shader);
            mat.SetColor("_BaseColor", tint);
            if (maps.albedo != null)
            {
                mat.SetTexture("_BaseMap", maps.albedo);
                mat.SetTextureScale("_BaseMap", tiling);
            }
            if (maps.normal != null)
            {
                mat.SetTexture("_BumpMap", maps.normal);
                mat.SetTextureScale("_BumpMap", tiling);
                mat.SetFloat("_BumpScale", 1.0f);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (maps.metallicSmoothness != null)
            {
                mat.SetTexture("_MetallicGlossMap", maps.metallicSmoothness);
                mat.SetTextureScale("_MetallicGlossMap", tiling);
                mat.SetFloat("_Metallic", 1.0f);
                mat.SetFloat("_Smoothness", 1.0f);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            if (maps.occlusion != null)
            {
                mat.SetTexture("_OcclusionMap", maps.occlusion);
                mat.SetTextureScale("_OcclusionMap", tiling);
                mat.SetFloat("_OcclusionStrength", 0.85f);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateLitMatWithNormal(string relPath, Shader shader, Color baseColor, float metallic, float smoothness, Texture2D normal)
        {
            Material mat = LoadOrCreateMat($"{RiftRoot}/Materials/{relPath}.mat", shader);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 0.55f);
                mat.EnableKeyword("_NORMALMAP");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateEmissiveMaterial(string relPath, Shader shader, Color baseColor, Color emissionColor)
        {
            Material mat = CreateLitMatWithNormal(relPath, shader, baseColor, 0.2f, 0.78f, null);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emissionColor);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateUnlitMaterial(string relPath, Shader shader, Color color)
        {
            Material mat = LoadOrCreateMat($"{RiftRoot}/Materials/{relPath}.mat", shader);
            mat.SetColor("_BaseColor", color);
            mat.SetColor("_Color", color);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateParticleMaterial(string relPath, Shader shader, Color color, bool additive)
        {
            Material mat = CreateUnlitMaterial(relPath, shader, color);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
            if (!additive)
            {
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 3000;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material LoadOrCreateMat(string path, Shader shader)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            return mat;
        }

        private static VolumeProfile BuildPostProcessVolumeProfile()
        {
            string path = $"{RiftRoot}/Settings/RIFT_VolumeProfile.asset";
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(path) != null)
                AssetDatabase.DeleteAsset(path);

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            var tonemap = profile.Add<Tonemapping>(true);
            tonemap.mode.Override(TonemappingMode.ACES);
            AssetDatabase.AddObjectToAsset(tonemap, profile);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.42f);
            bloom.scatter.Override(0.68f);
            AssetDatabase.AddObjectToAsset(bloom, profile);

            var colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.postExposure.Override(0.15f);
            colorAdj.contrast.Override(12f);
            colorAdj.saturation.Override(-6f); // Restrained cinematic industrial palette
            AssetDatabase.AddObjectToAsset(colorAdj, profile);

            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.42f);
            AssetDatabase.AddObjectToAsset(vignette, profile);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private struct AudioMixerSetup
        {
            public AudioMixer mixer;
            public AudioMixerGroup master;
            public AudioMixerGroup weapons;
            public AudioMixerGroup environment;
            public AudioMixerGroup music;
            public AudioMixerGroup ui;
        }

        private static AudioMixerSetup BuildAudioMixer()
        {
            string mixerPath = $"{RiftRoot}/Audio/RIFT_AudioMixer.mixer";
            var setup = new AudioMixerSetup();

            try
            {
                if (AssetDatabase.LoadAssetAtPath<AudioMixer>(mixerPath) != null)
                    AssetDatabase.DeleteAsset(mixerPath);

                Type controllerType = typeof(EditorApplication).Assembly.GetType("UnityEditor.Audio.AudioMixerController");
                Type groupType = typeof(EditorApplication).Assembly.GetType("UnityEditor.Audio.AudioMixerGroupController");
                Type groupParamPathType = typeof(EditorApplication).Assembly.GetType("UnityEditor.Audio.AudioGroupParameterPath");

                if (controllerType != null && groupType != null)
                {
                    MethodInfo createMethod = controllerType.GetMethod("CreateMixerControllerAtPath", BindingFlags.Public | BindingFlags.Static);
                    object controller = createMethod?.Invoke(null, new object[] { mixerPath });

                    if (controller is AudioMixer mixer)
                    {
                        setup.mixer = mixer;
                        object masterObj = controllerType.GetProperty("masterGroup")?.GetValue(controller);
                        setup.master = masterObj as AudioMixerGroup;

                        MethodInfo createGroup = controllerType.GetMethod("CreateNewGroup", new[] { typeof(string), typeof(bool) });
                        MethodInfo addChild = controllerType.GetMethod("AddChildToParent", new[] { groupType, groupType });
                        MethodInfo getVolGuid = groupType.GetMethod("GetGUIDForVolume", Type.EmptyTypes);
                        MethodInfo addExposed = controllerType.GetMethod("AddExposedParameter", BindingFlags.Public | BindingFlags.Instance);
                        PropertyInfo exposedProp = controllerType.GetProperty("exposedParameters", BindingFlags.Public | BindingFlags.Instance);

                        // Step 1: Create all 4 child AudioMixer groups under Master
                        object weaponsObj = createGroup.Invoke(controller, new object[] { "Weapons", false });
                        object envObj = createGroup.Invoke(controller, new object[] { "Environment", false });
                        object musicObj = createGroup.Invoke(controller, new object[] { "Music", false });
                        object uiObj = createGroup.Invoke(controller, new object[] { "UI", false });

                        addChild.Invoke(controller, new[] { weaponsObj, masterObj });
                        addChild.Invoke(controller, new[] { envObj, masterObj });
                        addChild.Invoke(controller, new[] { musicObj, masterObj });
                        addChild.Invoke(controller, new[] { uiObj, masterObj });

                        setup.weapons = weaponsObj as AudioMixerGroup;
                        setup.environment = envObj as AudioMixerGroup;
                        setup.music = musicObj as AudioMixerGroup;
                        setup.ui = uiObj as AudioMixerGroup;

                        // Step 2: Expose each group's Volume parameter with clean names
                        if (groupParamPathType != null && getVolGuid != null && addExposed != null && exposedProp != null)
                        {
                            var pairs = new (object grp, string paramName)[]
                            {
                                (masterObj, "MasterVolume"),
                                (weaponsObj, "WeaponsVolume"),
                                (envObj, "EnvironmentVolume"),
                                (musicObj, "MusicVolume"),
                                (uiObj, "UIVolume")
                            };

                            foreach (var pair in pairs)
                            {
                                object volGuid = getVolGuid.Invoke(pair.grp, null);
                                object paramPath = Activator.CreateInstance(groupParamPathType, new[] { pair.grp, volGuid });
                                addExposed.Invoke(controller, new[] { paramPath });
                            }

                            Array exposedArr = exposedProp.GetValue(controller) as Array;
                            if (exposedArr != null && exposedArr.Length >= pairs.Length)
                            {
                                Type elemType = exposedArr.GetType().GetElementType();
                                FieldInfo nameField = elemType.GetField("name", BindingFlags.Public | BindingFlags.Instance);
                                for (int i = 0; i < pairs.Length; i++)
                                {
                                    object boxed = exposedArr.GetValue(i);
                                    nameField?.SetValue(boxed, pairs[i].paramName);
                                    exposedArr.SetValue(boxed, i);
                                }
                                exposedProp.SetValue(controller, exposedArr);
                            }
                        }

                        EditorUtility.SetDirty(mixer);
                        Debug.Log("[RIFT Builder] Created RIFT_AudioMixer.mixer with Master, Weapons, Environment, Music, and UI groups + exposed volume parameters.");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RIFT Builder] AudioMixer reflection creation notice: {ex.Message}");
            }

            return setup;
        }

        private static SoundLibrary BuildSoundLibrary()
        {
            string path = $"{RiftRoot}/Audio/RIFT_SoundLibrary.asset";
            SoundLibrary lib = AssetDatabase.LoadAssetAtPath<SoundLibrary>(path);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<SoundLibrary>();
                AssetDatabase.CreateAsset(lib, path);
            }

            AudioClip ar1 = AssetDatabase.LoadAssetAtPath<AudioClip>($"{RiftRoot}/Audio/Military/ar_single_near_01.wav");
            AudioClip ar2 = AssetDatabase.LoadAssetAtPath<AudioClip>($"{RiftRoot}/Audio/Military/ar_single_near_02.wav");
            AudioClip sr1 = AssetDatabase.LoadAssetAtPath<AudioClip>($"{RiftRoot}/Audio/Military/sr_single_near_03.wav");
            AudioClip expNear = AssetDatabase.LoadAssetAtPath<AudioClip>($"{RiftRoot}/Audio/Military/fx_exp_single_near_01.wav");
            AudioClip expFar = AssetDatabase.LoadAssetAtPath<AudioClip>($"{RiftRoot}/Audio/Military/fx_exp_single_far_01.wav");

            lib.backgroundMusic = AssetDatabase.LoadAssetAtPath<AudioClip>($"{RiftRoot}/Audio/BGM_ArenaLoop.wav");
            lib.environmentAmbience = AssetDatabase.LoadAssetAtPath<AudioClip>($"{RiftRoot}/Audio/AMB_IndustrialFacility.wav");
            lib.sounds = new List<SoundEntry>
            {
                // Real CC0 Military Gunshots (variations prevent repetitive audio fatigue)
                new SoundEntry
                {
                    key = "RifleShoot",
                    channel = AudioChannel.Weapons,
                    clip = ar1,
                    variations = new[] { ar1, ar2 },
                    defaultVolume = 0.72f,
                    pitchMin = 0.96f,
                    pitchMax = 1.05f,
                    minRetriggerInterval = 0.04f
                },
                new SoundEntry
                {
                    key = "SidearmShoot",
                    channel = AudioChannel.Weapons,
                    clip = sr1,
                    variations = new[] { sr1 },
                    defaultVolume = 0.75f,
                    pitchMin = 0.97f,
                    pitchMax = 1.04f,
                    minRetriggerInterval = 0.06f
                },
                // Separate dedicated weapon mechanical SFX
                MakeSoundEntry("MagOut", "SFX_MagOut.wav", AudioChannel.Weapons, 0.85f, 0.98f, 1.02f),
                MakeSoundEntry("MagInsert", "SFX_MagInsert.wav", AudioChannel.Weapons, 0.92f, 0.98f, 1.02f),
                MakeSoundEntry("BoltRack", "SFX_BoltRack.wav", AudioChannel.Weapons, 0.88f, 0.97f, 1.03f),
                MakeSoundEntry("WeaponSwitch", "SFX_WeaponSwitch.wav", AudioChannel.Weapons, 0.75f, 0.96f, 1.04f),
                MakeSoundEntry("EmptyClick", "SFX_EmptyClick.wav", AudioChannel.Weapons, 0.80f, 0.97f, 1.03f),
                // Combat impacts & Robot audio (Environment channel)
                MakeSoundEntry("ImpactMetal", "SFX_ImpactMetal.wav", AudioChannel.Environment, 0.65f, 0.90f, 1.12f),
                MakeSoundEntry("RobotStep", "SFX_RobotStep.wav", AudioChannel.Environment, 0.45f, 0.90f, 1.10f),
                MakeSoundEntry("RobotAttack", "SFX_RobotAttack.wav", AudioChannel.Environment, 0.85f, 0.92f, 1.08f),
                MakeSoundEntry("RobotHit", "SFX_RobotHit.wav", AudioChannel.Environment, 0.75f, 0.92f, 1.08f),
                new SoundEntry
                {
                    key = "RobotDeath",
                    channel = AudioChannel.Environment,
                    clip = expNear,
                    variations = new[] { expNear, expFar },
                    defaultVolume = 0.78f,
                    pitchMin = 0.92f,
                    pitchMax = 1.06f,
                    minRetriggerInterval = 0.08f
                },
                // UI & Feedback audio
                MakeSoundEntry("HitMarker", "SFX_HitMarker.wav", AudioChannel.UI, 0.68f, 0.96f, 1.06f),
                MakeSoundEntry("PlayerHurt", "SFX_PlayerHurt.wav", AudioChannel.UI, 0.88f, 0.95f, 1.05f),
                MakeSoundEntry("WaveStart", "SFX_WaveStart.wav", AudioChannel.UI, 0.80f, 1.00f, 1.00f),
                MakeSoundEntry("UIClick", "SFX_UIClick.wav", AudioChannel.UI, 0.68f, 0.98f, 1.02f)
            };

            EditorUtility.SetDirty(lib);
            return lib;
        }

        private static SoundEntry MakeSoundEntry(string key, string fileName, AudioChannel channel, float vol, float pMin, float pMax)
        {
            return new SoundEntry
            {
                key = key,
                channel = channel,
                clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{RiftRoot}/Audio/{fileName}"),
                defaultVolume = vol,
                pitchMin = pMin,
                pitchMax = pMax,
                minRetriggerInterval = 0.02f
            };
        }

        private static AnimatorController BuildRobotAnimatorController()
        {
            string controllerPath = $"{RiftRoot}/Animations/AC_RiftRobot.controller";
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) != null)
                AssetDatabase.DeleteAsset(controllerPath);

            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(RobotFbxPath);
            var clips = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
            foreach (UnityEngine.Object obj in subAssets)
            {
                if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                    clips[clip.name] = clip;
            }

            string[] requiredClips = { "StaticIdle", "CombatIdle", "Walk", "Run", "BasicAttack", "GetHit", "Death" };
            foreach (string clipName in requiredClips)
            {
                if (!clips.ContainsKey(clipName))
                    throw new InvalidOperationException($"[RIFT Builder] Required animation clip '{clipName}' not found in {RobotFbxPath}!");
            }

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            controller.AddParameter("MoveSpeed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsAlert", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("GetHit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("IsDead", AnimatorControllerParameterType.Bool);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState sStaticIdle = sm.AddState("StaticIdle", new Vector3(240, 20, 0)); sStaticIdle.motion = clips["StaticIdle"];
            AnimatorState sCombatIdle = sm.AddState("CombatIdle", new Vector3(240, 120, 0)); sCombatIdle.motion = clips["CombatIdle"];
            AnimatorState sWalk = sm.AddState("Walk", new Vector3(520, 20, 0)); sWalk.motion = clips["Walk"];
            AnimatorState sRun = sm.AddState("Run", new Vector3(520, 120, 0)); sRun.motion = clips["Run"];
            AnimatorState sAttack = sm.AddState("BasicAttack", new Vector3(240, 240, 0)); sAttack.motion = clips["BasicAttack"];
            AnimatorState sGetHit = sm.AddState("GetHit", new Vector3(480, 240, 0)); sGetHit.motion = clips["GetHit"];
            AnimatorState sDeath = sm.AddState("Death", new Vector3(240, 340, 0)); sDeath.motion = clips["Death"];
            sm.defaultState = sStaticIdle;

            AddTransition(sStaticIdle, sCombatIdle, 0.15f, false, t => t.AddCondition(AnimatorConditionMode.If, 0, "IsAlert"));
            AddTransition(sCombatIdle, sStaticIdle, 0.2f, false, t => { t.AddCondition(AnimatorConditionMode.IfNot, 0, "IsAlert"); t.AddCondition(AnimatorConditionMode.Less, 0.15f, "MoveSpeed"); });
            AddTransition(sStaticIdle, sWalk, 0.12f, false, t => { t.AddCondition(AnimatorConditionMode.Greater, 0.2f, "MoveSpeed"); t.AddCondition(AnimatorConditionMode.Less, 3.0f, "MoveSpeed"); });
            AddTransition(sStaticIdle, sRun, 0.12f, false, t => t.AddCondition(AnimatorConditionMode.Greater, 3.0f, "MoveSpeed"));
            AddTransition(sCombatIdle, sWalk, 0.12f, false, t => { t.AddCondition(AnimatorConditionMode.Greater, 0.2f, "MoveSpeed"); t.AddCondition(AnimatorConditionMode.Less, 3.0f, "MoveSpeed"); });
            AddTransition(sCombatIdle, sRun, 0.10f, false, t => t.AddCondition(AnimatorConditionMode.Greater, 3.0f, "MoveSpeed"));
            AddTransition(sWalk, sRun, 0.12f, false, t => t.AddCondition(AnimatorConditionMode.Greater, 3.0f, "MoveSpeed"));
            AddTransition(sRun, sWalk, 0.15f, false, t => { t.AddCondition(AnimatorConditionMode.Less, 3.0f, "MoveSpeed"); t.AddCondition(AnimatorConditionMode.Greater, 0.2f, "MoveSpeed"); });
            AddTransition(sWalk, sStaticIdle, 0.15f, false, t => { t.AddCondition(AnimatorConditionMode.Less, 0.2f, "MoveSpeed"); t.AddCondition(AnimatorConditionMode.IfNot, 0, "IsAlert"); });
            AddTransition(sWalk, sCombatIdle, 0.15f, false, t => { t.AddCondition(AnimatorConditionMode.Less, 0.2f, "MoveSpeed"); t.AddCondition(AnimatorConditionMode.If, 0, "IsAlert"); });
            AddTransition(sRun, sCombatIdle, 0.12f, false, t => { t.AddCondition(AnimatorConditionMode.Less, 0.2f, "MoveSpeed"); t.AddCondition(AnimatorConditionMode.If, 0, "IsAlert"); });
            AddTransition(sRun, sStaticIdle, 0.15f, false, t => { t.AddCondition(AnimatorConditionMode.Less, 0.2f, "MoveSpeed"); t.AddCondition(AnimatorConditionMode.IfNot, 0, "IsAlert"); });

            var anyAttack = sm.AddAnyStateTransition(sAttack);
            anyAttack.hasExitTime = false; anyAttack.duration = 0.08f; anyAttack.canTransitionToSelf = false;
            anyAttack.AddCondition(AnimatorConditionMode.If, 0, "Attack");
            anyAttack.AddCondition(AnimatorConditionMode.IfNot, 0, "IsDead");
            var attackExit = sAttack.AddTransition(sCombatIdle);
            attackExit.hasExitTime = true; attackExit.exitTime = 0.88f; attackExit.duration = 0.12f;

            var anyHit = sm.AddAnyStateTransition(sGetHit);
            anyHit.hasExitTime = false; anyHit.duration = 0.05f; anyHit.canTransitionToSelf = true;
            anyHit.AddCondition(AnimatorConditionMode.If, 0, "GetHit");
            anyHit.AddCondition(AnimatorConditionMode.IfNot, 0, "IsDead");
            var hitExit = sGetHit.AddTransition(sCombatIdle);
            hitExit.hasExitTime = true; hitExit.exitTime = 0.85f; hitExit.duration = 0.10f;

            var anyDeath = sm.AddAnyStateTransition(sDeath);
            anyDeath.hasExitTime = false; anyDeath.duration = 0.08f; anyDeath.canTransitionToSelf = false;
            anyDeath.AddCondition(AnimatorConditionMode.If, 0, "Die");

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void AddTransition(AnimatorState from, AnimatorState to, float duration, bool hasExitTime, Action<AnimatorStateTransition> configure)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = hasExitTime;
            t.duration = duration;
            configure?.Invoke(t);
        }

        private class VfxSet
        {
            public GameObject muzzleFx;
            public GameObject muzzleSmokeFx;
            public GameObject shellCasingFx;
            public GameObject impactFx;
            public GameObject enemyHitFx;
            public GameObject tracerFx;
            public GameObject deathFx;
        }

        private static VfxSet BuildVfxPrefabs(MaterialSet mats)
        {
            return new VfxSet
            {
                muzzleFx = BuildBurstVfxPrefab("MuzzleFlashFX", mats.muzzleFlashMat, 0.08f, 12, 0.14f, 3.2f, new Color(1f, 0.78f, 0.35f), addLight: true, lightRange: 5f, lightIntensity: 3.5f, gravity: 0.05f),
                muzzleSmokeFx = BuildBurstVfxPrefab("MuzzleSmokeFX", mats.muzzleSmokeMat, 0.55f, 6, 0.16f, 0.8f, new Color(0.65f, 0.68f, 0.72f, 0.35f), addLight: false, lightRange: 0f, lightIntensity: 0f, gravity: -0.25f),
                shellCasingFx = BuildShellCasingPrefab(mats.brassShell),
                impactFx = BuildBurstVfxPrefab("ImpactSparksFX", mats.sparkOrange, 0.45f, 16, 0.065f, 6.8f, new Color(1f, 0.68f, 0.25f), addLight: false, lightRange: 0f, lightIntensity: 0f, gravity: 1.1f),
                enemyHitFx = BuildBurstVfxPrefab("EnemyHitFX", mats.sparkCyan, 0.48f, 20, 0.09f, 7.8f, new Color(0.35f, 0.88f, 1f), addLight: true, lightRange: 3.5f, lightIntensity: 2.2f, gravity: 0.9f),
                deathFx = BuildBurstVfxPrefab("RobotDeathFX", mats.explosionFire, 1.35f, 48, 0.26f, 10.5f, new Color(1f, 0.40f, 0.12f), addLight: true, lightRange: 9.5f, lightIntensity: 6.5f, gravity: 0.75f),
                tracerFx = BuildTracerVfxPrefab("BulletTracerFX", mats.tracerWarm)
            };
        }

        private static GameObject BuildShellCasingPrefab(Material brassMat)
        {
            string path = $"{RiftRoot}/Prefabs/VFX/ShellCasingFX.prefab";
            var root = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            root.name = "ShellCasingFX";
            root.transform.localScale = new Vector3(0.011f, 0.022f, 0.011f);
            if (root.TryGetComponent(out Collider col))
                UnityEngine.Object.DestroyImmediate(col);
            var mr = root.GetComponent<MeshRenderer>();
            mr.sharedMaterial = brassMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            root.AddComponent<ShellCasing>();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        private static GameObject BuildBurstVfxPrefab(string name, Material particleMat, float lifetime, int burstCount, float startSize, float startSpeed, Color color, bool addLight, float lightRange, float lightIntensity, float gravity)
        {
            string path = $"{RiftRoot}/Prefabs/VFX/{name}.prefab";
            var root = new GameObject(name);

            var ps = root.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = lifetime;
            main.loop = false;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.45f, lifetime * 0.92f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(startSpeed * 0.35f, startSpeed);
            main.startSize = new ParticleSystem.MinMaxCurve(startSize * 0.5f, startSize);
            main.startColor = color;
            main.gravityModifier = gravity;
            main.maxParticles = burstCount + 12;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burstCount) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = addLight ? 28f : 42f;
            shape.radius = 0.04f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));

            var renderer = root.GetComponent<ParticleSystemRenderer>();
            renderer.material = particleMat;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;

            if (addLight)
            {
                var lightObj = new GameObject("FlashLight");
                lightObj.transform.SetParent(root.transform, false);
                var light = lightObj.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = color;
                light.range = lightRange;
                light.intensity = lightIntensity;
                light.shadows = LightShadows.None;
            }

            var pooled = root.AddComponent<PooledVFX>();
            SetPrivateField(pooled, "lifetime", lifetime);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        private static GameObject BuildTracerVfxPrefab(string name, Material tracerMat)
        {
            string path = $"{RiftRoot}/Prefabs/VFX/{name}.prefab";
            var root = new GameObject(name);

            var lr = root.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.startWidth = 0.024f;
            lr.endWidth = 0.008f;
            lr.useWorldSpace = true;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.material = tracerMat;
            lr.startColor = new Color(1.0f, 0.85f, 0.45f, 0.95f);
            lr.endColor = new Color(1.0f, 0.55f, 0.15f, 0.20f);

            var pooled = root.AddComponent<PooledVFX>();
            SetPrivateField(pooled, "lifetime", 0.048f);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        private static WeaponData BuildWeaponData(
            string assetName, string displayName, bool isAuto, float damage, float fireRate,
            int magCap, int startReserve, int maxReserve, float reloadDur, float hipSpread,
            float aimSpread, float recoil, string shootKey, Vector3 hipPos, Vector3 aimPos, VfxSet vfx)
        {
            string path = $"{RiftRoot}/Data/{assetName}.asset";
            WeaponData data = AssetDatabase.LoadAssetAtPath<WeaponData>(path);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<WeaponData>();
                AssetDatabase.CreateAsset(data, path);
            }

            data.weaponName = displayName;
            data.isAutomatic = isAuto;
            data.damage = damage;
            data.fireRate = fireRate;
            data.range = 140f;
            data.magazineCapacity = magCap;
            data.startingReserveAmmo = startReserve;
            data.maxReserveAmmo = maxReserve;
            data.reloadDuration = reloadDur;
            data.hipSpreadDegrees = hipSpread;
            data.aimSpreadDegrees = aimSpread;
            data.recoilKick = recoil;
            data.shootSoundKey = shootKey;
            data.magOutSoundKey = "MagOut";
            data.magInsertSoundKey = "MagInsert";
            data.boltRackSoundKey = "BoltRack";
            data.emptySoundKey = "EmptyClick";
            data.switchSoundKey = "WeaponSwitch";
            data.impactSoundKey = "ImpactMetal";
            data.muzzleFlashPrefab = vfx.muzzleFx;
            data.muzzleSmokePrefab = vfx.muzzleSmokeFx;
            data.shellCasingPrefab = vfx.shellCasingFx;
            data.impactEffectPrefab = vfx.impactFx;
            data.enemyHitEffectPrefab = vfx.enemyHitFx;
            data.tracerPrefab = vfx.tracerFx;
            data.hipLocalPosition = hipPos;
            data.aimLocalPosition = aimPos;
            data.sprintLocalPosition = new Vector3(0.14f, -0.24f, 0.30f);
            data.sprintLocalEuler = new Vector3(14f, -26f, 8f);
            data.kickbackDistance = isAuto ? 0.038f : 0.055f;
            data.recoilPitchAngle = isAuto ? 2.8f : 4.2f;
            data.boltTravelDistance = 0.055f;

            EditorUtility.SetDirty(data);
            return data;
        }

        private static EnemyData BuildEnemyData(GameObject deathFx)
        {
            string path = $"{RiftRoot}/Data/RiftRobot_Data.asset";
            EnemyData data = AssetDatabase.LoadAssetAtPath<EnemyData>(path);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<EnemyData>();
                AssetDatabase.CreateAsset(data, path);
            }

            data.enemyName = "RIFT Assault Robot";
            data.maxHealth = 100f;
            data.scoreValue = 100;
            data.detectionRadius = 24f;
            data.attackRadius = 2.4f;
            data.attackDamage = 15f;
            data.attackCooldown = 1.25f;
            data.attackHitDelay = 0.28f;
            data.patrolSpeed = 2.2f;
            data.chaseSpeed = 4.6f;
            data.patrolRadius = 11f;
            data.idleDuration = 1.8f;
            data.detectAlertDuration = 0.45f;
            data.hitStunDuration = 0.20f;
            data.deathCleanupDelay = 2.4f;
            data.deathEffectPrefab = deathFx;

            EditorUtility.SetDirty(data);
            return data;
        }

        private static GameObject BuildUpgradedRobotEnemyPrefab(AnimatorController robotController, EnemyData enemyData, MaterialSet mats)
        {
            string path = $"{RiftRoot}/Prefabs/Enemies/RiftRobot_Enemy.prefab";
            GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RobotSourcePrefabPath);
            if (sourcePrefab == null)
                throw new InvalidOperationException($"[RIFT Builder] Could not load robot prefab at {RobotSourcePrefabPath}");

            var root = new GameObject("RiftRobot_Enemy");

            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = 0.48f;
            agent.height = 1.85f;
            agent.speed = enemyData.chaseSpeed;
            agent.angularSpeed = 420f;
            agent.acceleration = 14f;
            agent.stoppingDistance = 1.9f;
            agent.autoBraking = true;

            var collider = root.AddComponent<CapsuleCollider>();
            collider.center = new Vector3(0f, 0.95f, 0f);
            collider.radius = 0.46f;
            collider.height = 1.9f;

            // Instantiate imported robot rig intact without touching Assets/FreeLowPolyRobot/
            GameObject visual = UnityEngine.Object.Instantiate(sourcePrefab);
            visual.name = "RobotModel";
            visual.transform.SetParent(root.transform, false);

            foreach (MonoBehaviour mb in visual.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb != null && (mb.GetType().Name == "ModularRobotRandomizer" || mb.GetType().Name == "MatOffset"))
                    UnityEngine.Object.DestroyImmediate(mb);
            }

            // Apply upgraded PBR material copies while preserving original skeleton & UV atlas mapping
            foreach (SkinnedMeshRenderer smr in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Material[] origMats = smr.sharedMaterials;
                var upgraded = new Material[origMats.Length];
                for (int i = 0; i < origMats.Length; i++)
                {
                    string mName = origMats[i] != null ? origMats[i].name : "";
                    upgraded[i] = mName.IndexOf("Emissive", StringComparison.OrdinalIgnoreCase) >= 0
                        ? mats.robotVisor
                        : mats.robotArmor;
                }
                smr.sharedMaterials = upgraded;
            }

            // Attach visor sensor PointLight to head bone
            Transform headBone = null;
            foreach (Transform t in visual.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "DEF_Head") { headBone = t; break; }
            }
            var opticLightObj = new GameObject("VisorSensorLight");
            opticLightObj.transform.SetParent(headBone != null ? headBone : visual.transform, false);
            opticLightObj.transform.localPosition = headBone != null ? new Vector3(0f, 0.14f, 0.18f) : new Vector3(0f, 1.52f, 0.25f);
            var opticLight = opticLightObj.AddComponent<Light>();
            opticLight.type = LightType.Point;
            opticLight.color = new Color(1f, 0.22f, 0.08f);
            opticLight.range = 3.2f;
            opticLight.intensity = 2.4f;
            opticLight.shadows = LightShadows.None;

            // Persistent damaged-sparks ParticleSystem (activates below 55% HP)
            var sparkObj = new GameObject("DamagedSparksFX");
            sparkObj.transform.SetParent(root.transform, false);
            sparkObj.transform.localPosition = new Vector3(0f, 1.15f, 0.05f);
            var sparkPs = sparkObj.AddComponent<ParticleSystem>();
            var smain = sparkPs.main;
            smain.loop = true;
            smain.playOnAwake = false;
            smain.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            smain.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.8f);
            smain.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.06f);
            smain.startColor = new Color(1f, 0.62f, 0.18f);
            smain.gravityModifier = 0.85f;
            var sem = sparkPs.emission;
            sem.rateOverTime = 14f;
            var sshape = sparkPs.shape;
            sshape.shapeType = ParticleSystemShapeType.Sphere;
            sshape.radius = 0.22f;
            sparkObj.GetComponent<ParticleSystemRenderer>().material = mats.sparkOrange;

            Animator anim = visual.GetComponentInChildren<Animator>();
            if (anim == null) anim = visual.AddComponent<Animator>();
            anim.runtimeAnimatorController = robotController;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var health = root.AddComponent<EnemyHealth>();
            SetPrivateField(health, "enemyData", enemyData);

            var enemyAnim = root.AddComponent<EnemyAnimator>();
            SetPrivateField(enemyAnim, "animator", anim);

            var ai = root.AddComponent<EnemyAI>();
            SetPrivateField(ai, "enemyData", enemyData);

            var feedback = root.AddComponent<RobotVisualFeedback>();
            SetPrivateField(feedback, "opticLight", opticLight);
            SetPrivateField(feedback, "damagedSparks", sparkPs);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        private static void BuildIndustrialArenaScene(
            MaterialSet mats,
            VolumeProfile volumeProfile,
            AudioMixerSetup mixerSetup,
            SoundLibrary soundLibrary,
            WeaponData scarData,
            WeaponData f2000Data,
            GameObject scarViewPrefab,
            GameObject f2000ViewPrefab,
            GameObject enemyPrefab)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Restrained industrial ambient & atmospheric depth fog
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.24f, 0.29f, 0.36f);
            RenderSettings.ambientEquatorColor = new Color(0.16f, 0.17f, 0.20f);
            RenderSettings.ambientGroundColor = new Color(0.08f, 0.08f, 0.10f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.07f, 0.09f, 0.12f);
            RenderSettings.fogDensity = 0.014f;

            // --- GLOBAL POST-PROCESSING VOLUME (ACES Tonemapping + Bloom + Vignette) ---
            var volumeObj = new GameObject("GlobalPostProcessVolume");
            var globalVol = volumeObj.AddComponent<Volume>();
            globalVol.isGlobal = true;
            globalVol.priority = 10f;
            globalVol.sharedProfile = volumeProfile;

            // --- LIGHTING & REFLECTION PROBE ---
            var lightingRoot = new GameObject("Lighting");
            var dirLightObj = new GameObject("Skylight_Directional");
            dirLightObj.transform.SetParent(lightingRoot.transform);
            dirLightObj.transform.rotation = Quaternion.Euler(56f, -38f, 0f);
            var dirLight = dirLightObj.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.color = new Color(0.95f, 0.94f, 0.92f);
            dirLight.intensity = 1.75f;
            dirLight.shadows = LightShadows.Soft;
            dirLight.shadowStrength = 0.78f;

            // Cool cyan overhead bay lights + warm orange industrial wall sconces
            CreateArenaPointLight(lightingRoot.transform, "BayLight_Center", new Vector3(0f, 8.2f, 0f), new Color(0.55f, 0.85f, 1f), 26f, 6.2f);
            CreateArenaPointLight(lightingRoot.transform, "BayLight_South", new Vector3(0f, 7.6f, -12f), new Color(0.65f, 0.88f, 1f), 22f, 4.5f);
            CreateArenaPointLight(lightingRoot.transform, "WallSconce_NW", new Vector3(-16.5f, 4.2f, 11f), new Color(1.0f, 0.56f, 0.18f), 16f, 4.2f);
            CreateArenaPointLight(lightingRoot.transform, "WallSconce_NE", new Vector3(16.5f, 4.2f, 11f), new Color(1.0f, 0.56f, 0.18f), 16f, 4.2f);
            CreateArenaPointLight(lightingRoot.transform, "WallSconce_SW", new Vector3(-16.5f, 4.2f, -10f), new Color(1.0f, 0.54f, 0.16f), 16f, 3.8f);
            CreateArenaPointLight(lightingRoot.transform, "WallSconce_SE", new Vector3(16.5f, 4.2f, -10f), new Color(1.0f, 0.54f, 0.16f), 16f, 3.8f);

            // Box-Projected Reflection Probe (makes metallic guns, robots, and steel walls reflect the facility)
            var probeObj = new GameObject("FacilityReflectionProbe");
            probeObj.transform.SetParent(lightingRoot.transform);
            probeObj.transform.position = new Vector3(0f, 3.2f, 0f);
            var probe = probeObj.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.size = new Vector3(42f, 12f, 42f);
            probe.boxProjection = true;
            probe.intensity = 1.15f;
            probe.resolution = 256;

            // --- FUTURISTIC INDUSTRIAL COMBAT FACILITY ---
            var envRoot = new GameObject("ArenaEnvironment");
            envRoot.AddComponent<ArenaBounds>();

            // Concrete Floor (40m x 40m) + Central Metallic Grated Combat Deck + Hazard Borders
            CreateSolidBox("ConcreteFloor", envRoot.transform, new Vector3(0f, -0.25f, 0f), new Vector3(40f, 0.5f, 40f), mats.concreteFloor);
            CreateVisualPart("CentralGratingDeck", PrimitiveType.Cube, envRoot.transform, new Vector3(0f, 0.015f, 1f), new Vector3(13f, 0.03f, 13f), mats.gratingFloor);
            CreateVisualPart("HazardBorder_N", PrimitiveType.Cube, envRoot.transform, new Vector3(0f, 0.02f, 7.8f), new Vector3(13.6f, 0.03f, 0.55f), mats.hazardTrim);
            CreateVisualPart("HazardBorder_S", PrimitiveType.Cube, envRoot.transform, new Vector3(0f, 0.02f, -5.8f), new Vector3(13.6f, 0.03f, 0.55f), mats.hazardTrim);
            CreateVisualPart("HazardBorder_E", PrimitiveType.Cube, envRoot.transform, new Vector3(6.8f, 0.02f, 1f), new Vector3(0.55f, 0.03f, 13.6f), mats.hazardTrim);
            CreateVisualPart("HazardBorder_W", PrimitiveType.Cube, envRoot.transform, new Vector3(-6.8f, 0.02f, 1f), new Vector3(0.55f, 0.03f, 13.6f), mats.hazardTrim);

            // 9m Tall Industrial Perimeter Walls with Structural Buttresses, Pipes & Warning Trims
            BuildIndustrialPerimeterWall(envRoot.transform, "Wall_North", new Vector3(0f, 4.5f, 20.5f), new Vector3(42f, 9f, 1f), alongX: true, mats);
            BuildIndustrialPerimeterWall(envRoot.transform, "Wall_South", new Vector3(0f, 4.5f, -20.5f), new Vector3(42f, 9f, 1f), alongX: true, mats);
            BuildIndustrialPerimeterWall(envRoot.transform, "Wall_East", new Vector3(20.5f, 4.5f, 0f), new Vector3(1f, 9f, 40f), alongX: false, mats);
            BuildIndustrialPerimeterWall(envRoot.transform, "Wall_West", new Vector3(-20.5f, 4.5f, 0f), new Vector3(1f, 9f, 40f), alongX: false, mats);

            // Overhead Steel Ceiling Trusses, Ventilation Ducts & Skylight Bays
            BuildCeilingArchitecture(envRoot.transform, mats);

            // Tactical Armored Cover Barricades (4 quadrants)
            BuildArmoredCover(envRoot.transform, "Cover_NW", new Vector3(-8.2f, 0f, 7.2f), Quaternion.Euler(0f, 12f, 0f), mats);
            BuildArmoredCover(envRoot.transform, "Cover_NE", new Vector3(8.2f, 0f, 7.2f), Quaternion.Euler(0f, -12f, 0f), mats);
            BuildArmoredCover(envRoot.transform, "Cover_SW", new Vector3(-8.2f, 0f, -6.2f), Quaternion.Euler(0f, -10f, 0f), mats);
            BuildArmoredCover(envRoot.transform, "Cover_SE", new Vector3(8.2f, 0f, -6.2f), Quaternion.Euler(0f, 10f, 0f), mats);

            // Heavy Structural Support Columns + Conduit Pipes
            BuildIndustrialPillar(envRoot.transform, "Pillar_West", new Vector3(-13.2f, 0f, 0.5f), mats);
            BuildIndustrialPillar(envRoot.transform, "Pillar_East", new Vector3(13.2f, 0f, 0.5f), mats);

            // Stacked Tactical Weapon Crates
            BuildWeaponCrateStack(envRoot.transform, "CrateStack_SW", new Vector3(-13.5f, 0f, -12.5f), 20f, mats);
            BuildWeaponCrateStack(envRoot.transform, "CrateStack_SE", new Vector3(13.5f, 0f, -11.5f), -18f, mats);
            BuildWeaponCrateStack(envRoot.transform, "CrateStack_MidW", new Vector3(-4.5f, 0f, 13.0f), 8f, mats);

            // Industrial Generator Machinery Units against corners
            BuildIndustrialMachinery(envRoot.transform, "PowerUnit_NW", new Vector3(-16.2f, 0f, 15.8f), Quaternion.Euler(0f, 45f, 0f), mats);
            BuildIndustrialMachinery(envRoot.transform, "PowerUnit_SW", new Vector3(-16.2f, 0f, -16.2f), Quaternion.Euler(0f, 135f, 0f), mats);
            BuildIndustrialMachinery(envRoot.transform, "PowerUnit_SE", new Vector3(16.2f, 0f, -16.2f), Quaternion.Euler(0f, -135f, 0f), mats);

            // Player Staging Pad (Center-South)
            CreateVisualPart("StagingPad_Base", PrimitiveType.Cylinder, envRoot.transform, new Vector3(0f, 0.025f, -12.5f), new Vector3(3.4f, 0.05f, 3.4f), mats.darkSteel);
            CreateVisualPart("StagingPad_Grate", PrimitiveType.Cylinder, envRoot.transform, new Vector3(0f, 0.045f, -12.5f), new Vector3(2.8f, 0.03f, 2.8f), mats.gratingFloor);
            CreateVisualPart("StagingPad_Strip", PrimitiveType.Cube, envRoot.transform, new Vector3(0f, 0.055f, -10.8f), new Vector3(2.2f, 0.02f, 0.14f), mats.accentCyan);

            // 4 Reinforced Robot Spawn Blast Doors + User's Uploaded 3D Enemy Spawn Portals (enemy-spawn-portal.glb)
            GameObject portalPrefab = File.Exists(PortalGlbPath)
                ? RiftGlbAvatarImporter.ImportStaticGlb(PortalGlbPath, PortalOutDir, "EnemySpawnPortal")
                : null;
            var spawnPoints = new Transform[4];
            spawnPoints[0] = BuildReinforcedSpawnDoor(envRoot.transform, "SpawnDoor_North", new Vector3(0f, 0f, 18.8f), Quaternion.Euler(0f, 180f, 0f), mats, portalPrefab);
            spawnPoints[1] = BuildReinforcedSpawnDoor(envRoot.transform, "SpawnDoor_East", new Vector3(18.8f, 0f, 2.5f), Quaternion.Euler(0f, -90f, 0f), mats, portalPrefab);
            spawnPoints[2] = BuildReinforcedSpawnDoor(envRoot.transform, "SpawnDoor_West", new Vector3(-18.8f, 0f, 2.5f), Quaternion.Euler(0f, 90f, 0f), mats, portalPrefab);
            spawnPoints[3] = BuildReinforcedSpawnDoor(envRoot.transform, "SpawnDoor_NorthEast", new Vector3(13.0f, 0f, 18.8f), Quaternion.Euler(0f, 180f, 0f), mats, portalPrefab);

            // Bake NavMesh and PERSIST NavMeshData to disk as a real Unity asset + add RuntimeNavMeshGuard!
            NavMeshSurface navSurface = envRoot.AddComponent<NavMeshSurface>();
            navSurface.collectObjects = CollectObjects.Children;
            navSurface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            navSurface.BuildNavMesh();

            string navMeshAssetPath = $"{RiftRoot}/Scenes/Arena_Main_NavMesh.asset";
            if (navSurface.navMeshData != null)
            {
                AssetDatabase.DeleteAsset(navMeshAssetPath);
                AssetDatabase.CreateAsset(navSurface.navMeshData, navMeshAssetPath);
                EditorUtility.SetDirty(navSurface);
            }
            envRoot.AddComponent<RuntimeNavMeshGuard>();

            // --- CORE SYSTEMS ---
            var systemsRoot = new GameObject("Systems");
            systemsRoot.AddComponent<ObjectPool>();
            systemsRoot.AddComponent<ScoreManager>();

            var gfxObj = new GameObject("GraphicsSettingsManager");
            gfxObj.transform.SetParent(systemsRoot.transform);
            var graphicsManager = gfxObj.AddComponent<GraphicsSettingsManager>();

            var audioObj = new GameObject("AudioManager");
            audioObj.transform.SetParent(systemsRoot.transform);
            var audioManager = audioObj.AddComponent<AudioManager>();
            SetPrivateField(audioManager, "soundLibrary", soundLibrary);
            if (mixerSetup.mixer != null)
            {
                SetPrivateField(audioManager, "audioMixer", mixerSetup.mixer);
                SetPrivateField(audioManager, "masterGroup", mixerSetup.master);
                SetPrivateField(audioManager, "weaponsGroup", mixerSetup.weapons);
                SetPrivateField(audioManager, "environmentGroup", mixerSetup.environment);
                SetPrivateField(audioManager, "musicGroup", mixerSetup.music);
                SetPrivateField(audioManager, "uiGroup", mixerSetup.ui);
            }

            var spawnerObj = new GameObject("EnemySpawner");
            spawnerObj.transform.SetParent(systemsRoot.transform);
            var spawner = spawnerObj.AddComponent<EnemySpawner>();
            SetPrivateField(spawner, "enemyPrefab", enemyPrefab);
            SetPrivateField(spawner, "spawnPoints", spawnPoints);

            var waveObj = new GameObject("WaveManager");
            waveObj.transform.SetParent(systemsRoot.transform);
            var waveManager = waveObj.AddComponent<WaveManager>();

            var gmObj = new GameObject("GameManager");
            gmObj.transform.SetParent(systemsRoot.transform);
            var gameManager = gmObj.AddComponent<GameManager>();

            // --- PLAYER (with Dual-Camera URP Stack for Zero Weapon Wall Clipping!) ---
            GameObject playerObj = BuildPlayerInScene(scarData, f2000Data, scarViewPrefab, f2000ViewPrefab,
                out var inputHandler, out var playerController, out var playerCamera, out var playerHealth, out var weaponController);

            SetPrivateField(graphicsManager, "mainCamera", playerCamera.PlayerCamera);
            SetPrivateField(graphicsManager, "globalVolume", globalVol);

            PrefabUtility.SaveAsPrefabAsset(playerObj, $"{RiftRoot}/Prefabs/Player/RIFT_Player.prefab");

            SetPrivateField(waveManager, "spawner", spawner);
            SetPrivateField(waveManager, "playerTarget", playerObj.transform);
            SetPrivateField(waveManager, "playerHealth", playerHealth);
            SetPrivateField(waveManager, "weaponController", weaponController);

            SetPrivateField(gameManager, "inputHandler", inputHandler);
            SetPrivateField(gameManager, "playerController", playerController);
            SetPrivateField(gameManager, "playerCamera", playerCamera);
            SetPrivateField(gameManager, "playerHealth", playerHealth);
            SetPrivateField(gameManager, "weaponController", weaponController);
            SetPrivateField(gameManager, "waveManager", waveManager);
            SetPrivateField(gameManager, "startInMainMenu", true);

            // --- UPGRADED INDUSTRIAL UI (HUD + Main Menu + Tabbed Settings + Pause + Game Over) ---
            BuildUpgradedUI(inputHandler, graphicsManager, playerController, playerHealth, weaponController, waveManager);

            EditorSceneManager.SaveScene(scene, ArenaScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ArenaScenePath, true) };
            Debug.Log($"[RIFT Builder] Saved upgraded industrial combat facility scene at {ArenaScenePath}");
        }

        private static GameObject BuildPlayerInScene(
            WeaponData scarData,
            WeaponData f2000Data,
            GameObject scarViewPrefab,
            GameObject f2000ViewPrefab,
            out PlayerInputHandler inputHandler,
            out PlayerController playerController,
            out PlayerCameraController cameraController,
            out PlayerHealth playerHealth,
            out WeaponController weaponController)
        {
            var player = new GameObject("Player");
            player.tag = "Player";
            player.transform.position = new Vector3(0f, 1.05f, -12.5f);
            player.transform.rotation = Quaternion.identity;

            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.85f;
            cc.radius = 0.38f;
            cc.center = Vector3.zero;
            cc.slopeLimit = 45f;
            cc.stepOffset = 0.35f;

            var groundCheck = new GameObject("GroundCheck");
            groundCheck.transform.SetParent(player.transform, false);
            groundCheck.transform.localPosition = new Vector3(0f, -0.9f, 0f);

            inputHandler = player.AddComponent<PlayerInputHandler>();
            InputActionAsset inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (inputAsset != null) SetPrivateField(inputHandler, "inputActions", inputAsset);

            playerController = player.AddComponent<PlayerController>();
            SetPrivateField(playerController, "inputSource", inputHandler);
            SetPrivateField(playerController, "groundCheck", groundCheck.transform);

            playerHealth = player.AddComponent<PlayerHealth>();

            var camPivot = new GameObject("CameraPivot");
            camPivot.transform.SetParent(player.transform, false);
            camPivot.transform.localPosition = new Vector3(0f, 0.72f, 0f);

            // Main World Camera (URP Base + Post-Processing ON, excludes WeaponView layer)
            var camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            camObj.transform.SetParent(camPivot.transform, false);
            var cam = camObj.AddComponent<Camera>();
            cam.fieldOfView = 70f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 180f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.07f, 0.10f);
            cam.cullingMask = ~(1 << RiftGltfWeaponImporter.WeaponViewLayer);
            camObj.AddComponent<AudioListener>();

            var baseCamData = camObj.AddComponent<UniversalAdditionalCameraData>();
            baseCamData.renderType = CameraRenderType.Base;
            baseCamData.renderPostProcessing = true;
            baseCamData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;

            // Dedicated URP Overlay Weapon Camera (renders ONLY WeaponView layer -> ZERO wall clipping!)
            var weaponCamObj = new GameObject("WeaponCamera");
            weaponCamObj.transform.SetParent(camObj.transform, false);
            var weaponCam = weaponCamObj.AddComponent<Camera>();
            weaponCam.fieldOfView = 62f;
            weaponCam.nearClipPlane = 0.02f;
            weaponCam.farClipPlane = 8f;
            weaponCam.cullingMask = (1 << RiftGltfWeaponImporter.WeaponViewLayer);

            var overlayCamData = weaponCamObj.AddComponent<UniversalAdditionalCameraData>();
            overlayCamData.renderType = CameraRenderType.Overlay;
            overlayCamData.renderPostProcessing = false;
            baseCamData.cameraStack.Add(weaponCam);

            cameraController = camPivot.AddComponent<PlayerCameraController>();
            SetPrivateField(cameraController, "inputSource", inputHandler);
            SetPrivateField(cameraController, "playerBody", player.transform);
            SetPrivateField(cameraController, "playerCamera", cam);

            // Weapon Holder
            var weaponHolder = new GameObject("WeaponHolder");
            weaponHolder.transform.SetParent(camObj.transform, false);

            GameObject scarInstance = (GameObject)PrefabUtility.InstantiatePrefab(scarViewPrefab, weaponHolder.transform);
            scarInstance.name = "SCAR_L_MK16_Visual";
            var scarVisual = scarInstance.GetComponent<WeaponViewVisual>();

            GameObject f2000Instance = (GameObject)PrefabUtility.InstantiatePrefab(f2000ViewPrefab, weaponHolder.transform);
            f2000Instance.name = "FN_F2000_Visual";
            var f2000Visual = f2000Instance.GetComponent<WeaponViewVisual>();
            f2000Instance.SetActive(false);

            weaponController = player.AddComponent<WeaponController>();
            SetPrivateField(weaponController, "inputSource", inputHandler);
            SetPrivateField(weaponController, "aimOrigin", camObj.transform);
            SetPrivateField(weaponController, "cameraController", cameraController);
            SetPrivateField(weaponController, "playerController", playerController);

            var slots = new List<WeaponSlot>
            {
                new WeaponSlot { data = scarData, visual = scarVisual },
                new WeaponSlot { data = f2000Data, visual = f2000Visual }
            };
            SetPrivateField(weaponController, "weaponSlots", slots);

            // Attach user's uploaded infantry-soldier.glb full-body character (Main Menu showcase + [V] 3rd-person toggle + FP shadows)
            if (File.Exists(SoldierGlbPath))
            {
                var soldierImport = RiftGlbAvatarImporter.ImportSkinnedSoldierGlb(SoldierGlbPath, SoldierOutDir);
                if (soldierImport.basePrefab != null)
                {
                    GameObject bodyInst = (GameObject)PrefabUtility.InstantiatePrefab(soldierImport.basePrefab, player.transform);
                    bodyInst.name = "InfantrySoldier_PlayerBody";
                    bodyInst.transform.localPosition = new Vector3(0f, -0.92f, 0f);
                    bodyInst.transform.localRotation = Quaternion.identity;

                    var smr = bodyInst.GetComponentInChildren<SkinnedMeshRenderer>(true);
                    if (smr != null && soldierImport.baseMaterials != null && soldierImport.baseMaterials.Length > 0)
                        smr.sharedMaterials = soldierImport.baseMaterials;

                    GameObject tpGun = null;
                    GameObject hkSrc = AssetDatabase.LoadAssetAtPath<GameObject>(Hk416PrefabPath);
                    if (hkSrc != null)
                    {
                        Transform rightHand = FindChildRecursive(bodyInst.transform, "Hand_R") ?? bodyInst.transform;
                        tpGun = UnityEngine.Object.Instantiate(hkSrc, rightHand);
                        tpGun.name = "ThirdPerson_HK416D";
                        tpGun.transform.localPosition = new Vector3(0.05f, 0.02f, 0.14f);
                        tpGun.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
                        tpGun.transform.localScale = Vector3.one * 0.85f;
                        if (tpGun.TryGetComponent(out WeaponViewVisual oldV))
                            UnityEngine.Object.DestroyImmediate(oldV);
                        foreach (var col in tpGun.GetComponentsInChildren<Collider>(true))
                            UnityEngine.Object.DestroyImmediate(col);
                        SetLayerRecursive(tpGun, 0);
                    }

                    var charVis = player.AddComponent<PlayerCharacterVisual>();
                    SetPrivateField(charVis, "soldierBodyRoot", bodyInst);
                    SetPrivateField(charVis, "mainCameraTransform", camObj.transform);
                    SetPrivateField(charVis, "weaponOverlayCamera", weaponCam);
                    if (tpGun != null) SetPrivateField(charVis, "thirdPersonWeaponVisual", tpGun);
                    SetPrivateField(charVis, "characterController", cc);
                }
            }

            return player;
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null) return null;
            if (string.Equals(root.name, targetName, StringComparison.OrdinalIgnoreCase)) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindChildRecursive(root.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }

        private static void BuildIndustrialPerimeterWall(Transform parent, string name, Vector3 pos, Vector3 scale, bool alongX, MaterialSet mats)
        {
            CreateSolidBox(name, parent, pos, scale, mats.industrialWall);

            // Lower armored dado base + hazard warning strip
            float sign = alongX ? (pos.z > 0 ? -1f : 1f) : (pos.x > 0 ? -1f : 1f);
            Vector3 inward = alongX ? new Vector3(0f, 0f, sign * 0.56f) : new Vector3(sign * 0.56f, 0f, 0f);

            Vector3 trimScale = alongX ? new Vector3(scale.x - 1.5f, 0.28f, 0.14f) : new Vector3(0.14f, 0.28f, scale.z - 1.5f);
            CreateVisualPart($"{name}_HazardStrip", PrimitiveType.Cube, parent, new Vector3(pos.x, 0.35f, pos.z) + inward, trimScale, mats.hazardTrim);

            // Upper cyan light conduit strip (restrained thickness)
            Vector3 lightScale = alongX ? new Vector3(scale.x - 4f, 0.10f, 0.12f) : new Vector3(0.12f, 0.10f, scale.z - 4f);
            CreateVisualPart($"{name}_UpperConduit", PrimitiveType.Cube, parent, new Vector3(pos.x, 7.2f, pos.z) + inward, lightScale, mats.accentCyan);

            // Horizontal industrial pipe runs along wall
            for (int p = 0; p < 2; p++)
            {
                float pipeY = 5.4f + p * 0.55f;
                GameObject pipe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pipe.name = $"{name}_Pipe_{p}";
                pipe.transform.SetParent(parent, false);
                pipe.transform.position = new Vector3(pos.x, pipeY, pos.z) + inward * 1.15f;
                pipe.transform.rotation = alongX ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.Euler(90f, 0f, 0f);
                pipe.transform.localScale = new Vector3(0.24f, 19.5f, 0.24f);
                UnityEngine.Object.DestroyImmediate(pipe.GetComponent<Collider>());
                pipe.GetComponent<Renderer>().sharedMaterial = mats.pipeMetal;
                pipe.isStatic = true;
            }

            // Heavy vertical steel wall buttresses + orange industrial wall sconces
            for (int i = -14; i <= 14; i += 7)
            {
                Vector3 bPos = alongX ? new Vector3(i, 4.5f, pos.z) + inward * 0.8f : new Vector3(pos.x, 4.5f, i) + inward * 0.8f;
                Vector3 bScale = alongX ? new Vector3(0.9f, 9f, 0.8f) : new Vector3(0.8f, 9f, 0.9f);
                CreateVisualPart($"{name}_Buttress_{i}", PrimitiveType.Cube, parent, bPos, bScale, mats.darkSteel);

                if (Mathf.Abs(i) == 14)
                {
                    Vector3 sPos = alongX ? new Vector3(i, 4.0f, pos.z) + inward * 1.6f : new Vector3(pos.x, 4.0f, i) + inward * 1.6f;
                    CreateVisualPart($"{name}_Sconce_{i}", PrimitiveType.Cube, parent, sPos, new Vector3(0.28f, 0.65f, 0.28f), mats.accentOrange);
                }
            }
        }

        private static void BuildCeilingArchitecture(Transform parent, MaterialSet mats)
        {
            var roofRoot = new GameObject("CeilingStructure");
            roofRoot.transform.SetParent(parent, false);

            // Overhead steel cross-beams (industrial warehouse rafters)
            for (int z = -15; z <= 15; z += 6)
            {
                CreateVisualPart($"TrussBeam_{z}", PrimitiveType.Cube, roofRoot.transform, new Vector3(0f, 8.85f, z), new Vector3(40f, 0.65f, 0.55f), mats.darkSteel);
            }

            // Side roof deck sections leaving central skylight bay open for dramatic lighting
            CreateVisualPart("RoofDeck_West", PrimitiveType.Cube, roofRoot.transform, new Vector3(-13.5f, 9.2f, 0f), new Vector3(14f, 0.4f, 41f), mats.darkSteel);
            CreateVisualPart("RoofDeck_East", PrimitiveType.Cube, roofRoot.transform, new Vector3(13.5f, 9.2f, 0f), new Vector3(14f, 0.4f, 41f), mats.darkSteel);
            CreateVisualPart("SkylightPanel_N", PrimitiveType.Cube, roofRoot.transform, new Vector3(0f, 9.35f, 6f), new Vector3(12f, 0.12f, 8f), mats.skylightGlass);
            CreateVisualPart("SkylightPanel_S", PrimitiveType.Cube, roofRoot.transform, new Vector3(0f, 9.35f, -6f), new Vector3(12f, 0.12f, 8f), mats.skylightGlass);

            // Overhead industrial ventilation ducts
            CreateVisualPart("VentDuct_West", PrimitiveType.Cube, roofRoot.transform, new Vector3(-10f, 8.1f, 0f), new Vector3(1.6f, 1.1f, 38f), mats.pipeMetal);
            CreateVisualPart("VentDuct_East", PrimitiveType.Cube, roofRoot.transform, new Vector3(10f, 8.1f, 0f), new Vector3(1.6f, 1.1f, 38f), mats.pipeMetal);
        }

        private static void BuildArmoredCover(Transform parent, string name, Vector3 pos, Quaternion rot, MaterialSet mats)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, rot);

            // Main solid ballistic barrier
            CreateLocalSolidBox("BarrierCore", root.transform, new Vector3(0f, 0.85f, 0f), new Vector3(4.2f, 1.7f, 1.1f), mats.coverCrate);
            // Hazard base skirt
            CreateVisualPart("HazardBase", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.18f, 0f), new Vector3(4.32f, 0.36f, 1.18f), mats.hazardTrim);
            // Angled armored top rail + end stanchions
            CreateVisualPart("TopCap", PrimitiveType.Cube, root.transform, new Vector3(0f, 1.74f, 0f), new Vector3(4.3f, 0.12f, 1.16f), mats.darkSteel);
            CreateVisualPart("Stanchion_L", PrimitiveType.Cube, root.transform, new Vector3(-2.12f, 0.9f, 0f), new Vector3(0.24f, 1.82f, 1.24f), mats.darkSteel);
            CreateVisualPart("Stanchion_R", PrimitiveType.Cube, root.transform, new Vector3(2.12f, 0.9f, 0f), new Vector3(0.24f, 1.82f, 1.24f), mats.darkSteel);
            CreateVisualPart("StatusLight", PrimitiveType.Cube, root.transform, new Vector3(0f, 1.48f, -0.58f), new Vector3(0.75f, 0.08f, 0.06f), mats.accentOrange);
        }

        private static void BuildIndustrialPillar(Transform parent, string name, Vector3 pos, MaterialSet mats)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = pos;

            CreateLocalSolidBox("ColumnCore", root.transform, new Vector3(0f, 4.5f, 0f), new Vector3(2.2f, 9.0f, 2.2f), mats.industrialWall);
            CreateVisualPart("BasePlinth", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.35f, 0f), new Vector3(2.55f, 0.7f, 2.55f), mats.hazardTrim);
            CreateVisualPart("SteelCollar_Mid", PrimitiveType.Cube, root.transform, new Vector3(0f, 3.6f, 0f), new Vector3(2.45f, 0.45f, 2.45f), mats.darkSteel);
            CreateVisualPart("VerticalPipe_1", PrimitiveType.Cylinder, root.transform, new Vector3(1.22f, 4.5f, 0.55f), new Vector3(0.22f, 4.5f, 0.22f), mats.pipeMetal);
            CreateVisualPart("VerticalPipe_2", PrimitiveType.Cylinder, root.transform, new Vector3(-1.22f, 4.5f, -0.55f), new Vector3(0.22f, 4.5f, 0.22f), mats.pipeMetal);
            CreateVisualPart("ColLight", PrimitiveType.Cube, root.transform, new Vector3(0f, 4.2f, -1.16f), new Vector3(1.1f, 0.14f, 0.12f), mats.accentCyan);
        }

        private static void BuildWeaponCrateStack(Transform parent, string name, Vector3 pos, float yaw, MaterialSet mats)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            CreateLocalSolidBox("Crate_BottomA", root.transform, new Vector3(-0.75f, 0.55f, 0f), new Vector3(1.35f, 1.1f, 1.25f), mats.coverCrate);
            CreateLocalSolidBox("Crate_BottomB", root.transform, new Vector3(0.75f, 0.55f, 0.15f), new Vector3(1.35f, 1.1f, 1.25f), mats.coverCrate);
            CreateLocalSolidBox("Crate_Top", root.transform, new Vector3(-0.1f, 1.55f, 0.05f), new Vector3(1.25f, 0.9f, 1.15f), mats.coverCrate);
            CreateVisualPart("CrateLatch_Cyan", PrimitiveType.Cube, root.transform, new Vector3(-0.1f, 1.55f, -0.54f), new Vector3(0.55f, 0.08f, 0.06f), mats.accentCyan);
        }

        private static void BuildIndustrialMachinery(Transform parent, string name, Vector3 pos, Quaternion rot, MaterialSet mats)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, rot);

            CreateLocalSolidBox("GeneratorHousing", root.transform, new Vector3(0f, 1.6f, 0f), new Vector3(3.4f, 3.2f, 2.2f), mats.darkSteel);
            CreateVisualPart("ReactorCore", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 1.9f, -1.05f), new Vector3(0.95f, 1.2f, 0.95f), mats.pipeMetal);
            CreateVisualPart("ReactorGlow", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 2.5f, -1.05f), new Vector3(0.82f, 0.25f, 0.82f), mats.accentOrange);
            CreateVisualPart("ExhaustStack_L", PrimitiveType.Cylinder, root.transform, new Vector3(-1.1f, 4.4f, 0.4f), new Vector3(0.45f, 2.8f, 0.45f), mats.pipeMetal);
            CreateVisualPart("ExhaustStack_R", PrimitiveType.Cylinder, root.transform, new Vector3(1.1f, 4.4f, 0.4f), new Vector3(0.45f, 2.8f, 0.45f), mats.pipeMetal);
        }

        private static Transform BuildReinforcedSpawnDoor(Transform parent, string name, Vector3 pos, Quaternion rot, MaterialSet mats, GameObject portalPrefab = null)
        {
            var gateObj = new GameObject(name);
            gateObj.transform.SetParent(parent, false);
            gateObj.transform.SetPositionAndRotation(pos, rot);

            if (portalPrefab != null)
            {
                GameObject pInst = (GameObject)PrefabUtility.InstantiatePrefab(portalPrefab, gateObj.transform);
                pInst.name = $"{name}_EnemyPortalGLB";
                pInst.transform.localPosition = new Vector3(0f, 0f, -0.15f);
                pInst.transform.localRotation = Quaternion.identity;
            }
            else
            {
                // Fallback armored blast door bulkhead frame + recessed steel door panel
                CreateVisualPart("DoorBackplate", PrimitiveType.Cube, gateObj.transform, new Vector3(0f, 2.0f, -0.65f), new Vector3(3.8f, 4.0f, 0.35f), mats.blastDoor);
                CreateVisualPart("Frame_Left", PrimitiveType.Cube, gateObj.transform, new Vector3(-2.0f, 2.1f, -0.35f), new Vector3(0.55f, 4.2f, 0.85f), mats.darkSteel);
                CreateVisualPart("Frame_Right", PrimitiveType.Cube, gateObj.transform, new Vector3(2.0f, 2.1f, -0.35f), new Vector3(0.55f, 4.2f, 0.85f), mats.darkSteel);
                CreateVisualPart("Frame_Header", PrimitiveType.Cube, gateObj.transform, new Vector3(0f, 4.25f, -0.35f), new Vector3(4.6f, 0.65f, 0.95f), mats.darkSteel);
            }
            CreateVisualPart("WarningStrip_Top", PrimitiveType.Cube, gateObj.transform, new Vector3(0f, 3.85f, 0.14f), new Vector3(3.4f, 0.16f, 0.08f), mats.warningRed);
            CreateVisualPart("Threshold_Hazard", PrimitiveType.Cube, gateObj.transform, new Vector3(0f, 0.025f, 0.5f), new Vector3(3.8f, 0.04f, 1.4f), mats.hazardTrim);

            var lightObj = new GameObject("WarningBeaconLight");
            lightObj.transform.SetParent(gateObj.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 3.6f, 0.6f);
            var light = lightObj.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1.0f, 0.36f, 0.12f);
            light.range = 11f;
            light.intensity = 3.2f;
            light.shadows = LightShadows.None;

            var gateComp = gateObj.AddComponent<ArenaSpawnGate>();
            SetPrivateField(gateComp, "gateLight", light);

            var spawnPoint = new GameObject("SpawnPoint");
            spawnPoint.transform.SetParent(gateObj.transform, false);
            spawnPoint.transform.localPosition = new Vector3(0f, 0f, 1.35f);
            return spawnPoint.transform;
        }

        private static GameObject CreateSolidBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.isStatic = true;
            return go;
        }

        private static GameObject CreateLocalSolidBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.isStatic = true;
            return go;
        }

        private static GameObject CreateVisualPart(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            if (go.TryGetComponent(out Collider col))
                UnityEngine.Object.DestroyImmediate(col);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.isStatic = true;
            return go;
        }

        private static void CreateArenaPointLight(Transform parent, string name, Vector3 pos, Color color, float range, float intensity)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.transform.position = pos;
            var light = obj.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
        }

        private static void BuildUpgradedUI(
            PlayerInputHandler inputHandler,
            GraphicsSettingsManager graphicsManager,
            PlayerController playerController,
            PlayerHealth playerHealth,
            WeaponController weaponController,
            WaveManager waveManager)
        {
            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
            esObj.AddComponent<InputSystemUIInputModule>();

            var canvasObj = new GameObject("RIFT_Canvas");
            var canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            var scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObj.AddComponent<GraphicRaycaster>();

            // Restrained industrial dark-graphite palette
            Color panelDark = new Color(0.05f, 0.06f, 0.08f, 0.88f);
            Color hudCard = new Color(0.07f, 0.08f, 0.11f, 0.80f);
            Color cyan = new Color(0.14f, 0.78f, 0.96f, 1f);
            Color amber = new Color(0.96f, 0.56f, 0.12f, 1f);
            Color red = new Color(0.92f, 0.18f, 0.15f, 1f);
            Color white = new Color(0.93f, 0.95f, 0.98f, 1f);
            Color muted = new Color(0.68f, 0.74f, 0.82f, 1f);

            // ======================== INDUSTRIAL HUD ========================
            GameObject hudRoot = CreateFullStretchPanel("HUD_Root", canvasObj.transform, Color.clear, raycast: false);
            GameObject dmgObj = CreateFullStretchPanel("DamageVignette", hudRoot.transform, new Color(0.85f, 0.05f, 0.05f, 0f), raycast: false);
            Image damageVignette = dmgObj.GetComponent<Image>();

            // Top-Left: Wave & Hostiles
            GameObject waveCard = CreateAnchoredBox("WaveCard", hudRoot.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -34f), new Vector2(300f, 96f), hudCard);
            CreateAnchoredBox("WaveStripe", waveCard.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(5f, 0f), amber);
            Text waveText = CreateUIText("WaveText", waveCard.transform, uiFont, "WAVE 01", 30, FontStyle.Bold, amber, TextAnchor.MiddleLeft, new Vector2(22f, 18f), new Vector2(260f, 40f));
            Text enemiesText = CreateUIText("EnemiesText", waveCard.transform, uiFont, "HOSTILES  0", 20, FontStyle.Bold, white, TextAnchor.MiddleLeft, new Vector2(22f, -20f), new Vector2(260f, 32f));

            // Top-Right: Score
            GameObject scoreCard = CreateAnchoredBox("ScoreCard", hudRoot.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f, -34f), new Vector2(290f, 70f), hudCard);
            CreateAnchoredBox("ScoreStripe", scoreCard.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), Vector2.zero, new Vector2(5f, 0f), cyan);
            Text scoreText = CreateUIText("ScoreText", scoreCard.transform, uiFont, "SCORE  00000", 26, FontStyle.Bold, white, TextAnchor.MiddleRight, new Vector2(-22f, 0f), new Vector2(250f, 42f));

            // Top-Center: Sector Banner
            Text waveBannerText = CreateUIText("WaveBanner", hudRoot.transform, uiFont, "WAVE 01", 36, FontStyle.Bold, amber, TextAnchor.MiddleCenter, new Vector2(0f, 340f), new Vector2(980f, 60f));
            waveBannerText.gameObject.SetActive(false);

            // Bottom-Left: Armor Integrity
            GameObject healthCard = CreateAnchoredBox("HealthCard", hudRoot.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(36f, 34f), new Vector2(370f, 92f), hudCard);
            CreateAnchoredBox("HealthStripe", healthCard.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(5f, 0f), cyan);
            CreateUIText("HealthLabel", healthCard.transform, uiFont, "ARMOR INTEGRITY", 15, FontStyle.Bold, muted, TextAnchor.MiddleLeft, new Vector2(20f, 24f), new Vector2(200f, 24f));
            Text healthText = CreateUIText("HealthValue", healthCard.transform, uiFont, "100 / 100", 22, FontStyle.Bold, white, TextAnchor.MiddleRight, new Vector2(-18f, 24f), new Vector2(140f, 28f));
            Slider healthSlider = CreateUISlider("HealthSlider", healthCard.transform, new Vector2(4f, -14f), new Vector2(326f, 20f), cyan, out Image healthFillImage, interactable: false);
            healthSlider.minValue = 0f; healthSlider.maxValue = 1f; healthSlider.value = 1f;

            // Bottom-Right: Weapon, Ammo & Reload Progress Bar
            GameObject ammoCard = CreateAnchoredBox("AmmoCard", hudRoot.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-36f, 34f), new Vector2(360f, 122f), hudCard);
            CreateAnchoredBox("AmmoStripe", ammoCard.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), Vector2.zero, new Vector2(5f, 0f), amber);
            Text weaponNameText = CreateUIText("WeaponNameText", ammoCard.transform, uiFont, "SCAR-L MK16", 19, FontStyle.Bold, cyan, TextAnchor.MiddleRight, new Vector2(-20f, 36f), new Vector2(320f, 26f));
            Text ammoText = CreateUIText("AmmoText", ammoCard.transform, uiFont, "30  /  120", 36, FontStyle.Bold, white, TextAnchor.MiddleRight, new Vector2(-20f, 0f), new Vector2(320f, 44f));
            Text reloadIndicatorText = CreateUIText("ReloadText", ammoCard.transform, uiFont, "", 14, FontStyle.Bold, amber, TextAnchor.MiddleRight, new Vector2(-20f, -34f), new Vector2(320f, 22f));
            reloadIndicatorText.gameObject.SetActive(false);
            Slider reloadBar = CreateUISlider("ReloadProgressBar", ammoCard.transform, new Vector2(-4f, -50f), new Vector2(320f, 8f), amber, out _, interactable: false);
            reloadBar.minValue = 0f; reloadBar.maxValue = 1f; reloadBar.value = 0f;
            reloadBar.gameObject.SetActive(false);

            // Center Precision FPS Crosshair
            var crosshairObj = new GameObject("Crosshair");
            crosshairObj.transform.SetParent(hudRoot.transform, false);
            var chRect = crosshairObj.AddComponent<RectTransform>();
            chRect.anchorMin = chRect.anchorMax = new Vector2(0.5f, 0.5f);
            chRect.anchoredPosition = Vector2.zero;
            chRect.sizeDelta = new Vector2(64f, 64f);

            CreateCenterRectImage("Dot", crosshairObj.transform, Vector2.zero, new Vector2(3f, 3f), cyan);
            RectTransform topTick = CreateCenterRectImage("TopTick", crosshairObj.transform, new Vector2(0f, 10f), new Vector2(2f, 11f), white).rectTransform;
            RectTransform bottomTick = CreateCenterRectImage("BottomTick", crosshairObj.transform, new Vector2(0f, -10f), new Vector2(2f, 11f), white).rectTransform;
            RectTransform leftTick = CreateCenterRectImage("LeftTick", crosshairObj.transform, new Vector2(-10f, 0f), new Vector2(11f, 2f), white).rectTransform;
            RectTransform rightTick = CreateCenterRectImage("RightTick", crosshairObj.transform, new Vector2(10f, 0f), new Vector2(11f, 2f), white).rectTransform;
            Image hitMarker = CreateCenterRectImage("HitMarker", crosshairObj.transform, Vector2.zero, new Vector2(20f, 20f), new Color(1f, 0.2f, 0.15f, 0f));
            hitMarker.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            var crosshairUI = crosshairObj.AddComponent<CrosshairUI>();
            SetPrivateField(crosshairUI, "topTick", topTick);
            SetPrivateField(crosshairUI, "bottomTick", bottomTick);
            SetPrivateField(crosshairUI, "leftTick", leftTick);
            SetPrivateField(crosshairUI, "rightTick", rightTick);
            SetPrivateField(crosshairUI, "hitMarkerImage", hitMarker);

            var hudController = canvasObj.AddComponent<HUDController>();
            SetPrivateField(hudController, "playerController", playerController);
            SetPrivateField(hudController, "playerHealth", playerHealth);
            SetPrivateField(hudController, "weaponController", weaponController);
            SetPrivateField(hudController, "waveManager", waveManager);
            SetPrivateField(hudController, "hudRoot", hudRoot);
            SetPrivateField(hudController, "healthSlider", healthSlider);
            SetPrivateField(hudController, "healthFillImage", healthFillImage);
            SetPrivateField(hudController, "healthText", healthText);
            SetPrivateField(hudController, "weaponNameText", weaponNameText);
            SetPrivateField(hudController, "ammoText", ammoText);
            SetPrivateField(hudController, "reloadIndicatorText", reloadIndicatorText);
            SetPrivateField(hudController, "reloadProgressBar", reloadBar);
            SetPrivateField(hudController, "waveText", waveText);
            SetPrivateField(hudController, "enemiesRemainingText", enemiesText);
            SetPrivateField(hudController, "scoreText", scoreText);
            SetPrivateField(hudController, "waveBannerText", waveBannerText);
            SetPrivateField(hudController, "damageVignette", damageVignette);
            SetPrivateField(hudController, "crosshairUI", crosshairUI);

            // ======================== MAIN MENU PANEL ========================
            GameObject mainMenuPanel = CreateFullStretchPanel("MainMenu_Panel", canvasObj.transform, panelDark, raycast: true);
            CreateCenterRectImage("TitleDivider", mainMenuPanel.transform, new Vector2(0f, 185f), new Vector2(560f, 3f), amber);
            CreateUIText("TitleText", mainMenuPanel.transform, uiFont, "RIFT: ROBOT INVASION", 64, FontStyle.Bold, white, TextAnchor.MiddleCenter, new Vector2(0f, 240f), new Vector2(1150f, 90f));
            CreateUIText("SubtitleText", mainMenuPanel.transform, uiFont, "SECTOR 04 INDUSTRIAL COMBAT FACILITY", 22, FontStyle.Bold, cyan, TextAnchor.MiddleCenter, new Vector2(0f, 148f), new Vector2(960f, 36f));

            Button startBtn = CreateMenuButton("StartGame_Button", mainMenuPanel.transform, uiFont, "DEPLOY TO ARENA", new Vector2(0f, 44f), new Vector2(360f, 62f), amber, Color.black);
            Button mainSettingsBtn = CreateMenuButton("MainSettings_Button", mainMenuPanel.transform, uiFont, "SETTINGS", new Vector2(0f, -32f), new Vector2(360f, 56f), new Color(0.16f, 0.22f, 0.28f, 1f), white);
            Button mainQuitBtn = CreateMenuButton("MainQuit_Button", mainMenuPanel.transform, uiFont, "QUIT TO DESKTOP", new Vector2(0f, -104f), new Vector2(360f, 54f), new Color(0.18f, 0.21f, 0.26f, 1f), white);

            string controlsHelp =
                "KEYBOARD & MOUSE:   WASD Move  |  Shift Sprint  |  Space Jump  |  LMB Fire  |  RMB Aim  |  R Reload  |  Q / 1-2 Switch Rifle  |  Esc Pause\n" +
                "PS4 DUALSHOCK 4:   L-Stick Move  |  R-Stick Look  |  L3 Sprint  |  X Jump  |  R2 Fire  |  L2 Aim  |  Square Reload  |  Triangle Switch  |  Options Pause";
            CreateUIText("ControlsText", mainMenuPanel.transform, uiFont, controlsHelp, 17, FontStyle.Normal, muted, TextAnchor.MiddleCenter, new Vector2(0f, -240f), new Vector2(1560f, 84f));

            // ======================== PAUSE MENU PANEL ========================
            GameObject pauseMenuPanel = CreateFullStretchPanel("PauseMenu_Panel", canvasObj.transform, panelDark, raycast: true);
            CreateUIText("PauseTitle", pauseMenuPanel.transform, uiFont, "MISSION PAUSED", 50, FontStyle.Bold, white, TextAnchor.MiddleCenter, new Vector2(0f, 290f), new Vector2(680f, 64f));
            CreateCenterRectImage("PauseDivider", pauseMenuPanel.transform, new Vector2(0f, 248f), new Vector2(420f, 3f), amber);

            Button resumeBtn = CreateMenuButton("Resume_Button", pauseMenuPanel.transform, uiFont, "RESUME COMBAT", new Vector2(0f, 165f), new Vector2(360f, 58f), cyan, Color.black);
            Button pauseSettingsBtn = CreateMenuButton("PauseSettings_Button", pauseMenuPanel.transform, uiFont, "SETTINGS (GRAPHICS / AUDIO / CONTROLS)", new Vector2(0f, 92f), new Vector2(360f, 54f), new Color(0.18f, 0.25f, 0.32f, 1f), white);
            Button restartWaveBtn = CreateMenuButton("RestartWave_Button", pauseMenuPanel.transform, uiFont, "RESTART WAVE", new Vector2(0f, 24f), new Vector2(360f, 52f), new Color(0.16f, 0.22f, 0.28f, 1f), white);
            Button pauseRestartBtn = CreateMenuButton("PauseRestart_Button", pauseMenuPanel.transform, uiFont, "RESTART MISSION", new Vector2(0f, -44f), new Vector2(360f, 52f), new Color(0.16f, 0.20f, 0.26f, 1f), white);
            Button pauseMainMenuBtn = CreateMenuButton("PauseMainMenu_Button", pauseMenuPanel.transform, uiFont, "RETURN TO MAIN MENU", new Vector2(0f, -112f), new Vector2(360f, 50f), new Color(0.16f, 0.19f, 0.24f, 1f), white);
            Button pauseQuitBtn = CreateMenuButton("PauseQuit_Button", pauseMenuPanel.transform, uiFont, "QUIT GAME", new Vector2(0f, -180f), new Vector2(360f, 50f), new Color(0.42f, 0.14f, 0.12f, 1f), white);
            pauseMenuPanel.SetActive(false);

            // ======================== TABBED SETTINGS PANEL (GRAPHICS | AUDIO | CONTROLS) ========================
            SettingsMenuUI settingsMenuUI = BuildTabbedSettingsPanel(canvasObj.transform, uiFont, graphicsManager, inputHandler, panelDark, hudCard, cyan, amber, white, muted);

            // ======================== GAME OVER PANEL ========================
            GameObject gameOverPanel = CreateFullStretchPanel("GameOver_Panel", canvasObj.transform, new Color(0.09f, 0.02f, 0.02f, 0.92f), raycast: true);
            CreateUIText("GameOverTitle", gameOverPanel.transform, uiFont, "MISSION FAILED — ARMOR BREACHED", 50, FontStyle.Bold, red, TextAnchor.MiddleCenter, new Vector2(0f, 235f), new Vector2(1150f, 80f));
            Text gameOverStats = CreateUIText("GameOverStats", gameOverPanel.transform, uiFont, "WAVE REACHED: 01\nFINAL SCORE: 00000", 26, FontStyle.Bold, white, TextAnchor.MiddleCenter, new Vector2(0f, 95f), new Vector2(720f, 160f));

            Button goRestartBtn = CreateMenuButton("GameOverRestart_Button", gameOverPanel.transform, uiFont, "REDEPLOY", new Vector2(0f, -55f), new Vector2(340f, 60f), amber, Color.black);
            Button goMainMenuBtn = CreateMenuButton("GameOverMainMenu_Button", gameOverPanel.transform, uiFont, "MAIN MENU", new Vector2(0f, -130f), new Vector2(340f, 54f), new Color(0.18f, 0.21f, 0.26f, 1f), white);
            Button goQuitBtn = CreateMenuButton("GameOverQuit_Button", gameOverPanel.transform, uiFont, "QUIT", new Vector2(0f, -200f), new Vector2(340f, 54f), new Color(0.42f, 0.14f, 0.12f, 1f), white);
            gameOverPanel.SetActive(false);

            var menuController = canvasObj.AddComponent<MenuController>();
            SetPrivateField(menuController, "waveManager", waveManager);
            SetPrivateField(menuController, "settingsMenuUI", settingsMenuUI);
            SetPrivateField(menuController, "mainMenuPanel", mainMenuPanel);
            SetPrivateField(menuController, "pauseMenuPanel", pauseMenuPanel);
            SetPrivateField(menuController, "gameOverPanel", gameOverPanel);
            SetPrivateField(menuController, "startGameButton", startBtn);
            SetPrivateField(menuController, "mainSettingsButton", mainSettingsBtn);
            SetPrivateField(menuController, "mainQuitButton", mainQuitBtn);
            SetPrivateField(menuController, "resumeButton", resumeBtn);
            SetPrivateField(menuController, "pauseSettingsButton", pauseSettingsBtn);
            SetPrivateField(menuController, "restartWaveButton", restartWaveBtn);
            SetPrivateField(menuController, "pauseRestartButton", pauseRestartBtn);
            SetPrivateField(menuController, "pauseMainMenuButton", pauseMainMenuBtn);
            SetPrivateField(menuController, "pauseQuitButton", pauseQuitBtn);
            SetPrivateField(menuController, "gameOverStatsText", gameOverStats);
            SetPrivateField(menuController, "gameOverRestartButton", goRestartBtn);
            SetPrivateField(menuController, "gameOverMainMenuButton", goMainMenuBtn);
            SetPrivateField(menuController, "gameOverQuitButton", goQuitBtn);
        }

        private static SettingsMenuUI BuildTabbedSettingsPanel(
            Transform canvasParent,
            Font uiFont,
            GraphicsSettingsManager graphicsManager,
            PlayerInputHandler inputHandler,
            Color panelDark,
            Color cardBg,
            Color cyan,
            Color amber,
            Color white,
            Color muted)
        {
            GameObject settingsRoot = CreateFullStretchPanel("Settings_Panel", canvasParent, panelDark, raycast: true);
            CreateUIText("SettingsTitle", settingsRoot.transform, uiFont, "SYSTEM SETTINGS", 44, FontStyle.Bold, white, TextAnchor.MiddleCenter, new Vector2(0f, 410f), new Vector2(700f, 60f));
            CreateCenterRectImage("SettingsDivider", settingsRoot.transform, new Vector2(0f, 372f), new Vector2(780f, 3f), amber);

            // Top Tab Bar
            Button gfxTabBtn = CreateMenuButton("Tab_Graphics", settingsRoot.transform, uiFont, "GRAPHICS", new Vector2(-240f, 326f), new Vector2(220f, 48f), amber, Color.black);
            Button audioTabBtn = CreateMenuButton("Tab_Audio", settingsRoot.transform, uiFont, "AUDIO", new Vector2(0f, 326f), new Vector2(220f, 48f), new Color(0.16f, 0.19f, 0.24f, 1f), white);
            Button ctrlTabBtn = CreateMenuButton("Tab_Controls", settingsRoot.transform, uiFont, "CONTROLS", new Vector2(240f, 326f), new Vector2(220f, 48f), new Color(0.16f, 0.19f, 0.24f, 1f), white);

            // --- TAB 1: GRAPHICS (2 Clean Columns inside center container) ---
            var gfxPanel = new GameObject("GraphicsTab_Panel");
            gfxPanel.transform.SetParent(settingsRoot.transform, false);
            var gfxRect = gfxPanel.AddComponent<RectTransform>();
            gfxRect.anchorMin = gfxRect.anchorMax = new Vector2(0.5f, 0.5f);
            gfxRect.sizeDelta = new Vector2(1100f, 520f);

            float colL = -260f;
            float colR = 260f;
            Button presetBtn = CreateCycleRow(gfxPanel.transform, uiFont, "QUALITY PRESET", "HIGH", new Vector2(colL, 210f), cardBg, amber, white, out Text presetVal);
            Button resBtn = CreateCycleRow(gfxPanel.transform, uiFont, "RESOLUTION", "1920 x 1080", new Vector2(colL, 140f), cardBg, cyan, white, out Text resVal);
            Button winBtn = CreateCycleRow(gfxPanel.transform, uiFont, "DISPLAY MODE", "BORDERLESS", new Vector2(colL, 70f), cardBg, cyan, white, out Text winVal);
            Button vsyncBtn = CreateCycleRow(gfxPanel.transform, uiFont, "V-SYNC", "ON", new Vector2(colL, 0f), cardBg, cyan, white, out Text vsyncVal);
            Button fpsBtn = CreateCycleRow(gfxPanel.transform, uiFont, "FRAME-RATE LIMIT", "UNLIMITED", new Vector2(colL, -70f), cardBg, cyan, white, out Text fpsVal);
            Button postBtn = CreateCycleRow(gfxPanel.transform, uiFont, "POST-PROCESSING", "ON", new Vector2(colL, -140f), cardBg, cyan, white, out Text postVal);

            Button aaBtn = CreateCycleRow(gfxPanel.transform, uiFont, "ANTI-ALIASING", "FXAA", new Vector2(colR, 210f), cardBg, cyan, white, out Text aaVal);
            Button shadowBtn = CreateCycleRow(gfxPanel.transform, uiFont, "SHADOW QUALITY", "HIGH", new Vector2(colR, 140f), cardBg, cyan, white, out Text shadowVal);
            Button texBtn = CreateCycleRow(gfxPanel.transform, uiFont, "TEXTURE QUALITY", "HIGH", new Vector2(colR, 70f), cardBg, cyan, white, out Text texVal);

            Slider renderScaleSlider = CreateLabeledSlider(gfxPanel.transform, uiFont, "RENDER SCALE", "100%", new Vector2(colR, -12f), amber, white, out Text renderScaleVal);
            Slider brightnessSlider = CreateLabeledSlider(gfxPanel.transform, uiFont, "BRIGHTNESS (EXPOSURE)", "+0.15 EV", new Vector2(colR, -102f), amber, white, out Text brightnessVal);

            // --- TAB 2: AUDIO (5 AudioMixer Groups) ---
            var audioPanel = new GameObject("AudioTab_Panel");
            audioPanel.transform.SetParent(settingsRoot.transform, false);
            var audioRect = audioPanel.AddComponent<RectTransform>();
            audioRect.anchorMin = audioRect.anchorMax = new Vector2(0.5f, 0.5f);
            audioRect.sizeDelta = new Vector2(900f, 520f);

            Slider masterVol = CreateLabeledSlider(audioPanel.transform, uiFont, "MASTER VOLUME", "85%", new Vector2(0f, 180f), amber, white, out Text masterVal);
            Slider weaponsVol = CreateLabeledSlider(audioPanel.transform, uiFont, "WEAPONS VOLUME", "88%", new Vector2(0f, 100f), cyan, white, out Text weaponsVal);
            Slider envVol = CreateLabeledSlider(audioPanel.transform, uiFont, "ENVIRONMENT & AMBIENCE", "85%", new Vector2(0f, 20f), cyan, white, out Text envVal);
            Slider musicVol = CreateLabeledSlider(audioPanel.transform, uiFont, "MUSIC VOLUME", "35%", new Vector2(0f, -60f), cyan, white, out Text musicVal);
            Slider uiVol = CreateLabeledSlider(audioPanel.transform, uiFont, "UI VOLUME", "80%", new Vector2(0f, -140f), cyan, white, out Text uiVal);
            audioPanel.SetActive(false);

            // --- TAB 3: CONTROLS (Sensitivity + Dead-Zone + Bindings Reference) ---
            var ctrlPanel = new GameObject("ControlsTab_Panel");
            ctrlPanel.transform.SetParent(settingsRoot.transform, false);
            var ctrlRect = ctrlPanel.AddComponent<RectTransform>();
            ctrlRect.anchorMin = ctrlRect.anchorMax = new Vector2(0.5f, 0.5f);
            ctrlRect.sizeDelta = new Vector2(1000f, 520f);

            Slider mouseSens = CreateLabeledSlider(ctrlPanel.transform, uiFont, "MOUSE SENSITIVITY", "0.22", new Vector2(0f, 175f), cyan, white, out Text mouseVal);
            Slider padSens = CreateLabeledSlider(ctrlPanel.transform, uiFont, "PS4 DUALSHOCK 4 SENSITIVITY", "160", new Vector2(0f, 95f), cyan, white, out Text padVal);
            Slider deadzone = CreateLabeledSlider(ctrlPanel.transform, uiFont, "CONTROLLER STICK DEAD-ZONE", "0.15", new Vector2(0f, 15f), amber, white, out Text deadzoneVal);

            string bindSummary =
                "KEYBOARD + MOUSE:   WASD Move | Shift Sprint | Space Jump | LMB Fire | RMB Aim | R Reload | Q / 1-2 Switch Weapon | Esc Pause\n" +
                "PS4 DUALSHOCK 4:   L-Stick Move | R-Stick Look | L3 Sprint | X Jump | R2 Fire | L2 Aim | Square Reload | Triangle Switch | Options Pause";
            CreateUIText("ControlBindingsGuide", ctrlPanel.transform, uiFont, bindSummary, 16, FontStyle.Normal, muted, TextAnchor.MiddleCenter, new Vector2(0f, -115f), new Vector2(1050f, 90f));
            ctrlPanel.SetActive(false);

            // Bottom Footer Buttons
            Button resetBtn = CreateMenuButton("Settings_ResetDefaults", settingsRoot.transform, uiFont, "RESET DEFAULTS", new Vector2(-190f, -340f), new Vector2(260f, 52f), new Color(0.22f, 0.24f, 0.28f, 1f), white);
            Button backBtn = CreateMenuButton("Settings_Back", settingsRoot.transform, uiFont, "SAVE & BACK", new Vector2(190f, -340f), new Vector2(260f, 52f), amber, Color.black);

            settingsRoot.SetActive(false);

            var ui = settingsRoot.AddComponent<SettingsMenuUI>();
            SetPrivateField(ui, "graphicsManager", graphicsManager);
            SetPrivateField(ui, "inputHandler", inputHandler);
            SetPrivateField(ui, "settingsRoot", settingsRoot);
            SetPrivateField(ui, "graphicsTabButton", gfxTabBtn);
            SetPrivateField(ui, "audioTabButton", audioTabBtn);
            SetPrivateField(ui, "controlsTabButton", ctrlTabBtn);
            SetPrivateField(ui, "graphicsTabPanel", gfxPanel);
            SetPrivateField(ui, "audioTabPanel", audioPanel);
            SetPrivateField(ui, "controlsTabPanel", ctrlPanel);
            SetPrivateField(ui, "resetDefaultsButton", resetBtn);
            SetPrivateField(ui, "backButton", backBtn);

            SetPrivateField(ui, "presetButton", presetBtn);
            SetPrivateField(ui, "presetValueText", presetVal);
            SetPrivateField(ui, "resolutionButton", resBtn);
            SetPrivateField(ui, "resolutionValueText", resVal);
            SetPrivateField(ui, "windowModeButton", winBtn);
            SetPrivateField(ui, "windowModeValueText", winVal);
            SetPrivateField(ui, "vsyncButton", vsyncBtn);
            SetPrivateField(ui, "vsyncValueText", vsyncVal);
            SetPrivateField(ui, "antiAliasingButton", aaBtn);
            SetPrivateField(ui, "antiAliasingValueText", aaVal);
            SetPrivateField(ui, "shadowQualityButton", shadowBtn);
            SetPrivateField(ui, "shadowQualityValueText", shadowVal);
            SetPrivateField(ui, "textureQualityButton", texBtn);
            SetPrivateField(ui, "textureQualityValueText", texVal);
            SetPrivateField(ui, "postProcessingButton", postBtn);
            SetPrivateField(ui, "postProcessingValueText", postVal);
            SetPrivateField(ui, "fpsLimitButton", fpsBtn);
            SetPrivateField(ui, "fpsLimitValueText", fpsVal);
            SetPrivateField(ui, "renderScaleSlider", renderScaleSlider);
            SetPrivateField(ui, "renderScaleValueText", renderScaleVal);
            SetPrivateField(ui, "brightnessSlider", brightnessSlider);
            SetPrivateField(ui, "brightnessValueText", brightnessVal);

            SetPrivateField(ui, "masterVolumeSlider", masterVol);
            SetPrivateField(ui, "masterVolumeText", masterVal);
            SetPrivateField(ui, "weaponsVolumeSlider", weaponsVol);
            SetPrivateField(ui, "weaponsVolumeText", weaponsVal);
            SetPrivateField(ui, "environmentVolumeSlider", envVol);
            SetPrivateField(ui, "environmentVolumeText", envVal);
            SetPrivateField(ui, "musicVolumeSlider", musicVol);
            SetPrivateField(ui, "musicVolumeText", musicVal);
            SetPrivateField(ui, "uiVolumeSlider", uiVol);
            SetPrivateField(ui, "uiVolumeText", uiVal);

            SetPrivateField(ui, "mouseSensitivitySlider", mouseSens);
            SetPrivateField(ui, "mouseSensitivityText", mouseVal);
            SetPrivateField(ui, "controllerSensitivitySlider", padSens);
            SetPrivateField(ui, "controllerSensitivityText", padVal);
            SetPrivateField(ui, "deadzoneSlider", deadzone);
            SetPrivateField(ui, "deadzoneText", deadzoneVal);

            return ui;
        }

        private static Button CreateCycleRow(Transform parent, Font font, string label, string defaultValue, Vector2 pos, Color rowBg, Color accentColor, Color textColor, out Text valueText)
        {
            var row = CreateCenterRectImage($"Row_{label}", parent, pos, new Vector2(460f, 52f), rowBg);
            CreateUIText("Label", row.transform, font, label, 15, FontStyle.Bold, textColor, TextAnchor.MiddleLeft, new Vector2(-105f, 0f), new Vector2(220f, 40f));

            var btnObj = new GameObject($"Btn_{label}");
            btnObj.transform.SetParent(row.transform, false);
            var rect = btnObj.AddComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(115f, 0f);
            rect.sizeDelta = new Vector2(205f, 38f);
            var img = btnObj.AddComponent<Image>();
            img.color = new Color(0.14f, 0.17f, 0.22f, 1f);
            var btn = btnObj.AddComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
            colors.selectedColor = new Color(0.88f, 0.96f, 1f, 1f);
            btn.colors = colors;

            valueText = CreateUIText("Value", btnObj.transform, font, defaultValue, 16, FontStyle.Bold, accentColor, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(195f, 36f));
            return btn;
        }

        private static Slider CreateLabeledSlider(Transform parent, Font font, string label, string defaultVal, Vector2 centerPos, Color fillColor, Color labelColor, out Text valText)
        {
            CreateUIText($"{label}_Label", parent, font, label, 15, FontStyle.Bold, labelColor, TextAnchor.MiddleLeft, centerPos + new Vector2(-180f, 16f), new Vector2(280f, 24f));
            valText = CreateUIText($"{label}_Val", parent, font, defaultVal, 15, FontStyle.Bold, fillColor, TextAnchor.MiddleRight, centerPos + new Vector2(180f, 16f), new Vector2(100f, 24f));
            return CreateUISlider($"{label}_Slider", parent, centerPos + new Vector2(0f, -10f), new Vector2(360f, 20f), fillColor, out _, interactable: true);
        }

        private static GameObject CreateFullStretchPanel(string name, Transform parent, Color bgColor, bool raycast)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.color = bgColor; img.raycastTarget = raycast;
            return go;
        }

        private static GameObject CreateAnchoredBox(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size, Color bgColor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin; rect.anchorMax = anchorMax; rect.pivot = anchorMin;
            rect.anchoredPosition = anchoredPos; rect.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.color = bgColor; img.raycastTarget = false;
            return go;
        }

        private static Image CreateCenterRectImage(string name, Transform parent, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = pos; rect.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.color = color; img.raycastTarget = false;
            return img;
        }

        private static Text CreateUIText(string name, Transform parent, Font font, string content, int fontSize, FontStyle style, Color color, TextAnchor alignment, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPos; rect.sizeDelta = size;
            var txt = go.AddComponent<Text>();
            txt.font = font; txt.text = content; txt.fontSize = fontSize;
            txt.fontStyle = style; txt.color = color; txt.alignment = alignment;
            txt.raycastTarget = false;
            return txt;
        }

        private static Button CreateMenuButton(string name, Transform parent, Font font, string label, Vector2 anchoredPos, Vector2 size, Color bgColor, Color textColor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPos; rect.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.color = bgColor;
            var btn = go.AddComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            colors.selectedColor = new Color(0.88f, 0.96f, 1f, 1f);
            colors.pressedColor = new Color(0.76f, 0.76f, 0.76f, 1f);
            btn.colors = colors;
            CreateUIText("Label", go.transform, font, label, 22, FontStyle.Bold, textColor, TextAnchor.MiddleCenter, Vector2.zero, size);
            return btn;
        }

        private static Slider CreateUISlider(string name, Transform parent, Vector2 anchoredPos, Vector2 size, Color fillColor, out Image fillImg, bool interactable)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPos; rect.sizeDelta = size;

            var bg = CreateFullStretchPanel("Background", go.transform, new Color(0.14f, 0.17f, 0.22f, 0.95f), raycast: interactable);

            var fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(go.transform, false);
            var fillAreaRect = fillArea.AddComponent<RectTransform>();
            fillAreaRect.anchorMin = Vector2.zero; fillAreaRect.anchorMax = Vector2.one;
            fillAreaRect.offsetMin = new Vector2(2f, 2f); fillAreaRect.offsetMax = new Vector2(-2f, -2f);

            var fillObj = new GameObject("Fill");
            fillObj.transform.SetParent(fillArea.transform, false);
            var fillRect = fillObj.AddComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero; fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero; fillRect.offsetMax = Vector2.zero;
            fillImg = fillObj.AddComponent<Image>();
            fillImg.color = fillColor; fillImg.raycastTarget = false;

            var slider = go.AddComponent<Slider>();
            slider.fillRect = fillRect;
            slider.targetGraphic = bg.GetComponent<Image>();
            slider.direction = Slider.Direction.LeftToRight;
            slider.interactable = interactable;

            if (interactable)
            {
                var handleArea = new GameObject("Handle Slide Area");
                handleArea.transform.SetParent(go.transform, false);
                var handleAreaRect = handleArea.AddComponent<RectTransform>();
                handleAreaRect.anchorMin = Vector2.zero; handleAreaRect.anchorMax = Vector2.one;
                handleAreaRect.offsetMin = new Vector2(8f, 0f); handleAreaRect.offsetMax = new Vector2(-8f, 0f);

                var handleObj = new GameObject("Handle");
                handleObj.transform.SetParent(handleArea.transform, false);
                var handleRect = handleObj.AddComponent<RectTransform>();
                handleRect.sizeDelta = new Vector2(16f, size.y + 8f);
                var handleImg = handleObj.AddComponent<Image>();
                handleImg.color = Color.white;
                slider.handleRect = handleRect;
                slider.targetGraphic = handleImg;
            }
            return slider;
        }

        private static void SetPrivateField(UnityEngine.Object target, string fieldName, object value)
        {
            if (target == null) return;
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop == null)
            {
                Debug.LogWarning($"[RIFT Builder] Could not find serialized property '{fieldName}' on {target.GetType().Name}");
                return;
            }

            switch (value)
            {
                case UnityEngine.Object objVal:
                    prop.objectReferenceValue = objVal;
                    break;
                case float fVal:
                    prop.floatValue = fVal;
                    break;
                case int iVal:
                    prop.intValue = iVal;
                    break;
                case bool bVal:
                    prop.boolValue = bVal;
                    break;
                case string sVal:
                    prop.stringValue = sVal;
                    break;
                case Transform[] transforms:
                    prop.arraySize = transforms.Length;
                    for (int i = 0; i < transforms.Length; i++)
                        prop.GetArrayElementAtIndex(i).objectReferenceValue = transforms[i];
                    break;
                case List<WeaponSlot> slots:
                    prop.arraySize = slots.Count;
                    for (int i = 0; i < slots.Count; i++)
                    {
                        SerializedProperty elem = prop.GetArrayElementAtIndex(i);
                        elem.FindPropertyRelative("data").objectReferenceValue = slots[i].data;
                        elem.FindPropertyRelative("visual").objectReferenceValue = slots[i].visual;
                    }
                    break;
                default:
                    Debug.LogWarning($"[RIFT Builder] Unsupported property value type for '{fieldName}': {value?.GetType().Name}");
                    return;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }
    }
}
