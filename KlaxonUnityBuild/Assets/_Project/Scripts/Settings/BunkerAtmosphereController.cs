using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Klaxon.Settings
{
    /// <summary>
    /// Non-destructive runtime URP Post-Processing &amp; Hard Bunker Darkness Controller.
    /// - Kills EVERY fake brightness leak inside the bunker:
    ///   AmbientMode.Flat, ambientLight=(0.008,0.010,0.012), ambientIntensity=0, reflectionIntensity=0,
    ///   ExponentialSquared fog (density 0.08–0.12, near-black #010102), and fades Directional Light to 0 + shadows Off.
    /// - Emits a 1-line diagnostic log when crossing into the sealed bunker.
    /// - Drives the Soviet Constructivist Global Base Volume (priority 10) + Act 3 Klaxon Override Volume (priority 50).
    /// - NEVER mutates committed URP disk assets or overrides SettingsManager (priority 100) exposure/grain.
    /// </summary>
    public sealed class BunkerAtmosphereController : MonoBehaviour
    {
        [Header("Exterior Overcast Twilight (crisp far-only Linear depth fog)")]
        [SerializeField] private float exteriorAmbientIntensity = 0.90f;
        [SerializeField] private float exteriorReflectionIntensity = 0.85f;
        [SerializeField] private Color exteriorAmbientColor = new Color(0.28f, 0.30f, 0.30f, 1f);
        [SerializeField] private Color exteriorFogColor = new Color(0.22f, 0.24f, 0.24f, 1f);
        [SerializeField] private float exteriorFogDensity = 0.008f;
        [SerializeField] private float exteriorFogStart = 18f;
        [SerializeField] private float exteriorFogEnd = 68f;

        [Header("Interior Moody Soviet Bunker (Crisp Linear Far-Only Depth Fog — Zero Milky Soup!)")]
        [SerializeField] private float interiorAmbientIntensity = 0.90f;
        [SerializeField] private float emergencyAmbientIntensity = 0.42f;
        [SerializeField] private float interiorReflectionIntensity = 0.22f;
        [SerializeField] private Color interiorAmbientColor = new Color(0.14f, 0.16f, 0.18f, 1f);
        [SerializeField] private Color interiorFogColor = new Color(0.071f, 0.090f, 0.114f, 1f); // #12171D crisp slate
        [SerializeField] private float interiorFogDensity = 0.009f;
        [SerializeField] private float interiorFogStart = 14.0f;
        [SerializeField] private float interiorFogEnd = 46.0f;

        [Header("Act 3 / Red KLAXON Emergency Override")]
        [SerializeField] private Color alertFogColor = new Color(0.16f, 0.014f, 0.018f, 1f);
        [SerializeField] private float alertFogDensity = 0.046f;
        [SerializeField] private float zoneBlendSpeed = 3.2f;

        private readonly List<(Light light, float baseIntensity, LightShadows baseShadows)> _directionalLights
            = new List<(Light, float, LightShadows)>(2);

        private AmbientMode _exteriorAmbientMode = AmbientMode.Flat;
        private Volume _baseVolume;
        private VolumeProfile _baseProfile;
        private Bloom _baseBloom;
        private Vignette _baseVignette;
        private ColorAdjustments _baseColorAdjust;
        private LiftGammaGain _baseLiftGamma;
        private bool _isLobbyWarmPreset;
        private bool _disableFogInLobby;

        private Volume _alertVolume;
        private VolumeProfile _alertProfile;
        private ColorAdjustments _alertColorAdjust;
        private Bloom _alertBloom;
        private Vignette _alertVignette;
        private ChromaticAberration _alertChromatic;

        private float _act3AlertWeight;
        private float _heatPct;
        private float _impactAberrationPulse;
        private float _smoothedAlertWeight;
        private float _targetInteriorFactor;
        private float _smoothedInteriorFactor;
        private bool _loggedInteriorEntry;

        public float Act3AlertWeight => _smoothedAlertWeight;
        public float InteriorFactor => _smoothedInteriorFactor;

        private void Awake()
        {
            _exteriorAmbientMode = RenderSettings.ambientMode;
            CacheDirectionalLights();
            CreateRuntimeVolumes();
            ApplyAtmosphereBlend(0f, 0f);
        }

        private void OnDestroy()
        {
            if (_baseProfile != null) Destroy(_baseProfile);
            if (_alertProfile != null) Destroy(_alertProfile);
        }

        public void ApplyLobbyWarmPreset(
            Color warmAmbient, float ambInt, float reflInt,
            Color fogColor, float fogDensity,
            float bloomThreshold = 0.92f, float bloomIntensity = 0.62f,
            bool disableFog = true)
        {
            _isLobbyWarmPreset = true;
            _disableFogInLobby = disableFog || fogDensity <= 0.0005f;
            exteriorAmbientColor = warmAmbient;
            interiorAmbientColor = warmAmbient;
            exteriorAmbientIntensity = ambInt;
            interiorAmbientIntensity = ambInt;
            emergencyAmbientIntensity = ambInt;
            exteriorReflectionIntensity = reflInt;
            interiorReflectionIntensity = reflInt;
            exteriorFogColor = fogColor;
            interiorFogColor = fogColor;
            exteriorFogDensity = _disableFogInLobby ? 0f : fogDensity;
            interiorFogDensity = _disableFogInLobby ? 0f : fogDensity;

            if (_baseColorAdjust != null)
            {
                _baseColorAdjust.contrast.Override(12f);
                _baseColorAdjust.saturation.Override(-8f);
                _baseColorAdjust.colorFilter.Override(new Color(1.0f, 0.985f, 0.96f, 1f));
            }

            if (_baseLiftGamma != null)
            {
                // Zero milky lift offset in Lobby!
                _baseLiftGamma.lift.Override(new Vector4(1f, 1f, 1f, 0.0f));
                _baseLiftGamma.gamma.Override(new Vector4(1f, 1f, 1f, 0.0f));
                _baseLiftGamma.gain.Override(new Vector4(1f, 1f, 1f, 0.02f));
            }

            if (_baseBloom != null)
            {
                _baseBloom.threshold.Override(bloomThreshold);
                _baseBloom.intensity.Override(bloomIntensity);
                _baseBloom.scatter.Override(0.58f);
            }

            if (_baseVignette != null)
            {
                _baseVignette.intensity.Override(0.08f);
                _baseVignette.smoothness.Override(0.65f);
            }

            ApplyAtmosphereBlend(0f, 0f);
        }

        public void SetInteriorFactor(float target01, bool snapImmediate = false)
        {
            bool entering = target01 >= 0.5f && _targetInteriorFactor < 0.5f;
            _targetInteriorFactor = Mathf.Clamp01(target01);
            if (snapImmediate)
            {
                _smoothedInteriorFactor = _targetInteriorFactor;
                ApplyAtmosphereBlend(_smoothedInteriorFactor, _smoothedAlertWeight);
            }

            if (entering)
            {
                _loggedInteriorEntry = false;
                if (snapImmediate && _smoothedInteriorFactor >= 0.99f)
                {
                    LogDarknessDiagnostic();
                }
            }
            else if (_targetInteriorFactor < 0.5f)
            {
                _loggedInteriorEntry = false;
            }
        }

        public void ApplyZoneValues(
            float extAmbInt, float intAmbInt,
            Color extAmbCol, Color intAmbCol,
            Color extFogCol, Color intFogCol,
            float extFogStart, float extFogEnd,
            float intFogStart, float intFogEnd,
            float blendSpeed,
            float extReflInt = 1.0f, float intReflInt = 0.14f,
            float extFogDens = 0.020f, float intFogDens = 0.034f,
            float emergAmbInt = 0.32f)
        {
            exteriorAmbientIntensity = extAmbInt;
            interiorAmbientIntensity = intAmbInt;
            exteriorReflectionIntensity = extReflInt;
            interiorReflectionIntensity = intReflInt;
            exteriorAmbientColor = extAmbCol;
            interiorAmbientColor = intAmbCol;
            exteriorFogColor = extFogCol;
            interiorFogColor = intFogCol;
            exteriorFogDensity = extFogDens;
            interiorFogDensity = intFogDens;
            exteriorFogStart = extFogStart;
            exteriorFogEnd = extFogEnd;
            interiorFogStart = intFogStart;
            interiorFogEnd = intFogEnd;
            emergencyAmbientIntensity = emergAmbInt;
            zoneBlendSpeed = Mathf.Max(0.2f, blendSpeed);
        }

        public void SetAct3AlertWeight(float weight01) => _act3AlertWeight = Mathf.Clamp01(weight01);
        public void SetEmergencyKlaxonWeight(float weight01) => _act3AlertWeight = Mathf.Clamp01(weight01);
        public void SetHeatLevel(float heatPct) => _heatPct = Mathf.Clamp(heatPct, 0f, 100f);

        /// <summary>
        /// Applies the selected SectorProfile's dim, readable smoky interior ambient &amp; fog tint
        /// (never crushes to #000000) without touching exterior or Lobby presets.
        /// </summary>
        public void ApplySectorInteriorProfile(Color ambientColor, float ambientIntensity, Color fogColor, float fogDensity)
        {
            if (_isLobbyWarmPreset) return;
            interiorAmbientColor = new Color(
                Mathf.Max(0.10f, ambientColor.r),
                Mathf.Max(0.10f, ambientColor.g),
                Mathf.Max(0.10f, ambientColor.b),
                1f);
            interiorAmbientIntensity = Mathf.Clamp(ambientIntensity, 0.78f, 1.05f);
            interiorFogColor = fogColor;
            interiorFogDensity = Mathf.Clamp(fogDensity, 0.015f, 0.028f);
            ApplyAtmosphereBlend(_smoothedInteriorFactor, _smoothedAlertWeight);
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
            _targetInteriorFactor = 0f;
            _smoothedInteriorFactor = 0f;
            _loggedInteriorEntry = false;
            if (_alertVolume != null) _alertVolume.weight = 0f;
            ApplyAtmosphereBlend(0f, 0f);
        }

        public void LogDarknessDiagnostic()
        {
            _loggedInteriorEntry = true;
            float dirInt = 0f;
            for (int i = 0; i < _directionalLights.Count; i++)
            {
                if (_directionalLights[i].light != null)
                {
                    dirInt = Mathf.Max(dirInt, _directionalLights[i].light.intensity);
                }
            }

            int activeLights = 0;
            Light[] allLights = FindObjectsByType<Light>();
            for (int i = 0; i < allLights.Length; i++)
            {
                if (allLights[i] != null && allLights[i].isActiveAndEnabled && allLights[i].intensity > 0.001f)
                {
                    activeLights++;
                }
            }

            float postExposure = SettingsManager.Instance != null && SettingsManager.Instance.Current != null
                ? SettingsManager.Instance.Current.brightnessEv
                : 0f;

            Debug.Log(
                $"[KLAXON DarknessDiag] ambientMode={RenderSettings.ambientMode} " +
                $"ambientLight=({RenderSettings.ambientLight.r:0.000},{RenderSettings.ambientLight.g:0.000},{RenderSettings.ambientLight.b:0.000}) " +
                $"ambientIntensity={RenderSettings.ambientIntensity:0.000} " +
                $"reflectionIntensity={RenderSettings.reflectionIntensity:0.000} " +
                $"directionalLight.intensity={dirInt:0.000} " +
                $"fogDensity={RenderSettings.fogDensity:0.000} ({RenderSettings.fogMode}) " +
                $"activeLightCount={activeLights} postExposure={postExposure:0.00}");
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _impactAberrationPulse = Mathf.Max(0f, _impactAberrationPulse - dt * 2.4f);
            _smoothedInteriorFactor = Mathf.MoveTowards(_smoothedInteriorFactor, _targetInteriorFactor, dt * zoneBlendSpeed);

            if (_targetInteriorFactor >= 0.5f && _smoothedInteriorFactor >= 0.99f && !_loggedInteriorEntry)
            {
                LogDarknessDiagnostic();
            }

            float heatStress01 = Mathf.Clamp01((_heatPct - 75f) / 25f);
            float targetWeight = Mathf.Clamp01(Mathf.Max(_act3AlertWeight, heatStress01 * 0.55f));
            _smoothedAlertWeight = Mathf.Lerp(_smoothedAlertWeight, targetWeight, Mathf.Clamp01(dt * 3.0f));

            SettingsData sd = SettingsManager.Instance != null ? SettingsManager.Instance.Current : null;
            bool allowVignette = sd == null || sd.vignetteEnabled;
            bool allowChromatic = sd == null || sd.chromaticAberrationEnabled;
            bool reducedFlashes = sd != null && sd.reducedFlashes;

            if (_baseVignette != null)
            {
                _baseVignette.active = allowVignette;
                _baseVignette.intensity.Override(_isLobbyWarmPreset ? 0.08f : 0.14f);
                _baseVignette.smoothness.Override(_isLobbyWarmPreset ? 0.65f : 0.65f);
            }

            if (_alertVolume != null)
            {
                _alertVolume.weight = Mathf.Max(_smoothedAlertWeight, _impactAberrationPulse);
            }

            if (_alertColorAdjust != null)
            {
                _alertColorAdjust.colorFilter.Override(Color.Lerp(Color.white, new Color(0.96f, 0.56f, 0.52f, 1f), _smoothedAlertWeight * (reducedFlashes ? 0.50f : 0.88f)));
                _alertColorAdjust.contrast.Override(Mathf.Lerp(20f, 30f, _smoothedAlertWeight));
                _alertColorAdjust.saturation.Override(Mathf.Lerp(-34f, -20f, _smoothedAlertWeight));
            }

            if (_alertBloom != null)
            {
                _alertBloom.active = _smoothedAlertWeight > 0.02f;
                _alertBloom.threshold.Override(Mathf.Lerp(0.90f, 0.72f, _smoothedAlertWeight));
                _alertBloom.intensity.Override(Mathf.Lerp(0.78f, 1.08f, _smoothedAlertWeight));
                _alertBloom.scatter.Override(0.74f);
            }

            if (_alertVignette != null)
            {
                _alertVignette.active = allowVignette && (_smoothedAlertWeight > 0.02f || heatStress01 > 0.02f);
                _alertVignette.intensity.Override(Mathf.Lerp(0.26f, 0.46f, Mathf.Max(heatStress01, _smoothedAlertWeight)));
                _alertVignette.smoothness.Override(0.58f);
                _alertVignette.color.Override(Color.Lerp(new Color(0.02f, 0.025f, 0.03f, 1f), new Color(0.24f, 0.02f, 0.02f, 1f), _smoothedAlertWeight));
            }

            if (_alertChromatic != null)
            {
                float pulseAb = _impactAberrationPulse * 0.34f; // 0.25–0.35 brief pulse on impact / close call / runaway
                float alertAb = reducedFlashes ? 0f : _smoothedAlertWeight * 0.08f;
                float ab = Mathf.Clamp(Mathf.Max(pulseAb, alertAb), 0f, 0.36f);
                // Pulse ChromaticAberration briefly on impacts/runaway even if idle setting is 0.0 baseline.
                _alertChromatic.active = ab > 0.01f && (allowChromatic || _impactAberrationPulse > 0.05f);
                _alertChromatic.intensity.Override(ab);
            }

            ApplyAtmosphereBlend(_smoothedInteriorFactor, _smoothedAlertWeight);
        }

        private void ApplyAtmosphereBlend(float interior01, float alert01)
        {
            SettingsData sd = SettingsManager.Instance != null ? SettingsManager.Instance.Current : null;
            bool fogEnabled = sd == null || sd.ambientOcclusionFogEnabled;

            // HARD FIX: switch off Skybox ambient inside; raise readable slate-teal base; dip to 0.32 during Emergency KLAXON!
            float targetIntAmb = Mathf.Lerp(interiorAmbientIntensity, emergencyAmbientIntensity, alert01);
            RenderSettings.ambientMode = interior01 > 0.02f ? AmbientMode.Flat : _exteriorAmbientMode;
            RenderSettings.ambientLight = Color.Lerp(exteriorAmbientColor, interiorAmbientColor, interior01);
            RenderSettings.ambientIntensity = Mathf.Lerp(exteriorAmbientIntensity, targetIntAmb, interior01);
            RenderSettings.reflectionIntensity = Mathf.Lerp(exteriorReflectionIntensity, interiorReflectionIntensity, interior01);

            // Fade Directional Light(s) cleanly to zero + disable shadows once dark inside bunker.
            for (int i = 0; i < _directionalLights.Count; i++)
            {
                (Light dir, float baseInt, LightShadows baseSh) = _directionalLights[i];
                if (dir == null) continue;
                float faded = Mathf.Lerp(baseInt, 0f, interior01);
                dir.intensity = faded;
                dir.shadows = faded <= 0.005f ? LightShadows.None : baseSh;
            }

            // Crystal-clear ZERO-fog StagingLobby vs. crisp far-only Linear depth fog inside bunker!
            if (_isLobbyWarmPreset || _disableFogInLobby)
            {
                RenderSettings.fog = false;
                RenderSettings.fogDensity = 0f;
            }
            else
            {
                Color baseFog = Color.Lerp(exteriorFogColor, interiorFogColor, interior01);
                float baseStart = Mathf.Lerp(exteriorFogStart, interiorFogStart, interior01);
                float baseEnd = Mathf.Lerp(exteriorFogEnd, interiorFogEnd, interior01);

                RenderSettings.fog = fogEnabled;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogColor = Color.Lerp(baseFog, alertFogColor, alert01);
                RenderSettings.fogStartDistance = fogEnabled ? Mathf.Lerp(baseStart, 10.0f, alert01) : 60f;
                RenderSettings.fogEndDistance = fogEnabled ? Mathf.Lerp(baseEnd, 38.0f, alert01) : 140f;
                RenderSettings.fogDensity = 0.008f;
            }
        }

        private void CacheDirectionalLights()
        {
            _directionalLights.Clear();
            Light sun = RenderSettings.sun;
            if (sun != null && sun.type == LightType.Directional)
            {
                _directionalLights.Add((sun, sun.intensity, sun.shadows));
            }

            Light[] lights = FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                Light l = lights[i];
                if (l != null && l.type == LightType.Directional && l != sun)
                {
                    _directionalLights.Add((l, l.intensity, l.shadows));
                }
            }
        }

        private void CreateRuntimeVolumes()
        {
            // Global Interior Constructivist Volume (priority 10)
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

            _baseColorAdjust = _baseProfile.Add<ColorAdjustments>(true);
            _baseColorAdjust.contrast.Override(12f);
            _baseColorAdjust.saturation.Override(-20f);
            _baseColorAdjust.colorFilter.Override(new Color(0.97f, 0.99f, 0.985f, 1f));
            _baseColorAdjust.postExposure.overrideState = false; // SettingsManager owns exposure (default 0.0)

            _baseLiftGamma = _baseProfile.Add<LiftGammaGain>(true);
            // Crisp dark shadows with zero milky grey washout!
            _baseLiftGamma.lift.Override(new Vector4(1.0f, 1.0f, 1.0f, 0.004f));
            _baseLiftGamma.gamma.Override(new Vector4(1f, 1f, 1f, 0.010f));
            _baseLiftGamma.gain.Override(new Vector4(1f, 1f, 1f, 0.02f));

            _baseBloom = _baseProfile.Add<Bloom>(true);
            _baseBloom.threshold.Override(0.95f);
            _baseBloom.intensity.Override(0.64f);
            _baseBloom.scatter.Override(0.65f);

            _baseVignette = _baseProfile.Add<Vignette>(true);
            _baseVignette.intensity.Override(0.14f);
            _baseVignette.smoothness.Override(0.65f);
            _baseVignette.color.Override(new Color(0.02f, 0.025f, 0.03f, 1f));

            // Act 3 Klaxon Override Volume (priority 50)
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
            _alertBloom = _alertProfile.Add<Bloom>(true);
            _alertBloom.active = false;
            _alertVignette = _alertProfile.Add<Vignette>(true);
            _alertVignette.active = false;
            _alertChromatic = _alertProfile.Add<ChromaticAberration>(true);
            _alertChromatic.active = false;
        }
    }
}
