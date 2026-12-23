using Klaxon.Containment;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Klaxon.AI
{
    /// <summary>
    /// Procedural wall-scraping clawed arm controller for the Geiger Hunter ("Aura Farm" update).
    /// - Lightweight analytical 2-bone IK (shoulder -> elbow -> wrist), ZERO active-ragdoll simulation.
    /// - Horizontal raycasts ignoring Players, BombDolly, open SpringDoubleDoors, and triggers.
    /// - Side-switch hysteresis (2.5s lock + >=0.35m margin) preventing jitter in centered hallways.
    /// - Perlin concrete-seam chatter, stride-synced "drag-catch-drag" rhythm, high/back unnatural elbow bend,
    ///   subtle torso wall lean (6–10°), and flexing fingers when stopped to listen.
    /// - Spatialized concrete-rasp vs. metal-screech audio loop + pooled dust/spark particles + capped scuff queue.
    /// - F3 toggles debug gizmos (OFF by default).
    /// </summary>
    public sealed class HunterWallScrapeIK : MonoBehaviour
    {
        [SerializeField] private HunterAuraConfigSO auraConfig;
        [SerializeField] private GeigerHunterAI hunterAI;
        [SerializeField] private Transform bodyRigRoot;

        [Header("Articulated Left Arm Bone Chain")]
        [SerializeField] private Transform leftShoulder;
        [SerializeField] private Transform leftElbow;
        [SerializeField] private Transform leftWrist;
        [SerializeField] private Transform leftClawTip;
        [SerializeField] private Transform[] leftFingers;

        [Header("Articulated Right Arm Bone Chain")]
        [SerializeField] private Transform rightShoulder;
        [SerializeField] private Transform rightElbow;
        [SerializeField] private Transform rightWrist;
        [SerializeField] private Transform rightClawTip;
        [SerializeField] private Transform[] rightFingers;

        private float _upperLenL = 0.68f, _lowerLenL = 0.92f;
        private float _upperLenR = 0.68f, _lowerLenR = 0.92f;

        private int _activeSide; // -1 = left, +1 = right, 0 = none
        private float _sideLockTimer;
        private float _ikWeight;
        private float _ikWeightVel;
        private bool _hasWallHit;
        private bool _isMetalSurface;
        private Vector3 _targetHitPos;
        private Vector3 _targetHitNormal = Vector3.right;
        private Vector3 _smoothedWristPos;
        private Vector3 _lastScuffPos;

        // Cached audio & pooled VFX
        private AudioSource _scrapeAudio;
        private AudioClip _concreteScrapeLoop;
        private AudioClip _metalScrapeLoop;
        private AudioClip _catchTickClip;
        private float _catchTickTimer;
        private ParticleSystem _dustPs;
        private ParticleSystem _sparkPs;
        private GameObject[] _scuffPool;
        private int _scuffIdx;
        private Material _scuffMat;

        private bool _gizmosOn;
        private HunterVentCrawler _ventCrawler;
        private RaycastHit _debugHit;
        private bool _debugHasHit;
        private Vector3 _debugRayOrigin;
        private Vector3 _debugWristTarget;

        public int ActiveSide => _activeSide;
        public float IkWeight => _ikWeight;
        public bool IsScrapingMetal => _isMetalSurface;

        public void Configure(
            HunterAuraConfigSO cfg,
            GeigerHunterAI ai,
            Transform rigRoot,
            Transform lSh, Transform lEl, Transform lWr, Transform lTip, Transform[] lFing,
            Transform rSh, Transform rEl, Transform rWr, Transform rTip, Transform[] rFing)
        {
            auraConfig = cfg;
            hunterAI = ai;
            bodyRigRoot = rigRoot;
            leftShoulder = lSh; leftElbow = lEl; leftWrist = lWr; leftClawTip = lTip; leftFingers = lFing;
            rightShoulder = rSh; rightElbow = rEl; rightWrist = rWr; rightClawTip = rTip; rightFingers = rFing;
            CacheBoneLengths();
        }

        private void Awake()
        {
            if (hunterAI == null) hunterAI = GetComponent<GeigerHunterAI>();
            _ventCrawler = GetComponent<HunterVentCrawler>();
            CacheBoneLengths();
            EnsureAudio();
            EnsureVfxPools();
            _gizmosOn = auraConfig != null && auraConfig.showDebugGizmos;
        }

        private void OnDestroy()
        {
            if (_concreteScrapeLoop != null) Destroy(_concreteScrapeLoop);
            if (_metalScrapeLoop != null) Destroy(_metalScrapeLoop);
            if (_catchTickClip != null) Destroy(_catchTickClip);
            if (_scuffMat != null) Destroy(_scuffMat);
            if (_scuffPool != null)
            {
                for (int i = 0; i < _scuffPool.Length; i++)
                {
                    if (_scuffPool[i] != null) Destroy(_scuffPool[i]);
                }
            }
        }

        private void CacheBoneLengths()
        {
            if (leftShoulder != null && leftElbow != null) _upperLenL = Mathf.Max(0.25f, Vector3.Distance(leftShoulder.position, leftElbow.position));
            if (leftElbow != null && leftWrist != null) _lowerLenL = Mathf.Max(0.25f, Vector3.Distance(leftElbow.position, leftWrist.position));
            if (rightShoulder != null && rightElbow != null) _upperLenR = Mathf.Max(0.25f, Vector3.Distance(rightShoulder.position, rightElbow.position));
            if (rightElbow != null && rightWrist != null) _lowerLenR = Mathf.Max(0.25f, Vector3.Distance(rightElbow.position, rightWrist.position));
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame)
            {
                _gizmosOn = !_gizmosOn;
            }
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (hunterAI == null || dt <= 0.0001f) return;

            float crawlW = _ventCrawler != null ? _ventCrawler.CrawlWeight : 0f;
            bool activeState = crawlW < 0.25f && (hunterAI.State == HunterState.Stalk
                || hunterAI.State == HunterState.InvestigateNoise
                || hunterAI.State == HunterState.ClosePursuit);
            float speed = hunterAI.CurrentMoveSpeed;

            float range = Mathf.Max(2.10f, auraConfig != null ? auraConfig.wallDetectRangeM : 2.15f);
            float hysteresisSec = auraConfig != null ? auraConfig.sideSwitchHysteresisSec : 2.5f;
            float marginM = auraConfig != null ? auraConfig.sideSwitchMarginM : 0.35f;
            float dampSec = auraConfig != null ? auraConfig.ikBlendDampSec : 0.30f;

            _sideLockTimer = Mathf.Max(0f, _sideLockTimer - dt);

            Vector3 origin = transform.position + Vector3.up * 1.95f;
            _debugRayOrigin = origin;
            bool hitL = CastWall(origin, -transform.right, range, out RaycastHit lHit);
            bool hitR = CastWall(origin, transform.right, range, out RaycastHit rHit);

            // Side selection with hysteresis lock so arm never ping-pongs in centered corridors!
            int desiredSide = _activeSide;
            if (hitL && !hitR) desiredSide = -1;
            else if (hitR && !hitL) desiredSide = 1;
            else if (hitL && hitR)
            {
                if (_activeSide == 0 || (_sideLockTimer <= 0f))
                {
                    if (_activeSide == -1 && rHit.distance + marginM < lHit.distance) desiredSide = 1;
                    else if (_activeSide == 1 && lHit.distance + marginM < rHit.distance) desiredSide = -1;
                    else if (_activeSide == 0) desiredSide = lHit.distance <= rHit.distance ? -1 : 1;
                }
            }
            else
            {
                desiredSide = 0;
            }

            if (desiredSide != _activeSide && (desiredSide == 0 || _sideLockTimer <= 0f || _activeSide == 0))
            {
                _activeSide = desiredSide;
                _sideLockTimer = hysteresisSec;
            }

            RaycastHit activeHit = default;
            _hasWallHit = false;
            if (activeState && _activeSide == -1 && hitL) { activeHit = lHit; _hasWallHit = true; }
            else if (activeState && _activeSide == 1 && hitR) { activeHit = rHit; _hasWallHit = true; }
            _debugHasHit = _hasWallHit;
            if (_hasWallHit) _debugHit = activeHit;

            // Smooth IK blend in/out (even when stopped to "listen" keep hand planted flat if wall is next to Hunter!)
            float targetWeight = _hasWallHit ? 1f : 0f;
            _ikWeight = Mathf.SmoothDamp(_ikWeight, targetWeight, ref _ikWeightVel, dampSec);

            if (_hasWallHit)
            {
                _targetHitPos = activeHit.point;
                _targetHitNormal = activeHit.normal;
                _isMetalSurface = IsMetalColliderSafe(activeHit.collider);
            }

            // Torso lean 6–10° toward active scraping wall for unsettling asymmetric silhouette!
            if (bodyRigRoot != null && _ikWeight > 0.01f && _activeSide != 0)
            {
                float leanDeg = (auraConfig != null ? auraConfig.torsoWallLeanDeg : 8.0f) * _ikWeight;
                bodyRigRoot.localRotation *= Quaternion.Euler(0f, 0f, -_activeSide * leanDeg);
            }

            if (_ikWeight > 0.02f && _activeSide != 0)
            {
                Transform sh = _activeSide < 0 ? leftShoulder : rightShoulder;
                Transform el = _activeSide < 0 ? leftElbow : rightElbow;
                Transform wr = _activeSide < 0 ? leftWrist : rightWrist;
                Transform tip = _activeSide < 0 ? leftClawTip : rightClawTip;
                Transform[] fingers = _activeSide < 0 ? leftFingers : rightFingers;
                float uLen = _activeSide < 0 ? _upperLenL : _upperLenR;
                float lLen = _activeSide < 0 ? _lowerLenL : _lowerLenR;

                if (sh != null && el != null && wr != null)
                {
                    float wallOff = auraConfig != null ? auraConfig.wristWallOffsetM : 0.06f;
                    float nAmp = auraConfig != null ? auraConfig.dragNoiseAmplitude : 0.035f;
                    float nFreq = auraConfig != null ? auraConfig.dragNoiseFreq : 5.2f;

                    // Stride-synced "drag-catch-drag" trailing lag + Perlin concrete chatter
                    float catchPhase = Mathf.Sin(hunterAI.StridePhase);
                    float backLag = speed > 0.25f ? Mathf.Lerp(0.10f, 0.34f, Mathf.Clamp01(catchPhase * 0.5f + 0.5f)) : 0.02f;
                    float jitterY = (Mathf.PerlinNoise(Time.time * nFreq, 3.1f) - 0.5f) * 2f * nAmp * Mathf.Clamp01(speed);
                    float jitterZ = (Mathf.PerlinNoise(1.7f, Time.time * nFreq) - 0.5f) * 2f * nAmp * Mathf.Clamp01(speed);

                    Vector3 rawTarget = _targetHitPos + _targetHitNormal * wallOff
                        - transform.forward * backLag
                        + Vector3.up * (jitterY - 0.14f)
                        + transform.forward * jitterZ;

                    if (_smoothedWristPos == Vector3.zero) _smoothedWristPos = rawTarget;
                    _smoothedWristPos = Vector3.Lerp(_smoothedWristPos, rawTarget, 1f - Mathf.Exp(-14f * dt));
                    _debugWristTarget = _smoothedWristPos;

                    // Keep elbow bent awkwardly high & backward so silhouette reads hunched/unnatural!
                    Vector3 elbowHint = sh.position - transform.forward * 0.45f + Vector3.up * 0.55f + _targetHitNormal * 0.18f;
                    SolveTwoBoneIK(sh, el, wr, Vector3.Lerp(wr.position, _smoothedWristPos, _ikWeight), elbowHint, uLen, lLen);

                    // Flush palm to wall normal + trailing splayed claw flex (flexing in place when stopped to listen!)
                    Quaternion palmRot = Quaternion.LookRotation(-_targetHitNormal, -transform.forward * 0.25f + Vector3.down * 0.75f);
                    wr.rotation = Quaternion.Slerp(wr.rotation, palmRot, _ikWeight * 0.85f);
                    AnimateClaws(fingers, speed, dt);

                    UpdateAudioAndVfx(tip != null ? tip.position : wr.position, speed, dt);
                }
            }
            else
            {
                if (_scrapeAudio != null && _scrapeAudio.isPlaying) _scrapeAudio.volume = Mathf.MoveTowards(_scrapeAudio.volume, 0f, dt * 4f);
                AnimateClaws(leftFingers, 0f, dt);
                AnimateClaws(rightFingers, 0f, dt);
            }
        }

        private void AnimateClaws(Transform[] fingers, float speed, float dt)
        {
            if (fingers == null) return;
            for (int i = 0; i < fingers.Length; i++)
            {
                if (fingers[i] == null) continue;
                // Subtle eerie curling/flexing when listening stationary; splayed backward when dragging.
                float flex = speed < 0.25f
                    ? Mathf.Sin(Time.time * 2.6f + i * 0.9f) * 14f + 16f
                    : 8f + Mathf.Sin(hunterAI.StridePhase + i * 0.55f) * 6f;
                float splay = (i - 1.5f) * 9.5f;
                fingers[i].localRotation = Quaternion.Slerp(fingers[i].localRotation, Quaternion.Euler(flex, splay, 0f), dt * 10f);
            }
        }

        private void UpdateAudioAndVfx(Vector3 contactPos, float speed, float dt)
        {
            bool dragging = _ikWeight > 0.20f && speed > (auraConfig != null ? auraConfig.minMoveSpeedForScrapeMps : 0.25f);

            if (_scrapeAudio != null)
            {
                _scrapeAudio.transform.position = contactPos;
                AudioClip desiredClip = _isMetalSurface ? _metalScrapeLoop : _concreteScrapeLoop;
                if (_scrapeAudio.clip != desiredClip)
                {
                    _scrapeAudio.clip = desiredClip;
                    if (dragging) _scrapeAudio.Play();
                }

                if (dragging)
                {
                    if (!_scrapeAudio.isPlaying) _scrapeAudio.Play();
                    float vol = Mathf.Clamp01(_ikWeight * Mathf.InverseLerp(0.1f, 2.8f, speed)) * 0.58f;
                    _scrapeAudio.volume = Mathf.Lerp(_scrapeAudio.volume, vol, dt * 8f);
                    _scrapeAudio.pitch = Mathf.Lerp(0.82f, 1.24f, Mathf.Clamp01(speed / 3.1f));

                    _catchTickTimer -= dt;
                    if (_catchTickTimer <= 0f && _catchTickClip != null)
                    {
                        _catchTickTimer = Random.Range(0.28f, 0.95f);
                        _scrapeAudio.PlayOneShot(_catchTickClip, 0.35f);
                    }
                }
                else
                {
                    _scrapeAudio.volume = Mathf.MoveTowards(_scrapeAudio.volume, 0f, dt * 5f);
                }
            }

            if (!dragging) return;

            if (_dustPs != null)
            {
                _dustPs.transform.position = contactPos;
                var em = _dustPs.emission;
                em.rateOverTime = _isMetalSurface ? 2f : (auraConfig != null ? auraConfig.concreteDustRatePerSec : 10f);
                if (!_dustPs.isPlaying) _dustPs.Play();
            }

            float sparkProb = auraConfig != null ? auraConfig.metalSparkProbability : 0.38f;
            if (_isMetalSurface && _sparkPs != null && Random.value < sparkProb * dt * 12f)
            {
                _sparkPs.transform.position = contactPos;
                _sparkPs.Emit(Random.Range(1, 3));
            }

            // Optional cheap circular scuff queue (zero URP decal projector passes!)
            if (auraConfig != null && auraConfig.enableScratchScuffs && _scuffPool != null &&
                Vector3.Distance(contactPos, _lastScuffPos) >= 0.42f)
            {
                _lastScuffPos = contactPos;
                GameObject q = _scuffPool[_scuffIdx % _scuffPool.Length];
                _scuffIdx++;
                if (q != null)
                {
                    q.transform.SetPositionAndRotation(
                        _targetHitPos + _targetHitNormal * 0.008f,
                        Quaternion.LookRotation(-_targetHitNormal, Vector3.up) * Quaternion.Euler(0f, 0f, Random.Range(-8f, 8f)));
                    q.SetActive(true);
                }
            }
        }

        private bool CastWall(Vector3 origin, Vector3 dir, float range, out RaycastHit bestHit)
        {
            bestHit = default;
            float bestDist = float.MaxValue;
            RaycastHit[] hits = Physics.SphereCastAll(origin, 0.12f, dir, range, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null) continue;
                if (c.transform.IsChildOf(transform)) continue;
                if (c.CompareTag("Player")) continue;
                if (c.transform.root.name == "BombDolly") continue;
                if (c.GetComponentInParent<SpringDoubleDoor>() != null) continue;
                if (hits[i].distance < 0.05f || hits[i].distance >= bestDist) continue;
                bestDist = hits[i].distance;
                bestHit = hits[i];
            }

            return bestDist < float.MaxValue;
        }

        private static void SolveTwoBoneIK(Transform root, Transform mid, Transform tip, Vector3 targetPos, Vector3 hintPos, float lenA, float lenB)
        {
            Vector3 rootPos = root.position;
            Vector3 toTarget = targetPos - rootPos;
            float dist = Mathf.Clamp(toTarget.magnitude, 0.05f, (lenA + lenB) * 0.992f);
            Vector3 dir = toTarget.normalized;

            // Law of cosines for elbow bend angle
            float cosA = Mathf.Clamp((lenA * lenA + dist * dist - lenB * lenB) / (2f * lenA * dist), -1f, 1f);
            float sinA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));

            Vector3 bendPlane = Vector3.Cross(dir, (hintPos - rootPos).normalized);
            if (bendPlane.sqrMagnitude < 0.0001f) bendPlane = Vector3.Cross(dir, Vector3.up);
            bendPlane.Normalize();
            Vector3 elbowDir = Vector3.Cross(bendPlane, dir).normalized;

            Vector3 elbowPos = rootPos + dir * (lenA * cosA) + elbowDir * (lenA * sinA);

            // Rotate bones along their local -Y down axis (our arm segments extend toward -Y).
            root.rotation = Quaternion.FromToRotation(root.TransformDirection(Vector3.down), (elbowPos - rootPos).normalized) * root.rotation;
            mid.position = elbowPos;
            mid.rotation = Quaternion.FromToRotation(mid.TransformDirection(Vector3.down), (targetPos - elbowPos).normalized) * mid.rotation;
            tip.position = targetPos;
        }

        private static bool IsMetalColliderSafe(Collider col)
        {
            if (col == null) return false;
            string n = col.name ?? string.Empty;
            if (n.Contains("Pipe") || n.Contains("Frame") || n.Contains("Door") || n.Contains("Uline") ||
                n.Contains("Rack") || n.Contains("Grate") || n.Contains("Locker") || n.Contains("Cabinet"))
            {
                return true;
            }

            try
            {
                return col.CompareTag("Metal");
            }
            catch (UnityException)
            {
                return false;
            }
        }

        private void EnsureAudio()
        {
            GameObject ao = new GameObject("ClawScrapeAudioAnchor");
            ao.transform.SetParent(transform, false);
            _scrapeAudio = ao.AddComponent<AudioSource>();
            _scrapeAudio.playOnAwake = false;
            _scrapeAudio.loop = true;
            _scrapeAudio.spatialBlend = 1.0f;
            _scrapeAudio.minDistance = 1.8f;
            _scrapeAudio.maxDistance = 20.0f;
            _scrapeAudio.volume = 0f;
            Klaxon.Core.KlaxonAudioGroups.Route(_scrapeAudio, Klaxon.Core.KlaxonAudioChannel.SFX);

            const int sr = 22050;
            int len = sr * 1;
            float[] conc = new float[len];
            float[] met = new float[len];
            var rng = new System.Random(4141);
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.24f);
                float rasp = Mathf.Sin(t * Mathf.PI * 2f * 135f) * 0.25f + lp * 0.85f;
                conc[i] = Mathf.Clamp(rasp * 0.65f, -1f, 1f);
                float screech = (Mathf.Sin(t * Mathf.PI * 2f * 1480f + Mathf.Sin(t * 18f) * 0.5f) * 0.45f
                    + Mathf.Sin(t * Mathf.PI * 2f * 2310f) * 0.30f + n * 0.25f);
                met[i] = Mathf.Clamp(screech * 0.52f, -1f, 1f);
            }

            _concreteScrapeLoop = AudioClip.Create("Greybox_ClawConcreteScrape", len, 1, sr, false);
            _concreteScrapeLoop.SetData(conc, 0);
            _metalScrapeLoop = AudioClip.Create("Greybox_ClawMetalScreech", len, 1, sr, false);
            _metalScrapeLoop.SetData(met, 0);

            int cLen = (int)(sr * 0.045f);
            float[] ct = new float[cLen];
            for (int i = 0; i < cLen; i++)
            {
                float t = i / (float)sr;
                ct[i] = Mathf.Clamp(((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 95f), -1f, 1f);
            }

            _catchTickClip = AudioClip.Create("Greybox_ClawCatchTick", cLen, 1, sr, false);
            _catchTickClip.SetData(ct, 0);
            _scrapeAudio.clip = _concreteScrapeLoop;
        }

        private void EnsureVfxPools()
        {
            Shader pSh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");

            GameObject dGo = new GameObject("ClawDustParticles");
            dGo.transform.SetParent(transform, false);
            _dustPs = dGo.AddComponent<ParticleSystem>();
            var dm = _dustPs.main;
            dm.playOnAwake = false; dm.loop = true; dm.maxParticles = 32;
            dm.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
            dm.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.35f);
            dm.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
            dm.gravityModifier = 0.65f;
            dm.simulationSpace = ParticleSystemSimulationSpace.World;
            dm.startColor = new Color(0.55f, 0.56f, 0.54f, 0.45f);
            if (pSh != null)
            {
                var mat = new Material(pSh);
                mat.SetFloat("_Surface", 1f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                dGo.GetComponent<ParticleSystemRenderer>().material = mat;
            }

            GameObject sGo = new GameObject("ClawSparkParticles");
            sGo.transform.SetParent(transform, false);
            _sparkPs = sGo.AddComponent<ParticleSystem>();
            var sm = _sparkPs.main;
            sm.playOnAwake = false; sm.loop = false; sm.maxParticles = 24;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.038f);
            sm.gravityModifier = 0.95f;
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            sm.startColor = new Color(2.8f, 1.8f, 0.6f, 1f); // HDR sparks exceed Bloom threshold!
            var se = _sparkPs.emission; se.rateOverTime = 0f;
            if (pSh != null)
            {
                var smat = new Material(pSh);
                smat.SetColor("_BaseColor", new Color(2.8f, 1.8f, 0.6f, 1f));
                sGo.GetComponent<ParticleSystemRenderer>().material = smat;
            }

            // Capped scratch scuff quad pool (max 24 tiny quads, zero URP decal pass spikes!)
            int count = auraConfig != null ? Mathf.Clamp(auraConfig.maxScratchScuffs, 0, 32) : 24;
            if (count > 0)
            {
                _scuffPool = new GameObject[count];
                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                _scuffMat = new Material(unlit);
                _scuffMat.SetFloat("_Surface", 1f);
                _scuffMat.SetColor("_BaseColor", new Color(0.04f, 0.04f, 0.04f, 0.6f));
                for (int i = 0; i < count; i++)
                {
                    GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    q.name = $"ClawScuff_{i}";
                    Destroy(q.GetComponent<Collider>());
                    q.transform.localScale = new Vector3(0.28f, 0.055f, 1f);
                    q.GetComponent<Renderer>().sharedMaterial = _scuffMat;
                    q.SetActive(false);
                    _scuffPool[i] = q;
                }
            }
        }

        private void OnDrawGizmos()
        {
            if (!_gizmosOn && (auraConfig == null || !auraConfig.showDebugGizmos)) return;
            float range = auraConfig != null ? auraConfig.wallDetectRangeM : 1.68f;
            Vector3 origin = Application.isPlaying ? _debugRayOrigin : transform.position + Vector3.up * 1.95f;
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(origin, origin - transform.right * range);
            Gizmos.DrawLine(origin, origin + transform.right * range);

            if (_debugHasHit)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawSphere(_debugHit.point, 0.08f);
                Gizmos.DrawLine(_debugHit.point, _debugHit.point + _debugHit.normal * 0.45f);
                Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(_debugWristTarget, 0.10f);
            }

            // Head gaze cone preview
            Gizmos.color = new Color(1f, 0.7f, 0.2f, 0.45f);
            Gizmos.DrawRay(origin + Vector3.up * 0.4f, transform.forward * 4.0f);
        }
    }
}
