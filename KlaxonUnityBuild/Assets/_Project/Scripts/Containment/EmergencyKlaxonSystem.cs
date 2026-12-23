using System;
using System.Collections.Generic;
using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Settings;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Coordinates KLAXON's Red Spinning Emergency Takeover:
    /// - Triggers ON when Bomb Heat >= 80%, IsRunaway, or Act 3 Evacuation.
    /// - Hysteresis returns normal ONLY when cooled below 65% (Acts 1–2 only).
    /// - Breaker THUNK audio -> snaps ALL normal white overheads &amp; kick lights OFF immediately ->
    ///   spins up ALL RedKlaxonBeacons, blends crimson Volume override, and starts the deep metallic siren!
    /// </summary>
    public sealed class EmergencyKlaxonSystem : MonoBehaviour
    {
        public static bool IsEmergencyActive { get; private set; }

        [Header("References")]
        [SerializeField] private BombDollyController bombDolly;
        [SerializeField] private BunkerAtmosphereController atmosphere;
        [SerializeField] private KlaxonAudioMixerHook audioMixerHook;

        [Header("Hysteresis Thresholds")]
        [SerializeField] private float triggerHeatPct = 80f;
        [SerializeField] private float clearHeatPct = 65f;

        private bool _isAct3Evac;
        private bool _isRunaway;
        private bool _localEmergency;
        private bool _networkForcedState;
        private bool _hasNetworkAuthorityOverride;
        private AudioSource _thunkSource;
        private AudioClip _breakerThunkClip;

        public static event Action OnBreakerSlam;
        public event Action<bool> OnEmergencyStateChanged;

        public bool Active => _localEmergency;

        private void Awake()
        {
            IsEmergencyActive = false;
            EnsureThunkAudio();
        }

        private void Start()
        {
            if (bombDolly == null) bombDolly = FindAnyObjectByType<BombDollyController>();
            if (atmosphere == null) atmosphere = FindAnyObjectByType<BunkerAtmosphereController>();
            if (audioMixerHook == null) audioMixerHook = FindAnyObjectByType<KlaxonAudioMixerHook>();

            if (bombDolly != null)
            {
                bombDolly.OnBombRunaway += HandleBombRunaway;
            }
        }

        private void OnDestroy()
        {
            if (bombDolly != null) bombDolly.OnBombRunaway -= HandleBombRunaway;
            if (_breakerThunkClip != null) Destroy(_breakerThunkClip);
            IsEmergencyActive = false;
        }

        public void SetReferences(BombDollyController dolly, BunkerAtmosphereController atmos, KlaxonAudioMixerHook audio)
        {
            bombDolly = dolly;
            atmosphere = atmos;
            audioMixerHook = audio;
        }

        public void SetAct3Evacuation(bool evacActive)
        {
            _isAct3Evac = evacActive;
            Evaluate();
        }

        public void ApplySyncedEmergency(bool emergencyOn)
        {
            _hasNetworkAuthorityOverride = true;
            _networkForcedState = emergencyOn;
            SetEmergency(emergencyOn);
        }

        public void ResetEmergency()
        {
            _isAct3Evac = false;
            _isRunaway = false;
            _hasNetworkAuthorityOverride = false;
            _networkForcedState = false;
            SetEmergency(false);
        }

        private void HandleBombRunaway()
        {
            _isRunaway = true;
            Evaluate();
        }

        private void Update()
        {
            if (_hasNetworkAuthorityOverride)
            {
                SetEmergency(_networkForcedState);
                return;
            }

            Evaluate();
        }

        private void Evaluate()
        {
            float heat = bombDolly != null ? bombDolly.HeatPct : 0f;
            bool shouldTrigger = heat >= triggerHeatPct || _isRunaway || _isAct3Evac;
            bool shouldClear = heat < clearHeatPct && !_isRunaway && !_isAct3Evac;

            if (!_localEmergency && shouldTrigger)
            {
                SetEmergency(true);
            }
            else if (_localEmergency && shouldClear)
            {
                SetEmergency(false);
            }
        }

        private void SetEmergency(bool enable)
        {
            if (_localEmergency == enable) return;
            _localEmergency = enable;
            IsEmergencyActive = enable;

            // Play heavy electrical breaker THUNK + camera trauma slam!
            if (_thunkSource != null && _breakerThunkClip != null)
            {
                _thunkSource.pitch = enable ? 0.92f : 1.08f;
                _thunkSource.PlayOneShot(_breakerThunkClip, 0.95f);
            }

            if (enable)
            {
                Klaxon.Core.TraumaCamera.AddTrauma(0.42f);
                OnBreakerSlam?.Invoke();
            }

            // Snap ALL normal white overhead lights + kick lights OFF / ON instantaneously.
            IReadOnlyList<BunkerLightFixture> fixtures = BunkerLightFixture.ActiveRegistry;
            for (int i = 0; i < fixtures.Count; i++)
            {
                if (fixtures[i] != null) fixtures[i].SetEmergencyBlackout(enable);
            }

            // Spin up ALL red KLAXON beacons.
            IReadOnlyList<RedKlaxonBeacon> beacons = RedKlaxonBeacon.ActiveRegistry;
            for (int i = 0; i < beacons.Count; i++)
            {
                if (beacons[i] != null) beacons[i].SetEmergencyActive(enable);
            }

            // Blend crimson post-processing override & deep metallic siren.
            atmosphere?.SetEmergencyKlaxonWeight(enable ? 1f : 0f);
            if (enable)
            {
                audioMixerHook?.PlayDeepMetallicKlaxon(0.75f);
            }
            else
            {
                audioMixerHook?.StopSiren();
            }

            OnEmergencyStateChanged?.Invoke(enable);
            Debug.Log($"[KLAXON Emergency] Red spinning KLAXON takeover: {(enable ? "ENGAGED" : "CLEARED")}");
        }

        private void EnsureThunkAudio()
        {
            _thunkSource = gameObject.AddComponent<AudioSource>();
            _thunkSource.playOnAwake = false;
            _thunkSource.spatialBlend = 0f;
            Klaxon.Core.KlaxonAudioGroups.Route(_thunkSource, Klaxon.Core.KlaxonAudioChannel.SFX);

            const int sr = 22050;
            int len = (int)(sr * 0.28f);
            float[] buf = new float[len];
            var rng = new System.Random(1989);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float clunk = Mathf.Sin(t * Mathf.PI * 2f * 64f) * Mathf.Exp(-t * 18f);
                float snap = n * Mathf.Exp(-t * 68f) * 0.9f;
                float ring = Mathf.Sin(t * Mathf.PI * 2f * 240f) * Mathf.Exp(-t * 28f) * 0.4f;
                buf[i] = Mathf.Clamp(clunk * 0.85f + snap + ring, -1f, 1f);
            }

            _breakerThunkClip = AudioClip.Create("Greybox_BreakerThunk", len, 1, sr, false);
            _breakerThunkClip.SetData(buf, 0);
            _thunkSource.clip = _breakerThunkClip;
        }
    }
}
