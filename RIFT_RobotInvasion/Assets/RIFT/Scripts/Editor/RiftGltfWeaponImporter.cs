using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using RIFT.Weapons;

namespace RIFT.Editor
{
    /// <summary>
    /// Zero-dependency Unity Editor glTF 2.0 importer tailored for RetroFleshed Arsenal 128 firearms.
    /// Converts .gltf + .bin into native Unity .asset meshes, unpacks glTF ORM (R=AO, G=Roughness, B=Metallic)
    /// into URP MetallicSmoothness + Occlusion + NormalMap PBR materials, preserves all articulated child parts
    /// and sockets, and attaches tactical gloved first-person arms aligned to Socket_Grip and Socket_Handguard.
    /// </summary>
    public static class RiftGltfWeaponImporter
    {
        public const int WeaponViewLayer = 8;

        public struct ImportedWeaponResult
        {
            public GameObject prefab;
            public Vector3 recommendedAimLocalPos;
            public int meshCount;
            public int totalVertices;
        }

        public static ImportedWeaponResult ImportArsenalWeapon(
            string arsenalRootAbsolute,
            string categoryFolder,
            string weaponId,
            string outputFolderAssetPath,
            Material sleeveMat,
            Material gloveMat,
            Material gloveAccentMat,
            Material cuffMetalMat)
        {
            string gltfAbsPath = Path.Combine(arsenalRootAbsolute, "models", "lod0", categoryFolder, $"{weaponId}_LOD0.gltf");
            string texSrcDir = Path.Combine(arsenalRootAbsolute, "textures", categoryFolder, weaponId);
            if (!File.Exists(gltfAbsPath))
                throw new FileNotFoundException($"[RIFT glTF] Weapon glTF not found: {gltfAbsPath}");

            // Preserve third-party license intact alongside imported assets
            string licenseSrc = Path.Combine(arsenalRootAbsolute, "LICENSE.txt");
            string licenseDstDir = "Assets/RIFT/Weapons/Arsenal128";
            Directory.CreateDirectory(licenseDstDir);
            if (File.Exists(licenseSrc))
                File.Copy(licenseSrc, Path.Combine(licenseDstDir, "LICENSE.txt"), true);

            string weaponAssetDir = $"{outputFolderAssetPath}/{weaponId}";
            string meshesDir = $"{weaponAssetDir}/Meshes";
            string matsDir = $"{weaponAssetDir}/Materials";
            string texDir = $"{weaponAssetDir}/Textures";
            Directory.CreateDirectory(meshesDir);
            Directory.CreateDirectory(matsDir);
            Directory.CreateDirectory(texDir);

            // Parse glTF JSON & read .bin buffer
            string jsonText = File.ReadAllText(gltfAbsPath);
            var rootJson = (Dictionary<string, object>)MiniJson.Deserialize(jsonText);

            var buffers = (List<object>)rootJson["buffers"];
            var firstBuf = (Dictionary<string, object>)buffers[0];
            string binUri = (string)firstBuf["uri"];
            string binAbsPath = Path.Combine(Path.GetDirectoryName(gltfAbsPath), binUri);
            byte[] binData = File.ReadAllBytes(binAbsPath);

            var bufferViews = (List<object>)rootJson["bufferViews"];
            var accessors = (List<object>)rootJson["accessors"];
            var meshesJson = (List<object>)rootJson["meshes"];
            var nodesJson = (List<object>)rootJson["nodes"];
            var materialsJson = rootJson.ContainsKey("materials") ? (List<object>)rootJson["materials"] : new List<object>();

            // Import & convert PBR textures from glTF ORM -> URP MetallicSmoothness + Occlusion + Normal + Albedo + Emissive
            var urpMaterials = BuildUrpMaterialsFromGltf(materialsJson, texSrcDir, texDir, matsDir, weaponId);

            // Convert every glTF mesh into native Unity Mesh .asset
            var unityMeshes = new Mesh[meshesJson.Count];
            var meshMaterialIndices = new int[meshesJson.Count][];
            int totalVerts = 0;

            for (int m = 0; m < meshesJson.Count; m++)
            {
                var meshDict = (Dictionary<string, object>)meshesJson[m];
                string meshName = meshDict.ContainsKey("name") ? SanitizeFileName((string)meshDict["name"]) : $"Mesh_{m}";
                var primitives = (List<object>)meshDict["primitives"];

                Mesh mesh = BuildUnityMeshFromPrimitives(primitives, accessors, bufferViews, binData, out int[] submeshMatIds);
                mesh.name = $"{weaponId}_{m}_{meshName}";
                totalVerts += mesh.vertexCount;

                string meshPath = $"{meshesDir}/{mesh.name}.asset";
                AssetDatabase.DeleteAsset(meshPath);
                AssetDatabase.CreateAsset(mesh, meshPath);
                unityMeshes[m] = mesh;
                meshMaterialIndices[m] = submeshMatIds;
            }

            // Build scene hierarchy from glTF nodes (converting glTF Z-back to Unity Z-forward)
            var nodeObjects = new GameObject[nodesJson.Count];
            for (int i = 0; i < nodesJson.Count; i++)
            {
                var nd = (Dictionary<string, object>)nodesJson[i];
                string nName = nd.ContainsKey("name") ? (string)nd["name"] : $"Node_{i}";
                var go = new GameObject(nName);
                nodeObjects[i] = go;

                if (nd.ContainsKey("translation"))
                {
                    var tr = (List<object>)nd["translation"];
                    go.transform.localPosition = new Vector3(
                        Convert.ToSingle(tr[0]),
                        Convert.ToSingle(tr[1]),
                        -Convert.ToSingle(tr[2])); // Flip Z so barrel points +Z forward in Unity
                }

                if (nd.ContainsKey("rotation"))
                {
                    var rot = (List<object>)nd["rotation"];
                    go.transform.localRotation = new Quaternion(
                        -Convert.ToSingle(rot[0]),
                        -Convert.ToSingle(rot[1]),
                        Convert.ToSingle(rot[2]),
                        Convert.ToSingle(rot[3]));
                }

                if (nd.ContainsKey("scale"))
                {
                    var sc = (List<object>)nd["scale"];
                    go.transform.localScale = new Vector3(
                        Convert.ToSingle(sc[0]),
                        Convert.ToSingle(sc[1]),
                        Convert.ToSingle(sc[2]));
                }

                if (nd.ContainsKey("mesh"))
                {
                    int meshIdx = Convert.ToInt32(nd["mesh"]);
                    var mf = go.AddComponent<MeshFilter>();
                    mf.sharedMesh = unityMeshes[meshIdx];

                    var mr = go.AddComponent<MeshRenderer>();
                    int[] matIds = meshMaterialIndices[meshIdx];
                    var assignedMats = new Material[matIds.Length];
                    for (int s = 0; s < matIds.Length; s++)
                    {
                        int matIdx = matIds[s];
                        assignedMats[s] = (matIdx >= 0 && matIdx < urpMaterials.Length) ? urpMaterials[matIdx] : urpMaterials[0];
                    }
                    mr.sharedMaterials = assignedMats;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // Clean FPS viewmodel rendering
                    mr.receiveShadows = true;
                }
            }

            // Wire parent-child node hierarchy
            var hasParent = new bool[nodesJson.Count];
            for (int i = 0; i < nodesJson.Count; i++)
            {
                var nd = (Dictionary<string, object>)nodesJson[i];
                if (!nd.ContainsKey("children")) continue;
                var children = (List<object>)nd["children"];
                foreach (object childObj in children)
                {
                    int cIdx = Convert.ToInt32(childObj);
                    nodeObjects[cIdx].transform.SetParent(nodeObjects[i].transform, false);
                    hasParent[cIdx] = true;
                }
            }

            // Create clean weapon viewmodel root
            var weaponRoot = new GameObject($"{weaponId}_FPSView");
            var modelRoot = new GameObject("WeaponModel");
            modelRoot.transform.SetParent(weaponRoot.transform, false);

            for (int i = 0; i < nodeObjects.Length; i++)
            {
                if (!hasParent[i])
                    nodeObjects[i].transform.SetParent(modelRoot.transform, false);
            }

            // Locate articulated parts & sockets
            Transform muzzle = FindDescendantContains(modelRoot.transform, "Socket_Muzzle");
            Transform eject = FindDescendantContains(modelRoot.transform, "Socket_Eject");
            Transform grip = FindDescendantContains(modelRoot.transform, "Socket_Grip");
            Transform handguard = FindDescendantContains(modelRoot.transform, "Socket_Handguard");
            Transform optic = FindDescendantContains(modelRoot.transform, "Socket_Optic");
            Transform magazine = FindDescendantContains(modelRoot.transform, "Magazine");
            Transform bolt = FindDescendantContains(modelRoot.transform, "_Bolt");
            Transform chargingHandle = FindDescendantContains(modelRoot.transform, "Charging_Handle");
            Transform trigger = FindDescendantContains(modelRoot.transform, "Trigger");

            // Ensure muzzle points cleanly along +Z forward of the weapon
            if (muzzle != null)
            {
                muzzle.localRotation = Quaternion.identity;
            }
            else
            {
                var mGo = new GameObject("Socket_Muzzle");
                mGo.transform.SetParent(modelRoot.transform, false);
                mGo.transform.localPosition = new Vector3(0f, 0.05f, 0.42f);
                muzzle = mGo.transform;
            }

            if (eject == null)
            {
                var eGo = new GameObject("Socket_Eject");
                eGo.transform.SetParent(modelRoot.transform, false);
                eGo.transform.localPosition = new Vector3(0.03f, 0.05f, 0.02f);
                eject = eGo.transform;
            }

            // Add crisp dynamic muzzle point light (rendered in world layer so it illuminates nearby walls/robots!)
            var muzzleLightObj = new GameObject("MuzzleLight");
            muzzleLightObj.transform.SetParent(muzzle, false);
            muzzleLightObj.transform.localPosition = new Vector3(0f, 0f, 0.06f);
            var muzzleLight = muzzleLightObj.AddComponent<Light>();
            muzzleLight.type = LightType.Point;
            muzzleLight.color = new Color(1f, 0.72f, 0.32f);
            muzzleLight.range = 7.5f;
            muzzleLight.intensity = 4.5f;
            muzzleLight.shadows = LightShadows.None;
            muzzleLight.enabled = false;

            // Build First-Person Tactical Armored Arms & Gloved Hands anchored accurately to Grip & Handguard sockets
            Vector3 gripPos = grip != null ? weaponRoot.transform.InverseTransformPoint(grip.position) : new Vector3(0f, -0.055f, -0.12f);
            Vector3 handguardPos = handguard != null ? weaponRoot.transform.InverseTransformPoint(handguard.position) : new Vector3(0f, 0.02f, 0.14f);

            Transform rightArm = BuildTacticalArm("RightArm_FP", weaponRoot.transform, gripPos, isLeft: false, sleeveMat, gloveMat, gloveAccentMat, cuffMetalMat);
            Transform leftArm = BuildTacticalArm("LeftArm_FP", weaponRoot.transform, handguardPos, isLeft: true, sleeveMat, gloveMat, gloveAccentMat, cuffMetalMat);

            // Attach WeaponViewVisual and wire every socket, articulated part, and arm!
            var viewVisual = weaponRoot.AddComponent<WeaponViewVisual>();
            var so = new SerializedObject(viewVisual);
            so.FindProperty("muzzlePoint").objectReferenceValue = muzzle;
            so.FindProperty("ejectPoint").objectReferenceValue = eject;
            so.FindProperty("muzzleLight").objectReferenceValue = muzzleLight;
            so.FindProperty("magazineTransform").objectReferenceValue = magazine;
            so.FindProperty("boltTransform").objectReferenceValue = bolt;
            so.FindProperty("chargingHandleTransform").objectReferenceValue = chargingHandle;
            so.FindProperty("triggerTransform").objectReferenceValue = trigger;
            so.FindProperty("leftArmRoot").objectReferenceValue = leftArm;
            so.FindProperty("rightArmRoot").objectReferenceValue = rightArm;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Assign WeaponView layer (8) to all viewmodel geometry (prevents wall clipping via URP Overlay Camera)
            SetLayerRecursive(weaponRoot, WeaponViewLayer);
            // Keep muzzle light on Default layer so it lights the world environment
            muzzleLightObj.layer = 0;

            // Calculate exact ADS position aligning Socket_Optic cleanly with camera center (0, 0, z)
            Vector3 opticLocal = optic != null
                ? weaponRoot.transform.InverseTransformPoint(optic.position)
                : new Vector3(0f, 0.095f, -0.04f);
            Vector3 recommendedAds = new Vector3(-opticLocal.x, -(opticLocal.y + 0.012f), 0.25f);

            string prefabPath = $"{weaponAssetDir}/{weaponId}_FPSView.prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(weaponRoot, prefabPath);
            UnityEngine.Object.DestroyImmediate(weaponRoot);

            Debug.Log($"[RIFT glTF] Imported '{weaponId}' -> {prefabPath} ({meshesJson.Count} articulated meshes, {totalVerts} verts, ADS={recommendedAds})");

            return new ImportedWeaponResult
            {
                prefab = prefab,
                recommendedAimLocalPos = recommendedAds,
                meshCount = meshesJson.Count,
                totalVertices = totalVerts
            };
        }

        private static Transform BuildTacticalArm(
            string name,
            Transform parent,
            Vector3 handAnchorLocal,
            bool isLeft,
            Material sleeveMat,
            Material gloveMat,
            Material gloveAccentMat,
            Material cuffMetalMat)
        {
            var armRoot = new GameObject(name);
            armRoot.transform.SetParent(parent, false);
            armRoot.transform.localPosition = handAnchorLocal;

            float side = isLeft ? -1f : 1f;

            // Anatomical palm & back of tactical coyote-suede glove wrapping grip/handguard
            Vector3 palmPos = isLeft ? new Vector3(-0.012f, -0.026f, 0.004f) : new Vector3(0.014f, -0.010f, -0.008f);
            Vector3 palmScale = isLeft ? new Vector3(0.068f, 0.036f, 0.082f) : new Vector3(0.052f, 0.072f, 0.074f);
            CreateArmPart("Glove_Palm", PrimitiveType.Sphere, armRoot.transform, palmPos, Quaternion.Euler(isLeft ? 8f : -12f, 0f, side * 10f), palmScale, gloveMat);

            // Sculpted hard carbon-fiber knuckle shell across metacarpals (inspired by modern tactical gloves)
            Vector3 knucklePos = isLeft ? new Vector3(-0.036f, -0.016f, 0.014f) : new Vector3(0.036f, 0.008f, 0.008f);
            CreateArmPart("Glove_CarbonKnuckleShell", PrimitiveType.Sphere, armRoot.transform, knucklePos, Quaternion.Euler(0f, side * 12f, 0f), new Vector3(0.026f, 0.036f, 0.062f), cuffMetalMat);

            // Individual bent gloved fingers wrapping naturally around handguard or pistol grip
            for (int f = 0; f < 4; f++)
            {
                if (isLeft)
                {
                    float zOff = -0.028f + f * 0.019f;
                    // Proximal phalanx under rail + curled distal tip gripping side rail
                    CreateArmPart($"Finger_{f}_Base", PrimitiveType.Capsule, armRoot.transform,
                        new Vector3(0.014f, -0.026f, zOff),
                        Quaternion.Euler(0f, 0f, 84f),
                        new Vector3(0.016f, 0.024f, 0.016f), gloveMat);
                    CreateArmPart($"Finger_{f}_Tip", PrimitiveType.Capsule, armRoot.transform,
                        new Vector3(0.032f, -0.008f, zOff),
                        Quaternion.Euler(0f, 0f, 18f),
                        new Vector3(0.015f, 0.020f, 0.015f), gloveAccentMat);
                }
                else
                {
                    float yOff = 0.014f - f * 0.018f;
                    // Index finger (f==0) extends forward along trigger guard; other 3 wrap pistol grip
                    if (f == 0)
                    {
                        CreateArmPart("Finger_Index_Trigger", PrimitiveType.Capsule, armRoot.transform,
                            new Vector3(0.018f, 0.026f, 0.042f),
                            Quaternion.Euler(86f, -12f, 0f),
                            new Vector3(0.015f, 0.032f, 0.015f), gloveAccentMat);
                    }
                    else
                    {
                        CreateArmPart($"Finger_{f}_Grip", PrimitiveType.Capsule, armRoot.transform,
                            new Vector3(-0.004f, yOff, 0.024f),
                            Quaternion.Euler(0f, 0f, 88f),
                            new Vector3(0.016f, 0.026f, 0.016f), gloveMat);
                    }
                }
            }

            // Articulated thumb bracing receiver/handguard
            Vector3 thumbPos = isLeft ? new Vector3(-0.028f, 0.016f, 0.022f) : new Vector3(-0.018f, 0.024f, -0.006f);
            CreateArmPart("Glove_Thumb", PrimitiveType.Capsule, armRoot.transform, thumbPos, Quaternion.Euler(68f, side * -22f, 0f), new Vector3(0.018f, 0.032f, 0.018f), gloveAccentMat);

            // Natural forearm trajectory extending smoothly back to shoulder (never floating/disconnected)
            Vector3 forearmDir = isLeft
                ? new Vector3(-0.36f, -0.34f, -0.87f).normalized
                : new Vector3(0.28f, -0.28f, -0.92f).normalized;
            Quaternion forearmRot = Quaternion.LookRotation(forearmDir, Vector3.up);

            // Glove velcro wrist strap
            Vector3 wristPos = forearmDir * 0.056f + new Vector3(side * 0.008f, -0.012f, -0.006f);
            CreateArmPart("Glove_WristStrap", PrimitiveType.Cylinder, armRoot.transform, wristPos, forearmRot * Quaternion.Euler(90f, 0f, 0f), new Vector3(0.068f, 0.026f, 0.062f), gloveAccentMat);

            // Folded MultiCam military jacket cuff collar
            Vector3 cuffPos = forearmDir * 0.095f + new Vector3(side * 0.010f, -0.015f, -0.008f);
            CreateArmPart("Uniform_SleeveCuff", PrimitiveType.Cylinder, armRoot.transform, cuffPos, forearmRot * Quaternion.Euler(90f, 0f, 0f), new Vector3(0.088f, 0.032f, 0.082f), sleeveMat);

            // MultiCam combat uniform forearm sleeve
            Vector3 forearmPos = forearmDir * 0.28f + new Vector3(side * 0.014f, -0.022f, -0.010f);
            CreateArmPart("Uniform_ForearmSleeve", PrimitiveType.Capsule, armRoot.transform, forearmPos, forearmRot * Quaternion.Euler(90f, 0f, 0f), new Vector3(0.102f, 0.24f, 0.094f), sleeveMat);

            return armRoot.transform;
        }

        private static void CreateArmPart(string name, PrimitiveType primitive, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(primitive);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            if (go.TryGetComponent(out Collider col))
                UnityEngine.Object.DestroyImmediate(col);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }

        private static Material[] BuildUrpMaterialsFromGltf(List<object> materialsJson, string texSrcDir, string texDstDir, string matsDstDir, string weaponId)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            // Copy and convert PBR maps for the weapon
            Texture2D albedoTex = CopyAndImportTexture(Path.Combine(texSrcDir, "albedo.png"), $"{texDstDir}/albedo.png", isNormal: false, sRGB: true);
            Texture2D normalTex = CopyAndImportTexture(Path.Combine(texSrcDir, "normal.png"), $"{texDstDir}/normal.png", isNormal: true, sRGB: false);
            Texture2D emissiveTex = CopyAndImportTexture(Path.Combine(texSrcDir, "emissive.png"), $"{texDstDir}/emissive.png", isNormal: false, sRGB: true);

            // Unpack glTF ORM (R=AO, G=Roughness, B=Metallic) into URP MetallicSmoothness (R=Metal, A=1-Roughness) & Occlusion (G=AO)
            Texture2D metallicSmoothTex = null;
            Texture2D occlusionTex = null;
            string ormSrc = Path.Combine(texSrcDir, "orm.png");
            if (File.Exists(ormSrc))
            {
                ConvertOrmToUrpMaps(ormSrc, $"{texDstDir}/metallicSmoothness.png", $"{texDstDir}/occlusion.png");
                metallicSmoothTex = ImportTextureAsset($"{texDstDir}/metallicSmoothness.png", isNormal: false, sRGB: false);
                occlusionTex = ImportTextureAsset($"{texDstDir}/occlusion.png", isNormal: false, sRGB: false);
            }

            if (materialsJson.Count == 0)
            {
                return new[] { CreatePbrWeaponMaterial($"{matsDstDir}/{weaponId}_PBR.mat", urpLit, albedoTex, normalTex, metallicSmoothTex, occlusionTex, emissiveTex) };
            }

            var result = new Material[materialsJson.Count];
            for (int i = 0; i < materialsJson.Count; i++)
            {
                var md = (Dictionary<string, object>)materialsJson[i];
                string matName = md.ContainsKey("name") ? SanitizeFileName((string)md["name"]) : $"{weaponId}_Mat_{i}";
                string matPath = $"{matsDstDir}/{weaponId}_{i}_{matName}.mat";

                bool usesBaseColorTex = false;
                Color baseColor = Color.white;
                float metallic = 0.85f;
                float roughness = 0.35f;

                if (md.ContainsKey("pbrMetallicRoughness"))
                {
                    var pbr = (Dictionary<string, object>)md["pbrMetallicRoughness"];
                    usesBaseColorTex = pbr.ContainsKey("baseColorTexture");
                    if (pbr.ContainsKey("baseColorFactor"))
                    {
                        var bc = (List<object>)pbr["baseColorFactor"];
                        baseColor = new Color(Convert.ToSingle(bc[0]), Convert.ToSingle(bc[1]), Convert.ToSingle(bc[2]), Convert.ToSingle(bc[3]));
                    }
                    if (pbr.ContainsKey("metallicFactor")) metallic = Convert.ToSingle(pbr["metallicFactor"]);
                    if (pbr.ContainsKey("roughnessFactor")) roughness = Convert.ToSingle(pbr["roughnessFactor"]);
                }

                if (usesBaseColorTex)
                {
                    result[i] = CreatePbrWeaponMaterial(matPath, urpLit, albedoTex, normalTex, metallicSmoothTex, occlusionTex, emissiveTex);
                }
                else
                {
                    Material mat = LoadOrCreateMaterial(matPath, urpLit);
                    mat.SetColor("_BaseColor", baseColor);
                    mat.SetFloat("_Metallic", metallic);
                    mat.SetFloat("_Smoothness", Mathf.Clamp01(1f - roughness));

                    if (md.ContainsKey("alphaMode") && (string)md["alphaMode"] == "BLEND")
                    {
                        mat.SetFloat("_Surface", 1f);
                        mat.SetFloat("_Blend", 0f);
                        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        mat.SetInt("_ZWrite", 0);
                        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        mat.renderQueue = 3000;
                    }
                    EditorUtility.SetDirty(mat);
                    result[i] = mat;
                }
            }

            return result;
        }

        private static Material CreatePbrWeaponMaterial(string matPath, Shader urpLit, Texture2D albedo, Texture2D normal, Texture2D metallicSmooth, Texture2D occlusion, Texture2D emissive)
        {
            Material mat = LoadOrCreateMaterial(matPath, urpLit);
            mat.SetColor("_BaseColor", Color.white);
            if (albedo != null) mat.SetTexture("_BaseMap", albedo);

            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 1.0f);
                mat.EnableKeyword("_NORMALMAP");
            }

            if (metallicSmooth != null)
            {
                mat.SetTexture("_MetallicGlossMap", metallicSmooth);
                mat.SetFloat("_Metallic", 1.0f);
                mat.SetFloat("_Smoothness", 1.0f);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            else
            {
                mat.SetFloat("_Metallic", 0.72f);
                mat.SetFloat("_Smoothness", 0.55f);
            }

            if (occlusion != null)
            {
                mat.SetTexture("_OcclusionMap", occlusion);
                mat.SetFloat("_OcclusionStrength", 0.85f);
            }

            if (emissive != null)
            {
                mat.SetTexture("_EmissionMap", emissive);
                mat.SetColor("_EmissionColor", new Color(1.8f, 1.8f, 1.8f, 1f));
                mat.EnableKeyword("_EMISSION");
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material LoadOrCreateMaterial(string path, Shader shader)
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

        private static Texture2D CopyAndImportTexture(string srcAbs, string dstAssetPath, bool isNormal, bool sRGB)
        {
            if (!File.Exists(srcAbs)) return null;
            File.Copy(srcAbs, dstAssetPath, true);
            return ImportTextureAsset(dstAssetPath, isNormal, sRGB);
        }

        private static Texture2D ImportTextureAsset(string dstAssetPath, bool isNormal, bool sRGB)
        {
            AssetDatabase.ImportAsset(dstAssetPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(dstAssetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.sRGBTexture = sRGB;
                importer.maxTextureSize = 1024;
                importer.anisoLevel = 4;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(dstAssetPath);
        }

        private static void ConvertOrmToUrpMaps(string ormSrcAbs, string metalSmoothDstPath, string occlusionDstPath)
        {
            byte[] raw = File.ReadAllBytes(ormSrcAbs);
            var srcTex = new Texture2D(2, 2, TextureFormat.RGBA32, false, linear: true);
            srcTex.LoadImage(raw);

            int w = srcTex.width;
            int h = srcTex.height;
            Color32[] srcPixels = srcTex.GetPixels32();
            var msPixels = new Color32[srcPixels.Length];
            var aoPixels = new Color32[srcPixels.Length];

            for (int i = 0; i < srcPixels.Length; i++)
            {
                byte ao = srcPixels[i].r;
                byte roughness = srcPixels[i].g;
                byte metallic = srcPixels[i].b;
                byte smoothness = (byte)(255 - roughness);

                // URP MetallicGlossMap expects R=Metallic, A=Smoothness
                msPixels[i] = new Color32(metallic, metallic, metallic, smoothness);
                // URP OcclusionMap reads G channel
                aoPixels[i] = new Color32(ao, ao, ao, 255);
            }

            var msTex = new Texture2D(w, h, TextureFormat.RGBA32, false, linear: true);
            msTex.SetPixels32(msPixels);
            msTex.Apply();
            File.WriteAllBytes(metalSmoothDstPath, msTex.EncodeToPNG());

            var aoTex = new Texture2D(w, h, TextureFormat.RGBA32, false, linear: true);
            aoTex.SetPixels32(aoPixels);
            aoTex.Apply();
            File.WriteAllBytes(occlusionDstPath, aoTex.EncodeToPNG());

            UnityEngine.Object.DestroyImmediate(srcTex);
            UnityEngine.Object.DestroyImmediate(msTex);
            UnityEngine.Object.DestroyImmediate(aoTex);
        }

        private static Mesh BuildUnityMeshFromPrimitives(List<object> primitives, List<object> accessors, List<object> bufferViews, byte[] binData, out int[] submeshMatIds)
        {
            var allVerts = new List<Vector3>();
            var allNormals = new List<Vector3>();
            var allUVs = new List<Vector2>();
            var allTangents = new List<Vector4>();
            var submeshIndices = new List<int[]>();
            submeshMatIds = new int[primitives.Count];

            for (int p = 0; p < primitives.Count; p++)
            {
                var prim = (Dictionary<string, object>)primitives[p];
                var attrs = (Dictionary<string, object>)prim["attributes"];
                submeshMatIds[p] = prim.ContainsKey("material") ? Convert.ToInt32(prim["material"]) : 0;

                int baseVertex = allVerts.Count;
                Vector3[] pos = ReadVec3Accessor(Convert.ToInt32(attrs["POSITION"]), accessors, bufferViews, binData, flipZ: true);
                allVerts.AddRange(pos);

                if (attrs.ContainsKey("NORMAL"))
                {
                    Vector3[] norms = ReadVec3Accessor(Convert.ToInt32(attrs["NORMAL"]), accessors, bufferViews, binData, flipZ: true);
                    allNormals.AddRange(norms);
                }
                else
                {
                    for (int i = 0; i < pos.Length; i++) allNormals.Add(Vector3.up);
                }

                if (attrs.ContainsKey("TEXCOORD_0"))
                {
                    Vector2[] uvs = ReadVec2Accessor(Convert.ToInt32(attrs["TEXCOORD_0"]), accessors, bufferViews, binData, flipV: true);
                    allUVs.AddRange(uvs);
                }
                else
                {
                    for (int i = 0; i < pos.Length; i++) allUVs.Add(Vector2.zero);
                }

                if (attrs.ContainsKey("TANGENT"))
                {
                    Vector4[] tans = ReadVec4Accessor(Convert.ToInt32(attrs["TANGENT"]), accessors, bufferViews, binData, flipZAndHandedness: true);
                    allTangents.AddRange(tans);
                }

                int[] idx = ReadIndicesAccessor(Convert.ToInt32(prim["indices"]), accessors, bufferViews, binData);
                // Reverse triangle winding due to Z-axis reflection (right-handed glTF -> left-handed Unity)
                for (int t = 0; t + 2 < idx.Length; t += 3)
                {
                    int i0 = idx[t] + baseVertex;
                    int i1 = idx[t + 1] + baseVertex;
                    int i2 = idx[t + 2] + baseVertex;
                    idx[t] = i0;
                    idx[t + 1] = i2;
                    idx[t + 2] = i1;
                }
                submeshIndices.Add(idx);
            }

            var mesh = new Mesh();
            if (allVerts.Count > 65000)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

            mesh.SetVertices(allVerts);
            mesh.SetNormals(allNormals);
            mesh.SetUVs(0, allUVs);
            if (allTangents.Count == allVerts.Count)
                mesh.SetTangents(allTangents);

            mesh.subMeshCount = submeshIndices.Count;
            for (int s = 0; s < submeshIndices.Count; s++)
                mesh.SetTriangles(submeshIndices[s], s);

            if (allTangents.Count != allVerts.Count)
                mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3[] ReadVec3Accessor(int accessorIdx, List<object> accessors, List<object> bufferViews, byte[] binData, bool flipZ)
        {
            var acc = (Dictionary<string, object>)accessors[accessorIdx];
            var bv = (Dictionary<string, object>)bufferViews[Convert.ToInt32(acc["bufferView"])];
            int count = Convert.ToInt32(acc["count"]);
            int offset = GetInt(bv, "byteOffset") + GetInt(acc, "byteOffset");
            int stride = GetInt(bv, "byteStride");
            if (stride == 0) stride = 12;

            var result = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                int pos = offset + i * stride;
                float x = BitConverter.ToSingle(binData, pos);
                float y = BitConverter.ToSingle(binData, pos + 4);
                float z = BitConverter.ToSingle(binData, pos + 8);
                result[i] = new Vector3(x, y, flipZ ? -z : z);
            }
            return result;
        }

        private static Vector2[] ReadVec2Accessor(int accessorIdx, List<object> accessors, List<object> bufferViews, byte[] binData, bool flipV)
        {
            var acc = (Dictionary<string, object>)accessors[accessorIdx];
            var bv = (Dictionary<string, object>)bufferViews[Convert.ToInt32(acc["bufferView"])];
            int count = Convert.ToInt32(acc["count"]);
            int offset = GetInt(bv, "byteOffset") + GetInt(acc, "byteOffset");
            int stride = GetInt(bv, "byteStride");
            if (stride == 0) stride = 8;

            var result = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                int pos = offset + i * stride;
                float u = BitConverter.ToSingle(binData, pos);
                float v = BitConverter.ToSingle(binData, pos + 4);
                result[i] = new Vector2(u, flipV ? 1f - v : v);
            }
            return result;
        }

        private static Vector4[] ReadVec4Accessor(int accessorIdx, List<object> accessors, List<object> bufferViews, byte[] binData, bool flipZAndHandedness)
        {
            var acc = (Dictionary<string, object>)accessors[accessorIdx];
            var bv = (Dictionary<string, object>)bufferViews[Convert.ToInt32(acc["bufferView"])];
            int count = Convert.ToInt32(acc["count"]);
            int offset = GetInt(bv, "byteOffset") + GetInt(acc, "byteOffset");
            int stride = GetInt(bv, "byteStride");
            if (stride == 0) stride = 16;

            var result = new Vector4[count];
            for (int i = 0; i < count; i++)
            {
                int pos = offset + i * stride;
                float x = BitConverter.ToSingle(binData, pos);
                float y = BitConverter.ToSingle(binData, pos + 4);
                float z = BitConverter.ToSingle(binData, pos + 8);
                float w = BitConverter.ToSingle(binData, pos + 12);
                result[i] = flipZAndHandedness ? new Vector4(x, y, -z, -w) : new Vector4(x, y, z, w);
            }
            return result;
        }

        private static int[] ReadIndicesAccessor(int accessorIdx, List<object> accessors, List<object> bufferViews, byte[] binData)
        {
            var acc = (Dictionary<string, object>)accessors[accessorIdx];
            var bv = (Dictionary<string, object>)bufferViews[Convert.ToInt32(acc["bufferView"])];
            int count = Convert.ToInt32(acc["count"]);
            int componentType = Convert.ToInt32(acc["componentType"]);
            int offset = GetInt(bv, "byteOffset") + GetInt(acc, "byteOffset");

            var result = new int[count];
            if (componentType == 5123) // UNSIGNED_SHORT
            {
                for (int i = 0; i < count; i++)
                    result[i] = BitConverter.ToUInt16(binData, offset + i * 2);
            }
            else if (componentType == 5125) // UNSIGNED_INT
            {
                for (int i = 0; i < count; i++)
                    result[i] = (int)BitConverter.ToUInt32(binData, offset + i * 4);
            }
            else if (componentType == 5121) // UNSIGNED_BYTE
            {
                for (int i = 0; i < count; i++)
                    result[i] = binData[offset + i];
            }
            return result;
        }

        private static int GetInt(Dictionary<string, object> dict, string key)
        {
            return dict.ContainsKey(key) ? Convert.ToInt32(dict[key]) : 0;
        }

        private static Transform FindDescendantContains(Transform root, string partial)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.IndexOf(partial, StringComparison.OrdinalIgnoreCase) >= 0)
                    return t;
            }
            return null;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }

        private static string SanitizeFileName(string raw)
        {
            var sb = new StringBuilder(raw.Length);
            foreach (char c in raw)
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            return sb.ToString();
        }

        // Minimal, rock-solid JSON parser for glTF 2.0 files (zero external packages)
        private sealed class MiniJson
        {
            private readonly string _json;
            private int _pos;

            private MiniJson(string json) { _json = json; }

            public static object Deserialize(string json) => new MiniJson(json).ParseValue();

            private void SkipWs()
            {
                while (_pos < _json.Length && char.IsWhiteSpace(_json[_pos])) _pos++;
            }

            private object ParseValue()
            {
                SkipWs();
                if (_pos >= _json.Length) return null;
                char c = _json[_pos];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == 't') { _pos += 4; return true; }
                if (c == 'f') { _pos += 5; return false; }
                if (c == 'n') { _pos += 4; return null; }
                return ParseNumber();
            }

            private Dictionary<string, object> ParseObject()
            {
                var dict = new Dictionary<string, object>();
                _pos++; // '{'
                while (true)
                {
                    SkipWs();
                    if (_pos >= _json.Length || _json[_pos] == '}') { _pos++; return dict; }
                    string key = ParseString();
                    SkipWs();
                    _pos++; // ':'
                    dict[key] = ParseValue();
                    SkipWs();
                    if (_pos < _json.Length && _json[_pos] == ',') _pos++;
                }
            }

            private List<object> ParseArray()
            {
                var list = new List<object>();
                _pos++; // '['
                while (true)
                {
                    SkipWs();
                    if (_pos >= _json.Length || _json[_pos] == ']') { _pos++; return list; }
                    list.Add(ParseValue());
                    SkipWs();
                    if (_pos < _json.Length && _json[_pos] == ',') _pos++;
                }
            }

            private string ParseString()
            {
                var sb = new StringBuilder();
                _pos++; // '"'
                while (_pos < _json.Length)
                {
                    char c = _json[_pos++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\' && _pos < _json.Length)
                    {
                        char esc = _json[_pos++];
                        sb.Append(esc switch
                        {
                            'n' => '\n', 'r' => '\r', 't' => '\t',
                            '"' => '"', '\\' => '\\', '/' => '/',
                            _ => esc
                        });
                    }
                    else sb.Append(c);
                }
                return sb.ToString();
            }

            private object ParseNumber()
            {
                int start = _pos;
                while (_pos < _json.Length && "0123456789+-.eE".IndexOf(_json[_pos]) >= 0) _pos++;
                string token = _json.Substring(start, _pos - start);
                if (token.IndexOf('.') >= 0 || token.IndexOf('e') >= 0 || token.IndexOf('E') >= 0)
                    return double.Parse(token, CultureInfo.InvariantCulture);
                return long.Parse(token, CultureInfo.InvariantCulture);
            }
        }
    }
}
