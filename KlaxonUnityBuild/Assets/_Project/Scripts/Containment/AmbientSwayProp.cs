using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Lightweight ambient life component: gently sways hanging overhead pendants/cables
    /// and optionally emits quiet water-drip plink SFX over puddles (all routed through KlaxonMixer).
    /// Zero per-frame allocations, zero shadows.
    /// </summary>
    public sealed class AmbientSwayProp : MonoBehaviour
    {
        [Header("Pendulum Sway")]
        [SerializeField] private float swayAmplitudeDeg = 2.6f;
        [SerializeField] private float swaySpeedHz = 0.34f;
        [SerializeField] private float phaseOffset;
        [SerializeField] private Vector3 swayAxis = new Vector3(0f, 0f, 1f);

        [Header("Optional Water Drip Audio")]
        [SerializeField] private bool enableDripAudio;
        [SerializeField] private float dripMinIntervalSec = 2.2f;
        [SerializeField] private float dripMaxIntervalSec = 5.0f;

        private Quaternion _baseRot;
        private AudioSource _dripSrc;
        private AudioClip _dripClip;
        private float _dripTimer;
        private System.Random _rng;

        private void Awake()
        {
            _baseRot = transform.localRotation;
            if (enableDripAudio)
            {
                _rng = new System.Random(GetEntityId().GetHashCode() ^ 0x41B9);
                _dripTimer = 0.8f + (float)_rng.NextDouble() * 2.5f;
                EnsureDripAudio();
            }
        }

        private void OnDestroy()
        {
            if (_dripClip != null) Destroy(_dripClip);
        }

        public void ConfigureSway(float ampDeg, float speedHz, float phase)
        {
            swayAmplitudeDeg = ampDeg;
            swaySpeedHz = speedHz;
            phaseOffset = phase;
        }

        public void EnableDripAudio(float minSec = 2.2f, float maxSec = 5.0f)
        {
            enableDripAudio = true;
            dripMinIntervalSec = minSec;
            dripMaxIntervalSec = maxSec;
            if (_rng == null) _rng = new System.Random(GetEntityId().GetHashCode() ^ 0x41B9);
            _dripTimer = minSec + (float)_rng.NextDouble() * (maxSec - minSec);
            if (_dripSrc == null) EnsureDripAudio();
        }

        private void Update()
        {
            if (swayAmplitudeDeg > 0.01f)
            {
                float angle = Mathf.Sin((Time.time * swaySpeedHz * Mathf.PI * 2f) + phaseOffset) * swayAmplitudeDeg;
                transform.localRotation = _baseRot * Quaternion.AngleAxis(angle, swayAxis);
            }

            if (enableDripAudio && _dripSrc != null && _dripClip != null)
            {
                _dripTimer -= Time.deltaTime;
                if (_dripTimer <= 0f)
                {
                    _dripTimer = dripMinIntervalSec + (float)_rng.NextDouble() * Mathf.Max(0.2f, dripMaxIntervalSec - dripMinIntervalSec);
                    _dripSrc.pitch = 0.88f + (float)_rng.NextDouble() * 0.28f;
                    _dripSrc.PlayOneShot(_dripClip, 0.22f);
                }
            }
        }

        private void EnsureDripAudio()
        {
            _dripSrc = gameObject.AddComponent<AudioSource>();
            _dripSrc.playOnAwake = false;
            _dripSrc.loop = false;
            _dripSrc.spatialBlend = 1f;
            _dripSrc.minDistance = 1.2f;
            _dripSrc.maxDistance = 11.0f;
            KlaxonAudioGroups.Route(_dripSrc, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            int len = (int)(sr * 0.085f);
            float[] buf = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float freq = Mathf.Lerp(1180f, 2100f, t / 0.085f);
                buf[i] = Mathf.Clamp(Mathf.Sin(t * Mathf.PI * 2f * freq) * Mathf.Exp(-t * 52f) * 0.65f, -1f, 1f);
            }

            _dripClip = AudioClip.Create("Greybox_WaterDrip", len, 1, sr, false);
            _dripClip.SetData(buf, 0);
        }
    }
}
