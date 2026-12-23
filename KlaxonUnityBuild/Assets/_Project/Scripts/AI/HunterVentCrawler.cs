using Klaxon.Core;
using UnityEngine;

namespace Klaxon.AI
{
    /// <summary>
    /// Smooth procedural posture blender between Hunched Bipedal Walk and Contorted Low Vent Crawl
    /// (~0.45s blend time):
    /// - Pivots bodyRigRoot (origin at feet y=0) cleanly so pelvis (local y=1.64m) actually rests ~0.44m above floor
    ///   pitched nearly horizontal (76° forward) — NEVER sinks below concrete!
    /// - Splays knees sharply outward/high like a spider or contorted human crawling through a tight steel shaft.
    /// - Reaches long spindly forearms far ahead along the floor with elbows bent high/backward pulling on the grate.
    /// - Cranes thin neck awkwardly forward/up (-78° local) so glowing pinpoint eyes stare straight out of the vent!
    /// - Cleanly resets knees/elbows/arms back to neutral gaunt walk angles when blending back to standing!
    /// - Shrinks BoxCollider smoothly between hunched (0.58x2.55x0.56) and vent crawl (0.60x0.85x1.15).
    /// - Emits metallic vent-clatter/scraping SFX (KlaxonMixer.SFX, clip assigned before playback) and dust puffs.
    /// </summary>
    [DefaultExecutionOrder(40)]
    public sealed class HunterVentCrawler : MonoBehaviour
    {
        [Header("Rig Pivots")]
        [SerializeField] private Transform bodyRigRoot;
        [SerializeField] private Transform upperSpinePivot;
        [SerializeField] private Transform headPivot;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform rightArmPivot;
        [SerializeField] private Transform leftElbowPivot;
        [SerializeField] private Transform rightElbowPivot;
        [SerializeField] private Transform leftLegPivot;
        [SerializeField] private Transform rightLegPivot;
        [SerializeField] private Transform leftKneePivot;
        [SerializeField] private Transform rightKneePivot;
        [SerializeField] private BoxCollider bodyCollider;

        [Header("Posture & Collider Dimensions")]
        [SerializeField] private float blendDurationSec = 0.45f;
        [SerializeField] private float pelvisLocalY = 1.64f;
        [SerializeField] private float crawlPelvisWorldY = 0.44f;
        [SerializeField] private Vector3 hunchedColliderSize = new Vector3(0.58f, 2.55f, 0.56f);
        [SerializeField] private Vector3 hunchedColliderCenter = new Vector3(0f, 1.275f, 0f);
        [SerializeField] private Vector3 crawlColliderSize = new Vector3(0.60f, 0.85f, 1.15f);
        [SerializeField] private Vector3 crawlColliderCenter = new Vector3(0f, 0.425f, 0.08f);

        private float _crawlWeight;
        private float _targetCrawlWeight;
        private float _crawlPhase;
        private float _clatterTimer;
        private Vector3 _baseRigLocalPos;
        private bool _capturedBase;

        private AudioSource _sfxSource;
        private AudioClip _ventClatterClip;
        private ParticleSystem _dustPs;

        public float CrawlWeight => _crawlWeight;
        public bool IsCrawling => _crawlWeight > 0.12f;
        public float DesiredCrawlHeadPitchDeg => -78f; // counters +76° bodyRigRoot pitch so eyes stare straight forward/up!

        private void Awake()
        {
            if (bodyCollider == null) bodyCollider = GetComponent<BoxCollider>();
            CaptureBase();
            EnsureAudioAndVfx();
        }

        private void OnDestroy()
        {
            if (_ventClatterClip != null) Destroy(_ventClatterClip);
        }

        public void Configure(
            Transform rigRoot,
            Transform upperSpine,
            Transform head,
            Transform lArm,
            Transform rArm,
            Transform lElbow,
            Transform rElbow,
            Transform lLeg,
            Transform rLeg,
            Transform lKnee,
            Transform rKnee,
            BoxCollider col,
            float blendSec = 0.45f)
        {
            bodyRigRoot = rigRoot;
            upperSpinePivot = upperSpine;
            headPivot = head;
            leftArmPivot = lArm;
            rightArmPivot = rArm;
            leftElbowPivot = lElbow;
            rightElbowPivot = rElbow;
            leftLegPivot = lLeg;
            rightLegPivot = rLeg;
            leftKneePivot = lKnee;
            rightKneePivot = rKnee;
            bodyCollider = col;
            blendDurationSec = Mathf.Max(0.10f, blendSec);
            _capturedBase = false;
            CaptureBase();
        }

        public void SetBlendDuration(float sec) => blendDurationSec = Mathf.Max(0.10f, sec);

        public void SetCrawlTarget(bool crawl) => _targetCrawlWeight = crawl ? 1f : 0f;

        public void ForceCrawlImmediate(bool crawl)
        {
            _targetCrawlWeight = crawl ? 1f : 0f;
            _crawlWeight = _targetCrawlWeight;
            ApplyCollider();
            if (!crawl)
            {
                ResetLimbOverridesToNeutral();
            }
        }

        public void ResetLimbOverridesToNeutral()
        {
            if (bodyRigRoot != null)
            {
                bodyRigRoot.localPosition = _baseRigLocalPos;
                bodyRigRoot.localRotation = Quaternion.identity;
            }

            if (upperSpinePivot != null) upperSpinePivot.localRotation = Quaternion.identity;
            if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.identity;
            if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.identity;
            if (leftElbowPivot != null) leftElbowPivot.localRotation = Quaternion.Euler(-14f, 0f, 0f);
            if (rightElbowPivot != null) rightElbowPivot.localRotation = Quaternion.Euler(-14f, 0f, 0f);
            if (leftLegPivot != null) leftLegPivot.localRotation = Quaternion.identity;
            if (rightLegPivot != null) rightLegPivot.localRotation = Quaternion.identity;
            if (leftKneePivot != null) leftKneePivot.localRotation = Quaternion.Euler(14f, 0f, 0f);
            if (rightKneePivot != null) rightKneePivot.localRotation = Quaternion.Euler(14f, 0f, 0f);
        }

        public void TriggerVentTransitionBurst()
        {
            if (_dustPs != null) _dustPs.Emit(24);
            if (_sfxSource != null && _ventClatterClip != null)
            {
                _sfxSource.pitch = Random.Range(0.86f, 1.12f);
                _sfxSource.PlayOneShot(_ventClatterClip, 0.90f);
            }
        }

        private void CaptureBase()
        {
            if (_capturedBase) return;
            if (bodyRigRoot != null) _baseRigLocalPos = Vector3.zero;
            _capturedBase = true;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            float rate = 1f / Mathf.Max(0.10f, blendDurationSec);
            _crawlWeight = Mathf.MoveTowards(_crawlWeight, _targetCrawlWeight, dt * rate);

            if (_crawlWeight > 0.05f)
            {
                _crawlPhase += dt * Mathf.Lerp(2.4f, 6.2f, _crawlWeight);
                _clatterTimer -= dt;
                if (_clatterTimer <= 0f)
                {
                    _clatterTimer = Random.Range(0.42f, 0.78f);
                    if (_sfxSource != null && _ventClatterClip != null && _targetCrawlWeight > 0.5f)
                    {
                        _sfxSource.pitch = Random.Range(0.88f, 1.24f);
                        _sfxSource.PlayOneShot(_ventClatterClip, 0.42f * _crawlWeight);
                    }
                }
            }

            ApplyCollider();
        }

        private void ApplyCollider()
        {
            if (bodyCollider == null) return;
            float w = Mathf.SmoothStep(0f, 1f, _crawlWeight);
            bodyCollider.size = Vector3.Lerp(hunchedColliderSize, crawlColliderSize, w);
            bodyCollider.center = Vector3.Lerp(hunchedColliderCenter, crawlColliderCenter, w);
        }

        private void LateUpdate()
        {
            float w = Mathf.SmoothStep(0f, 1f, _crawlWeight);
            if (w <= 0.001f)
            {
                // Keep secondary joints gently digitigrade / crooked when standing hunched!
                if (leftElbowPivot != null) leftElbowPivot.localRotation = Quaternion.Euler(-16f, 0f, 0f);
                if (rightElbowPivot != null) rightElbowPivot.localRotation = Quaternion.Euler(-18f, 0f, 0f);
                if (leftKneePivot != null) leftKneePivot.localRotation = Quaternion.Euler(22f, 0f, 0f);
                if (rightKneePivot != null) rightKneePivot.localRotation = Quaternion.Euler(22f, 0f, 0f);
                return;
            }

            float cyc = Mathf.Sin(_crawlPhase);
            float cycOpp = -cyc;
            float lift = Mathf.Abs(Mathf.Cos(_crawlPhase));
            const float bodyPitchDeg = 76f;
            float pRad = bodyPitchDeg * Mathf.Deg2Rad;

            if (bodyRigRoot != null)
            {
                // Compensate pivot-at-feet so local pelvis (0, 1.64, 0) lands at world (0, 0.44m, -0.35m)!
                float compY = crawlPelvisWorldY - pelvisLocalY * Mathf.Cos(pRad);
                float compZ = -pelvisLocalY * Mathf.Sin(pRad) + 0.35f;
                Vector3 crawlPos = new Vector3(cyc * 0.04f, compY + lift * 0.03f, compZ);
                bodyRigRoot.localPosition = Vector3.Lerp(bodyRigRoot.localPosition, crawlPos, w);

                Quaternion crawlRot = Quaternion.Euler(bodyPitchDeg, cyc * 6f, cyc * 8f);
                bodyRigRoot.localRotation = Quaternion.Slerp(bodyRigRoot.localRotation, crawlRot, w);
            }

            if (upperSpinePivot != null)
            {
                upperSpinePivot.localRotation = Quaternion.Slerp(
                    upperSpinePivot.localRotation,
                    Quaternion.Euler(6f, -cyc * 5f, cyc * 4f),
                    w);
            }

            // Reach long spindly arms FAR forward OUTSIDE the skull with elbows bent HIGH toward vent ceiling!
            if (leftArmPivot != null)
            {
                Quaternion reachL = Quaternion.Euler(-138f + cyc * 14f, -24f, 28f);
                leftArmPivot.localRotation = Quaternion.Slerp(leftArmPivot.localRotation, reachL, w);
            }

            if (rightArmPivot != null)
            {
                Quaternion reachR = Quaternion.Euler(-138f + cycOpp * 14f, 24f, -28f);
                rightArmPivot.localRotation = Quaternion.Slerp(rightArmPivot.localRotation, reachR, w);
            }

            if (leftElbowPivot != null)
            {
                Quaternion elL = Quaternion.Euler(-52f - Mathf.Max(0f, cyc) * 16f, 0f, 12f);
                leftElbowPivot.localRotation = Quaternion.Slerp(Quaternion.Euler(-16f, 0f, 0f), elL, w);
            }

            if (rightElbowPivot != null)
            {
                Quaternion elR = Quaternion.Euler(-52f - Mathf.Max(0f, cycOpp) * 16f, 0f, -12f);
                rightElbowPivot.localRotation = Quaternion.Slerp(Quaternion.Euler(-18f, 0f, 0f), elR, w);
            }

            // Spider-like splayed knees pulled wide outward & slightly forward, shins angled back low to the floor!
            if (leftLegPivot != null)
            {
                Quaternion thighL = Quaternion.Euler(-52f + cycOpp * 14f, -22f, -28f);
                leftLegPivot.localRotation = Quaternion.Slerp(leftLegPivot.localRotation, thighL, w);
            }

            if (rightLegPivot != null)
            {
                Quaternion thighR = Quaternion.Euler(-52f + cyc * 14f, 22f, 28f);
                rightLegPivot.localRotation = Quaternion.Slerp(rightLegPivot.localRotation, thighR, w);
            }

            if (leftKneePivot != null)
            {
                Quaternion shinL = Quaternion.Euler(108f + Mathf.Max(0f, cycOpp) * 14f, 0f, 0f);
                leftKneePivot.localRotation = Quaternion.Slerp(Quaternion.Euler(22f, 0f, 0f), shinL, w);
            }

            if (rightKneePivot != null)
            {
                Quaternion shinR = Quaternion.Euler(108f + Mathf.Max(0f, cyc) * 14f, 0f, 0f);
                rightKneePivot.localRotation = Quaternion.Slerp(Quaternion.Euler(22f, 0f, 0f), shinR, w);
            }

            if (headPivot != null && GetComponent<HunterEyeController>() == null)
            {
                Quaternion stareRot = Quaternion.Euler(DesiredCrawlHeadPitchDeg, cyc * 8f, -8f);
                headPivot.localRotation = Quaternion.Slerp(headPivot.localRotation, stareRot, w);
            }
        }

        private void EnsureAudioAndVfx()
        {
            const int sr = 22050;
            int len = (int)(sr * 0.36f);
            float[] buf = new float[len];
            var rng = new System.Random(4191);
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.24f);
                float scrape = lp * (0.4f + 0.6f * Mathf.Sin(t * 58f)) * Mathf.Exp(-t * 4.5f) * 0.7f;
                float tinClack = Mathf.Sin(t * Mathf.PI * 2f * (340f + Mathf.Sin(t * 40f) * 65f)) * Mathf.Exp(-t * 14f) * 0.35f;
                buf[i] = Mathf.Clamp(scrape + tinClack, -1f, 1f);
            }

            _ventClatterClip = AudioClip.Create("Greybox_HunterVentClatter", len, 1, sr, false);
            _ventClatterClip.SetData(buf, 0);

            // Dedicated child GameObject so GeigerHunterAI's AudioLowPassFilter on root never logs a clip-timing warning!
            GameObject aGo = new GameObject("VentCrawlAudio");
            aGo.transform.SetParent(transform, false);
            _sfxSource = aGo.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 1f;
            _sfxSource.minDistance = 2.0f;
            _sfxSource.maxDistance = 28.0f;
            _sfxSource.clip = _ventClatterClip;
            KlaxonAudioGroups.Route(_sfxSource, KlaxonAudioChannel.SFX);

            Shader pSh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            GameObject dGo = new GameObject("VentCrawlDust");
            dGo.transform.SetParent(transform, false);
            dGo.transform.localPosition = new Vector3(0f, 0.38f, 0.45f);
            _dustPs = dGo.AddComponent<ParticleSystem>();
            var dm = _dustPs.main;
            dm.playOnAwake = false;
            dm.loop = false;
            dm.maxParticles = 32;
            dm.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.35f);
            dm.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
            dm.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.42f);
            dm.startColor = new Color(0.55f, 0.57f, 0.55f, 0.36f);
            dm.gravityModifier = 0.20f;
            var em = _dustPs.emission;
            em.enabled = false;
            if (pSh != null)
            {
                Material m = new Material(pSh);
                m.SetFloat("_Surface", 1f);
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.renderQueue = 3000;
                m.SetColor("_BaseColor", new Color(0.55f, 0.57f, 0.55f, 0.36f));
                dGo.GetComponent<ParticleSystemRenderer>().material = m;
            }
        }
    }
}
