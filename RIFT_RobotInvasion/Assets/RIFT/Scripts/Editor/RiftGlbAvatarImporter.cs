using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace RIFT.Editor
{
    /// <summary>
    /// Zero-dependency Unity Editor binary GLB 2.0 importer for skinned soldier avatars (infantry-soldier.glb).
    /// Extracts embedded PBR textures, converts skinned meshes (bones, bindposes, boneWeights), builds
    /// Team A (Blue) and Team B (Red) material variants, and saves native Unity assets and prefabs.
    /// </summary>
    public static class RiftGlbAvatarImporter
    {
        public struct ImportedAvatarResult
        {
            public GameObject basePrefab;
            public Material[] baseMaterials;
            public Material[] teamBlueMaterials;
            public Material[] teamRedMaterials;
            public int vertexCount;
            public int boneCount;
        }

        public static ImportedAvatarResult ImportSkinnedSoldierGlb(string glbAssetPath, string outputFolderAssetPath)
        {
            string absPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", glbAssetPath));
            if (!File.Exists(absPath))
                throw new FileNotFoundException($"[RIFT GLB] File not found: {absPath}");

            byte[] fileBytes = File.ReadAllBytes(absPath);
            if (fileBytes.Length < 20 || Encoding.ASCII.GetString(fileBytes, 0, 4) != "glTF")
                throw new InvalidDataException($"[RIFT GLB] Invalid GLB header: {glbAssetPath}");

            int jsonLen = BitConverter.ToInt32(fileBytes, 12);
            string jsonStr = Encoding.UTF8.GetString(fileBytes, 20, jsonLen).TrimEnd('\0', ' ');

            int binChunkStart = 20 + jsonLen;
            int binLen = BitConverter.ToInt32(fileBytes, binChunkStart);
            var binData = new byte[binLen];
            Buffer.BlockCopy(fileBytes, binChunkStart + 8, binData, 0, binLen);

            var rootJson = (Dictionary<string, object>)MiniJson.Deserialize(jsonStr);
            var bufferViews = (List<object>)rootJson["bufferViews"];
            var accessors = (List<object>)rootJson["accessors"];
            var nodesJson = (List<object>)rootJson["nodes"];
            var meshesJson = (List<object>)rootJson["meshes"];
            var materialsJson = rootJson.ContainsKey("materials") ? (List<object>)rootJson["materials"] : new List<object>();
            var texturesJson = rootJson.ContainsKey("textures") ? (List<object>)rootJson["textures"] : new List<object>();
            var imagesJson = rootJson.ContainsKey("images") ? (List<object>)rootJson["images"] : new List<object>();
            var skinsJson = rootJson.ContainsKey("skins") ? (List<object>)rootJson["skins"] : new List<object>();

            string texDir = $"{outputFolderAssetPath}/Textures";
            string matDir = $"{outputFolderAssetPath}/Materials";
            string meshDir = $"{outputFolderAssetPath}/Meshes";
            Directory.CreateDirectory(texDir);
            Directory.CreateDirectory(matDir);
            Directory.CreateDirectory(meshDir);

            // 1. Extract embedded PNG/JPG textures from BIN chunk
            var extractedTextures = new Texture2D[imagesJson.Count];
            for (int i = 0; i < imagesJson.Count; i++)
            {
                var imgDict = (Dictionary<string, object>)imagesJson[i];
                if (!imgDict.ContainsKey("bufferView")) continue;
                int bvIdx = Convert.ToInt32(imgDict["bufferView"]);
                var bv = (Dictionary<string, object>)bufferViews[bvIdx];
                int offset = GetInt(bv, "byteOffset");
                int length = GetInt(bv, "byteLength");
                string mime = imgDict.ContainsKey("mimeType") ? (string)imgDict["mimeType"] : "image/png";
                string ext = mime.Contains("jpeg") || mime.Contains("jpg") ? ".jpg" : ".png";

                string outTexPath = $"{texDir}/Soldier_Tex_{i}{ext}";
                var imgBytes = new byte[length];
                Buffer.BlockCopy(binData, offset, imgBytes, 0, length);
                File.WriteAllBytes(outTexPath, imgBytes);
                AssetDatabase.ImportAsset(outTexPath, ImportAssetOptions.ForceUpdate);

                var imp = AssetImporter.GetAtPath(outTexPath) as TextureImporter;
                if (imp != null)
                {
                    imp.maxTextureSize = 1024;
                    imp.textureCompression = TextureImporterCompression.CompressedHQ;
                    imp.SaveAndReimport();
                }
                extractedTextures[i] = AssetDatabase.LoadAssetAtPath<Texture2D>(outTexPath);
            }

            // 2. Build Base, Team Blue, and Team Red URP Lit materials
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var baseMats = new Material[Mathf.Max(1, materialsJson.Count)];
            var blueMats = new Material[Mathf.Max(1, materialsJson.Count)];
            var redMats = new Material[Mathf.Max(1, materialsJson.Count)];

            for (int i = 0; i < materialsJson.Count; i++)
            {
                var md = (Dictionary<string, object>)materialsJson[i];
                string matName = md.ContainsKey("name") ? Sanitize((string)md["name"]) : $"Mat_{i}";
                Color baseCol = Color.white;
                float metallic = 0.15f;
                float roughness = 0.65f;
                Texture2D mainTex = null;

                if (md.ContainsKey("pbrMetallicRoughness"))
                {
                    var pbr = (Dictionary<string, object>)md["pbrMetallicRoughness"];
                    if (pbr.ContainsKey("baseColorFactor"))
                    {
                        var bc = (List<object>)pbr["baseColorFactor"];
                        baseCol = new Color(Convert.ToSingle(bc[0]), Convert.ToSingle(bc[1]), Convert.ToSingle(bc[2]), Convert.ToSingle(bc[3]));
                    }
                    if (pbr.ContainsKey("metallicFactor")) metallic = Convert.ToSingle(pbr["metallicFactor"]);
                    if (pbr.ContainsKey("roughnessFactor")) roughness = Convert.ToSingle(pbr["roughnessFactor"]);
                    if (pbr.ContainsKey("baseColorTexture"))
                    {
                        var bct = (Dictionary<string, object>)pbr["baseColorTexture"];
                        int texIdx = Convert.ToInt32(bct["index"]);
                        if (texIdx >= 0 && texIdx < texturesJson.Count)
                        {
                            int srcIdx = Convert.ToInt32(((Dictionary<string, object>)texturesJson[texIdx])["source"]);
                            if (srcIdx >= 0 && srcIdx < extractedTextures.Length)
                                mainTex = extractedTextures[srcIdx];
                        }
                    }
                }

                bool isTeamUniform = matName.Contains("Camo") || matName.Contains("Helmet") || matName.Contains("Olive") || matName.Contains("Coyote") || matName.Contains("Glove");
                bool isVisor = matName.Contains("Lens");

                baseMats[i] = CreateTeamMat($"{matDir}/Base_{i}_{matName}.mat", urpLit, mainTex, baseCol, metallic, 1f - roughness, Color.black);

                Color blueTint = isTeamUniform ? Color.Lerp(baseCol, new Color(0.18f, 0.48f, 0.92f, 1f), 0.62f) : baseCol;
                Color blueEmit = isVisor ? new Color(0.10f, 1.45f, 2.60f, 1f) : Color.black;
                blueMats[i] = CreateTeamMat($"{matDir}/TeamBlue_{i}_{matName}.mat", urpLit, mainTex, blueTint, isVisor ? 0.4f : metallic, isVisor ? 0.9f : (1f - roughness), blueEmit);

                Color redTint = isTeamUniform ? Color.Lerp(baseCol, new Color(0.88f, 0.18f, 0.16f, 1f), 0.62f) : baseCol;
                Color redEmit = isVisor ? new Color(2.60f, 0.25f, 0.12f, 1f) : Color.black;
                redMats[i] = CreateTeamMat($"{matDir}/TeamRed_{i}_{matName}.mat", urpLit, mainTex, redTint, isVisor ? 0.4f : metallic, isVisor ? 0.9f : (1f - roughness), redEmit);
            }

            // 3. Reconstruct Node Hierarchy (flipping Z for right-handed glTF -> left-handed Unity)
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
                    go.transform.localPosition = new Vector3(Convert.ToSingle(tr[0]), Convert.ToSingle(tr[1]), -Convert.ToSingle(tr[2]));
                }
                if (nd.ContainsKey("rotation"))
                {
                    var rot = (List<object>)nd["rotation"];
                    go.transform.localRotation = new Quaternion(-Convert.ToSingle(rot[0]), -Convert.ToSingle(rot[1]), Convert.ToSingle(rot[2]), Convert.ToSingle(rot[3]));
                }
                if (nd.ContainsKey("scale"))
                {
                    var sc = (List<object>)nd["scale"];
                    go.transform.localScale = new Vector3(Convert.ToSingle(sc[0]), Convert.ToSingle(sc[1]), Convert.ToSingle(sc[2]));
                }
            }

            var hasParent = new bool[nodesJson.Count];
            for (int i = 0; i < nodesJson.Count; i++)
            {
                var nd = (Dictionary<string, object>)nodesJson[i];
                if (!nd.ContainsKey("children")) continue;
                foreach (object c in (List<object>)nd["children"])
                {
                    int ci = Convert.ToInt32(c);
                    nodeObjects[ci].transform.SetParent(nodeObjects[i].transform, false);
                    hasParent[ci] = true;
                }
            }

            var rootObj = new GameObject("InfantrySoldier_Avatar");
            for (int i = 0; i < nodeObjects.Length; i++)
            {
                if (!hasParent[i])
                    nodeObjects[i].transform.SetParent(rootObj.transform, false);
            }

            // 4. Build Skinned Mesh with bone weights & reflected bindposes
            int totalVerts = 0;
            int totalBones = 0;

            for (int i = 0; i < nodesJson.Count; i++)
            {
                var nd = (Dictionary<string, object>)nodesJson[i];
                if (!nd.ContainsKey("mesh")) continue;

                int meshIdx = Convert.ToInt32(nd["mesh"]);
                var meshDict = (Dictionary<string, object>)meshesJson[meshIdx];
                var prims = (List<object>)meshDict["primitives"];

                Mesh mesh = BuildSkinnedUnityMesh(prims, accessors, bufferViews, binData, out int[] matIds);
                mesh.name = $"InfantrySoldier_Mesh_{meshIdx}";
                totalVerts += mesh.vertexCount;

                Transform[] bones = null;
                if (nd.ContainsKey("skin") && skinsJson.Count > 0)
                {
                    int skinIdx = Convert.ToInt32(nd["skin"]);
                    var skin = (Dictionary<string, object>)skinsJson[skinIdx];
                    var joints = (List<object>)skin["joints"];
                    bones = new Transform[joints.Count];
                    for (int j = 0; j < joints.Count; j++)
                        bones[j] = nodeObjects[Convert.ToInt32(joints[j])].transform;
                    totalBones = bones.Length;

                    if (skin.ContainsKey("inverseBindMatrices"))
                    {
                        Matrix4x4[] ibms = ReadMat4Accessor(Convert.ToInt32(skin["inverseBindMatrices"]), accessors, bufferViews, binData);
                        mesh.bindposes = ibms;
                    }
                }

                string meshPath = $"{meshDir}/{mesh.name}.asset";
                AssetDatabase.DeleteAsset(meshPath);
                AssetDatabase.CreateAsset(mesh, meshPath);

                var matsForMesh = new Material[matIds.Length];
                for (int s = 0; s < matIds.Length; s++)
                    matsForMesh[s] = (matIds[s] >= 0 && matIds[s] < blueMats.Length) ? blueMats[matIds[s]] : blueMats[0];

                if (bones != null && bones.Length > 0)
                {
                    var smr = nodeObjects[i].AddComponent<SkinnedMeshRenderer>();
                    smr.sharedMesh = mesh;
                    smr.bones = bones;
                    smr.rootBone = bones[0];
                    smr.sharedMaterials = matsForMesh;
                    smr.updateWhenOffscreen = true;
                }
                else
                {
                    nodeObjects[i].AddComponent<MeshFilter>().sharedMesh = mesh;
                    nodeObjects[i].AddComponent<MeshRenderer>().sharedMaterials = matsForMesh;
                }
            }

            string prefabPath = $"{outputFolderAssetPath}/InfantrySoldier_Base.prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(rootObj, prefabPath);
            UnityEngine.Object.DestroyImmediate(rootObj);

            Debug.Log($"[RIFT GLB] Imported infantry-soldier.glb -> {prefabPath} ({totalVerts} verts, {totalBones} bones, Team Blue & Red PBR materials ready)");

            return new ImportedAvatarResult
            {
                basePrefab = prefab,
                baseMaterials = baseMats,
                teamBlueMaterials = blueMats,
                teamRedMaterials = redMats,
                vertexCount = totalVerts,
                boneCount = totalBones
            };
        }

        /// <summary>
        /// Imports a static PBR binary GLB 2.0 prop (such as enemy-spawn-portal.glb) with embedded textures and materials.
        /// </summary>
        public static GameObject ImportStaticGlb(string glbAssetPath, string outputFolderAssetPath, string prefabName)
        {
            string absPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", glbAssetPath));
            if (!File.Exists(absPath))
            {
                Debug.LogWarning($"[RIFT GLB] Static GLB not found: {absPath}");
                return null;
            }

            byte[] fileBytes = File.ReadAllBytes(absPath);
            if (fileBytes.Length < 20 || Encoding.ASCII.GetString(fileBytes, 0, 4) != "glTF")
                throw new InvalidDataException($"[RIFT GLB] Invalid GLB header: {glbAssetPath}");

            int jsonLen = BitConverter.ToInt32(fileBytes, 12);
            string jsonStr = Encoding.UTF8.GetString(fileBytes, 20, jsonLen).TrimEnd('\0', ' ');

            int binChunkStart = 20 + jsonLen;
            int binLen = BitConverter.ToInt32(fileBytes, binChunkStart);
            var binData = new byte[binLen];
            Buffer.BlockCopy(fileBytes, binChunkStart + 8, binData, 0, binLen);

            var rootJson = (Dictionary<string, object>)MiniJson.Deserialize(jsonStr);
            var bufferViews = (List<object>)rootJson["bufferViews"];
            var accessors = (List<object>)rootJson["accessors"];
            var nodesJson = (List<object>)rootJson["nodes"];
            var meshesJson = (List<object>)rootJson["meshes"];
            var materialsJson = rootJson.ContainsKey("materials") ? (List<object>)rootJson["materials"] : new List<object>();
            var texturesJson = rootJson.ContainsKey("textures") ? (List<object>)rootJson["textures"] : new List<object>();
            var imagesJson = rootJson.ContainsKey("images") ? (List<object>)rootJson["images"] : new List<object>();

            string texDir = $"{outputFolderAssetPath}/Textures";
            string matDir = $"{outputFolderAssetPath}/Materials";
            string meshDir = $"{outputFolderAssetPath}/Meshes";
            Directory.CreateDirectory(texDir);
            Directory.CreateDirectory(matDir);
            Directory.CreateDirectory(meshDir);

            var extractedTextures = new Texture2D[imagesJson.Count];
            for (int i = 0; i < imagesJson.Count; i++)
            {
                var imgDict = (Dictionary<string, object>)imagesJson[i];
                if (!imgDict.ContainsKey("bufferView")) continue;
                int bvIdx = Convert.ToInt32(imgDict["bufferView"]);
                var bv = (Dictionary<string, object>)bufferViews[bvIdx];
                int offset = GetInt(bv, "byteOffset");
                int length = GetInt(bv, "byteLength");
                string mime = imgDict.ContainsKey("mimeType") ? (string)imgDict["mimeType"] : "image/png";
                string ext = mime.Contains("jpeg") || mime.Contains("jpg") ? ".jpg" : ".png";

                string outTexPath = $"{texDir}/{prefabName}_Tex_{i}{ext}";
                var imgBytes = new byte[length];
                Buffer.BlockCopy(binData, offset, imgBytes, 0, length);
                File.WriteAllBytes(outTexPath, imgBytes);
                AssetDatabase.ImportAsset(outTexPath, ImportAssetOptions.ForceUpdate);
                extractedTextures[i] = AssetDatabase.LoadAssetAtPath<Texture2D>(outTexPath);
            }

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mats = new Material[Mathf.Max(1, materialsJson.Count)];
            if (materialsJson.Count == 0)
            {
                mats[0] = CreateTeamMat($"{matDir}/{prefabName}_Default.mat", urpLit, null, new Color(0.28f, 0.34f, 0.42f), 0.7f, 0.55f, new Color(0.15f, 0.75f, 1.2f));
            }
            for (int i = 0; i < materialsJson.Count; i++)
            {
                var md = (Dictionary<string, object>)materialsJson[i];
                string matName = md.ContainsKey("name") ? Sanitize((string)md["name"]) : $"Mat_{i}";
                Color baseCol = Color.white;
                Color emitCol = Color.black;
                float metallic = 0.45f;
                float roughness = 0.45f;
                Texture2D mainTex = null;

                if (md.ContainsKey("pbrMetallicRoughness"))
                {
                    var pbr = (Dictionary<string, object>)md["pbrMetallicRoughness"];
                    if (pbr.ContainsKey("baseColorFactor"))
                    {
                        var bc = (List<object>)pbr["baseColorFactor"];
                        baseCol = new Color(Convert.ToSingle(bc[0]), Convert.ToSingle(bc[1]), Convert.ToSingle(bc[2]), Convert.ToSingle(bc[3]));
                    }
                    if (pbr.ContainsKey("metallicFactor")) metallic = Convert.ToSingle(pbr["metallicFactor"]);
                    if (pbr.ContainsKey("roughnessFactor")) roughness = Convert.ToSingle(pbr["roughnessFactor"]);
                    if (pbr.ContainsKey("baseColorTexture"))
                    {
                        var bct = (Dictionary<string, object>)pbr["baseColorTexture"];
                        int texIdx = Convert.ToInt32(bct["index"]);
                        if (texIdx >= 0 && texIdx < texturesJson.Count)
                        {
                            int srcIdx = Convert.ToInt32(((Dictionary<string, object>)texturesJson[texIdx])["source"]);
                            if (srcIdx >= 0 && srcIdx < extractedTextures.Length) mainTex = extractedTextures[srcIdx];
                        }
                    }
                }
                if (md.ContainsKey("emissiveFactor"))
                {
                    var ef = (List<object>)md["emissiveFactor"];
                    emitCol = new Color(Convert.ToSingle(ef[0]), Convert.ToSingle(ef[1]), Convert.ToSingle(ef[2])) * 2.2f;
                }
                mats[i] = CreateTeamMat($"{matDir}/{prefabName}_{i}_{matName}.mat", urpLit, mainTex, baseCol, metallic, 1f - roughness, emitCol);
            }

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
                    go.transform.localPosition = new Vector3(Convert.ToSingle(tr[0]), Convert.ToSingle(tr[1]), -Convert.ToSingle(tr[2]));
                }
                if (nd.ContainsKey("rotation"))
                {
                    var rot = (List<object>)nd["rotation"];
                    go.transform.localRotation = new Quaternion(-Convert.ToSingle(rot[0]), -Convert.ToSingle(rot[1]), Convert.ToSingle(rot[2]), Convert.ToSingle(rot[3]));
                }
                if (nd.ContainsKey("scale"))
                {
                    var sc = (List<object>)nd["scale"];
                    go.transform.localScale = new Vector3(Convert.ToSingle(sc[0]), Convert.ToSingle(sc[1]), Convert.ToSingle(sc[2]));
                }
            }

            var hasParent = new bool[nodesJson.Count];
            for (int i = 0; i < nodesJson.Count; i++)
            {
                var nd = (Dictionary<string, object>)nodesJson[i];
                if (!nd.ContainsKey("children")) continue;
                foreach (object c in (List<object>)nd["children"])
                {
                    int ci = Convert.ToInt32(c);
                    nodeObjects[ci].transform.SetParent(nodeObjects[i].transform, false);
                    hasParent[ci] = true;
                }
            }

            var rootObj = new GameObject(prefabName);
            for (int i = 0; i < nodeObjects.Length; i++)
                if (!hasParent[i]) nodeObjects[i].transform.SetParent(rootObj.transform, false);

            int totalVerts = 0;
            for (int i = 0; i < nodesJson.Count; i++)
            {
                var nd = (Dictionary<string, object>)nodesJson[i];
                if (!nd.ContainsKey("mesh")) continue;
                int meshIdx = Convert.ToInt32(nd["mesh"]);
                var meshDict = (Dictionary<string, object>)meshesJson[meshIdx];
                var prims = (List<object>)meshDict["primitives"];

                Mesh mesh = BuildSkinnedUnityMesh(prims, accessors, bufferViews, binData, out int[] matIds);
                mesh.name = $"{prefabName}_Mesh_{meshIdx}";
                totalVerts += mesh.vertexCount;

                string meshPath = $"{meshDir}/{mesh.name}.asset";
                AssetDatabase.DeleteAsset(meshPath);
                AssetDatabase.CreateAsset(mesh, meshPath);

                var matsForMesh = new Material[matIds.Length];
                for (int s = 0; s < matIds.Length; s++)
                    matsForMesh[s] = (matIds[s] >= 0 && matIds[s] < mats.Length) ? mats[matIds[s]] : mats[0];

                nodeObjects[i].AddComponent<MeshFilter>().sharedMesh = mesh;
                nodeObjects[i].AddComponent<MeshRenderer>().sharedMaterials = matsForMesh;
            }

            // Normalize height to ~3.6m and place base at y=0 so spawn portals sit flush on floor
            Bounds b = new Bounds(Vector3.zero, Vector3.zero);
            bool hasBounds = false;
            foreach (var r in rootObj.GetComponentsInChildren<Renderer>(true))
            {
                if (!hasBounds) { b = r.bounds; hasBounds = true; }
                else b.Encapsulate(r.bounds);
            }
            if (hasBounds && b.size.y > 0.01f)
            {
                float scale = 3.6f / b.size.y;
                var wrapper = new GameObject($"{prefabName}_Normalized");
                rootObj.transform.SetParent(wrapper.transform, false);
                rootObj.transform.localScale = Vector3.one * scale;
                rootObj.transform.localPosition = new Vector3(-b.center.x * scale, -b.min.y * scale, -b.center.z * scale);
                rootObj = wrapper;
            }

            string prefabPath = $"{outputFolderAssetPath}/{prefabName}.prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(rootObj, prefabPath);
            UnityEngine.Object.DestroyImmediate(rootObj);
            Debug.Log($"[RIFT GLB] Imported static prop {glbAssetPath} -> {prefabPath} ({totalVerts} verts)");
            return prefab;
        }

        private static Material CreateTeamMat(string path, Shader shader, Texture2D mainTex, Color color, float metallic, float smoothness, Color emission)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = shader;

            mat.SetColor("_BaseColor", color);
            if (mainTex != null) mat.SetTexture("_BaseMap", mainTex);
            mat.SetFloat("_Metallic", Mathf.Clamp01(metallic));
            mat.SetFloat("_Smoothness", Mathf.Clamp01(smoothness));
            if (emission.maxColorComponent > 0.01f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Mesh BuildSkinnedUnityMesh(List<object> prims, List<object> accessors, List<object> bufferViews, byte[] binData, out int[] matIds)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var subIndices = new List<int[]>();
            matIds = new int[prims.Count];

            for (int p = 0; p < prims.Count; p++)
            {
                var prim = (Dictionary<string, object>)prims[p];
                var attrs = (Dictionary<string, object>)prim["attributes"];
                matIds[p] = prim.ContainsKey("material") ? Convert.ToInt32(prim["material"]) : 0;

                int baseV = verts.Count;
                Vector3[] pos = ReadVec3(Convert.ToInt32(attrs["POSITION"]), accessors, bufferViews, binData, flipZ: true);
                verts.AddRange(pos);

                if (attrs.ContainsKey("NORMAL"))
                    norms.AddRange(ReadVec3(Convert.ToInt32(attrs["NORMAL"]), accessors, bufferViews, binData, flipZ: true));
                else
                    for (int i = 0; i < pos.Length; i++) norms.Add(Vector3.up);

                if (attrs.ContainsKey("TEXCOORD_0"))
                    uvs.AddRange(ReadVec2(Convert.ToInt32(attrs["TEXCOORD_0"]), accessors, bufferViews, binData, flipV: true));
                else
                    for (int i = 0; i < pos.Length; i++) uvs.Add(Vector2.zero);

                if (attrs.ContainsKey("JOINTS_0") && attrs.ContainsKey("WEIGHTS_0"))
                {
                    int[][] jArr = ReadJoints4(Convert.ToInt32(attrs["JOINTS_0"]), accessors, bufferViews, binData);
                    Vector4[] wArr = ReadVec4(Convert.ToInt32(attrs["WEIGHTS_0"]), accessors, bufferViews, binData);
                    for (int i = 0; i < pos.Length; i++)
                    {
                        float sum = wArr[i].x + wArr[i].y + wArr[i].z + wArr[i].w;
                        float inv = sum > 0.0001f ? 1f / sum : 1f;
                        weights.Add(new BoneWeight
                        {
                            boneIndex0 = jArr[i][0], weight0 = wArr[i].x * inv,
                            boneIndex1 = jArr[i][1], weight1 = wArr[i].y * inv,
                            boneIndex2 = jArr[i][2], weight2 = wArr[i].z * inv,
                            boneIndex3 = jArr[i][3], weight3 = wArr[i].w * inv
                        });
                    }
                }

                int[] idx = ReadIndices(Convert.ToInt32(prim["indices"]), accessors, bufferViews, binData);
                for (int t = 0; t + 2 < idx.Length; t += 3)
                {
                    int i0 = idx[t] + baseV;
                    int i1 = idx[t + 1] + baseV;
                    int i2 = idx[t + 2] + baseV;
                    idx[t] = i0; idx[t + 1] = i2; idx[t + 2] = i1;
                }
                subIndices.Add(idx);
            }

            var mesh = new Mesh();
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            if (weights.Count == verts.Count) mesh.boneWeights = weights.ToArray();

            mesh.subMeshCount = subIndices.Count;
            for (int s = 0; s < subIndices.Count; s++)
                mesh.SetTriangles(subIndices[s], s);

            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Matrix4x4[] ReadMat4Accessor(int accIdx, List<object> accessors, List<object> bufferViews, byte[] binData)
        {
            var acc = (Dictionary<string, object>)accessors[accIdx];
            var bv = (Dictionary<string, object>)bufferViews[Convert.ToInt32(acc["bufferView"])];
            int count = Convert.ToInt32(acc["count"]);
            int offset = GetInt(bv, "byteOffset") + GetInt(acc, "byteOffset");

            Matrix4x4 flipZ = Matrix4x4.Scale(new Vector3(1f, 1f, -1f));
            var result = new Matrix4x4[count];
            for (int i = 0; i < count; i++)
            {
                int p = offset + i * 64;
                var m = new Matrix4x4();
                for (int c = 0; c < 4; c++)
                    for (int r = 0; r < 4; r++)
                        m[r, c] = BitConverter.ToSingle(binData, p + (c * 4 + r) * 4);
                result[i] = flipZ * m * flipZ;
            }
            return result;
        }

        private static Vector3[] ReadVec3(int accIdx, List<object> accessors, List<object> bufferViews, byte[] binData, bool flipZ)
        {
            var acc = (Dictionary<string, object>)accessors[accIdx];
            var bv = (Dictionary<string, object>)bufferViews[Convert.ToInt32(acc["bufferView"])];
            int count = Convert.ToInt32(acc["count"]);
            int offset = GetInt(bv, "byteOffset") + GetInt(acc, "byteOffset");
            int stride = GetInt(bv, "byteStride"); if (stride == 0) stride = 12;

            var res = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                int p = offset + i * stride;
                res[i] = new Vector3(BitConverter.ToSingle(binData, p), BitConverter.ToSingle(binData, p + 4),
                    flipZ ? -BitConverter.ToSingle(binData, p + 8) : BitConverter.ToSingle(binData, p + 8));
            }
            return res;
        }

        private static Vector2[] ReadVec2(int accIdx, List<object> accessors, List<object> bufferViews, byte[] binData, bool flipV)
        {
            var acc = (Dictionary<string, object>)accessors[accIdx];
            var bv = (Dictionary<string, object>)bufferViews[Convert.ToInt32(acc["bufferView"])];
            int count = Convert.ToInt32(acc["count"]);
            int offset = GetInt(bv, "byteOffset") + GetInt(acc, "byteOffset");
            int stride = GetInt(bv, "byteStride"); if (stride == 0) stride = 8;

            var res = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                int p = offset + i * stride;
                float u = BitConverter.ToSingle(binData, p);
                float v = BitConverter.ToSingle(binData, p + 4);
                res[i] = new Vector2(u, flipV ? 1f - v : v);
            }
            return res;
        }

        private static Vector4[] ReadVec4(int accIdx, List<object> accessors, List<object> bufferViews, byte[] binData)
        {
            var acc = (Dictionary<string, object>)accessors[accIdx];
            var bv = (Dictionary<string, object>)bufferViews[Convert.ToInt32(acc["bufferView"])];
            int count = Convert.ToInt32(acc["count"]);
            int offset = GetInt(bv, "byteOffset") + GetInt(acc, "byteOffset");
            int stride = GetInt(bv, "byteStride"); if (stride == 0) stride = 16;

            var res = new Vector4[count];
            for (int i = 0; i < count; i++)
            {
                int p = offset + i * stride;
                res[i] = new Vector4(BitConverter.ToSingle(binData, p), BitConverter.ToSingle(binData, p + 4),
                    BitConverter.ToSingle(binData, p + 8), BitConverter.ToSingle(binData, p + 12));
            }
            return res;
        }

        private static int[][] ReadJoints4(int accIdx, List<object> accessors, List<object> bufferViews, byte[] binData)
        {
            var acc = (Dictionary<string, object>)accessors[accIdx];
            var bv = (Dictionary<string, object>)bufferViews[Convert.ToInt32(acc["bufferView"])];
            int count = Convert.ToInt32(acc["count"]);
            int compType = Convert.ToInt32(acc["componentType"]);
            int offset = GetInt(bv, "byteOffset") + GetInt(acc, "byteOffset");
            int stride = GetInt(bv, "byteStride");
            int elemSize = compType == 5121 ? 1 : 2;
            if (stride == 0) stride = elemSize * 4;

            var res = new int[count][];
            for (int i = 0; i < count; i++)
            {
                int p = offset + i * stride;
                res[i] = new int[4];
                for (int k = 0; k < 4; k++)
                    res[i][k] = compType == 5121 ? binData[p + k] : BitConverter.ToUInt16(binData, p + k * 2);
            }
            return res;
        }

        private static int[] ReadIndices(int accIdx, List<object> accessors, List<object> bufferViews, byte[] binData)
        {
            var acc = (Dictionary<string, object>)accessors[accIdx];
            var bv = (Dictionary<string, object>)bufferViews[Convert.ToInt32(acc["bufferView"])];
            int count = Convert.ToInt32(acc["count"]);
            int compType = Convert.ToInt32(acc["componentType"]);
            int offset = GetInt(bv, "byteOffset") + GetInt(acc, "byteOffset");

            var res = new int[count];
            if (compType == 5123)
                for (int i = 0; i < count; i++) res[i] = BitConverter.ToUInt16(binData, offset + i * 2);
            else if (compType == 5125)
                for (int i = 0; i < count; i++) res[i] = (int)BitConverter.ToUInt32(binData, offset + i * 4);
            else
                for (int i = 0; i < count; i++) res[i] = binData[offset + i];
            return res;
        }

        private static int GetInt(Dictionary<string, object> d, string k) => d.ContainsKey(k) ? Convert.ToInt32(d[k]) : 0;

        private static string Sanitize(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            return sb.ToString();
        }

        private sealed class MiniJson
        {
            private readonly string _s; private int _p;
            private MiniJson(string s) { _s = s; }
            public static object Deserialize(string s) => new MiniJson(s).Val();
            private void Ws() { while (_p < _s.Length && char.IsWhiteSpace(_s[_p])) _p++; }
            private object Val()
            {
                Ws(); if (_p >= _s.Length) return null;
                char c = _s[_p];
                if (c == '{') return Obj(); if (c == '[') return Arr(); if (c == '"') return Str();
                if (c == 't') { _p += 4; return true; } if (c == 'f') { _p += 5; return false; } if (c == 'n') { _p += 4; return null; }
                return Num();
            }
            private Dictionary<string, object> Obj()
            {
                var d = new Dictionary<string, object>(); _p++;
                while (true) { Ws(); if (_p >= _s.Length || _s[_p] == '}') { _p++; return d; } string k = Str(); Ws(); _p++; d[k] = Val(); Ws(); if (_p < _s.Length && _s[_p] == ',') _p++; }
            }
            private List<object> Arr()
            {
                var l = new List<object>(); _p++;
                while (true) { Ws(); if (_p >= _s.Length || _s[_p] == ']') { _p++; return l; } l.Add(Val()); Ws(); if (_p < _s.Length && _s[_p] == ',') _p++; }
            }
            private string Str()
            {
                var sb = new StringBuilder(); _p++;
                while (_p < _s.Length) { char c = _s[_p++]; if (c == '"') return sb.ToString(); if (c == '\\' && _p < _s.Length) { char e = _s[_p++]; sb.Append(e == 'n' ? '\n' : e == 'r' ? '\r' : e == 't' ? '\t' : e); } else sb.Append(c); }
                return sb.ToString();
            }
            private object Num()
            {
                int st = _p; while (_p < _s.Length && "0123456789+-.eE".IndexOf(_s[_p]) >= 0) _p++;
                string tok = _s.Substring(st, _p - st);
                return (tok.Contains(".") || tok.Contains("e") || tok.Contains("E")) ? (object)double.Parse(tok, CultureInfo.InvariantCulture) : long.Parse(tok, CultureInfo.InvariantCulture);
            }
        }
    }
}
