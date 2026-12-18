using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RIFT.Settings
{
    public enum GraphicsPreset { Low = 0, Medium = 1, High = 2, Ultra = 3 }
    public enum DisplayWindowMode { Borderless = 0, Fullscreen = 1, Windowed = 2 }
    public enum AntiAliasingOption { Off = 0, FXAA = 1, SMAA = 2 }
    public enum ShadowQualityOption { Low = 0, Medium = 1, High = 2, Ultra = 3 }
    public enum TextureQualityOption { Low = 0, Medium = 1, High = 2 }

    /// <summary>
    /// Persistent PC Graphics & Display Settings controller wired directly to Unity 6 URP,
    /// Camera post-processing/AA, Volume brightness exposure, QualitySettings, and Screen display APIs.
    /// Every setting actively modifies runtime rendering and persists across restarts via PlayerPrefs.
    /// </summary>
    public class GraphicsSettingsManager : MonoBehaviour
    {
        public static GraphicsSettingsManager Instance { get; private set; }

        [Header("Scene References")]
        [SerializeField] private Camera mainCamera;
        [SerializeField] private Volume globalVolume;

        public GraphicsPreset CurrentPreset { get; private set; } = GraphicsPreset.High;
        public int ResolutionIndex { get; private set; }
        public DisplayWindowMode WindowMode { get; private set; } = DisplayWindowMode.Borderless;
        public bool VSyncEnabled { get; private set; } = true;
        public AntiAliasingOption AntiAliasing { get; private set; } = AntiAliasingOption.FXAA;
        public ShadowQualityOption ShadowQuality { get; private set; } = ShadowQualityOption.High;
        public TextureQualityOption TextureQuality { get; private set; } = TextureQualityOption.High;
        public float RenderScale { get; private set; } = 1.0f;
        public bool PostProcessingEnabled { get; private set; } = true;
        public float Brightness { get; private set; } = 0.15f;
        public int FrameRateLimitIndex { get; private set; } = 4; // Unlimited

        public static readonly int[] FrameRateOptions = { 30, 60, 120, 144, -1 };
        public static readonly string[] FrameRateLabels = { "30 FPS", "60 FPS", "120 FPS", "144 FPS", "UNLIMITED" };

        private readonly List<Vector2Int> _resolutions = new List<Vector2Int>();
        public IReadOnlyList<Vector2Int> AvailableResolutions => _resolutions;

        private const string P = "RIFT_GFX_";

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            if (mainCamera == null) mainCamera = Camera.main;
            if (globalVolume == null) globalVolume = FindAnyObjectByType<Volume>();

            BuildResolutionList();
            LoadPreferences();
            ApplyAll(applyDisplayMode: false); // Avoid jarring resolution blink on editor play start
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void ApplyPreset(GraphicsPreset preset)
        {
            CurrentPreset = preset;
            switch (preset)
            {
                case GraphicsPreset.Low:
                    AntiAliasing = AntiAliasingOption.Off;
                    ShadowQuality = ShadowQualityOption.Low;
                    TextureQuality = TextureQualityOption.Low;
                    RenderScale = 0.75f;
                    PostProcessingEnabled = false;
                    break;
                case GraphicsPreset.Medium:
                    AntiAliasing = AntiAliasingOption.FXAA;
                    ShadowQuality = ShadowQualityOption.Medium;
                    TextureQuality = TextureQualityOption.Medium;
                    RenderScale = 0.90f;
                    PostProcessingEnabled = true;
                    break;
                case GraphicsPreset.High:
                    AntiAliasing = AntiAliasingOption.FXAA;
                    ShadowQuality = ShadowQualityOption.High;
                    TextureQuality = TextureQualityOption.High;
                    RenderScale = 1.00f;
                    PostProcessingEnabled = true;
                    break;
                case GraphicsPreset.Ultra:
                    AntiAliasing = AntiAliasingOption.SMAA;
                    ShadowQuality = ShadowQualityOption.Ultra;
                    TextureQuality = TextureQualityOption.High;
                    RenderScale = 1.15f;
                    PostProcessingEnabled = true;
                    break;
            }
            SavePreferences();
            ApplyAll(applyDisplayMode: false);
        }

        public void SetResolutionIndex(int index)
        {
            if (_resolutions.Count == 0) return;
            ResolutionIndex = Mathf.Clamp(index, 0, _resolutions.Count - 1);
            SavePreferences();
            ApplyDisplay();
        }

        public void SetWindowMode(DisplayWindowMode mode)
        {
            WindowMode = mode;
            SavePreferences();
            ApplyDisplay();
        }

        public void SetVSync(bool enabled)
        {
            VSyncEnabled = enabled;
            SavePreferences();
            ApplyVSyncAndFrameRate();
        }

        public void SetAntiAliasing(AntiAliasingOption aa)
        {
            AntiAliasing = aa;
            SavePreferences();
            ApplyCameraSettings();
        }

        public void SetShadowQuality(ShadowQualityOption quality)
        {
            ShadowQuality = quality;
            SavePreferences();
            ApplyUrpSettings();
        }

        public void SetTextureQuality(TextureQualityOption quality)
        {
            TextureQuality = quality;
            SavePreferences();
            ApplyQualitySettings();
        }

        public void SetRenderScale(float scale)
        {
            RenderScale = Mathf.Clamp(scale, 0.50f, 1.25f);
            SavePreferences();
            ApplyUrpSettings();
        }

        public void SetPostProcessing(bool enabled)
        {
            PostProcessingEnabled = enabled;
            SavePreferences();
            ApplyCameraSettings();
        }

        public void SetBrightness(float exposureEv)
        {
            Brightness = Mathf.Clamp(exposureEv, -1.0f, 1.2f);
            SavePreferences();
            ApplyBrightness();
        }

        public void SetFrameRateLimitIndex(int index)
        {
            FrameRateLimitIndex = Mathf.Clamp(index, 0, FrameRateOptions.Length - 1);
            SavePreferences();
            ApplyVSyncAndFrameRate();
        }

        public void ResetToDefaults()
        {
            WindowMode = DisplayWindowMode.Borderless;
            VSyncEnabled = true;
            Brightness = 0.15f;
            FrameRateLimitIndex = 4;
            if (_resolutions.Count > 0) ResolutionIndex = _resolutions.Count - 1;
            ApplyPreset(GraphicsPreset.High);
            ApplyDisplay();
            ApplyVSyncAndFrameRate();
            ApplyBrightness();
        }

        public string GetResolutionLabel(int idx)
        {
            if (_resolutions.Count == 0) return "1920 x 1080";
            Vector2Int r = _resolutions[Mathf.Clamp(idx, 0, _resolutions.Count - 1)];
            return $"{r.x} x {r.y}";
        }

        public void ApplyAll(bool applyDisplayMode)
        {
            if (applyDisplayMode) ApplyDisplay();
            ApplyVSyncAndFrameRate();
            ApplyQualitySettings();
            ApplyUrpSettings();
            ApplyCameraSettings();
            ApplyBrightness();
        }

        private void ApplyDisplay()
        {
            if (_resolutions.Count == 0) return;
            Vector2Int res = _resolutions[Mathf.Clamp(ResolutionIndex, 0, _resolutions.Count - 1)];
            FullScreenMode mode = WindowMode switch
            {
                DisplayWindowMode.Fullscreen => FullScreenMode.ExclusiveFullScreen,
                DisplayWindowMode.Windowed => FullScreenMode.Windowed,
                _ => FullScreenMode.FullScreenWindow
            };
            Screen.SetResolution(res.x, res.y, mode);
        }

        private void ApplyVSyncAndFrameRate()
        {
            QualitySettings.vSyncCount = VSyncEnabled ? 1 : 0;
            int cap = FrameRateOptions[Mathf.Clamp(FrameRateLimitIndex, 0, FrameRateOptions.Length - 1)];
            Application.targetFrameRate = VSyncEnabled ? -1 : cap;
        }

        private void ApplyQualitySettings()
        {
            // 0 = Full Res, 1 = Half Res, 2 = Quarter Res
            QualitySettings.globalTextureMipmapLimit = TextureQuality switch
            {
                TextureQualityOption.Low => 2,
                TextureQualityOption.Medium => 1,
                _ => 0
            };
        }

        private void ApplyUrpSettings()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) return;

            urp.renderScale = Mathf.Clamp(RenderScale, 0.50f, 1.25f);
            switch (ShadowQuality)
            {
                case ShadowQualityOption.Low:
                    urp.shadowDistance = 24f;
                    urp.shadowCascadeCount = 1;
                    break;
                case ShadowQualityOption.Medium:
                    urp.shadowDistance = 42f;
                    urp.shadowCascadeCount = 2;
                    break;
                case ShadowQualityOption.High:
                    urp.shadowDistance = 65f;
                    urp.shadowCascadeCount = 4;
                    break;
                case ShadowQualityOption.Ultra:
                    urp.shadowDistance = 95f;
                    urp.shadowCascadeCount = 4;
                    break;
            }
        }

        private void ApplyCameraSettings()
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera != null && mainCamera.TryGetComponent(out UniversalAdditionalCameraData camData))
            {
                camData.renderPostProcessing = PostProcessingEnabled;
                switch (AntiAliasing)
                {
                    case AntiAliasingOption.Off:
                        camData.antialiasing = AntialiasingMode.None;
                        break;
                    case AntiAliasingOption.FXAA:
                        camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                        break;
                    case AntiAliasingOption.SMAA:
                        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                        camData.antialiasingQuality = AntialiasingQuality.High;
                        break;
                }
            }

            if (globalVolume != null)
                globalVolume.enabled = PostProcessingEnabled;
        }

        private void ApplyBrightness()
        {
            if (globalVolume == null) return;
            VolumeProfile activeProfile = Application.isPlaying ? globalVolume.profile : globalVolume.sharedProfile;
            if (activeProfile == null) return;
            if (activeProfile.TryGet(out ColorAdjustments colorAdj))
            {
                colorAdj.postExposure.Override(Brightness);
            }
        }

        private void BuildResolutionList()
        {
            _resolutions.Clear();
            var seen = new HashSet<Vector2Int>();
            Resolution[] systemRes = Screen.resolutions;
            if (systemRes != null)
            {
                for (int i = 0; i < systemRes.Length; i++)
                {
                    if (systemRes[i].width < 1024 || systemRes[i].height < 600) continue;
                    var pair = new Vector2Int(systemRes[i].width, systemRes[i].height);
                    if (seen.Add(pair)) _resolutions.Add(pair);
                }
            }

            if (_resolutions.Count == 0)
            {
                _resolutions.Add(new Vector2Int(1280, 720));
                _resolutions.Add(new Vector2Int(1600, 900));
                _resolutions.Add(new Vector2Int(1920, 1080));
                _resolutions.Add(new Vector2Int(2560, 1440));
            }
        }

        private void LoadPreferences()
        {
            CurrentPreset = (GraphicsPreset)PlayerPrefs.GetInt(P + "Preset", (int)GraphicsPreset.High);
            ResolutionIndex = Mathf.Clamp(PlayerPrefs.GetInt(P + "ResIdx", _resolutions.Count - 1), 0, Mathf.Max(0, _resolutions.Count - 1));
            WindowMode = (DisplayWindowMode)PlayerPrefs.GetInt(P + "WinMode", (int)DisplayWindowMode.Borderless);
            VSyncEnabled = PlayerPrefs.GetInt(P + "VSync", 1) == 1;
            AntiAliasing = (AntiAliasingOption)PlayerPrefs.GetInt(P + "AA", (int)AntiAliasingOption.FXAA);
            ShadowQuality = (ShadowQualityOption)PlayerPrefs.GetInt(P + "Shadow", (int)ShadowQualityOption.High);
            TextureQuality = (TextureQualityOption)PlayerPrefs.GetInt(P + "Tex", (int)TextureQualityOption.High);
            RenderScale = Mathf.Clamp(PlayerPrefs.GetFloat(P + "RenderScale", 1.0f), 0.50f, 1.25f);
            PostProcessingEnabled = PlayerPrefs.GetInt(P + "PostFX", 1) == 1;
            Brightness = Mathf.Clamp(PlayerPrefs.GetFloat(P + "Brightness", 0.15f), -1.0f, 1.2f);
            FrameRateLimitIndex = Mathf.Clamp(PlayerPrefs.GetInt(P + "FpsIdx", 4), 0, FrameRateOptions.Length - 1);
        }

        private void SavePreferences()
        {
            PlayerPrefs.SetInt(P + "Preset", (int)CurrentPreset);
            PlayerPrefs.SetInt(P + "ResIdx", ResolutionIndex);
            PlayerPrefs.SetInt(P + "WinMode", (int)WindowMode);
            PlayerPrefs.SetInt(P + "VSync", VSyncEnabled ? 1 : 0);
            PlayerPrefs.SetInt(P + "AA", (int)AntiAliasing);
            PlayerPrefs.SetInt(P + "Shadow", (int)ShadowQuality);
            PlayerPrefs.SetInt(P + "Tex", (int)TextureQuality);
            PlayerPrefs.SetFloat(P + "RenderScale", RenderScale);
            PlayerPrefs.SetInt(P + "PostFX", PostProcessingEnabled ? 1 : 0);
            PlayerPrefs.SetFloat(P + "Brightness", Brightness);
            PlayerPrefs.SetInt(P + "FpsIdx", FrameRateLimitIndex);
            PlayerPrefs.Save();
        }
    }
}
