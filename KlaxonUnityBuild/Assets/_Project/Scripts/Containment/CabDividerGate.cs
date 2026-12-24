using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Heavy ribbed steel roll-down shutter divider sealing the Ural/ZiL cab pass-through window.
    /// Open in StagingLobby while choosing a destination with the driver; slams straight down on confirm
    /// and remains completely closed throughout the Phase1_GreyboxTest truck reversing intro &amp; mission.
    /// </summary>
    public sealed class CabDividerGate : MonoBehaviour
    {
        [SerializeField] private Transform shutterLeaf;
        [SerializeField] private Vector3 openLocalPos = new Vector3(0f, 2.38f, -2.35f);
        [SerializeField] private Vector3 closedLocalPos = new Vector3(0f, 1.77f, -2.35f);
        [SerializeField] private bool startClosed;

        private bool _isClosed;
        private bool _animating;
        private bool _impactPlayed;
        private float _animTimer;
        private float _animDuration = 0.42f;
        private AudioSource _sfxSrc;
        private AudioClip _slamClip;
        private ParticleSystem _dustPs;

        public bool IsClosed => _isClosed;

        public void Configure(Transform leaf, Vector3 openPos, Vector3 closedPos, bool initiallyClosed)
        {
            shutterLeaf = leaf;
            openLocalPos = openPos;
            closedLocalPos = closedPos;
            startClosed = initiallyClosed;
            _isClosed = initiallyClosed;
            _animating = false;
            if (shutterLeaf != null) shutterLeaf.localPosition = initiallyClosed ? closedLocalPos : openLocalPos;
        }

        private void Awake()
        {
            _isClosed = startClosed;
            if (shutterLeaf != null) shutterLeaf.localPosition = _isClosed ? closedLocalPos : openLocalPos;
            EnsureAudio();
        }

        private void OnDestroy()
        {
            if (_slamClip != null) Destroy(_slamClip);
        }

        public void SlamClosed(bool playAudio = true)
        {
            if (_isClosed && !_animating) return;
            _isClosed = true;
            _animating = true;
            _impactPlayed = false;
            _animTimer = 0f;
            if (playAudio && _sfxSrc != null && _slamClip != null)
            {
                _sfxSrc.pitch = 1.0f;
                _sfxSrc.PlayOneShot(_slamClip, 0.95f);
            }
        }

        public void SnapClosedImmediate()
        {
            _isClosed = true;
            _animating = false;
            if (shutterLeaf != null) shutterLeaf.localPosition = closedLocalPos;
        }

        public void SnapOpenImmediate()
        {
            _isClosed = false;
            _animating = false;
            if (shutterLeaf != null) shutterLeaf.localPosition = openLocalPos;
        }

        private void Update()
        {
            if (!_animating || shutterLeaf == null) return;
            _animTimer += Time.deltaTime;
            float u = Mathf.Clamp01(_animTimer / _animDuration);

            // Fast gravity drop (0..0.72) with crisp steel bottom-track bounce (0.72..1.0)!
            float t;
            if (u < 0.72f)
            {
                float d = u / 0.72f;
                t = d * d;
            }
            else
            {
                if (!_impactPlayed)
                {
                    _impactPlayed = true;
                    EmitImpactDust();
                    TraumaCamera.AddTraumaAt(0.12f, shutterLeaf.position, 10f);
                }
                float b = (u - 0.72f) / 0.28f;
                t = 1f - Mathf.Sin(b * Mathf.PI) * 0.055f * (1f - b);
            }

            shutterLeaf.localPosition = Vector3.LerpUnclamped(openLocalPos, closedLocalPos, t);
            if (u >= 1f)
            {
                shutterLeaf.localPosition = closedLocalPos;
                _animating = false;
            }
        }

        private void EnsureAudio()
        {
            _sfxSrc = gameObject.AddComponent<AudioSource>();
            _sfxSrc.playOnAwake = false;
            _sfxSrc.spatialBlend = 0.65f;
            _sfxSrc.minDistance = 2.0f;
            _sfxSrc.maxDistance = 18.0f;
            KlaxonAudioGroups.Route(_sfxSrc, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            int len = (int)(sr * 0.62f);
            float[] buf = new float[len];
            var rng = new System.Random(1979);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Metallic roller track rattle (0..0.30s) + heavy bottom latch CLUNK (0.30..0.60s)
                float rattle = t < 0.30f ? (n * 0.35f + Mathf.Sin(t * Mathf.PI * 2f * 46f) * 0.25f) * (0.65f + 0.35f * Mathf.Sin(t * Mathf.PI * 2f * 28f)) : 0f;
                float ct = Mathf.Max(0f, t - 0.30f);
                float clunk = t >= 0.30f
                    ? (Mathf.Sin(ct * Mathf.PI * 2f * 84f) * Mathf.Exp(-ct * 18f) * 0.95f
                       + Mathf.Sin(ct * Mathf.PI * 2f * 320f) * Mathf.Exp(-ct * 38f) * 0.35f
                       + n * Mathf.Exp(-ct * 42f) * 0.55f)
                    : 0f;
                buf[i] = Mathf.Clamp(rattle + clunk, -1f, 1f);
            }

            _slamClip = AudioClip.Create("Greybox_CabDividerSlam", len, 1, sr, false);
            _slamClip.SetData(buf, 0);
        }

        private void EmitImpactDust()
        {
            if (shutterLeaf == null) return;
            if (_dustPs == null)
            {
                GameObject psGo = new GameObject("CabDividerDustPuff");
                psGo.transform.SetParent(transform, false);
                psGo.transform.localPosition = closedLocalPos + new Vector3(0f, -0.25f, 0.10f);
                _dustPs = psGo.AddComponent<ParticleSystem>();
                var m = _dustPs.main;
                m.playOnAwake = false;
                m.loop = false;
                m.maxParticles = 16;
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 1.35f);
                m.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.30f);
                m.startColor = new Color(0.76f, 0.74f, 0.68f, 0.38f);
                var em = _dustPs.emission; em.enabled = false;
                var sh = _dustPs.shape;
                sh.shapeType = ParticleSystemShapeType.Box;
                sh.scale = new Vector3(1.1f, 0.08f, 0.12f);
                var rend = psGo.GetComponent<ParticleSystemRenderer>();
                if (KlaxonVfxMaterials.SteamPuff != null) rend.sharedMaterial = KlaxonVfxMaterials.SteamPuff;
            }
            _dustPs.Emit(10);
        }
    }
}
