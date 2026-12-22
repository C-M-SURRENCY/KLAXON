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

        [Header("Human-Authored Siren Clip Slot (empty = procedural dev placeholder)")]
        [SerializeField] private AudioClip humanKlaxonSirenClip;
        [SerializeField] private AudioSource sirenSource;

        private AudioClip _proceduralSirenClip;

        public AudioMixerGroup MasterGroup => masterGroup;
        public AudioMixerGroup SfxGroup => sfxGroup;
        public AudioMixerGroup AmbientGroup => ambientGroup;
        public AudioMixerGroup SirenGroup => sirenGroup;
        public AudioMixerGroup VoipGroup => voipGroup;

        private void Awake()
        {
            EnsureSirenSource();
        }

        private void OnDestroy()
        {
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

        private void EnsureSirenSource()
        {
            if (sirenSource == null)
            {
                sirenSource = gameObject.AddComponent<AudioSource>();
                sirenSource.playOnAwake = false;
                sirenSource.loop = true;
                sirenSource.spatialBlend = 0f;
                if (sirenGroup != null) sirenSource.outputAudioMixerGroup = sirenGroup;
            }

            if (humanKlaxonSirenClip != null)
            {
                sirenSource.clip = humanKlaxonSirenClip;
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
                    // Slow heavy saw-like low metallic swell (110 Hz -> 96 Hz, NOT a vintage horn!).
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
        }
    }
}
