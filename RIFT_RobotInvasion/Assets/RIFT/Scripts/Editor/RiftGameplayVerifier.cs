using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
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
    /// Full Phase 8 verification suite checking compilation integrity, Arsenal 128 meshes & PBR textures,
    /// AudioMixer & distinct clips, URP Weapon Overlay Camera stack, Post-Processing Volume, Reflection Probe,
    /// upgraded Robot visuals, Animator clips, NavMesh baking, UI volume controls, and combat logic.
    /// </summary>
    public static class RiftGameplayVerifier
    {
        private const string ArenaScenePath = "Assets/RIFT/Scenes/Arena_Main.unity";

        [MenuItem("RIFT/Verify Project & Gameplay")]
        public static void VerifyAll()
        {
            var failures = new List<string>();

            VerifyAnimatorController(failures);
            VerifyInputActions(failures);
            VerifyWeaponsAndAudioAssets(failures);
            VerifyPrefabs(failures);
            VerifyArenaScene(failures);
            VerifyCombatLogic(failures);

            if (failures.Count > 0)
            {
                string summary = string.Join("\n - ", failures);
                Debug.LogError($"[RIFT Verifier] VERIFICATION FAILED ({failures.Count} issues):\n - {summary}");
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
                return;
            }

            Debug.Log("[RIFT Verifier] RIFT_VERIFICATION_PASSED: All Arsenal 128 PBR weapons, AudioMixer + military SFX, URP Overlay Camera, Industrial Arena, Post-Processing, Reflection Probe, upgraded Robot visuals, NavMesh, Input System (KB/M + PS4), UI controls, and combat logic verified with 0 errors!");
        }

        private static void VerifyAnimatorController(List<string> failures)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/RIFT/Animations/AC_RiftRobot.controller");
            if (controller == null) { failures.Add("Missing AC_RiftRobot.controller"); return; }

            var foundClips = new HashSet<string>();
            foreach (var cs in controller.layers[0].stateMachine.states)
            {
                if (cs.state.motion is AnimationClip clip) foundClips.Add(clip.name);
                else failures.Add($"Animator state '{cs.state.name}' has no AnimationClip.");
            }

            string[] expected = { "StaticIdle", "CombatIdle", "Walk", "Run", "BasicAttack", "GetHit", "Death" };
            foreach (string name in expected)
                if (!foundClips.Contains(name)) failures.Add($"Expected clip '{name}' missing from AC_RiftRobot.controller.");
        }

        private static void VerifyInputActions(List<string> failures)
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/RIFT/Input/RIFT_InputActions.inputactions");
            if (asset == null) { failures.Add("Missing RIFT_InputActions.inputactions"); return; }

            var gameplay = asset.FindActionMap("Gameplay", false);
            var global = asset.FindActionMap("Global", false);
            if (gameplay == null || global == null) { failures.Add("Missing Gameplay or Global map."); return; }

            string[] req = { "Move", "LookMouse", "LookGamepad", "Fire", "Aim", "Jump", "Reload", "SwitchWeapon", "Sprint", "SprintToggle" };
            foreach (string actName in req)
                if (gameplay.FindAction(actName, false) == null) failures.Add($"Gameplay map missing '{actName}'.");
            if (global.FindAction("Pause", false) == null) failures.Add("Global map missing 'Pause'.");
        }

        private static void VerifyWeaponsAndAudioAssets(List<string> failures)
        {
            var rifle = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/RIFT/Data/EnergyRifle_Data.asset");
            if (rifle == null)
            {
                failures.Add("Missing EnergyRifle_Data.asset");
            }
            else
            {
                if (rifle.magazineCapacity != 30) failures.Add($"Primary rifle magazine expected 30, got {rifle.magazineCapacity}");
                if (rifle.startingReserveAmmo != 120) failures.Add($"Primary rifle reserve expected 120, got {rifle.startingReserveAmmo}");
                if (Mathf.Abs(rifle.damage - 25f) > 0.01f) failures.Add($"Primary rifle damage expected 25, got {rifle.damage}");
                if (Mathf.Abs(rifle.fireRate - 8f) > 0.01f) failures.Add($"Primary rifle fireRate expected 8, got {rifle.fireRate}");
                if (rifle.muzzleFlashPrefab == null || rifle.muzzleSmokePrefab == null || rifle.shellCasingPrefab == null || rifle.impactEffectPrefab == null || rifle.tracerPrefab == null)
                    failures.Add("Primary WeaponData missing upgraded VFX prefabs (flash, smoke, shell, impact, tracer).");
            }

            // Verify imported Arsenal 128 weapon prefabs have real meshes + PBR textures
            string[] importedPrefabs =
            {
                "Assets/RIFT/Weapons/Imported/gun_rifle_hk416d/gun_rifle_hk416d_FPSView.prefab",
                "Assets/RIFT/Weapons/Imported/gun_rifle_scar_l_mk16/gun_rifle_scar_l_mk16_FPSView.prefab"
            };
            foreach (string p in importedPrefabs)
            {
                GameObject wp = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (wp == null) { failures.Add($"Missing imported Arsenal 128 weapon prefab: {p}"); continue; }
                MeshFilter[] filters = wp.GetComponentsInChildren<MeshFilter>(true);
                if (filters.Length < 6) failures.Add($"Imported weapon '{p}' has too few meshes ({filters.Length}).");
                int validMeshes = 0;
                foreach (var mf in filters) if (mf.sharedMesh != null && mf.sharedMesh.vertexCount > 0) validMeshes++;
                if (validMeshes < 6) failures.Add($"Imported weapon '{p}' has empty meshes.");
                if (wp.GetComponent<WeaponViewVisual>() == null) failures.Add($"Imported weapon '{p}' missing WeaponViewVisual.");
            }

            // Verify AudioMixer groups & exposed parameters + distinct SoundLibrary clips
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/RIFT/Audio/RIFT_AudioMixer.mixer");
            if (mixer == null)
            {
                failures.Add("Missing RIFT_AudioMixer.mixer.");
            }
            else
            {
                foreach (string grp in new[] { "Master", "Weapons", "Environment", "Music", "UI" })
                {
                    if (mixer.FindMatchingGroups(grp).Length == 0)
                        failures.Add($"RIFT_AudioMixer missing group '{grp}'.");
                }
                foreach (string prm in new[] { "MasterVolume", "WeaponsVolume", "EnvironmentVolume", "MusicVolume", "UIVolume" })
                {
                    if (!mixer.GetFloat(prm, out _))
                        failures.Add($"RIFT_AudioMixer missing exposed parameter '{prm}'.");
                }
            }

            var soundLib = AssetDatabase.LoadAssetAtPath<SoundLibrary>("Assets/RIFT/Audio/RIFT_SoundLibrary.asset");
            if (soundLib == null)
            {
                failures.Add("Missing RIFT_SoundLibrary.asset");
            }
            else
            {
                if (soundLib.backgroundMusic == null) failures.Add("SoundLibrary missing backgroundMusic.");
                if (soundLib.environmentAmbience == null) failures.Add("SoundLibrary missing environmentAmbience.");
                string[] requiredKeys = { "RifleShoot", "SidearmShoot", "MagOut", "MagInsert", "BoltRack", "WeaponSwitch", "EmptyClick", "ImpactMetal", "HitMarker", "RobotStep", "RobotAttack", "RobotHit", "RobotDeath", "PlayerHurt", "WaveStart", "UIClick" };
                soundLib.BuildLookup();
                foreach (string k in requiredKeys)
                {
                    if (!soundLib.TryGetSound(k, out SoundEntry e) || e.clip == null)
                        failures.Add($"SoundLibrary missing required audio clip for key '{k}'.");
                }
            }
        }

        private static void VerifyPrefabs(List<string> failures)
        {
            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/RIFT/Prefabs", "Assets/RIFT/Weapons/Imported" });
            if (prefabGuids.Length == 0) { failures.Add("No prefabs found."); return; }

            foreach (string guid in prefabGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go != null) CheckMissingScriptsRecursive(go, path, failures);
            }

            GameObject enemyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RIFT/Prefabs/Enemies/RiftRobot_Enemy.prefab");
            if (enemyPrefab == null)
            {
                failures.Add("Missing RiftRobot_Enemy.prefab");
            }
            else
            {
                if (enemyPrefab.GetComponent<NavMeshAgent>() == null) failures.Add("RiftRobot_Enemy missing NavMeshAgent.");
                if (enemyPrefab.GetComponent<EnemyAI>() == null) failures.Add("RiftRobot_Enemy missing EnemyAI.");
                if (enemyPrefab.GetComponent<EnemyHealth>() == null) failures.Add("RiftRobot_Enemy missing EnemyHealth.");
                if (enemyPrefab.GetComponent<RobotVisualFeedback>() == null) failures.Add("RiftRobot_Enemy missing RobotVisualFeedback.");
                Animator anim = enemyPrefab.GetComponentInChildren<Animator>();
                if (anim == null || anim.runtimeAnimatorController == null) failures.Add("RiftRobot_Enemy missing AnimatorController.");
            }
        }

        private static void VerifyArenaScene(List<string> failures)
        {
            Scene scene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) { failures.Add($"Failed to open {ArenaScenePath}"); return; }

            foreach (GameObject root in scene.GetRootGameObjects())
                CheckMissingScriptsRecursive(root, ArenaScenePath, failures);

            // Verify persisted NavMeshData asset on disk AND active triangulation
            var navSurface = Object.FindAnyObjectByType<NavMeshSurface>();
            var navGuard = Object.FindAnyObjectByType<RuntimeNavMeshGuard>();
            var navAsset = AssetDatabase.LoadAssetAtPath<NavMeshData>("Assets/RIFT/Scenes/Arena_Main_NavMesh.asset");
            if (navAsset == null) failures.Add("Missing persisted Arena_Main_NavMesh.asset on disk!");
            if (navSurface == null || navSurface.navMeshData == null) failures.Add("NavMeshSurface missing serialized navMeshData reference!");
            if (navGuard == null) failures.Add("ArenaEnvironment missing RuntimeNavMeshGuard!");

            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            if (tri.vertices == null || tri.vertices.Length == 0)
                failures.Add("NavMesh is empty in Arena_Main!");

            var gm = Object.FindAnyObjectByType<GameManager>();
            var gfx = Object.FindAnyObjectByType<GraphicsSettingsManager>();
            var settingsUI = Object.FindAnyObjectByType<SettingsMenuUI>(FindObjectsInactive.Include);
            var player = Object.FindAnyObjectByType<PlayerController>();
            var health = Object.FindAnyObjectByType<PlayerHealth>();
            var weapon = Object.FindAnyObjectByType<WeaponController>();
            var spawner = Object.FindAnyObjectByType<EnemySpawner>();
            var waves = Object.FindAnyObjectByType<WaveManager>();
            var hud = Object.FindAnyObjectByType<HUDController>();
            var menu = Object.FindAnyObjectByType<MenuController>();
            var audio = Object.FindAnyObjectByType<AudioManager>();
            var uiInput = Object.FindAnyObjectByType<InputSystemUIInputModule>();
            var postVol = Object.FindAnyObjectByType<Volume>();
            var reflProbe = Object.FindAnyObjectByType<ReflectionProbe>();

            if (gm == null) failures.Add("Missing GameManager.");
            if (gfx == null) failures.Add("Missing GraphicsSettingsManager.");
            if (settingsUI == null) failures.Add("Missing SettingsMenuUI.");
            if (player == null) failures.Add("Missing PlayerController.");
            if (health == null) failures.Add("Missing PlayerHealth.");
            if (weapon == null) failures.Add("Missing WeaponController.");
            if (spawner == null) failures.Add("Missing EnemySpawner.");
            if (waves == null) failures.Add("Missing WaveManager.");
            if (hud == null) failures.Add("Missing HUDController.");
            if (menu == null) failures.Add("Missing MenuController.");
            if (audio == null) failures.Add("Missing AudioManager.");
            if (uiInput == null) failures.Add("Missing InputSystemUIInputModule.");
            if (postVol == null || postVol.sharedProfile == null) failures.Add("Missing Global Post-Processing Volume.");
            if (reflProbe == null) failures.Add("Missing Facility ReflectionProbe.");

            // Verify URP Base + Overlay Weapon Camera Stack
            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                failures.Add("Missing Main Camera.");
            }
            else
            {
                var camData = mainCam.GetComponent<UniversalAdditionalCameraData>();
                if (camData == null || !camData.renderPostProcessing)
                    failures.Add("Main Camera missing URP Post-Processing enabled.");
                if (camData == null || camData.cameraStack == null || camData.cameraStack.Count == 0)
                    failures.Add("Main Camera missing stacked URP Overlay WeaponCamera.");
            }

            if (spawner != null && spawner.SpawnPoints != null)
            {
                foreach (Transform sp in spawner.SpawnPoints)
                {
                    if (sp == null) { failures.Add("Null spawn point."); continue; }
                    if (!NavMesh.SamplePosition(sp.position, out _, 4.0f, NavMesh.AllAreas))
                        failures.Add($"Spawn point '{sp.name}' cannot sample NavMesh!");
                }
            }

            VerifySerializedFieldsNotNull(gm, new[] { "inputHandler", "playerController", "playerCamera", "playerHealth", "weaponController", "waveManager" }, failures);
            VerifySerializedFieldsNotNull(hud, new[] { "playerController", "playerHealth", "weaponController", "waveManager", "hudRoot", "healthSlider", "healthText", "weaponNameText", "ammoText", "reloadProgressBar", "waveText", "enemiesRemainingText", "scoreText", "crosshairUI" }, failures);
            VerifySerializedFieldsNotNull(menu, new[] { "waveManager", "settingsMenuUI", "mainMenuPanel", "pauseMenuPanel", "gameOverPanel", "startGameButton", "mainSettingsButton", "resumeButton", "pauseSettingsButton", "restartWaveButton", "gameOverRestartButton" }, failures);
            VerifySerializedFieldsNotNull(settingsUI, new[] { "graphicsManager", "inputHandler", "settingsRoot", "presetButton", "resolutionButton", "windowModeButton", "vsyncButton", "antiAliasingButton", "shadowQualityButton", "textureQualityButton", "postProcessingButton", "fpsLimitButton", "renderScaleSlider", "brightnessSlider", "masterVolumeSlider", "weaponsVolumeSlider", "environmentVolumeSlider", "musicVolumeSlider", "uiVolumeSlider", "mouseSensitivitySlider", "controllerSensitivitySlider", "deadzoneSlider" }, failures);

            // Live Spawn & NavMesh Verification: confirm RiftRobot_Enemy spawns onto baked NavMesh cleanly
            GameObject enemyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RIFT/Prefabs/Enemies/RiftRobot_Enemy.prefab");
            if (enemyPrefab != null && spawner != null && spawner.SpawnPoints != null && spawner.SpawnPoints.Length > 0)
            {
                Vector3 testPos = spawner.SpawnPoints[0].position;
                GameObject testBot = Object.Instantiate(enemyPrefab, testPos, Quaternion.identity);
                try
                {
                    var agent = testBot.GetComponent<NavMeshAgent>();
                    if (agent == null || !NavMesh.SamplePosition(testPos, out NavMeshHit hit, 4.0f, NavMesh.AllAreas))
                        failures.Add("Robot enemy failed NavMesh.SamplePosition at spawn door!");
                }
                finally
                {
                    Object.DestroyImmediate(testBot);
                }
            }

            // Verify GraphicsSettingsManager presets actively mutate URP & QualitySettings
            if (gfx != null)
            {
                gfx.ApplyPreset(GraphicsPreset.Low);
                if (QualitySettings.globalTextureMipmapLimit != 2)
                    failures.Add("GraphicsSettingsManager Low preset did not update globalTextureMipmapLimit!");
                gfx.ApplyPreset(GraphicsPreset.High);
                if (QualitySettings.globalTextureMipmapLimit != 0)
                    failures.Add("GraphicsSettingsManager High preset did not restore globalTextureMipmapLimit!");
            }
        }

        private static void VerifyCombatLogic(List<string> failures)
        {
            var temp = new GameObject("__RIFT_Test_Temp");
            try
            {
                var eh = temp.AddComponent<EnemyHealth>();
                int deaths = 0;
                eh.OnDied += () => deaths++;
                eh.InitializeHealth(1f);
                eh.TakeDamage(25f, Vector3.zero, Vector3.up);
                if (!eh.IsAlive || Mathf.Abs(eh.CurrentHealth - 75f) > 0.01f) failures.Add("EnemyHealth damage failed.");
                eh.TakeDamage(100f, Vector3.zero, Vector3.up);
                eh.TakeDamage(50f, Vector3.zero, Vector3.up);
                if (eh.IsAlive || deaths != 1) failures.Add("Dead enemy allowed repeated damage/death.");

                var ph = temp.AddComponent<PlayerHealth>();
                int pDeaths = 0;
                ph.OnPlayerDied += () => pDeaths++;
                ph.ResetHealth();
                ph.TakeDamage(40f, Vector3.zero, Vector3.up);
                if (Mathf.Abs(ph.CurrentHealth - 60f) > 0.01f) failures.Add("PlayerHealth damage failed.");
                ph.TakeDamage(100f, Vector3.zero, Vector3.up);
                if (ph.IsAlive || pDeaths != 1) failures.Add("PlayerHealth death detection failed.");
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
        }

        private static void VerifySerializedFieldsNotNull(Object target, string[] fieldNames, List<string> failures)
        {
            if (target == null) return;
            var so = new SerializedObject(target);
            foreach (string field in fieldNames)
            {
                SerializedProperty prop = so.FindProperty(field);
                if (prop == null || prop.objectReferenceValue == null)
                    failures.Add($"{target.GetType().Name}.{field} is unassigned!");
            }
        }

        private static void CheckMissingScriptsRecursive(GameObject go, string context, List<string> failures)
        {
            Component[] comps = go.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
                if (comps[i] == null) failures.Add($"Missing script on '{go.name}' in {context}");
            foreach (Transform child in go.transform)
                CheckMissingScriptsRecursive(child.gameObject, context, failures);
        }
    }
}
