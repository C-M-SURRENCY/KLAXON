using Klaxon.Acoustics;
using Klaxon.Core;
using Klaxon.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Klaxon.UI
{
    /// <summary>
    /// Public-Domain Russian Squat Jig ("Kalinka", 1860 — synthesized procedurally in pure code!).
    /// Triggered via [J] key:
    /// - Plays cheerful lo-fi accordion/balalaika Kalinka melody loop routed through KlaxonMixer.SFX.
    /// - Bounces local camera &amp; drops Mirror/Remote avatar into Kazachok squat-kick animation!
    /// - Emits spatialized r=26m AcousticBus noise events so dancing in the bunker summons the Hunter!
    /// </summary>
    public sealed class RussianJigController : MonoBehaviour
    {
        public static bool IsLocalPlayerDancing { get; private set; }
        public static float BeatPhase01 { get; private set; }

        [SerializeField] private GreyboxPlayerController player;
        [SerializeField] private float bpm = 136f;

        private bool _dancing;
        private AudioSource _musicSrc;
        private AudioLowPassFilter _musicLpf;
        private AudioClip _kalinkaClip;
        private float _noiseTimer;
        private float _beatTimer;
        private float _occlusionTimer;

        public bool IsDancing => _dancing;

        private void Awake()
        {
            if (player == null) player = GetComponent<GreyboxPlayerController>() ?? FindAnyObjectByType<GreyboxPlayerController>();
            EnsureKalinkaAudio();
        }

        private void OnDestroy()
        {
            IsLocalPlayerDancing = false;
            if (_kalinkaClip != null) Destroy(_kalinkaClip);
        }

        private void Update()
        {
            if (player == null || player.IsDead || Cursor.lockState != CursorLockMode.Locked)
            {
                if (_dancing) SetDancing(false);
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.jKey.wasPressedThisFrame && !player.IsHoldingHandle)
            {
                SetDancing(!_dancing);
            }

            if (!_dancing) return;

            float dt = Time.deltaTime;
            _beatTimer += dt * (bpm / 60f);
            BeatPhase01 = _beatTimer % 1f;

            // Gentle FP camera beat bounce so you FEEL the jig!
            if (player.PlayerCamera != null)
            {
                float hop = Mathf.Abs(Mathf.Sin(_beatTimer * Mathf.PI)) * 0.085f;
                player.PlayerCamera.transform.localPosition += Vector3.down * (0.28f - hop);
                player.PlayerCamera.transform.localRotation *= Quaternion.Euler(0f, 0f, Mathf.Sin(_beatTimer * Mathf.PI) * 3.8f);
            }

            // Drive full EOD-7 Kazachok squat-kick dance through CharacterAppearanceApplier (folded arms, kicking boots, flapping groin apron)!
            player.SetDancingJigState(true, BeatPhase01);

            // Emit loud folk-music noise event summoning the Geiger Hunter!
            _noiseTimer -= dt;
            if (_noiseTimer <= 0f)
            {
                _noiseTimer = 1.15f;
                AcousticBus.Emit(AcousticEventId.ACT_TIMER_RING, transform.position, 26.0f, 2, 1);
            }

            // Smooth low-pass wall/door occlusion so Kalinka echoes hilariously through closed steel doors!
            if (_musicLpf != null)
            {
                _occlusionTimer -= dt;
                if (_occlusionTimer <= 0f)
                {
                    _occlusionTimer = 0.15f;
                    Camera cam = Camera.main;
                    bool blocked = false;
                    if (cam != null && Vector3.Distance(cam.transform.position, transform.position) > 1.8f)
                    {
                        if (Physics.Linecast(cam.transform.position, transform.position + Vector3.up * 1.1f, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
                        {
                            if (hit.collider != null && !hit.collider.CompareTag("Player")) blocked = true;
                        }
                    }
                    _musicLpf.cutoffFrequency = Mathf.Lerp(_musicLpf.cutoffFrequency, blocked ? 950f : 22000f, 0.35f);
                }
            }
        }

        public void SetDancing(bool on)
        {
            if (_dancing == on) return;
            _dancing = on;
            IsLocalPlayerDancing = on;
            _noiseTimer = 0.25f;
            _beatTimer = 0f;

            if (on)
            {
                if (_musicSrc != null && _kalinkaClip != null && !_musicSrc.isPlaying) _musicSrc.Play();
                Debug.Log("[KLAXON Emote] KALINKA SQUAT JIG STARTED (r=26m noise — Hunter incoming!)");
            }
            else
            {
                if (_musicSrc != null) _musicSrc.Stop();
                player?.SetDancingJigState(false, 0f);
                Debug.Log("[KLAXON Emote] Kalinka Jig stopped.");
            }
        }

        private void EnsureKalinkaAudio()
        {
            GameObject go = new GameObject("KalinkaJigAudio");
            go.transform.SetParent(transform, false);
            _musicSrc = go.AddComponent<AudioSource>();
            _musicSrc.playOnAwake = false;
            _musicSrc.loop = true;
            _musicSrc.spatialBlend = 0.85f;
            _musicSrc.minDistance = 2.5f;
            _musicSrc.maxDistance = 30.0f;
            _musicSrc.volume = 0.56f;
            KlaxonAudioGroups.Route(_musicSrc, KlaxonAudioChannel.SFX);
            _musicLpf = go.AddComponent<AudioLowPassFilter>();
            _musicLpf.cutoffFrequency = 22000f;

            // Synthesize public-domain "Kalinka" (1860 Russian folk song) chorus motif in pure code!
            // Lo-fi accordion/balalaika reed + plucked bass chord oom-pah!
            const int sr = 22050;
            float beatSec = 60f / 136f;
            // Melody (MIDI note, beats): D5-C5-A4-B4-C5-A4-G4-A4... (Kalinka chorus!)
            (float hz, float beats)[] melody =
            {
                (587.33f, 1.0f), // Ka-lin-ka
                (523.25f, 0.5f), (440.00f, 0.5f), (493.88f, 0.5f), (523.25f, 0.5f),
                (440.00f, 0.5f), (392.00f, 0.5f), (440.00f, 1.0f),
                (587.33f, 1.0f),
                (523.25f, 0.5f), (440.00f, 0.5f), (493.88f, 0.5f), (523.25f, 0.5f),
                (440.00f, 0.5f), (392.00f, 0.5f), (440.00f, 1.0f),
                (659.25f, 0.5f), (659.25f, 0.5f), (587.33f, 0.5f), (523.25f, 0.5f),
                (493.88f, 0.5f), (440.00f, 0.5f), (523.25f, 1.0f),
                (587.33f, 0.5f), (523.25f, 0.5f), (493.88f, 0.5f), (440.00f, 0.5f),
                (440.00f, 2.0f)
            };

            float totalBeats = 0f;
            for (int i = 0; i < melody.Length; i++) totalBeats += melody[i].beats;
            float totalDur = totalBeats * beatSec;
            int totalSamples = (int)(sr * totalDur);
            float[] buf = new float[totalSamples];

            int cursor = 0;
            float bassPhase = 0f;
            for (int m = 0; m < melody.Length; m++)
            {
                int segLen = Mathf.Min(totalSamples - cursor, (int)(melody[m].beats * beatSec * sr));
                float hz = melody[m].hz;
                for (int i = 0; i < segLen; i++)
                {
                    int idx = cursor + i;
                    float tGlobal = idx / (float)sr;
                    float tLocal = i / (float)sr;
                    float segDur = segLen / (float)sr;
                    // Accordion reed timbre (warm square-ish harmonic blend)
                    float env = Mathf.Clamp01(tLocal / 0.012f) * Mathf.Clamp01((segDur - tLocal) / 0.025f);
                    float lead = (Mathf.Sin(tLocal * Mathf.PI * 2f * hz) * 0.58f
                        + Mathf.Sin(tLocal * Mathf.PI * 2f * (hz * 2f)) * 0.22f
                        + Mathf.Sin(tLocal * Mathf.PI * 2f * (hz * 3f)) * 0.08f) * env;
                    // Oom-pah balalaika bass pulse on every beat!
                    float beatPos = (tGlobal / beatSec) % 1f;
                    float bassHz = ((int)(tGlobal / beatSec) % 2 == 0) ? 146.83f : 220.00f;
                    bassPhase += (bassHz * Mathf.PI * 2f) / sr;
                    float bass = Mathf.Sin(bassPhase) * Mathf.Exp(-beatPos * 9.0f) * 0.38f;
                    buf[idx] = Mathf.Clamp((lead * 0.58f + bass) * 0.72f, -1f, 1f);
                }

                cursor += segLen;
                if (cursor >= totalSamples) break;
            }

            _kalinkaClip = AudioClip.Create("PublicDomain_Kalinka_1860", totalSamples, 1, sr, false);
            _kalinkaClip.SetData(buf, 0);
            _musicSrc.clip = _kalinkaClip;
        }
    }
}
