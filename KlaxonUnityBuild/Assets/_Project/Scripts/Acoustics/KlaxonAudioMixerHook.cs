using UnityEngine;
using UnityEngine.Audio;

namespace Klaxon.Acoustics
{
    /// <summary>
    /// Audio mixer group routing slots (Master, SFX, Ambient, Siren, VOIP) plus a deep metallic
    /// echoing submarine/industrial klaxon siren dev placeholder (klaxon_siren_deep_metallic).
    /// NO vintage "ah-oo-ga" horn! Replace serialized clip slots with 100% human-authored audio for shipping.
    /// </summary>
    public sealed class KlaxonAudioMixerHook : MonoBehaviour
    {
        public const string SirenAssetTag = "klaxon_siren_deep_metallic";

        [Header("Mixer Groups (assign human-authored AudioMixer asset)")]
        [SerializeField] private AudioMixerGroup masterGroup;
        [SerializeField] private AudioMixerGroup sfxGroup;
        [SerializeField] private AudioMixerGroup ambientGroup;
        [SerializeField] private AudioMixerGroup sirenGroup;
        [SerializeField] private AudioMixerGroup voipGroup;

        public static KlaxonAudioMixerHook ActiveInstance { get; private set; }

        [Header("Human-Authored Siren Clip Slot (empty = procedural dev placeholder)")]
        [SerializeField] private AudioClip humanKlaxonSirenClip;
        [SerializeField] private AudioSource sirenSource;
        private AudioLowPassFilter _sirenLpf;
        private Transform _listenerTransform;

        private AudioClip _proceduralSirenClip;
        private AudioMixer _mixerAsset;
        private float _duckRemainingSec;
        private float _duckTargetOffsetDb;
        private float _duckCurrentOffsetDb;
        private float _ambientBaseDb;
        private bool _hasAmbientBase;

        public AudioMixerGroup MasterGroup => masterGroup;
        public AudioMixerGroup SfxGroup => sfxGroup;
        public AudioMixerGroup AmbientGroup => ambientGroup;
        public AudioMixerGroup SirenGroup => sirenGroup;
        public AudioMixerGroup VoipGroup => voipGroup;
        public float CurrentAmbientDuckDb => _duckCurrentOffsetDb;

        private void Awake()
        {
            ActiveInstance = this;
            _mixerAsset = Resources.Load<AudioMixer>("KlaxonMixer");
            EnsureSirenSource();
        }

        public static void TriggerDreadSilenceDuckGlobal(float durationSec = 1.6f, float duckDb = -12f)
        {
            if (ActiveInstance != null)
            {
                ActiveInstance.TriggerDreadSilenceDuck(durationSec, duckDb);
            }
        }

        /// <summary>
        /// Immediately cancels any active dread-silence duck and restores AmbientVol cleanly
        /// (called on Retry, Return to Lobby, Disconnect, and Death).
        /// </summary>
        public static void ResetDreadSilenceDuckImmediate()
        {
            if (ActiveInstance != null)
            {
                ActiveInstance.ResetDreadSilenceDuckLocal();
            }
        }

        public void ResetDreadSilenceDuckLocal()
        {
            _duckRemainingSec = 0f;
            _duckCurrentOffsetDb = 0f;
            if (_hasAmbientBase && _mixerAsset != null)
            {
                _mixerAsset.SetFloat("AmbientVol", _ambientBaseDb);
            }
            _hasAmbientBase = false;
        }

        /// <summary>
        /// Weaponized Dread Silence: smoothly dips AmbientVol by -10..-14 dB for 1.2-2.0s right
        /// before giant vent breakouts or Hunter chase telegraphs, then restores cleanly without
        /// overwriting the player's SettingsScreen volume permanently.
        /// </summary>
        public void TriggerDreadSilenceDuck(float durationSec = 1.6f, float duckDb = -12f)
        {
            if (_mixerAsset == null) _mixerAsset = Resources.Load<AudioMixer>("KlaxonMixer");
            if (_mixerAsset == null) return;
            if (_duckRemainingSec <= 0f && Mathf.Abs(_duckCurrentOffsetDb) < 0.1f)
            {
                if (_mixerAsset.GetFloat("AmbientVol", out float curDb))
                {
                    _ambientBaseDb = curDb;
                    _hasAmbientBase = true;
                }
            }

            _duckTargetOffsetDb = Mathf.Clamp(duckDb, -18f, -6f);
            _duckRemainingSec = Mathf.Max(_duckRemainingSec, Mathf.Clamp(durationSec, 0.8f, 3.0f));
        }

        private void OnDestroy()
        {
            if (_hasAmbientBase && _mixerAsset != null)
            {
                _mixerAsset.SetFloat("AmbientVol", _ambientBaseDb);
            }

            if (ActiveInstance == this) ActiveInstance = null;
            if (_proceduralSirenClip != null)
            {
                Destroy(_proceduralSirenClip);
            }
        }

        public void PlayDeepMetallicKlaxon(float volume = 0.65f)
        {
            EnsureSirenSource();
            if (sirenSource != null && sirenSource.clip != null)
            {
                sirenSource.volume = Mathf.Clamp01(volume);
                sirenSource.Play();
                AcousticBus.Emit(AcousticEventId.ACT_KLAXON_SIREN, transform.position, 999f, 0, 0);
            }
        }

        public void StopSiren()
        {
            if (sirenSource != null && sirenSource.isPlaying)
            {
                sirenSource.Stop();
            }
        }

        private void Update()
        {
            // Weaponized Dread Silence ducking envelope on AmbientVol!
            if (_mixerAsset != null && _hasAmbientBase)
            {
                if (_duckRemainingSec > 0f)
                {
                    _duckRemainingSec = Mathf.Max(0f, _duckRemainingSec - Time.unscaledDeltaTime);
                    _duckCurrentOffsetDb = Mathf.MoveTowards(_duckCurrentOffsetDb, _duckTargetOffsetDb, Time.unscaledDeltaTime * 52f);
                    _mixerAsset.SetFloat("AmbientVol", Mathf.Clamp(_ambientBaseDb + _duckCurrentOffsetDb, -80f, 0f));
                }
                else if (Mathf.Abs(_duckCurrentOffsetDb) > 0.05f)
                {
                    _duckCurrentOffsetDb = Mathf.MoveTowards(_duckCurrentOffsetDb, 0f, Time.unscaledDeltaTime * 14f);
                    _mixerAsset.SetFloat("AmbientVol", Mathf.Clamp(_ambientBaseDb + _duckCurrentOffsetDb, -80f, 0f));
                }
                else
                {
                    _mixerAsset.SetFloat("AmbientVol", _ambientBaseDb);
                    _hasAmbientBase = false;
                }
            }

            if (sirenSource == null || !sirenSource.isPlaying || _sirenLpf == null) return;
            if (_listenerTransform == null && Camera.main != null) _listenerTransform = Camera.main.transform;
            if (_listenerTransform == null) return;

            Vector3 dir = _listenerTransform.position - transform.position;
            float dist = dir.magnitude;
            int walls = 0;
            if (dist > 0.5f)
            {
                RaycastHit[] hits = Physics.RaycastAll(transform.position, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits.Length; i++)
                {
                    if (!hits[i].collider.CompareTag("Player")) walls++;
                }
            }

            float targetHz = walls > 0 ? Mathf.Lerp(1100f, 380f, Mathf.Clamp01(walls * 0.4f)) : 22000f;
            _sirenLpf.cutoffFrequency = Mathf.Lerp(_sirenLpf.cutoffFrequency, targetHz, Time.deltaTime * 6f);
        }

        private void EnsureSirenSource()
        {
            if (sirenSource == null)
            {
                sirenSource = gameObject.AddComponent<AudioSource>();
                sirenSource.playOnAwake = false;
                sirenSource.loop = true;
                sirenSource.spatialBlend = 0f;
            }

            if (sirenGroup != null) sirenSource.outputAudioMixerGroup = sirenGroup;
            else Klaxon.Core.KlaxonAudioGroups.Route(sirenSource, Klaxon.Core.KlaxonAudioChannel.Siren);

            if (humanKlaxonSirenClip != null)
            {
                sirenSource.clip = humanKlaxonSirenClip;
                EnsureSirenLpf();
                return;
            }

            if (_proceduralSirenClip == null)
            {
                // Deep echoing industrial submarine/Purge-style metallic klaxon drone (dev placeholder only).
                const int sr = 22050;
                float dur = 3.2f;
                int len = (int)(sr * dur);
                float[] data = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float env = Mathf.Sin(Mathf.Clamp01(t / 0.25f) * Mathf.PI * 0.5f)
                        * Mathf.Clamp01((dur - t) / 0.6f);
                    // Slow heavy saw-like low metallic swell (112 Hz -> 92 Hz, NOT a vintage horn!).
                    float freq = Mathf.Lerp(112f, 92f, t / dur);
                    float f0 = Mathf.Sin(t * Mathf.PI * 2f * freq);
                    float f1 = Mathf.Sin(t * Mathf.PI * 2f * (freq * 1.498f)) * 0.45f; // minor industrial dissonance
                    float f2 = Mathf.Sin(t * Mathf.PI * 2f * (freq * 2.02f)) * 0.25f;
                    float echo = Mathf.Sin(t * Mathf.PI * 2f * (freq * 0.5f)) * 0.35f;
                    data[i] = Mathf.Clamp((f0 + f1 + f2 + echo) * 0.38f * env, -1f, 1f);
                }

                _proceduralSirenClip = AudioClip.Create("Greybox_" + SirenAssetTag, len, 1, sr, false);
                _proceduralSirenClip.SetData(data, 0);
            }

            sirenSource.clip = _proceduralSirenClip;
            EnsureSirenLpf();
        }

        private void EnsureSirenLpf()
        {
            if (_sirenLpf == null)
            {
                _sirenLpf = gameObject.GetComponent<AudioLowPassFilter>();
                if (_sirenLpf == null)
                {
                    _sirenLpf = gameObject.AddComponent<AudioLowPassFilter>();
                }

                _sirenLpf.cutoffFrequency = 22000f;
            }
        }
    }
}
