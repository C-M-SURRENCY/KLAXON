using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Klaxon.Settings
{
    /// <summary>
    /// Non-destructive runtime URP Post-Processing &amp; Atmosphere controller.
    /// Creates a lower-priority base Volume (priority 10: ACES Tonemapping, subtle cool grey-green
    /// bunker color grading, crisp low-threshold Bloom) and a dynamic Act 3 / Runaway override Volume
    /// (priority 50, blended smoothly by weight) that shifts fog slate-green -> dark crimson haze,
    /// tightens Vignette above 75% heat, and pulses faint Chromatic Aberration on heavy impacts/Runaway.
    /// NEVER mutates any committed URP asset on disk and NEVER overrides user SettingsManager preferences.
    /// </summary>
    public sealed class BunkerAtmosphereController : MonoBehaviour
    {
        [Header("Base Bunker Fog")]
        [SerializeField] private Color baseFogColor = new Color(0.045f, 0.068f, 0.060f, 1f); // tight dark slate-green subterranean haze
        [SerializeField] private Color alertFogColor = new Color(0.24f, 0.04f, 0.04f, 1f);
        [SerializeField] private float baseFogStart = 4.5f;
        [SerializeField] private float baseFogEnd = 24.5f;
        [SerializeField] private float alertFogEnd = 16.5f;

        private Volume _baseVolume;
        private VolumeProfile _baseProfile;
        private Volume _alertVolume;
        private VolumeProfile _alertProfile;
        private ColorAdjustments _alertColorAdjust;
        private Vignette _alertVignette;
        private ChromaticAberration _alertChromatic;

        private float _act3AlertWeight;
        private float _heatPct;
        private float _impactAberrationPulse;
        private float _smoothedAlertWeight;

        public float Act3AlertWeight => _smoothedAlertWeight;

        private void Awake()
        {
            CreateRuntimeVolumes();
            ApplyFog(0f);
        }

        private void OnDestroy()
        {
            if (_baseProfile != null) Destroy(_baseProfile);
            if (_alertProfile != null) Destroy(_alertProfile);
        }

        public void SetAct3AlertWeight(float weight01)
        {
            _act3AlertWeight = Mathf.Clamp01(weight01);
        }

        public void SetHeatLevel(float heatPct)
        {
            _heatPct = Mathf.Clamp(heatPct, 0f, 100f);
        }

        public void TriggerImpactAberrationPulse(float intensity01 = 0.65f)
        {
            _impactAberrationPulse = Mathf.Max(_impactAberrationPulse, Mathf.Clamp01(intensity01));
        }

        public void ResetAtmosphere()
        {
            _act3AlertWeight = 0f;
            _heatPct = 0f;
            _impactAberrationPulse = 0f;
            _smoothedAlertWeight = 0f;
            if (_alertVolume != null) _alertVolume.weight = 0f;
            ApplyFog(0f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _impactAberrationPulse = Mathf.Max(0f, _impactAberrationPulse - dt * 2.2f);

            float heatStress01 = Mathf.Clamp01((_heatPct - 75f) / 25f);
            float targetWeight = Mathf.Clamp01(Mathf.Max(_act3AlertWeight, heatStress01 * 0.55f));
            _smoothedAlertWeight = Mathf.Lerp(_smoothedAlertWeight, targetWeight, Mathf.Clamp01(dt * 3.0f));

            SettingsData sd = SettingsManager.Instance != null ? SettingsManager.Instance.Current : null;
            bool allowVignette = sd == null || sd.vignetteEnabled;
            bool allowChromatic = sd == null || sd.chromaticAberrationEnabled;
            bool reducedFlashes = sd != null && sd.reducedFlashes;

            if (_alertVolume != null)
            {
                _alertVolume.weight = Mathf.Max(_smoothedAlertWeight, _impactAberrationPulse);
            }

            if (_alertColorAdjust != null)
            {
                // Blend subtle crimson grading during Act 3/Runaway without touching postExposure (owned by SettingsManager).
                _alertColorAdjust.colorFilter.Override(Color.Lerp(Color.white, new Color(1.0f, 0.72f, 0.68f, 1f), _smoothedAlertWeight * (reducedFlashes ? 0.55f : 0.9f)));
                _alertColorAdjust.contrast.Override(Mathf.Lerp(8f, 18f, _smoothedAlertWeight));
            }

            if (_alertVignette != null)
            {
                _alertVignette.active = allowVignette && (_smoothedAlertWeight > 0.02f || heatStress01 > 0.02f);
                _alertVignette.intensity.Override(Mathf.Lerp(0.24f, 0.44f, Mathf.Max(heatStress01, _smoothedAlertWeight)));
                _alertVignette.color.Override(Color.Lerp(Color.black, new Color(0.24f, 0.02f, 0.02f, 1f), _smoothedAlertWeight));
            }

            if (_alertChromatic != null)
            {
                float ab = Mathf.Clamp01(_impactAberrationPulse * 0.42f + (reducedFlashes ? 0f : _smoothedAlertWeight * 0.14f));
                _alertChromatic.active = allowChromatic && ab > 0.01f;
                _alertChromatic.intensity.Override(ab);
            }

            ApplyFog(_smoothedAlertWeight);
        }

        private void ApplyFog(float alert01)
        {
            SettingsData sd = SettingsManager.Instance != null ? SettingsManager.Instance.Current : null;
            bool fogEnabled = sd == null || sd.ambientOcclusionFogEnabled;
            RenderSettings.fog = fogEnabled;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Color.Lerp(baseFogColor, alertFogColor, alert01);
            RenderSettings.fogStartDistance = baseFogStart;
            RenderSettings.fogEndDistance = fogEnabled ? Mathf.Lerp(baseFogEnd, alertFogEnd, alert01) : 160f;
        }

        private void CreateRuntimeVolumes()
        {
            // Base bunker grading Volume (priority 10 — BELOW SettingsManager priority 100!).
            GameObject baseGo = new GameObject("RuntimeBunkerBaseVolume");
            baseGo.transform.SetParent(transform, false);
            _baseVolume = baseGo.AddComponent<Volume>();
            _baseVolume.isGlobal = true;
            _baseVolume.priority = 10f;
            _baseVolume.weight = 1f;

            _baseProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _baseProfile.name = "KlaxonBaseAtmosphereProfile";
            _baseVolume.profile = _baseProfile;

            Tonemapping tm = _baseProfile.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.ACES);

            ColorAdjustments ca = _baseProfile.Add<ColorAdjustments>(true);
            ca.colorFilter.Override(new Color(0.94f, 0.99f, 0.96f, 1f)); // cool industrial slate-green
            ca.saturation.Override(-12f);
            ca.contrast.Override(8f);
            // Explicitly do NOT override postExposure here so SettingsManager owns Brightness/Exposure!
            ca.postExposure.overrideState = false;

            Bloom bloom = _baseProfile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.62f);

            // Dynamic Act 3 / Runaway override Volume (priority 50, blended by weight 0..1).
            GameObject alertGo = new GameObject("RuntimeAct3AlertVolume");
            alertGo.transform.SetParent(transform, false);
            _alertVolume = alertGo.AddComponent<Volume>();
            _alertVolume.isGlobal = true;
            _alertVolume.priority = 50f;
            _alertVolume.weight = 0f;

            _alertProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _alertProfile.name = "KlaxonAlertAtmosphereProfile";
            _alertVolume.profile = _alertProfile;

            _alertColorAdjust = _alertProfile.Add<ColorAdjustments>(true);
            _alertColorAdjust.postExposure.overrideState = false;
            _alertVignette = _alertProfile.Add<Vignette>(true);
            _alertVignette.active = false;
            _alertChromatic = _alertProfile.Add<ChromaticAberration>(true);
            _alertChromatic.active = false;
        }
    }
}
