using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using RIFT.Audio;
using RIFT.Input;
using RIFT.Settings;

namespace RIFT.UI
{
    /// <summary>
    /// Modern military tabbed Settings Panel (Graphics | Audio | Controls) accessible from both Main Menu and Pause Menu.
    /// Every button and slider actively updates Unity Quality/URP/Display/AudioMixer/Input settings and persists via PlayerPrefs.
    /// </summary>
    public class SettingsMenuUI : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private GraphicsSettingsManager graphicsManager;
        [SerializeField] private PlayerInputHandler inputHandler;

        [Header("Panel & Tabs")]
        [SerializeField] private GameObject settingsRoot;
        [SerializeField] private Button graphicsTabButton;
        [SerializeField] private Button audioTabButton;
        [SerializeField] private Button controlsTabButton;
        [SerializeField] private GameObject graphicsTabPanel;
        [SerializeField] private GameObject audioTabPanel;
        [SerializeField] private GameObject controlsTabPanel;
        [SerializeField] private Button resetDefaultsButton;
        [SerializeField] private Button backButton;

        [Header("Graphics Controls")]
        [SerializeField] private Button presetButton;
        [SerializeField] private Text presetValueText;
        [SerializeField] private Button resolutionButton;
        [SerializeField] private Text resolutionValueText;
        [SerializeField] private Button windowModeButton;
        [SerializeField] private Text windowModeValueText;
        [SerializeField] private Button vsyncButton;
        [SerializeField] private Text vsyncValueText;
        [SerializeField] private Button antiAliasingButton;
        [SerializeField] private Text antiAliasingValueText;
        [SerializeField] private Button shadowQualityButton;
        [SerializeField] private Text shadowQualityValueText;
        [SerializeField] private Button textureQualityButton;
        [SerializeField] private Text textureQualityValueText;
        [SerializeField] private Button postProcessingButton;
        [SerializeField] private Text postProcessingValueText;
        [SerializeField] private Button fpsLimitButton;
        [SerializeField] private Text fpsLimitValueText;
        [SerializeField] private Slider renderScaleSlider;
        [SerializeField] private Text renderScaleValueText;
        [SerializeField] private Slider brightnessSlider;
        [SerializeField] private Text brightnessValueText;

        [Header("Audio Sliders")]
        [SerializeField] private Slider masterVolumeSlider;
        [SerializeField] private Text masterVolumeText;
        [SerializeField] private Slider weaponsVolumeSlider;
        [SerializeField] private Text weaponsVolumeText;
        [SerializeField] private Slider environmentVolumeSlider;
        [SerializeField] private Text environmentVolumeText;
        [SerializeField] private Slider musicVolumeSlider;
        [SerializeField] private Text musicVolumeText;
        [SerializeField] private Slider uiVolumeSlider;
        [SerializeField] private Text uiVolumeText;

        [Header("Input Sliders")]
        [SerializeField] private Slider mouseSensitivitySlider;
        [SerializeField] private Text mouseSensitivityText;
        [SerializeField] private Slider controllerSensitivitySlider;
        [SerializeField] private Text controllerSensitivityText;
        [SerializeField] private Slider deadzoneSlider;
        [SerializeField] private Text deadzoneText;

        private Action _onClosedCallback;

        public bool IsOpen => settingsRoot != null && settingsRoot.activeSelf;

        private void Awake()
        {
            if (graphicsManager == null) graphicsManager = FindAnyObjectByType<GraphicsSettingsManager>();
            if (inputHandler == null) inputHandler = FindAnyObjectByType<PlayerInputHandler>();

            BindTabs();
            BindGraphicsControls();
            BindAudioControls();
            BindInputControls();
        }

        private void Start()
        {
            if (settingsRoot != null) settingsRoot.SetActive(false);
        }

        public void Open(Action onClosed)
        {
            _onClosedCallback = onClosed;
            if (settingsRoot != null) settingsRoot.SetActive(true);
            SelectTab(0);
            RefreshAllUI();

            if (EventSystem.current != null && presetButton != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
                EventSystem.current.SetSelectedGameObject(presetButton.gameObject);
            }
        }

        public void Close()
        {
            if (settingsRoot != null) settingsRoot.SetActive(false);
            Action cb = _onClosedCallback;
            _onClosedCallback = null;
            cb?.Invoke();
        }

        private void SelectTab(int tabIndex)
        {
            if (graphicsTabPanel != null) graphicsTabPanel.SetActive(tabIndex == 0);
            if (audioTabPanel != null) audioTabPanel.SetActive(tabIndex == 1);
            if (controlsTabPanel != null) controlsTabPanel.SetActive(tabIndex == 2);

            SetTabHighlight(graphicsTabButton, tabIndex == 0);
            SetTabHighlight(audioTabButton, tabIndex == 1);
            SetTabHighlight(controlsTabButton, tabIndex == 2);
            RefreshAllUI();
        }

        private static void SetTabHighlight(Button btn, bool active)
        {
            if (btn == null) return;
            var img = btn.GetComponent<Image>();
            if (img != null)
                img.color = active ? new Color(0.96f, 0.56f, 0.12f, 1f) : new Color(0.16f, 0.19f, 0.24f, 1f);
            var txt = btn.GetComponentInChildren<Text>();
            if (txt != null)
                txt.color = active ? Color.black : new Color(0.92f, 0.95f, 0.98f, 1f);
        }

        private void BindTabs()
        {
            if (graphicsTabButton != null) graphicsTabButton.onClick.AddListener(() => { Click(); SelectTab(0); });
            if (audioTabButton != null) audioTabButton.onClick.AddListener(() => { Click(); SelectTab(1); });
            if (controlsTabButton != null) controlsTabButton.onClick.AddListener(() => { Click(); SelectTab(2); });
            if (backButton != null) backButton.onClick.AddListener(() => { Click(); Close(); });
            if (resetDefaultsButton != null)
            {
                resetDefaultsButton.onClick.AddListener(() =>
                {
                    Click();
                    graphicsManager?.ResetToDefaults();
                    RefreshAllUI();
                });
            }
        }

        private void BindGraphicsControls()
        {
            if (presetButton != null)
            {
                presetButton.onClick.AddListener(() =>
                {
                    Click();
                    if (graphicsManager == null) return;
                    int next = ((int)graphicsManager.CurrentPreset + 1) % 4;
                    graphicsManager.ApplyPreset((GraphicsPreset)next);
                    RefreshAllUI();
                });
            }

            if (resolutionButton != null)
            {
                resolutionButton.onClick.AddListener(() =>
                {
                    Click();
                    if (graphicsManager == null || graphicsManager.AvailableResolutions.Count == 0) return;
                    int next = (graphicsManager.ResolutionIndex + 1) % graphicsManager.AvailableResolutions.Count;
                    graphicsManager.SetResolutionIndex(next);
                    RefreshAllUI();
                });
            }

            if (windowModeButton != null)
            {
                windowModeButton.onClick.AddListener(() =>
                {
                    Click();
                    if (graphicsManager == null) return;
                    int next = ((int)graphicsManager.WindowMode + 1) % 3;
                    graphicsManager.SetWindowMode((DisplayWindowMode)next);
                    RefreshAllUI();
                });
            }

            if (vsyncButton != null)
            {
                vsyncButton.onClick.AddListener(() =>
                {
                    Click();
                    if (graphicsManager == null) return;
                    graphicsManager.SetVSync(!graphicsManager.VSyncEnabled);
                    RefreshAllUI();
                });
            }

            if (antiAliasingButton != null)
            {
                antiAliasingButton.onClick.AddListener(() =>
                {
                    Click();
                    if (graphicsManager == null) return;
                    int next = ((int)graphicsManager.AntiAliasing + 1) % 3;
                    graphicsManager.SetAntiAliasing((AntiAliasingOption)next);
                    RefreshAllUI();
                });
            }

            if (shadowQualityButton != null)
            {
                shadowQualityButton.onClick.AddListener(() =>
                {
                    Click();
                    if (graphicsManager == null) return;
                    int next = ((int)graphicsManager.ShadowQuality + 1) % 4;
                    graphicsManager.SetShadowQuality((ShadowQualityOption)next);
                    RefreshAllUI();
                });
            }

            if (textureQualityButton != null)
            {
                textureQualityButton.onClick.AddListener(() =>
                {
                    Click();
                    if (graphicsManager == null) return;
                    int next = ((int)graphicsManager.TextureQuality + 1) % 3;
                    graphicsManager.SetTextureQuality((TextureQualityOption)next);
                    RefreshAllUI();
                });
            }

            if (postProcessingButton != null)
            {
                postProcessingButton.onClick.AddListener(() =>
                {
                    Click();
                    if (graphicsManager == null) return;
                    graphicsManager.SetPostProcessing(!graphicsManager.PostProcessingEnabled);
                    RefreshAllUI();
                });
            }

            if (fpsLimitButton != null)
            {
                fpsLimitButton.onClick.AddListener(() =>
                {
                    Click();
                    if (graphicsManager == null) return;
                    int next = (graphicsManager.FrameRateLimitIndex + 1) % GraphicsSettingsManager.FrameRateOptions.Length;
                    graphicsManager.SetFrameRateLimitIndex(next);
                    RefreshAllUI();
                });
            }

            if (renderScaleSlider != null)
            {
                renderScaleSlider.minValue = 0.50f;
                renderScaleSlider.maxValue = 1.25f;
                renderScaleSlider.onValueChanged.AddListener(v =>
                {
                    graphicsManager?.SetRenderScale(v);
                    if (renderScaleValueText != null) renderScaleValueText.text = $"{Mathf.RoundToInt(v * 100f)}%";
                });
            }

            if (brightnessSlider != null)
            {
                brightnessSlider.minValue = -1.0f;
                brightnessSlider.maxValue = 1.2f;
                brightnessSlider.onValueChanged.AddListener(v =>
                {
                    graphicsManager?.SetBrightness(v);
                    if (brightnessValueText != null) brightnessValueText.text = $"{v:+0.00;-0.00;0.00} EV";
                });
            }
        }

        private void BindAudioControls()
        {
            BindVol(masterVolumeSlider, masterVolumeText, AudioChannel.Master);
            BindVol(weaponsVolumeSlider, weaponsVolumeText, AudioChannel.Weapons);
            BindVol(environmentVolumeSlider, environmentVolumeText, AudioChannel.Environment);
            BindVol(musicVolumeSlider, musicVolumeText, AudioChannel.Music);
            BindVol(uiVolumeSlider, uiVolumeText, AudioChannel.UI);
        }

        private static void BindVol(Slider slider, Text label, AudioChannel channel)
        {
            if (slider == null) return;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.onValueChanged.AddListener(v =>
            {
                AudioManager.Instance?.SetChannelVolume(channel, v);
                if (label != null) label.text = $"{Mathf.RoundToInt(v * 100f)}%";
            });
        }

        private void BindInputControls()
        {
            if (mouseSensitivitySlider != null)
            {
                mouseSensitivitySlider.minValue = 0.05f;
                mouseSensitivitySlider.maxValue = 1.0f;
                mouseSensitivitySlider.onValueChanged.AddListener(v =>
                {
                    if (inputHandler != null) inputHandler.MouseSensitivity = v;
                    if (mouseSensitivityText != null) mouseSensitivityText.text = $"{v:0.00}";
                });
            }

            if (controllerSensitivitySlider != null)
            {
                controllerSensitivitySlider.minValue = 40f;
                controllerSensitivitySlider.maxValue = 320f;
                controllerSensitivitySlider.onValueChanged.AddListener(v =>
                {
                    if (inputHandler != null) inputHandler.ControllerSensitivity = v;
                    if (controllerSensitivityText != null) controllerSensitivityText.text = $"{Mathf.RoundToInt(v)}";
                });
            }

            if (deadzoneSlider != null)
            {
                deadzoneSlider.minValue = 0.05f;
                deadzoneSlider.maxValue = 0.35f;
                deadzoneSlider.onValueChanged.AddListener(v =>
                {
                    if (inputHandler != null) inputHandler.StickDeadzone = v;
                    if (deadzoneText != null) deadzoneText.text = $"{v:0.00}";
                });
            }
        }

        public void RefreshAllUI()
        {
            if (graphicsManager != null)
            {
                if (presetValueText != null) presetValueText.text = graphicsManager.CurrentPreset.ToString().ToUpperInvariant();
                if (resolutionValueText != null) resolutionValueText.text = graphicsManager.GetResolutionLabel(graphicsManager.ResolutionIndex);
                if (windowModeValueText != null) windowModeValueText.text = graphicsManager.WindowMode.ToString().ToUpperInvariant();
                if (vsyncValueText != null) vsyncValueText.text = graphicsManager.VSyncEnabled ? "ON" : "OFF";
                if (antiAliasingValueText != null) antiAliasingValueText.text = graphicsManager.AntiAliasing.ToString().ToUpperInvariant();
                if (shadowQualityValueText != null) shadowQualityValueText.text = graphicsManager.ShadowQuality.ToString().ToUpperInvariant();
                if (textureQualityValueText != null) textureQualityValueText.text = graphicsManager.TextureQuality.ToString().ToUpperInvariant();
                if (postProcessingValueText != null) postProcessingValueText.text = graphicsManager.PostProcessingEnabled ? "ON" : "OFF";
                if (fpsLimitValueText != null) fpsLimitValueText.text = GraphicsSettingsManager.FrameRateLabels[graphicsManager.FrameRateLimitIndex];

                if (renderScaleSlider != null)
                {
                    renderScaleSlider.SetValueWithoutNotify(graphicsManager.RenderScale);
                    if (renderScaleValueText != null) renderScaleValueText.text = $"{Mathf.RoundToInt(graphicsManager.RenderScale * 100f)}%";
                }
                if (brightnessSlider != null)
                {
                    brightnessSlider.SetValueWithoutNotify(graphicsManager.Brightness);
                    if (brightnessValueText != null) brightnessValueText.text = $"{graphicsManager.Brightness:+0.00;-0.00;0.00} EV";
                }
            }

            if (AudioManager.Instance != null)
            {
                SyncVol(masterVolumeSlider, masterVolumeText, AudioChannel.Master);
                SyncVol(weaponsVolumeSlider, weaponsVolumeText, AudioChannel.Weapons);
                SyncVol(environmentVolumeSlider, environmentVolumeText, AudioChannel.Environment);
                SyncVol(musicVolumeSlider, musicVolumeText, AudioChannel.Music);
                SyncVol(uiVolumeSlider, uiVolumeText, AudioChannel.UI);
            }

            if (inputHandler != null)
            {
                if (mouseSensitivitySlider != null)
                {
                    mouseSensitivitySlider.SetValueWithoutNotify(inputHandler.MouseSensitivity);
                    if (mouseSensitivityText != null) mouseSensitivityText.text = $"{inputHandler.MouseSensitivity:0.00}";
                }
                if (controllerSensitivitySlider != null)
                {
                    controllerSensitivitySlider.SetValueWithoutNotify(inputHandler.ControllerSensitivity);
                    if (controllerSensitivityText != null) controllerSensitivityText.text = $"{Mathf.RoundToInt(inputHandler.ControllerSensitivity)}";
                }
                if (deadzoneSlider != null)
                {
                    deadzoneSlider.SetValueWithoutNotify(inputHandler.StickDeadzone);
                    if (deadzoneText != null) deadzoneText.text = $"{inputHandler.StickDeadzone:0.00}";
                }
            }
        }

        private static void SyncVol(Slider slider, Text label, AudioChannel channel)
        {
            if (slider == null || AudioManager.Instance == null) return;
            float v = AudioManager.Instance.GetChannelVolume(channel);
            slider.SetValueWithoutNotify(v);
            if (label != null) label.text = $"{Mathf.RoundToInt(v * 100f)}%";
        }

        private static void Click() => AudioManager.Instance?.PlaySFX("UIClick", 0.78f);
    }
}
