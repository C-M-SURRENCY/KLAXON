using System;
using System.Collections.Generic;
using UnityEngine;

namespace Klaxon.Containment
{
    public enum FixtureState : byte
    {
        On = 0,
        Flicker = 1,
        Dead = 2,
        Recovering = 3
    }

    /// <summary>
    /// Mine-shaft caged circular overhead light fixture with FSM: On -> Flicker -> Dead -> Recovering -> On.
    /// Snaps BOTH the Light component and emissive bulb cap pitch-black with an audible relay CLICK/POP
    /// when disrupted by the Geiger Hunter's LightDisruptor aura, stays dead ~8–14s, then dimly buzzes back on.
    /// Registered globally so BunkerLightManager and LightDisruptor operate with zero allocations.
    /// </summary>
    public sealed class BunkerLightFixture : MonoBehaviour
    {
        private static readonly List<BunkerLightFixture> AllFixtures = new List<BunkerLightFixture>(24);
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public static IReadOnlyList<BunkerLightFixture> ActiveRegistry => AllFixtures;

        [Header("Fixture References")]
        [SerializeField] private Light fixtureLight;
        [SerializeField] private Light bounceLight;
        [SerializeField] private float bounceBaseIntensity = 0f;
        [SerializeField] private Renderer bulbRenderer;
        [SerializeField] private float baseIntensity = 12.0f;
        [SerializeField] private Color bulbColor = new Color(0.90f, 0.94f, 0.92f, 1f); // sterile cool white #E6F0EA
        [SerializeField] private bool isHeroShadowCandidate = true;
        [SerializeField] private bool isKickLight;
        [SerializeField] private bool startsDead;
        [SerializeField] private float emissionMult = 3.6f;
        [SerializeField] private int fixtureSeed = 101;

        [Header("Blackout Timing")]
        [SerializeField] private float flickerBeforeKillSec = 0.22f;
        [SerializeField] private float deadHoldMinSec = 8.0f;
        [SerializeField] private float deadHoldMaxSec = 14.0f;
        [SerializeField] private float recoverDurationSec = 1.6f;

        private FixtureState _state = FixtureState.On;
        private float _stateTimer;
        private float _deadDuration;
        private float _lastDisruptedTime = -99f;
        private float _currentMult = 1f;
        private System.Random _rng;
        private MaterialPropertyBlock _mpb;
        private AudioSource _relaySource;
        private AudioClip _relayPopClip;
        private AudioClip _buzzClip;

        private bool _emergencyBlackout;
        private float _nextIdleDipTimer;
        private float _idleDipRemaining;
        public static event System.Action<BunkerLightFixture> OnAnyOverheadFixturePopped;

        public event Action<FixtureState> OnFixtureStateChanged;

        public FixtureState State => _state;
        public Light FixtureLight => fixtureLight;
        public bool IsHeroShadowCandidate => isHeroShadowCandidate && !isKickLight;
        public bool IsKickLight => isKickLight;
        public bool IsEmergencyBlackout => _emergencyBlackout;
        public bool IsBlackedOut => _state == FixtureState.Dead || _emergencyBlackout;
        public int FixtureId => fixtureSeed;

        private void OnEnable()
        {
            if (!AllFixtures.Contains(this)) AllFixtures.Add(this);
        }

        private void OnDisable()
        {
            AllFixtures.Remove(this);
        }

        private void Awake()
        {
            _rng = new System.Random(fixtureSeed);
            _mpb = new MaterialPropertyBlock();
            _nextIdleDipTimer = 5f + (float)_rng.NextDouble() * 14f;
            if (fixtureLight == null) fixtureLight = GetComponentInChildren<Light>();
            EnsureAudio();
            if (startsDead)
            {
                _state = FixtureState.Dead;
                _deadDuration = 999f;
                ApplyVisual(0f);
            }
            else
            {
                _state = FixtureState.On;
                ApplyVisual(1f);
            }
        }

        private void OnDestroy()
        {
            if (_relayPopClip != null) Destroy(_relayPopClip);
            if (_buzzClip != null) Destroy(_buzzClip);
        }

        public void Configure(Light l, Renderer bulb, float intensity, Color color, int id, bool shadowCandidate = true, bool beginDead = false, bool kickLight = false, float emissiveBoost = 3.6f, Light softBounceLight = null, float softBounceIntensity = 0f)
        {
            fixtureLight = l;
            bounceLight = softBounceLight;
            bounceBaseIntensity = softBounceIntensity;
            bulbRenderer = bulb;
            baseIntensity = intensity;
            bulbColor = color;
            fixtureSeed = id;
            isHeroShadowCandidate = shadowCandidate && !kickLight;
            isKickLight = kickLight;
            startsDead = beginDead;
            emissionMult = emissiveBoost;
            _rng = new System.Random(id);
            _emergencyBlackout = false;
            _state = beginDead ? FixtureState.Dead : FixtureState.On;
            _deadDuration = beginDead ? 999f : 10f;
            ApplyVisual(beginDead ? 0f : 1f);
        }

        public void SetEmergencyBlackout(bool blackout)
        {
            if (_emergencyBlackout == blackout) return;
            _emergencyBlackout = blackout;
            if (blackout)
            {
                ApplyVisual(0f);
            }
            else if (!startsDead && _state != FixtureState.Dead)
            {
                ApplyVisual(1f);
            }
        }

        /// <summary>Called by LightDisruptor when the Geiger Hunter walks within range.</summary>
        public void TriggerMonsterDisruption()
        {
            if (isKickLight || _emergencyBlackout) return; // Kick lights stay eerie during bulb pops!
            _lastDisruptedTime = Time.time;
            if (_state == FixtureState.On || _state == FixtureState.Recovering)
            {
                if (_rng == null) _rng = new System.Random(fixtureSeed);
                _deadDuration = Mathf.Lerp(deadHoldMinSec, deadHoldMaxSec, (float)_rng.NextDouble());
                flickerBeforeKillSec = Mathf.Lerp(0.15f, 0.30f, (float)_rng.NextDouble());
                SetState(FixtureState.Flicker);
                _stateTimer = flickerBeforeKillSec;
            }
            else if (_state == FixtureState.Dead)
            {
                // Keep dead while the monster lingers underneath.
                _stateTimer = _deadDuration;
            }
        }

        /// <summary>Forces immediate kill (used on Hunter awaken inside offshoot tunnel).</summary>
        public void ForceKillImmediate()
        {
            if (_rng == null) _rng = new System.Random(fixtureSeed);
            _deadDuration = Mathf.Lerp(deadHoldMinSec, deadHoldMaxSec, (float)_rng.NextDouble());
            _stateTimer = _deadDuration;
            PlayRelayPop();
            SetState(FixtureState.Dead);
            ApplyVisual(0f);
            OnAnyOverheadFixturePopped?.Invoke(this);
        }

        public void ApplySyncedState(FixtureState next)
        {
            if (_state == next) return;
            _state = next;
            if (next == FixtureState.Dead)
            {
                PlayRelayPop();
                ApplyVisual(0f);
            }
            else if (next == FixtureState.On)
            {
                ApplyVisual(1f);
            }
        }

        public void ResetFixture()
        {
            _emergencyBlackout = false;
            if (startsDead)
            {
                _state = FixtureState.Dead;
                _deadDuration = 999f;
                ApplyVisual(0f);
            }
            else
            {
                _state = FixtureState.On;
                _stateTimer = 0f;
                ApplyVisual(1f);
            }
        }

        private void Update()
        {
            if (_emergencyBlackout)
            {
                if (fixtureLight != null && fixtureLight.enabled) ApplyVisual(0f);
                return;
            }

            float dt = Time.deltaTime;
            if (_rng == null) _rng = new System.Random(fixtureSeed);

            switch (_state)
            {
                case FixtureState.On:
                    // Organic irregular ballast micro-dip per fixture (staggered seeded intervals, zero synchronized sine waves!)
                    if (!isKickLight)
                    {
                        if (_idleDipRemaining > 0f)
                        {
                            _idleDipRemaining -= dt;
                            float dip = Mathf.Sin(Time.time * 58f + fixtureSeed) > 0f ? 0.88f : 0.62f;
                            ApplyVisual(dip);
                            break;
                        }
                        _nextIdleDipTimer -= dt;
                        if (_nextIdleDipTimer <= 0f)
                        {
                            _nextIdleDipTimer = 7f + (float)_rng.NextDouble() * 15f;
                            _idleDipRemaining = 0.06f + (float)_rng.NextDouble() * 0.09f;
                        }
                    }

                    if (_currentMult < 0.99f)
                    {
                        _currentMult = Mathf.MoveTowards(_currentMult, 1f, dt * 6f);
                        ApplyVisual(_currentMult);
                    }
                    break;

                case FixtureState.Flicker:
                    _stateTimer -= dt;
                    float stutter = Mathf.Sin(Time.time * 68f + fixtureSeed) > 0.1f ? 1.15f : 0.06f;
                    ApplyVisual(stutter);
                    if (_stateTimer <= 0f)
                    {
                        PlayRelayPop();
                        _stateTimer = _deadDuration;
                        SetState(FixtureState.Dead);
                        ApplyVisual(0f);
                        OnAnyOverheadFixturePopped?.Invoke(this);
                    }
                    break;

                case FixtureState.Dead:
                    // Stay permanently dead if startsDead and never awakened.
                    if (startsDead && _deadDuration > 500f)
                    {
                        ApplyVisual(0f);
                        break;
                    }

                    // Don't start recovery until monster moves away.
                    if (Time.time - _lastDisruptedTime < 0.8f)
                    {
                        _stateTimer = _deadDuration;
                    }
                    else
                    {
                        _stateTimer -= dt;
                        if (_stateTimer <= 0f)
                        {
                            _stateTimer = recoverDurationSec;
                            if (_relaySource != null && _buzzClip != null)
                            {
                                _relaySource.pitch = 0.93f + (float)_rng.NextDouble() * 0.14f;
                                _relaySource.PlayOneShot(_buzzClip, 0.35f);
                            }

                            SetState(FixtureState.Recovering);
                        }
                    }
                    break;

                case FixtureState.Recovering:
                    _stateTimer -= dt;
                    float u = 1f - Mathf.Clamp01(_stateTimer / Mathf.Max(0.2f, recoverDurationSec));
                    float sputter = (Mathf.Sin(Time.time * 34f + fixtureSeed) > -0.2f ? 1f : 0.15f) * Mathf.Lerp(0.18f, 1.0f, u);
                    ApplyVisual(sputter);
                    if (_stateTimer <= 0f)
                    {
                        ApplyVisual(1f);
                        SetState(FixtureState.On);
                    }
                    break;
            }
        }

        private void ApplyVisual(float mult)
        {
            _currentMult = mult;
            if (fixtureLight != null)
            {
                fixtureLight.intensity = baseIntensity * mult;
                fixtureLight.enabled = mult > 0.01f;
                fixtureLight.color = bulbColor;
            }

            if (bounceLight != null)
            {
                bounceLight.intensity = bounceBaseIntensity * mult;
                bounceLight.enabled = mult > 0.01f;
                bounceLight.color = Color.Lerp(bulbColor, new Color(0.76f, 0.84f, 0.88f, 1f), 0.35f);
            }

            if (bulbRenderer != null)
            {
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                bulbRenderer.GetPropertyBlock(_mpb);
                Color col = bulbColor * Mathf.Lerp(0.03f, 1.0f, mult);
                _mpb.SetColor(BaseColorId, col);
                _mpb.SetColor(EmissionColorId, bulbColor * (emissionMult * mult));
                bulbRenderer.SetPropertyBlock(_mpb);
            }
        }

        private void PlayRelayPop()
        {
            if (_relaySource != null && _relayPopClip != null)
            {
                _relaySource.pitch = 0.88f + (float)_rng.NextDouble() * 0.24f;
                _relaySource.PlayOneShot(_relayPopClip, 0.82f);
            }
        }

        private void SetState(FixtureState next)
        {
            if (_state == next) return;
            _state = next;
            OnFixtureStateChanged?.Invoke(_state);
        }

        private void EnsureAudio()
        {
            _relaySource = gameObject.AddComponent<AudioSource>();
            _relaySource.playOnAwake = false;
            _relaySource.loop = false;
            _relaySource.spatialBlend = 1.0f;
            _relaySource.minDistance = 2.0f;
            _relaySource.maxDistance = 24.0f;
            Klaxon.Core.KlaxonAudioGroups.Route(_relaySource, Klaxon.Core.KlaxonAudioChannel.Ambient);

            const int sr = 22050;
            // Crisp electrical relay CLICK / POP
            int pLen = (int)(sr * 0.085f);
            float[] p = new float[pLen];
            var rng = new System.Random(fixtureSeed + 77);
            for (int i = 0; i < pLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float snap = Mathf.Sin(t * Mathf.PI * 2f * 1450f) * Mathf.Exp(-t * 110f);
                float pop = n * Mathf.Exp(-t * 58f) * 0.8f;
                p[i] = Mathf.Clamp(snap * 0.65f + pop, -1f, 1f);
            }

            _relayPopClip = AudioClip.Create("Greybox_RelayPop", pLen, 1, sr, false);
            _relayPopClip.SetData(p, 0);

            // Brief sputtering ballast buzz on recovery
            int bLen = (int)(sr * 0.72f);
            float[] b = new float[bLen];
            for (int i = 0; i < bLen; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.1f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * 2.4f);
                float hum = Mathf.Sin(t * Mathf.PI * 2f * 120f) * 0.5f + Mathf.Sin(t * Mathf.PI * 2f * 240f) * 0.35f;
                b[i] = Mathf.Clamp(hum * env, -1f, 1f);
            }

            _buzzClip = AudioClip.Create("Greybox_BallastBuzz", bLen, 1, sr, false);
            _buzzClip.SetData(b, 0);
        }
    }
}
