using Klaxon.Core;
using Klaxon.Networking;
using UnityEngine;

namespace Klaxon.BombDolly
{
    /// <summary>
    /// Diegetic brutalist Soviet analog instrument box mounted between the rear push handles,
    /// readable directly in first-person while hauling the bomb dolly:
    /// - Rotating needle Heat gauge (olive/green -> amber -> redline)
    /// - 3 physical glass Integrity bulbs (flicker/shatter dark per tier)
    /// - Coolant / Steam pressure tube bar (pulses cyan-white on water pour / patch)
    /// - Recessed red warning dome lamp (faster >75%, strobes during Runaway)
    /// Driven live from either solo BombDollyController or synced NetworkBombDolly.
    /// </summary>
    public sealed class DiegeticHandlebarPanel : MonoBehaviour
    {
        [Header("Data Sources (either solo or networked)")]
        [SerializeField] private BombDollyController localDolly;
        [SerializeField] private NetworkBombDolly networkDolly;

        [Header("Instrument Parts")]
        [SerializeField] private Transform heatNeedlePivot;
        [SerializeField] private Renderer[] integrityBulbs = new Renderer[3];
        [SerializeField] private Transform coolantBarFill;
        [SerializeField] private Renderer coolantBarRenderer;
        [SerializeField] private Renderer warningDomeRenderer;
        [SerializeField] private Light warningDomeLight;
        [SerializeField] private Renderer inspectionWindowRenderer;
        [SerializeField] private Light inspectionWindowLight;
        [SerializeField] private Renderer[] seamVentRenderers;
        [SerializeField] private Transform casingTrembleTarget;

        [Header("Needle Sweep")]
        [SerializeField] private float needleMinAngleDeg = 72f;   // 0% heat (left / green)
        [SerializeField] private float needleMaxAngleDeg = -72f;  // 100% heat (right / redline)

        private float _displayedHeat;
        private SecondOrderDynamicsFloat _needleDyn;
        private bool _needleStuck;
        private float _stuckHeatValue;
        private float _stuckFlickTimer;
        private float _lastSeenSnapDeg;
        private float _netCoolantPulse;
        private MaterialPropertyBlock _mpb;
        private Vector3 _casingBaseLocalPos;
        private bool _casingBaseCached;
        private ParticleSystem _heatSteamPs;
        private ParticleSystem _overheatSparkPs;
        private float _heatSteamEmitAccum;
        private float _overheatSparkTimer;
        private AudioSource _geigerTickSrc;
        private AudioClip _geigerTickClip;
        private float _geigerTickTimer;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public bool IsNeedleStuck => _needleStuck;

        /// <summary>
        /// Called by [V] Crew Micro-Ritual ("Tap the Glass"): clears analog needle friction stickiness,
        /// delivers a spring flick impulse, and briefly stabilizes chatter!
        /// </summary>
        public void TapGlass()
        {
            _needleStuck = false;
            _stuckFlickTimer = 0.45f;
            _needleDyn.AddImpulse(UnityEngine.Random.Range(42f, 68f) * (UnityEngine.Random.value > 0.5f ? 1f : -1f));
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            _needleDyn = new SecondOrderDynamicsFloat(3.4f, 0.62f, 1.2f, GameConstants.BOMB_HEAT_START);
            if (localDolly == null) localDolly = GetComponentInParent<BombDollyController>();
            if (networkDolly == null) networkDolly = GetComponentInParent<NetworkBombDolly>();
            if (casingTrembleTarget != null) { _casingBaseLocalPos = casingTrembleTarget.localPosition; _casingBaseCached = true; }
            EnsureHeatCoreVfxAndGeiger();
        }

        private void OnDestroy()
        {
            if (_geigerTickClip != null) Destroy(_geigerTickClip);
        }

        private void OnEnable()
        {
            if (networkDolly != null)
            {
                networkDolly.OnSteamCloudEvent += HandleNetSteamPulse;
            }
        }

        private void OnDisable()
        {
            if (networkDolly != null)
            {
                networkDolly.OnSteamCloudEvent -= HandleNetSteamPulse;
            }
        }

        public void ConfigureParts(
            BombDollyController dolly,
            NetworkBombDolly netDolly,
            Transform needlePivot,
            Renderer[] bulbs,
            Transform coolantFill,
            Renderer coolantRend,
            Renderer domeRend,
            Light domeLight,
            Renderer inspectRend = null,
            Light inspectLight = null,
            Renderer[] seamRends = null,
            Transform trembleTarget = null)
        {
            localDolly = dolly;
            networkDolly = netDolly;
            heatNeedlePivot = needlePivot;
            integrityBulbs = bulbs;
            coolantBarFill = coolantFill;
            coolantBarRenderer = coolantRend;
            warningDomeRenderer = domeRend;
            warningDomeLight = domeLight;
            inspectionWindowRenderer = inspectRend;
            inspectionWindowLight = inspectLight;
            seamVentRenderers = seamRends;
            casingTrembleTarget = trembleTarget;
        }

        private void HandleNetSteamPulse(Vector3 _, float __)
        {
            _netCoolantPulse = 1f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            float targetHeat = GameConstants.BOMB_HEAT_START;
            IntegrityTier tier = IntegrityTier.Tier0_Nominal;
            bool isRunaway = false;
            float coolant01 = 0f;
            float flare01 = 0f;
            float needleSnapDeg = 0f;
            bool crackFlicker = false;

            if (networkDolly != null && networkDolly.IsSpawned)
            {
                targetHeat = networkDolly.BombHeat.Value;
                tier = networkDolly.IntegrityTier.Value;
                isRunaway = networkDolly.State.Value == DollyState.Runaway;
                _netCoolantPulse = Mathf.Max(0f, _netCoolantPulse - dt * 0.25f);
                coolant01 = _netCoolantPulse;
            }
            else if (localDolly != null)
            {
                targetHeat = localDolly.HeatPct;
                tier = localDolly.Tier;
                isRunaway = localDolly.State == DollyState.Runaway;
                coolant01 = localDolly.CoolantPulse01;
                flare01 = localDolly.ImpactFlare01;
                needleSnapDeg = localDolly.NeedleSnapDeg;
                crackFlicker = localDolly.TierCrackFlickerTimer > 0f;
            }

            // Needle friction stickiness: sharp bumps above 45% heat can briefly jam the glass needle until >6% shift or [V] Tap Glass!
            if (needleSnapDeg > 14f && _lastSeenSnapDeg <= 14f && targetHeat > 45f && !isRunaway && !_needleStuck)
            {
                if (UnityEngine.Random.value < 0.35f)
                {
                    _needleStuck = true;
                    _stuckHeatValue = _displayedHeat;
                }
            }
            _lastSeenSnapDeg = needleSnapDeg;

            if (_needleStuck && (isRunaway || Mathf.Abs(targetHeat - _stuckHeatValue) > 6.5f))
            {
                _needleStuck = false;
            }

            if (_stuckFlickTimer > 0f) _stuckFlickTimer = Mathf.Max(0f, _stuckFlickTimer - dt);

            // Second-Order Dynamics analog heat needle (micro-flutter + mechanical snap overshoot on bumps!)
            float effectiveHeat = _needleStuck ? _stuckHeatValue : targetHeat;
            _displayedHeat = _needleDyn.Update(dt, effectiveHeat);
            float heat01 = Mathf.Clamp01(_displayedHeat / 100f);
            float jitter = isRunaway
                ? Mathf.Sin(Time.time * 47f) * 6.5f
                : (_stuckFlickTimer > 0f
                    ? Mathf.Sin(Time.time * 52f) * 3.5f * (_stuckFlickTimer / 0.45f)
                    : (_needleStuck ? 0f : (heat01 > 0.72f ? Mathf.Sin(Time.time * 26f) * 2.2f : 0f)));

            if (heatNeedlePivot != null)
            {
                // Snap clockwise (negative Z) toward redline when jolted!
                float angle = Mathf.Lerp(needleMinAngleDeg, needleMaxAngleDeg, heat01) - (_needleStuck ? 0f : needleSnapDeg) + jitter;
                heatNeedlePivot.localRotation = Quaternion.Euler(0f, 0f, angle);
            }

            UpdateIntegrityBulbs(tier, crackFlicker);
            UpdateCoolantBar(coolant01, heat01);
            UpdateWarningDome(heat01, tier, isRunaway, flare01);
            UpdateInspectionWindow(heat01, isRunaway, flare01);
            UpdateAliveBombCore(heat01, isRunaway, flare01, dt);
        }

        private void UpdateAliveBombCore(float heat01, bool isRunaway, float flare01, float dt)
        {
            // 1. Heat-scaled glowing seam vents: 0% dark steel -> 65% faint amber shimmer -> 85%+ molten orange-red core glow!
            if (seamVentRenderers != null && seamVentRenderers.Length > 0)
            {
                float seamHeat = Mathf.InverseLerp(0.55f, 0.92f, heat01);
                if (isRunaway) seamHeat = 1f;
                float pulse = 0.72f + 0.28f * Mathf.Sin(Time.time * Mathf.Lerp(4f, 24f, seamHeat));
                Color darkSteel = new Color(0.11f, 0.12f, 0.12f, 1f);
                Color amber = new Color(1.0f, 0.66f, 0.17f, 1f);
                Color molten = new Color(1.0f, 0.14f, 0.09f, 1f);
                Color col = seamHeat <= 0.01f
                    ? darkSteel
                    : seamHeat < 0.60f
                        ? Color.Lerp(darkSteel, amber, seamHeat / 0.60f)
                        : Color.Lerp(amber, molten, (seamHeat - 0.60f) / 0.40f);
                float em = seamHeat <= 0.01f ? 0f : Mathf.Lerp(0.4f, isRunaway ? 6.2f : 4.2f, seamHeat) * pulse + flare01 * 2.5f;
                for (int i = 0; i < seamVentRenderers.Length; i++)
                {
                    if (seamVentRenderers[i] != null) ApplyEmission(seamVentRenderers[i], col, em);
                }
            }

            // 2. Rising wispy heat-shimmer / steam curls above 60% heat (uses saved URP SteamPuff asset!)
            if (_heatSteamPs != null && (heat01 >= 0.60f || isRunaway))
            {
                float rate = isRunaway ? 26f : Mathf.Lerp(3f, 16f, Mathf.InverseLerp(0.60f, 0.95f, heat01));
                _heatSteamEmitAccum += rate * dt;
                if (_heatSteamEmitAccum >= 1f)
                {
                    int n = Mathf.Min(6, (int)_heatSteamEmitAccum);
                    _heatSteamEmitAccum -= n;
                    _heatSteamPs.Emit(n);
                }
            }

            // 2b. Electrical overheat spark arcs above 80% heat or Runaway (saved URP ImpactSparks asset!)
            if (_overheatSparkPs != null && (heat01 >= 0.80f || isRunaway))
            {
                _overheatSparkTimer -= dt;
                if (_overheatSparkTimer <= 0f)
                {
                    float t01 = isRunaway ? 1f : Mathf.InverseLerp(0.80f, 1.0f, heat01);
                    _overheatSparkTimer = Mathf.Lerp(1.35f, 0.22f, t01) * Random.Range(0.65f, 1.45f);
                    _overheatSparkPs.Emit(isRunaway ? 12 : Random.Range(4, 9));
                }
            }

            // 3. Subtle chassis/casing tremble above 85% heat!
            if (casingTrembleTarget != null)
            {
                if (!_casingBaseCached) { _casingBaseLocalPos = casingTrembleTarget.localPosition; _casingBaseCached = true; }
                if (heat01 >= 0.85f || isRunaway)
                {
                    float amp = isRunaway ? 0.014f : Mathf.Lerp(0.002f, 0.0085f, Mathf.InverseLerp(0.85f, 1.0f, heat01));
                    casingTrembleTarget.localPosition = _casingBaseLocalPos + new Vector3(
                        Mathf.Sin(Time.time * 68f) * amp,
                        Mathf.Cos(Time.time * 83f) * amp * 0.7f,
                        Mathf.Sin(Time.time * 54f) * amp * 0.5f);
                }
                else
                {
                    casingTrembleTarget.localPosition = Vector3.Lerp(casingTrembleTarget.localPosition, _casingBaseLocalPos, dt * 12f);
                }
            }

            // 4. Heat-scaled rapid Geiger crackling ticks (routed cleanly through KlaxonMixer.SFX!)
            if (_geigerTickSrc != null && _geigerTickClip != null && (heat01 >= 0.40f || isRunaway))
            {
                _geigerTickTimer -= dt;
                if (_geigerTickTimer <= 0f)
                {
                    float t01 = isRunaway ? 1f : Mathf.InverseLerp(0.40f, 0.98f, heat01);
                    _geigerTickTimer = Mathf.Lerp(0.62f, 0.045f, t01 * t01) * Random.Range(0.70f, 1.35f);
                    _geigerTickSrc.pitch = Random.Range(0.92f, 1.34f);
                    _geigerTickSrc.PlayOneShot(_geigerTickClip, Mathf.Lerp(0.10f, 0.52f, t01));
                }
            }
        }

        private void EnsureHeatCoreVfxAndGeiger()
        {
            Transform host = casingTrembleTarget != null ? casingTrembleTarget : transform;
            GameObject psGo = new GameObject("BombHeatSteamCurls");
            psGo.transform.SetParent(host, false);
            psGo.transform.localPosition = new Vector3(0f, 0.36f, 0f);
            _heatSteamPs = psGo.AddComponent<ParticleSystem>();
            var main = _heatSteamPs.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 48;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.75f, 1.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.32f, 0.78f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.34f);
            main.startColor = new Color(0.92f, 0.88f, 0.82f, 0.28f);
            main.gravityModifier = -0.14f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = _heatSteamPs.emission;
            em.enabled = false;
            var sh = _heatSteamPs.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(0.48f, 0.08f, 0.76f);
            if (KlaxonVfxMaterials.SteamPuff != null)
            {
                psGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = KlaxonVfxMaterials.SteamPuff;
            }

            GameObject sparkGo = new GameObject("BombOverheatSparks");
            sparkGo.transform.SetParent(host, false);
            sparkGo.transform.localPosition = new Vector3(0f, 0.34f, 0.18f);
            _overheatSparkPs = sparkGo.AddComponent<ParticleSystem>();
            var sm = _overheatSparkPs.main;
            sm.playOnAwake = false;
            sm.loop = false;
            sm.maxParticles = 32;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.38f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.6f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.020f, 0.045f);
            sm.startColor = new Color(1.0f, 0.78f, 0.26f, 1.0f);
            sm.gravityModifier = 1.5f;
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            var sem = _overheatSparkPs.emission;
            sem.enabled = false;
            var ssh = _overheatSparkPs.shape;
            ssh.shapeType = ParticleSystemShapeType.Cone;
            ssh.angle = 48f;
            ssh.radius = 0.22f;
            if (KlaxonVfxMaterials.ImpactSparks != null)
            {
                sparkGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = KlaxonVfxMaterials.ImpactSparks;
            }

            _geigerTickSrc = gameObject.AddComponent<AudioSource>();
            _geigerTickSrc.playOnAwake = false;
            _geigerTickSrc.spatialBlend = 1.0f;
            _geigerTickSrc.minDistance = 1.4f;
            _geigerTickSrc.maxDistance = 11.0f;
            KlaxonAudioGroups.Route(_geigerTickSrc, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            int len = (int)(sr * 0.018f);
            float[] buf = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                buf[i] = Mathf.Clamp(Mathf.Sin(t * Mathf.PI * 2f * 3400f) * Mathf.Exp(-t * 280f) * 0.85f, -1f, 1f);
            }
            _geigerTickClip = AudioClip.Create("BombCore_GeigerTick", len, 1, sr, false);
            _geigerTickClip.SetData(buf, 0);
        }

        private void UpdateIntegrityBulbs(IntegrityTier tier, bool crackFlicker)
        {
            if (integrityBulbs == null) return;
            for (int i = 0; i < integrityBulbs.Length; i++)
            {
                Renderer r = integrityBulbs[i];
                if (r == null) continue;

                // Bulb 0 = Tier 2 (last remaining), Bulb 1 = Tier 1, Bulb 2 = Tier 0 (first to shatter dark)
                bool intact;
                bool flickering = false;
                if (tier == IntegrityTier.Detonated)
                {
                    intact = false;
                }
                else if (tier == IntegrityTier.Runaway)
                {
                    intact = false;
                    flickering = i == 0 && Mathf.Sin(Time.time * 38f) > 0.1f;
                }
                else if (tier == IntegrityTier.Tier2_Critical)
                {
                    intact = i == 0;
                    flickering = i == 1 && Mathf.Sin(Time.time * 21f) > 0.5f;
                }
                else if (tier == IntegrityTier.Tier1_Elevated)
                {
                    intact = i <= 1;
                    flickering = i == 2 && Mathf.Sin(Time.time * 18f) > 0.7f;
                }
                else
                {
                    intact = true;
                }

                Color col;
                float em;
                if (intact)
                {
                    bool stutter = crackFlicker && Mathf.Sin(Time.time * 42f + i * 2.3f) > 0.45f;
                    col = i == 0 && tier == IntegrityTier.Tier2_Critical
                        ? new Color(1f, 0.25f, 0.12f, 1f)
                        : new Color(0.95f, 0.76f, 0.24f, 1f);
                    em = stutter ? 0.25f : 2.1f;
                }
                else if (flickering)
                {
                    col = new Color(1f, 0.36f, 0.10f, 1f);
                    em = 1.8f;
                }
                else
                {
                    col = new Color(0.11f, 0.11f, 0.10f, 1f);
                    em = 0f;
                }

                ApplyEmission(r, col, em);
            }
        }

        private void UpdateCoolantBar(float coolant01, float heat01)
        {
            float baseLevel = Mathf.Clamp01(0.18f + (1f - heat01) * 0.22f + coolant01 * 0.60f);
            float pulse = coolant01 > 0.05f ? (0.85f + 0.15f * Mathf.Sin(Time.time * 14f)) : 1f;
            float finalScaleX = Mathf.Clamp(baseLevel * pulse, 0.06f, 1f);

            if (coolantBarFill != null)
            {
                Vector3 s = coolantBarFill.localScale;
                s.x = finalScaleX;
                coolantBarFill.localScale = s;
            }

            if (coolantBarRenderer != null)
            {
                Color c = coolant01 > 0.05f
                    ? Color.Lerp(new Color(0.18f, 0.78f, 0.90f, 1f), new Color(0.75f, 0.96f, 1f, 1f), coolant01)
                    : new Color(0.20f, 0.52f, 0.58f, 1f);
                ApplyEmission(coolantBarRenderer, c, coolant01 > 0.05f ? 2.6f : 0.6f);
            }
        }

        private void UpdateWarningDome(float heat01, IntegrityTier tier, bool isRunaway, float flare01)
        {
            Color c;
            float em;
            if (tier == IntegrityTier.Detonated)
            {
                c = new Color(0.12f, 0.10f, 0.10f, 1f);
                em = 0f;
            }
            else if (isRunaway)
            {
                bool on = Mathf.Sin(Time.time * 36f) > 0f;
                c = on ? new Color(1f, 0.08f, 0.06f, 1f) : new Color(0.24f, 0.02f, 0.02f, 1f);
                em = on ? 6.2f : 0.2f;
            }
            else if (flare01 > 0.05f)
            {
                c = Color.Lerp(new Color(1f, 0.45f, 0.08f, 1f), new Color(1f, 0.10f, 0.06f, 1f), flare01);
                em = Mathf.Lerp(1.2f, 6.5f, flare01);
            }
            else if (heat01 >= 0.75f || tier == IntegrityTier.Tier2_Critical)
            {
                float speed = Mathf.Lerp(10f, 22f, Mathf.Clamp01((heat01 - 0.75f) / 0.25f));
                float pulse = Mathf.Sin(Time.time * speed) > 0f ? 1f : 0.15f;
                c = new Color(1f, 0.14f, 0.09f, 1f) * pulse;
                em = 4.2f * pulse;
            }
            else if (heat01 >= 0.45f)
            {
                float pulse = 0.4f + 0.6f * (0.5f + 0.5f * Mathf.Sin(Time.time * 4.5f));
                c = new Color(1f, 0.52f, 0.10f, 1f) * pulse;
                em = 1.6f * pulse;
            }
            else
            {
                c = new Color(0.32f, 0.10f, 0.08f, 1f);
                em = 0.18f;
            }

            if (warningDomeRenderer != null)
            {
                ApplyEmission(warningDomeRenderer, c, em);
            }

            if (warningDomeLight != null)
            {
                warningDomeLight.color = c;
                warningDomeLight.intensity = em * 0.42f;
            }
        }

        private void UpdateInspectionWindow(float heat01, bool isRunaway, float flare01)
        {
            Color col = isRunaway
                ? Color.Lerp(new Color(1f, 0.18f, 0.08f, 1f), new Color(1f, 0.85f, 0.65f, 1f), 0.5f + 0.5f * Mathf.Sin(Time.time * 32f))
                : heat01 < 0.45f
                    ? Color.Lerp(new Color(0.18f, 0.88f, 0.55f, 1f), new Color(0.95f, 0.76f, 0.22f, 1f), heat01 / 0.45f)
                    : Color.Lerp(new Color(0.95f, 0.76f, 0.22f, 1f), new Color(1f, 0.18f, 0.08f, 1f), (heat01 - 0.45f) / 0.55f);
            if (!isRunaway && flare01 > 0.05f)
            {
                col = Color.Lerp(col, new Color(1f, 0.22f, 0.06f, 1f), flare01 * 0.85f);
            }

            float em = isRunaway ? 6.0f : Mathf.Lerp(1.1f, 3.8f, heat01) + flare01 * 4.5f;

            if (inspectionWindowRenderer != null)
            {
                ApplyEmission(inspectionWindowRenderer, col, em);
            }

            if (inspectionWindowLight != null)
            {
                inspectionWindowLight.color = col;
                inspectionWindowLight.intensity = isRunaway ? 3.5f : Mathf.Lerp(0.45f, 1.9f, heat01) + flare01 * 3.2f;
            }
        }

        private void ApplyEmission(Renderer rend, Color col, float intensity)
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            rend.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, col);
            _mpb.SetColor(EmissionColorId, col * intensity);
            rend.SetPropertyBlock(_mpb);
        }
    }
}
