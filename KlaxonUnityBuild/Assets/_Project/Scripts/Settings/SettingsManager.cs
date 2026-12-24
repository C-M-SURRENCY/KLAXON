using System;
using System.IO;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Klaxon.Settings
{
    /// <summary>
    /// Persistent AAA Settings singleton initialized before first scene load.
    /// Atomically persists klaxon_settings.json, applies FOV/Volume/AudioMixer/Input on every sceneLoaded,
    /// NEVER mutates committed source URP asset files on disk (snapshots &amp; restores baselines cleanly),
    /// and exposes colorblind tape symbols + voice/accessibility hooks.
    /// </summary>
    public sealed class SettingsManager : MonoBehaviour
    {
        public const string FileName = "klaxon_settings.json";
        public const string ParamMaster = "MasterVol";
        public const string ParamSfx = "SfxVol";
        public const string ParamAmbient = "AmbientVol";
        public const string ParamSiren = "SirenVol";
        public const string ParamVoice = "VoiceVol";
        public const string ParamUi = "UiVol";

        private static readonly string[] ColorblindSymbols = { "▲", "■", "●", "◆" };

        private static SettingsManager _instance;
        private static bool _hasBaseline;

        // Baseline URP & Quality values restored cleanly on Play exit / quit (zero dirty assets on disk!)
        private static float _baseRenderScale = 1f;
        private static float _baseShadowDistance = 50f;
        private static int _baseShadowCascades = 4;
        private static int _baseTextureMipLimit;
        private static AnisotropicFiltering _baseAniso = AnisotropicFiltering.Enable;
        private static int _baseVSync;
        private static bool _baseFogEnabled;
        private static float _baseFogEnd = 48f;

        private SettingsData _current = new SettingsData();
        private AudioMixer _mixer;
        private InputActionAsset _rebindAsset;
        private readonly System.Collections.Generic.Dictionary<string, string> _cachedKeyLabels = new System.Collections.Generic.Dictionary<string, string>(16);

        // Runtime-only global URP Volume (never touches project asset profiles on disk!)
        private Volume _runtimeVolume;
        private VolumeProfile _runtimeProfile;
        private ColorAdjustments _colorAdjustments;
        private FilmGrain _filmGrain;
        private MotionBlur _motionBlur;
        private ChromaticAberration _chromaticAberration;
        private Vignette _vignette;

        public static SettingsManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    EnsureInitialized();
                }

                return _instance;
            }
        }

        public static string SettingsFilePath => Path.Combine(Application.persistentDataPath, FileName);
        public SettingsData Current => _current;
        public AudioMixer Mixer => _mixer;
        public InputActionAsset ActiveInputAsset => _rebindAsset;

        public static event Action<SettingsData> OnSettingsApplied;
        public static event Action<float, bool> OnVoiceGainChanged; // (gain0to2, isPushToTalk)
        public static event Action<SettingsData> OnVoiceSettingsChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void EnsureInitialized()
        {
            if (_instance != null)
            {
                return;
            }

            CaptureBaselinesOnce();

            GameObject go = new GameObject("[Klaxon_SettingsManager]");
            if (Application.isPlaying)
            {
                DontDestroyOnLoad(go);
            }

            _instance = go.AddComponent<SettingsManager>();
            _instance.InitializeInternal();
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterEditorRestoreHook()
        {
            UnityEditor.EditorApplication.playModeStateChanged -= OnEditorPlayModeChanged;
            UnityEditor.EditorApplication.playModeStateChanged += OnEditorPlayModeChanged;
        }

        private static void OnEditorPlayModeChanged(UnityEditor.PlayModeStateChange change)
        {
            if (change == UnityEditor.PlayModeStateChange.ExitingPlayMode)
            {
                RestoreBaselines();
            }
        }
#endif

        private static void CaptureBaselinesOnce()
        {
            if (_hasBaseline)
            {
                return;
            }

            _hasBaseline = true;
            UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                _baseRenderScale = urp.renderScale;
                _baseShadowDistance = urp.shadowDistance;
                _baseShadowCascades = urp.shadowCascadeCount;
            }

            _baseTextureMipLimit = QualitySettings.globalTextureMipmapLimit;
            _baseAniso = QualitySettings.anisotropicFiltering;
            _baseVSync = QualitySettings.vSyncCount;
            _baseFogEnabled = RenderSettings.fog;
            _baseFogEnd = RenderSettings.fogEndDistance;
        }

        public static void RestoreBaselines()
        {
            if (!_hasBaseline)
            {
                return;
            }

            UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.renderScale = _baseRenderScale;
                urp.shadowDistance = _baseShadowDistance;
                urp.shadowCascadeCount = _baseShadowCascades;
            }

            QualitySettings.globalTextureMipmapLimit = _baseTextureMipLimit;
            QualitySettings.anisotropicFiltering = _baseAniso;
            QualitySettings.vSyncCount = _baseVSync;
            RenderSettings.fog = _baseFogEnabled;
            RenderSettings.fogEndDistance = _baseFogEnd;
            AudioListener.pause = false;
        }

        public static float LinearToDecibels(float value01)
        {
            float clamped = Mathf.Clamp01(value01);
            return clamped <= 0.0001f ? -80f : Mathf.Log10(clamped) * 20f;
        }

        public static string GetTapeSymbolForSlot(int slotOneBased)
        {
            int idx = Mathf.Clamp(slotOneBased - 1, 0, ColorblindSymbols.Length - 1);
            return ColorblindSymbols[idx];
        }

        private void InitializeInternal()
        {
            _mixer = Resources.Load<AudioMixer>("KlaxonMixer");
            CreateRuntimeVolume();
            LoadFromDisk();
            ApplyAll(_current, applyDisplayModeAndRes: false);

            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            if (_runtimeProfile != null)
            {
                Destroy(_runtimeProfile);
            }
        }

        private void OnApplicationQuit()
        {
            RestoreBaselines();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (_current != null && _current.muteWhenUnfocused)
            {
                AudioListener.pause = !hasFocus;
            }
            else
            {
                AudioListener.pause = false;
            }
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ApplySceneOverrides();
            ForceStandardTextGeneratorOnAllUi();
        }

        public void RegisterInputActionAsset(InputActionAsset asset)
        {
            if (asset == null)
            {
                return;
            }

            _rebindAsset = asset;
            _cachedKeyLabels.Clear();
            if (!string.IsNullOrEmpty(_current.bindingOverridesJson))
            {
                try
                {
                    _rebindAsset.LoadBindingOverridesFromJson(_current.bindingOverridesJson);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[KLAXON Settings] Failed to load binding overrides: {ex.Message}");
                }
            }
        }

        public void InvalidateBindingDisplayCache() => _cachedKeyLabels.Clear();

        /// <summary>
        /// Returns a crisp short uppercase display keycap for any Gameplay action (e.g., "E", "G", "X", "F", "SHIFT")
        /// reflecting active SettingsManager binding overrides. Cached to avoid per-frame allocations.
        /// </summary>
        public string GetActionKeyLabel(string actionName, string fallback)
        {
            if (string.IsNullOrEmpty(actionName)) return fallback;
            if (_cachedKeyLabels.TryGetValue(actionName, out string cached)) return cached;

            string result = fallback;
            if (_rebindAsset != null)
            {
                InputActionMap map = _rebindAsset.FindActionMap("Gameplay", false);
                InputAction act = map != null ? map.FindAction(actionName, false) : null;
                if (act != null && act.bindings.Count > 0)
                {
                    string raw = act.GetBindingDisplayString(0, InputBinding.DisplayStringOptions.DontIncludeInteractions);
                    if (!string.IsNullOrEmpty(raw))
                    {
                        result = NormalizeKeycapLabel(raw, fallback);
                    }
                }
            }

            _cachedKeyLabels[actionName] = result;
            return result;
        }

        private static string NormalizeKeycapLabel(string raw, string fallback)
        {
            string s = raw.Trim();
            if (string.IsNullOrEmpty(s)) return fallback;
            if (s.Equals("Left Shift", StringComparison.OrdinalIgnoreCase) || s.Equals("LShift", StringComparison.OrdinalIgnoreCase)) return "Shift";
            if (s.Equals("Left Ctrl", StringComparison.OrdinalIgnoreCase) || s.Equals("LCtrl", StringComparison.OrdinalIgnoreCase)) return "Ctrl";
            if (s.Equals("Left Button", StringComparison.OrdinalIgnoreCase) || s.Equals("LMB", StringComparison.OrdinalIgnoreCase)) return "LMB";
            if (s.Equals("Right Button", StringComparison.OrdinalIgnoreCase) || s.Equals("RMB", StringComparison.OrdinalIgnoreCase)) return "RMB";
            return s.Length <= 2 ? s.ToUpperInvariant() : s;
        }

        public void LoadFromDisk()
        {
            string path = SettingsFilePath;
            if (!File.Exists(path))
            {
                _current = SettingsData.CreateDefaults();
                SaveToDisk();
                return;
            }

            try
            {
                string json = File.ReadAllText(path);
                SettingsData loaded = JsonUtility.FromJson<SettingsData>(json);
                if (loaded == null || loaded.schemaVersion <= 0)
                {
                    _current = SettingsData.CreateDefaults();
                }
                else
                {
                    _current = loaded;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[KLAXON Settings] Corrupt settings JSON, reverting to defaults: {ex.Message}");
                _current = SettingsData.CreateDefaults();
            }
        }

        public void SaveToDisk()
        {
            try
            {
                if (_rebindAsset != null)
                {
                    _current.bindingOverridesJson = _rebindAsset.SaveBindingOverridesAsJson();
                }

                string path = SettingsFilePath;
                string tmpPath = path + ".tmp";
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = JsonUtility.ToJson(_current, true);
                File.WriteAllText(tmpPath, json);
                if (File.Exists(path))
                {
                    File.Replace(tmpPath, path, null);
                }
                else
                {
                    File.Move(tmpPath, path);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[KLAXON Settings] Failed atomic save: {ex.Message}");
            }
        }

        public void ApplyAndSave(SettingsData newData, bool applyDisplayModeAndRes)
        {
            _current = newData.Clone();
            _cachedKeyLabels.Clear();
            ApplyAll(_current, applyDisplayModeAndRes);
            SaveToDisk();
        }

        public void ApplyPreview(SettingsData data, bool applyDisplayModeAndRes = false)
        {
            ApplyAll(data, applyDisplayModeAndRes);
        }

        public void ApplyAll(SettingsData data, bool applyDisplayModeAndRes)
        {
            if (data == null)
            {
                return;
            }

            if (applyDisplayModeAndRes)
            {
                FullScreenMode mode = data.displayMode switch
                {
                    KlaxonDisplayMode.ExclusiveFullScreen => FullScreenMode.ExclusiveFullScreen,
                    KlaxonDisplayMode.Windowed => FullScreenMode.Windowed,
                    _ => FullScreenMode.FullScreenWindow
                };

                RefreshRate rr = new RefreshRate
                {
                    numerator = (uint)Math.Max(1, data.refreshRateNumerator),
                    denominator = (uint)Math.Max(1, data.refreshRateDenominator)
                };

                Screen.SetResolution(Mathf.Max(640, data.resolutionWidth), Mathf.Max(360, data.resolutionHeight), mode, rr);
            }

            // VSync & Target FPS
            QualitySettings.vSyncCount = data.vSync ? 1 : 0;
            Application.targetFrameRate = data.vSync ? -1 : data.frameRateLimit;

            // Texture & Anisotropic
            QualitySettings.globalTextureMipmapLimit = (int)data.textureQuality;
            QualitySettings.anisotropicFiltering = data.anisotropicFiltering switch
            {
                KlaxonAnisotropicMode.Disabled => AnisotropicFiltering.Disable,
                KlaxonAnisotropicMode.ForceEnable => AnisotropicFiltering.ForceEnable,
                _ => AnisotropicFiltering.Enable
            };

            // Safe runtime URP adjustments (restored on Play exit!)
            UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.renderScale = Mathf.Clamp(data.renderScale, 0.50f, 1.00f);
                ApplyShadowQuality(urp, data.shadowQuality);
            }

            // Fog toggle (defer density/color blending to BunkerAtmosphereController when present!)
            if (FindAnyObjectByType<BunkerAtmosphereController>() == null)
            {
                RenderSettings.fog = data.ambientOcclusionFogEnabled ? _baseFogEnabled : false;
                RenderSettings.fogEndDistance = data.ambientOcclusionFogEnabled ? _baseFogEnd : 160f;
            }

            // Runtime global Volume overrides (never mutates committed profile assets!)
            if (_colorAdjustments != null)
            {
                _colorAdjustments.active = true;
                _colorAdjustments.postExposure.Override(Mathf.Clamp(data.brightnessEv, -1.5f, 1.5f));
            }

            if (_filmGrain != null)
            {
                float grain = Mathf.Clamp(data.filmGrainIntensity, 0f, 0.10f);
                _filmGrain.active = grain > 0.0005f;
                _filmGrain.type.Override(FilmGrainLookup.Medium3);
                _filmGrain.intensity.Override(grain);
                _filmGrain.response.Override(0.85f);
            }

            if (_motionBlur != null)
            {
                _motionBlur.active = data.motionBlurEnabled;
                _motionBlur.intensity.Override(data.motionBlurEnabled ? 0.25f : 0f);
            }

            // Hand Vignette & ChromaticAberration intensity control cleanly to BunkerAtmosphereController when enabled;
            // only override to zero when the user explicitly toggles them OFF in Settings.
            if (_chromaticAberration != null)
            {
                _chromaticAberration.active = !data.chromaticAberrationEnabled;
                _chromaticAberration.intensity.Override(0f);
            }

            if (_vignette != null)
            {
                _vignette.active = !data.vignetteEnabled;
                _vignette.intensity.Override(0f);
            }

            // AudioMixer logarithmic dB mapping
            ApplyMixerParam(ParamMaster, data.masterVolume);
            ApplyMixerParam(ParamSfx, data.sfxVolume);
            ApplyMixerParam(ParamAmbient, data.ambientVolume);
            ApplyMixerParam(ParamSiren, data.sirenVolume);
            ApplyMixerParam(ParamVoice, data.voiceVolume);
            ApplyMixerParam(ParamUi, data.uiVolume);
            AudioListener.volume = Mathf.Clamp01(data.masterVolume);

            OnVoiceGainChanged?.Invoke(Mathf.Clamp(data.micInputGain, 0f, 2f), data.voiceMode == KlaxonVoiceMode.PushToTalk);
            OnVoiceSettingsChanged?.Invoke(data);

            // Localization hook
            LocalizationHook.SetLanguage(data.language);

            // Apply camera FOV & AA on active scene camera
            ApplySceneOverrides(data);
            ForceStandardTextGeneratorOnAllUi();

            OnSettingsApplied?.Invoke(data);
        }

        /// <summary>
        /// Workaround for Unity 6.7 LTS Advanced Text Generator SDF atlas corruption on macOS/Metal:
        /// guarantees every active UIDocument root inherits the rock-solid Standard text generator.
        /// </summary>
        public static void ForceStandardTextGeneratorOnAllUi()
        {
            UIDocument[] docs = FindObjectsByType<UIDocument>();
            for (int i = 0; i < docs.Length; i++)
            {
                if (docs[i] != null && docs[i].rootVisualElement != null)
                {
                    docs[i].rootVisualElement.style.unityTextGenerator = TextGeneratorType.Standard;
                }
            }
        }

        private void ApplySceneOverrides(SettingsData data = null)
        {
            data ??= _current;
            if (data == null)
            {
                return;
            }

            Camera cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            cam.fieldOfView = Mathf.Clamp(data.fieldOfViewDeg, 70f, 110f);
            cam.allowHDR = true;

            if (!cam.TryGetComponent(out UniversalAdditionalCameraData urpCam))
            {
                urpCam = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            }

            urpCam.renderPostProcessing = true;
            urpCam.dithering = true;
            urpCam.antialiasing = data.antiAliasing switch
            {
                KlaxonAntiAliasingMode.FXAA => AntialiasingMode.FastApproximateAntialiasing,
                KlaxonAntiAliasingMode.SMAA => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
                _ => AntialiasingMode.None
            };
        }

        private void ApplyMixerParam(string exposedName, float value01)
        {
            if (_mixer == null)
            {
                return;
            }

            _mixer.SetFloat(exposedName, LinearToDecibels(value01));
        }

        private static void ApplyShadowQuality(UniversalRenderPipelineAsset urp, KlaxonShadowQuality q)
        {
            switch (q)
            {
                case KlaxonShadowQuality.Off:
                    urp.shadowDistance = 0f;
                    urp.shadowCascadeCount = 1;
                    break;
                case KlaxonShadowQuality.Low:
                    urp.shadowDistance = 16f;
                    urp.shadowCascadeCount = 1;
                    break;
                case KlaxonShadowQuality.Medium:
                    urp.shadowDistance = 24f;
                    urp.shadowCascadeCount = 2;
                    break;
                case KlaxonShadowQuality.High:
                    urp.shadowDistance = 36f;
                    urp.shadowCascadeCount = 4;
                    break;
                case KlaxonShadowQuality.Ultra:
                    urp.shadowDistance = 50f;
                    urp.shadowCascadeCount = 4;
                    break;
            }
        }

        private void CreateRuntimeVolume()
        {
            GameObject volGo = new GameObject("RuntimeSettingsVolume");
            volGo.transform.SetParent(transform, false);
            _runtimeVolume = volGo.AddComponent<Volume>();
            _runtimeVolume.isGlobal = true;
            _runtimeVolume.priority = 100f;
            _runtimeVolume.weight = 1f;

            _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _runtimeProfile.name = "KlaxonRuntimeSettingsProfile";
            _runtimeVolume.profile = _runtimeProfile;

            _colorAdjustments = _runtimeProfile.Add<ColorAdjustments>(true);
            _filmGrain = _runtimeProfile.Add<FilmGrain>(true);
            _motionBlur = _runtimeProfile.Add<MotionBlur>(true);
            _chromaticAberration = _runtimeProfile.Add<ChromaticAberration>(true);
            _vignette = _runtimeProfile.Add<Vignette>(true);
        }
    }
}
