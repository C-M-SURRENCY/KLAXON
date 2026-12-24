using UnityEngine;
using UnityEngine.InputSystem;

namespace Klaxon.Settings
{
    /// <summary>
    /// Live runtime controller for KLAXON's Soviet Constructivist Cel-Dither &amp; Outline pass.
    /// Supports F4 side-by-side A/B toggle in Play Mode (New Input System) and pushes
    /// StylizedLookConfigSO constants to KlaxonPosterizeDither.mat without mutating the asset permanently.
    /// </summary>
    public sealed class StylizedLookController : MonoBehaviour
    {
        private static readonly int EffectEnabledId = Shader.PropertyToID("_EffectEnabled");
        private static readonly int PosterizeStepsId = Shader.PropertyToID("_PosterizeSteps");
        private static readonly int PosterizeStrengthId = Shader.PropertyToID("_PosterizeStrength");
        private static readonly int BandSharpnessId = Shader.PropertyToID("_BandSharpness");
        private static readonly int DitherStrengthId = Shader.PropertyToID("_DitherStrength");
        private static readonly int RimCrispnessId = Shader.PropertyToID("_RimCrispness");
        private static readonly int DarkAnchorStrengthId = Shader.PropertyToID("_DarkAnchorStrength");
        private static readonly int DeepShadowAnchorId = Shader.PropertyToID("_DeepShadowAnchor");
        private static readonly int OutlineStrengthId = Shader.PropertyToID("_OutlineStrength");
        private static readonly int OutlineDepthThresholdId = Shader.PropertyToID("_OutlineDepthThreshold");
        private static readonly int OutlineNormalThresholdId = Shader.PropertyToID("_OutlineNormalThreshold");
        private static readonly int OutlineFadeStartId = Shader.PropertyToID("_OutlineFadeStart");
        private static readonly int OutlineFadeEndId = Shader.PropertyToID("_OutlineFadeEnd");
        private static readonly int InkColorId = Shader.PropertyToID("_InkColor");

        [SerializeField] private StylizedLookConfigSO config;
        [SerializeField] private Material passMaterial;

        private bool _effectEnabled = true;
        private bool _hasSceneOverride;
        private float _overrideDarkAnchor = 0.24f;
        private float _overridePosterize = 0.46f;
        private Color _overrideShadowColor = new Color(0.11f, 0.105f, 0.10f, 1f);

        public bool EffectEnabled => _effectEnabled;
        public StylizedLookConfigSO Config => config;
        public Material PassMaterial => passMaterial;

        public void SetSceneOverride(float darkAnchorStrength, float posterizeStrength, Color deepShadowColor)
        {
            _hasSceneOverride = true;
            _overrideDarkAnchor = Mathf.Clamp01(darkAnchorStrength);
            _overridePosterize = Mathf.Clamp01(posterizeStrength);
            _overrideShadowColor = deepShadowColor;
            ApplyToMaterial();
        }

        public void ClearSceneOverride()
        {
            _hasSceneOverride = false;
            ApplyToMaterial();
        }

        public void SetReferences(StylizedLookConfigSO cfg, Material mat)
        {
            config = cfg;
            passMaterial = mat;
            _effectEnabled = cfg == null || cfg.enabledByDefault;
            ApplyToMaterial();
        }

        private void Awake()
        {
            if (config != null)
            {
                _effectEnabled = config.enabledByDefault;
            }

            ApplyToMaterial();
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f4Key.wasPressedThisFrame)
            {
                SetEffectEnabled(!_effectEnabled);
            }
        }

        private void OnDisable()
        {
            // Leave material restored to config baseline when exiting Play Mode or leaving Lobby.
            _hasSceneOverride = false;
            if (config != null && passMaterial != null)
            {
                _effectEnabled = config.enabledByDefault;
                ApplyToMaterial();
            }
        }

        public void SetEffectEnabled(bool enabled)
        {
            _effectEnabled = enabled;
            if (passMaterial != null)
            {
                passMaterial.SetFloat(EffectEnabledId, enabled ? 1f : 0f);
            }

            Debug.Log($"[KLAXON StylizedLook] Cel-Dither / Outlines: {(enabled ? "ON" : "OFF")} (F4 toggles)");
        }

        public void ApplyToMaterial()
        {
            if (passMaterial == null)
            {
                return;
            }

            passMaterial.SetFloat(EffectEnabledId, _effectEnabled ? 1f : 0f);
            if (config == null)
            {
                return;
            }

            passMaterial.SetFloat(PosterizeStepsId, Mathf.Clamp(config.posterizeSteps, 4f, 24f));
            passMaterial.SetFloat(PosterizeStrengthId, Mathf.Clamp01(_hasSceneOverride ? _overridePosterize : config.posterizeStrength));
            passMaterial.SetFloat(BandSharpnessId, Mathf.Clamp(config.bandSharpness, 0.02f, 0.30f));
            passMaterial.SetFloat(DitherStrengthId, Mathf.Clamp01(config.ditherStrength));
            passMaterial.SetFloat(RimCrispnessId, Mathf.Clamp(config.rimCrispness, 0f, 0.25f));
            passMaterial.SetFloat(DarkAnchorStrengthId, Mathf.Clamp01(_hasSceneOverride ? _overrideDarkAnchor : config.darkAnchorStrength));
            passMaterial.SetColor(DeepShadowAnchorId, (_hasSceneOverride ? _overrideShadowColor : config.deepShadowAnchorColor).linear);
            passMaterial.SetFloat(OutlineStrengthId, Mathf.Clamp01(config.outlineStrength));
            passMaterial.SetFloat(OutlineDepthThresholdId, Mathf.Clamp(config.outlineDepthThreshold, 0.01f, 0.5f));
            passMaterial.SetFloat(OutlineNormalThresholdId, Mathf.Clamp(config.outlineNormalThreshold, 0.05f, 1.2f));
            passMaterial.SetFloat(OutlineFadeStartId, config.outlineFadeStartM);
            passMaterial.SetFloat(OutlineFadeEndId, config.outlineFadeEndM);
            passMaterial.SetColor(InkColorId, config.inkColor.linear);
        }
    }
}
