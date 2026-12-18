using System.IO;
using UnityEditor;
using UnityEngine;

namespace RIFT.Editor
{
    /// <summary>
    /// Generates tileable, high-contrast procedural PBR texture sets (Albedo, Normal, MetallicSmoothness, Occlusion)
    /// for the futuristic industrial combat facility, weapon crates, and brushed armor micro-detail.
    /// </summary>
    public static class RiftPbrTextureGenerator
    {
        public struct PbrMapSet
        {
            public Texture2D albedo;
            public Texture2D normal;
            public Texture2D metallicSmoothness;
            public Texture2D occlusion;
        }

        public static PbrMapSet GenerateConcreteFloor(string folderPath)
        {
            const int size = 512;
            var albedo = new Color[size * size];
            var height = new float[size * size];
            var metal = new float[size * size];
            var smooth = new float[size * size];
            var ao = new float[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int idx = y * size + x;
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float n1 = TileableNoise(u, v, 8f, 11);
                    float n2 = TileableNoise(u, v, 24f, 37);
                    float n3 = TileableNoise(u, v, 64f, 73);
                    float grime = TileableNoise(u, v, 4f, 101);

                    // Industrial concrete slab expansion seams (2x2 grid)
                    float seamX = Mathf.Min(Mathf.Abs((u * 2f) % 1f), 1f - Mathf.Abs((u * 2f) % 1f));
                    float seamY = Mathf.Min(Mathf.Abs((v * 2f) % 1f), 1f - Mathf.Abs((v * 2f) % 1f));
                    float seam = Mathf.Min(seamX, seamY);
                    float groove = 1f - Mathf.SmoothStep(0.008f, 0.022f, seam);

                    float baseVal = 0.21f + (n1 - 0.5f) * 0.08f + (n2 - 0.5f) * 0.045f + (n3 - 0.5f) * 0.025f;
                    baseVal -= grime * 0.055f;
                    baseVal *= (1f - groove * 0.45f);

                    // Subtle cool industrial slate tint with weathered oil patches
                    albedo[idx] = new Color(baseVal * 0.96f, baseVal * 0.99f, baseVal * 1.04f, 1f);
                    height[idx] = Mathf.Clamp01(0.55f + (n1 - 0.5f) * 0.2f + (n2 - 0.5f) * 0.14f + (n3 - 0.5f) * 0.08f - groove * 0.45f);
                    metal[idx] = 0.06f;
                    smooth[idx] = Mathf.Clamp01(0.24f + (1f - grime) * 0.18f + (n2 - 0.5f) * 0.12f - groove * 0.18f);
                    ao[idx] = Mathf.Clamp01(0.95f - groove * 0.48f - grime * 0.14f);
                }
            }

            return SavePbrSet(folderPath, "T_IndustrialConcrete", size, albedo, height, metal, smooth, ao, normalStrength: 2.6f);
        }

        public static PbrMapSet GenerateIndustrialWall(string folderPath)
        {
            const int size = 512;
            var albedo = new Color[size * size];
            var height = new float[size * size];
            var metal = new float[size * size];
            var smooth = new float[size * size];
            var ao = new float[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int idx = y * size + x;
                    float u = x / (float)size;
                    float v = y / (float)size;

                    // Vertical panel seams + horizontal armored ribs
                    float panelX = Mathf.Min((u * 2f) % 1f, 1f - ((u * 2f) % 1f));
                    float panelY = Mathf.Min((v * 2f) % 1f, 1f - ((v * 2f) % 1f));
                    float seam = 1f - Mathf.SmoothStep(0.008f, 0.022f, Mathf.Min(panelX, panelY));

                    float ribWave = Mathf.Sin(v * Mathf.PI * 16f);
                    float rib = Mathf.SmoothStep(0.15f, 0.65f, ribWave) * 0.35f;

                    float brush = TileableNoise(u * 0.5f, v * 3f, 32f, 29);
                    float wear = TileableNoise(u, v, 6f, 53);

                    // Corner rivets along panel seams
                    float rivetX = Mathf.Abs(((u * 2f) % 1f) - 0.06f);
                    float rivetX2 = Mathf.Abs(((u * 2f) % 1f) - 0.94f);
                    float rivetY = Mathf.Abs(((v * 8f) % 1f) - 0.5f);
                    float dRivet = Mathf.Min(Mathf.Sqrt(rivetX * rivetX + rivetY * rivetY * 0.06f), Mathf.Sqrt(rivetX2 * rivetX2 + rivetY * rivetY * 0.06f));
                    float rivet = 1f - Mathf.SmoothStep(0.014f, 0.022f, dRivet);

                    float lum = 0.22f + rib * 0.05f + (brush - 0.5f) * 0.04f - wear * 0.04f + rivet * 0.08f;
                    lum *= (1f - seam * 0.55f);

                    albedo[idx] = new Color(lum * 0.94f, lum * 0.98f, lum * 1.06f, 1f);
                    height[idx] = Mathf.Clamp01(0.45f + rib * 0.35f + rivet * 0.28f + (brush - 0.5f) * 0.05f - seam * 0.42f);
                    metal[idx] = Mathf.Clamp01(0.68f + rivet * 0.22f - wear * 0.15f);
                    smooth[idx] = Mathf.Clamp01(0.42f + (brush - 0.5f) * 0.12f - wear * 0.16f - seam * 0.22f);
                    ao[idx] = Mathf.Clamp01(0.95f - seam * 0.52f - (1f - rib) * 0.10f);
                }
            }

            return SavePbrSet(folderPath, "T_IndustrialSteelWall", size, albedo, height, metal, smooth, ao, normalStrength: 3.4f);
        }

        public static PbrMapSet GenerateMetalGrating(string folderPath)
        {
            const int size = 512;
            var albedo = new Color[size * size];
            var height = new float[size * size];
            var metal = new float[size * size];
            var smooth = new float[size * size];
            var ao = new float[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int idx = y * size + x;
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float gx = Mathf.Abs(((u * 12f) % 1f) - 0.5f);
                    float gy = Mathf.Abs(((v * 12f) % 1f) - 0.5f);
                    bool bar = gx > 0.34f || gy > 0.34f;
                    float wear = TileableNoise(u, v, 10f, 89);

                    float lum = bar ? (0.28f + (wear - 0.5f) * 0.06f) : 0.06f;
                    albedo[idx] = new Color(lum * 0.95f, lum * 0.98f, lum * 1.03f, 1f);
                    height[idx] = bar ? (0.80f + (wear - 0.5f) * 0.06f) : 0.10f;
                    metal[idx] = bar ? 0.85f : 0.25f;
                    smooth[idx] = bar ? Mathf.Clamp01(0.55f - wear * 0.18f) : 0.15f;
                    ao[idx] = bar ? 0.98f : 0.22f;
                }
            }

            return SavePbrSet(folderPath, "T_MetalGrating", size, albedo, height, metal, smooth, ao, normalStrength: 4.0f);
        }

        public static PbrMapSet GenerateHazardStripe(string folderPath)
        {
            const int size = 256;
            var albedo = new Color[size * size];
            var height = new float[size * size];
            var metal = new float[size * size];
            var smooth = new float[size * size];
            var ao = new float[size * size];

            Color graphite = new Color(0.11f, 0.12f, 0.14f, 1f);
            Color warnOrange = new Color(0.76f, 0.42f, 0.08f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int idx = y * size + x;
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float diag = ((u + v) * 4f) % 1f;
                    bool isStripe = diag < 0.48f;
                    float scratch = TileableNoise(u, v, 18f, 131);
                    float grime = TileableNoise(u, v, 5f, 149);

                    Color c = isStripe ? warnOrange : graphite;
                    c = Color.Lerp(c, graphite * 1.15f, grime * 0.30f);
                    if (scratch > 0.78f) c = Color.Lerp(c, new Color(0.45f, 0.47f, 0.50f), 0.35f);

                    albedo[idx] = c;
                    height[idx] = 0.5f + (scratch - 0.5f) * 0.12f;
                    metal[idx] = scratch > 0.78f ? 0.75f : 0.30f;
                    smooth[idx] = Mathf.Clamp01(0.38f - grime * 0.15f);
                    ao[idx] = Mathf.Clamp01(0.92f - grime * 0.18f);
                }
            }

            return SavePbrSet(folderPath, "T_HazardStripe", size, albedo, height, metal, smooth, ao, normalStrength: 1.8f);
        }

        public static PbrMapSet GenerateCrateArmor(string folderPath)
        {
            const int size = 256;
            var albedo = new Color[size * size];
            var height = new float[size * size];
            var metal = new float[size * size];
            var smooth = new float[size * size];
            var ao = new float[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int idx = y * size + x;
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    bool border = edge < 0.10f;
                    float innerBevel = Mathf.SmoothStep(0.08f, 0.14f, edge);
                    float rib = (Mathf.Abs(v - 0.5f) < 0.04f || Mathf.Abs(u - 0.5f) < 0.04f) ? 0.25f : 0f;
                    float noise = TileableNoise(u, v, 14f, 67);

                    float lum = (border ? 0.24f : 0.18f) + rib * 0.08f + (noise - 0.5f) * 0.04f;
                    albedo[idx] = new Color(lum * 0.96f, lum * 1.0f, lum * 1.04f, 1f);
                    height[idx] = Mathf.Clamp01((border ? 0.78f : 0.45f) + rib * 0.30f + (noise - 0.5f) * 0.06f);
                    metal[idx] = border ? 0.80f : 0.58f;
                    smooth[idx] = Mathf.Clamp01(0.44f + (border ? 0.10f : 0f) - noise * 0.12f);
                    ao[idx] = Mathf.Clamp01(0.75f + innerBevel * 0.22f);
                }
            }

            return SavePbrSet(folderPath, "T_CrateArmor", size, albedo, height, metal, smooth, ao, normalStrength: 3.0f);
        }

        public static Texture2D GenerateBrushedMetalNormal(string folderPath)
        {
            const int size = 256;
            var height = new float[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float streak = TileableNoise(u * 0.4f, v * 4.0f, 24f, 211);
                    float grain = TileableNoise(u, v, 48f, 227);
                    height[y * size + x] = streak * 0.7f + grain * 0.3f;
                }
            }

            Directory.CreateDirectory(folderPath);
            string path = $"{folderPath}/T_BrushedMetal_Normal.png";
            WriteNormalMap(path, height, size, 1.4f);
            return ImportTexture(path, isNormal: true, sRGB: false);
        }

        public static PbrMapSet GenerateMultiCamSleeve(string folderPath)
        {
            const int size = 512;
            var albedo = new Color[size * size];
            var height = new float[size * size];
            var metal = new float[size * size];
            var smooth = new float[size * size];
            var ao = new float[size * size];

            Color baseOlive = new Color(0.28f, 0.30f, 0.24f, 1f);
            Color tanPatch = new Color(0.46f, 0.43f, 0.34f, 1f);
            Color darkBrown = new Color(0.18f, 0.17f, 0.14f, 1f);
            Color mutedSlate = new Color(0.22f, 0.25f, 0.22f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int idx = y * size + x;
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float c1 = TileableNoise(u, v, 5f, 301);
                    float c2 = TileableNoise(u + 0.37f, v + 0.19f, 9f, 313);
                    float weave = (((x / 2 + y / 2) & 1) == 0 ? 0.56f : 0.44f);
                    float ripstop = ((x % 12 == 0) || (y % 12 == 0)) ? 0.08f : 0f;

                    Color col = baseOlive;
                    if (c1 > 0.60f) col = tanPatch;
                    else if (c1 < 0.34f) col = darkBrown;
                    if (c2 > 0.66f) col = Color.Lerp(col, mutedSlate, 0.7f);

                    col *= (0.92f + weave * 0.16f - ripstop * 0.4f);
                    col.a = 1f;

                    albedo[idx] = col;
                    height[idx] = Mathf.Clamp01(weave * 0.65f + ripstop * 1.4f + (c2 - 0.5f) * 0.12f);
                    metal[idx] = 0.04f;
                    smooth[idx] = 0.18f;
                    ao[idx] = Mathf.Clamp01(0.92f - ripstop * 0.6f);
                }
            }

            return SavePbrSet(folderPath, "T_MultiCamSleeve", size, albedo, height, metal, smooth, ao, normalStrength: 2.2f);
        }

        public static PbrMapSet GenerateTacticalGlove(string folderPath)
        {
            const int size = 256;
            var albedo = new Color[size * size];
            var height = new float[size * size];
            var metal = new float[size * size];
            var smooth = new float[size * size];
            var ao = new float[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int idx = y * size + x;
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float meshPat = (Mathf.Sin(u * Mathf.PI * 48f) * Mathf.Sin(v * Mathf.PI * 48f)) * 0.5f + 0.5f;
                    float leatherGrain = TileableNoise(u, v, 26f, 401);

                    float lum = 0.36f + (leatherGrain - 0.5f) * 0.08f + (meshPat - 0.5f) * 0.05f;
                    albedo[idx] = new Color(lum * 1.04f, lum * 0.99f, lum * 0.84f, 1f); // Coyote/tan tactical suede
                    height[idx] = Mathf.Clamp01(0.45f + meshPat * 0.35f + (leatherGrain - 0.5f) * 0.2f);
                    metal[idx] = 0.06f;
                    smooth[idx] = Mathf.Clamp01(0.24f + (leatherGrain - 0.5f) * 0.1f);
                    ao[idx] = Mathf.Clamp01(0.84f + meshPat * 0.16f);
                }
            }

            return SavePbrSet(folderPath, "T_TacticalGlove", size, albedo, height, metal, smooth, ao, normalStrength: 2.6f);
        }

        public static PbrMapSet GenerateCarbonKnuckle(string folderPath)
        {
            const int size = 256;
            var albedo = new Color[size * size];
            var height = new float[size * size];
            var metal = new float[size * size];
            var smooth = new float[size * size];
            var ao = new float[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int idx = y * size + x;
                    float u = x / (float)size;
                    float v = y / (float)size;

                    bool twill = (((x / 3) + (y / 3)) & 1) == 0;
                    float scuff = TileableNoise(u, v, 10f, 509);
                    float edgeWear = scuff > 0.72f ? (scuff - 0.72f) * 2.5f : 0f;

                    float baseLum = (twill ? 0.13f : 0.09f) + edgeWear * 0.22f;
                    albedo[idx] = new Color(baseLum * 0.96f, baseLum * 0.98f, baseLum * 1.08f, 1f);
                    height[idx] = Mathf.Clamp01((twill ? 0.62f : 0.42f) - edgeWear * 0.15f);
                    metal[idx] = Mathf.Clamp01(0.55f + edgeWear * 0.3f);
                    smooth[idx] = Mathf.Clamp01(0.68f - edgeWear * 0.32f);
                    ao[idx] = twill ? 0.96f : 0.80f;
                }
            }

            return SavePbrSet(folderPath, "T_CarbonKnuckle", size, albedo, height, metal, smooth, ao, normalStrength: 2.4f);
        }

        private static PbrMapSet SavePbrSet(string folderPath, string baseName, int size, Color[] albedo, float[] height, float[] metal, float[] smooth, float[] ao, float normalStrength)
        {
            Directory.CreateDirectory(folderPath);
            string albPath = $"{folderPath}/{baseName}_Albedo.png";
            string nrmPath = $"{folderPath}/{baseName}_Normal.png";
            string msPath = $"{folderPath}/{baseName}_MetalSmooth.png";
            string aoPath = $"{folderPath}/{baseName}_AO.png";

            // Albedo
            var albTex = new Texture2D(size, size, TextureFormat.RGBA32, false, linear: false);
            albTex.SetPixels(albedo);
            albTex.Apply();
            File.WriteAllBytes(albPath, albTex.EncodeToPNG());
            Object.DestroyImmediate(albTex);

            // Normal
            WriteNormalMap(nrmPath, height, size, normalStrength);

            // MetallicSmoothness (R=Metallic, A=Smoothness) & AO (G=AO)
            var msPixels = new Color32[size * size];
            var aoPixels = new Color32[size * size];
            for (int i = 0; i < size * size; i++)
            {
                byte m = (byte)Mathf.RoundToInt(Mathf.Clamp01(metal[i]) * 255f);
                byte s = (byte)Mathf.RoundToInt(Mathf.Clamp01(smooth[i]) * 255f);
                byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(ao[i]) * 255f);
                msPixels[i] = new Color32(m, m, m, s);
                aoPixels[i] = new Color32(a, a, a, 255);
            }

            var msTex = new Texture2D(size, size, TextureFormat.RGBA32, false, linear: true);
            msTex.SetPixels32(msPixels);
            msTex.Apply();
            File.WriteAllBytes(msPath, msTex.EncodeToPNG());
            Object.DestroyImmediate(msTex);

            var aoTex = new Texture2D(size, size, TextureFormat.RGBA32, false, linear: true);
            aoTex.SetPixels32(aoPixels);
            aoTex.Apply();
            File.WriteAllBytes(aoPath, aoTex.EncodeToPNG());
            Object.DestroyImmediate(aoTex);

            return new PbrMapSet
            {
                albedo = ImportTexture(albPath, isNormal: false, sRGB: true),
                normal = ImportTexture(nrmPath, isNormal: true, sRGB: false),
                metallicSmoothness = ImportTexture(msPath, isNormal: false, sRGB: false),
                occlusion = ImportTexture(aoPath, isNormal: false, sRGB: false)
            };
        }

        private static void WriteNormalMap(string path, float[] height, int size, float strength)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;

                    float dx = (height[y * size + xp] - height[y * size + xm]) * strength;
                    float dy = (height[yp * size + x] - height[ym * size + x]) * strength;

                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    pixels[y * size + x] = new Color32(
                        (byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f),
                        255);
                }
            }

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, linear: true);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static Texture2D ImportTexture(string assetPath, bool isNormal, bool sRGB)
        {
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.sRGBTexture = sRGB;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.anisoLevel = 6;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        // Seamless tileable periodic value noise
        private static float TileableNoise(float u, float v, float period, int seed)
        {
            int p = Mathf.Max(1, Mathf.RoundToInt(period));
            float x = u * p;
            float y = v * p;
            int x0 = Mathf.FloorToInt(x) % p; if (x0 < 0) x0 += p;
            int y0 = Mathf.FloorToInt(y) % p; if (y0 < 0) y0 += p;
            int x1 = (x0 + 1) % p;
            int y1 = (y0 + 1) % p;
            float fx = x - Mathf.Floor(x);
            float fy = y - Mathf.Floor(y);
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);

            float v00 = Hash(x0, y0, seed);
            float v10 = Hash(x1, y0, seed);
            float v01 = Hash(x0, y1, seed);
            float v11 = Hash(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(v00, v10, fx), Mathf.Lerp(v01, v11, fx), fy);
        }

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0x7FFFFFFF) / (float)0x7FFFFFFF;
            }
        }
    }
}
