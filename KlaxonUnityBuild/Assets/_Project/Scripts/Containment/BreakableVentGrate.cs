using Klaxon.Acoustics;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Massive heavy bolted industrial ventilation grate (~2.6m W x 2.8m H) sealing the Geiger Hunter's
    /// dark recessed service shaft. Players CANNOT open it with [E] or walk inside early.
    /// On Hunter awaken: bolts shear with sparks + concrete dust + booming r=32m metallic RIP/CRASH SFX;
    /// the grate hinges/detaches violently outward onto the floor, then settles non-blocking so it never traps the dolly.
    /// </summary>
    public sealed class BreakableVentGrate : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GameObject grateLeafObject;
        [SerializeField] private BoxCollider blockingSealCollider;
        [SerializeField] private Light shaftCrimsonGlow;

        [Header("Burst Settings")]
        [SerializeField] private float breakImpulseForce = 420f;
        [SerializeField] private float settleAfterSec = 2.2f;

        private Rigidbody _grateRb;
        private Vector3 _initialLeafLocalPos;
        private Quaternion _initialLeafLocalRot;
        private bool _isBroken;
        private float _settleTimer;
        private float _ambientThudTimer = 6.5f;

        private AudioSource _sfxSource;
        private AudioClip _ripCrashClip;
        private AudioClip _distantThudClip;
        private ParticleSystem _sparkPs;
        private ParticleSystem _dustPs;

        public bool IsBroken => _isBroken;

        private void Awake()
        {
            if (grateLeafObject != null)
            {
                _initialLeafLocalPos = grateLeafObject.transform.localPosition;
                _initialLeafLocalRot = grateLeafObject.transform.localRotation;
                _grateRb = grateLeafObject.GetComponent<Rigidbody>();
                if (_grateRb == null)
                {
                    _grateRb = grateLeafObject.AddComponent<Rigidbody>();
                }

                _grateRb.mass = 65f;
                _grateRb.isKinematic = true;
                _grateRb.interpolation = RigidbodyInterpolation.Interpolate;
                _grateRb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }

            EnsureAudioAndVfx();
        }

        private void OnDestroy()
        {
            if (_ripCrashClip != null) Destroy(_ripCrashClip);
            if (_distantThudClip != null) Destroy(_distantThudClip);
        }

        public void Configure(GameObject grateLeaf, BoxCollider sealCollider, Light crimsonShaftLight)
        {
            grateLeafObject = grateLeaf;
            blockingSealCollider = sealCollider;
            shaftCrimsonGlow = crimsonShaftLight;
            if (grateLeafObject != null)
            {
                _initialLeafLocalPos = grateLeafObject.transform.localPosition;
                _initialLeafLocalRot = grateLeafObject.transform.localRotation;
            }
        }

        public void BreakOpen(Vector3 outwardDir)
        {
            if (_isBroken) return;
            _isBroken = true;
            _settleTimer = settleAfterSec;

            if (blockingSealCollider != null) blockingSealCollider.enabled = false;
            if (outwardDir.sqrMagnitude < 0.01f) outwardDir = -transform.right;
            outwardDir.Normalize();

            if (_grateRb != null)
            {
                // Ignore frame/wall collisions immediately so the sheared grate ALWAYS flies cleanly outward onto the floor!
                Collider[] myCols = grateLeafObject != null ? grateLeafObject.GetComponentsInChildren<Collider>(true) : null;
                Collider[] frameCols = GetComponentsInChildren<Collider>(true);
                if (myCols != null && frameCols != null)
                {
                    for (int i = 0; i < myCols.Length; i++)
                        for (int j = 0; j < frameCols.Length; j++)
                            if (myCols[i] != null && frameCols[j] != null && myCols[i] != frameCols[j])
                                Physics.IgnoreCollision(myCols[i], frameCols[j], true);
                }

                // Clear floor/wall snag on adjacent Main_WallR edges while bursting free.
                Collider[] nearby = Physics.OverlapSphere(transform.position + Vector3.up * 1.4f, 1.8f);
                if (myCols != null)
                {
                    for (int n = 0; n < nearby.Length; n++)
                    {
                        if (nearby[n] == null || nearby[n].name.StartsWith("Floor_")) continue;
                        for (int i = 0; i < myCols.Length; i++)
                        {
                            if (myCols[i] != null && myCols[i] != nearby[n])
                                Physics.IgnoreCollision(myCols[i], nearby[n], true);
                        }
                    }
                }

                _grateRb.isKinematic = false;
                _grateRb.WakeUp();
                _grateRb.AddForce(outwardDir * (breakImpulseForce * 1.35f) + Vector3.up * 140f, ForceMode.Impulse);
                _grateRb.AddTorque(new Vector3(Random.Range(-18f, 18f), Random.Range(-32f, 32f), Random.Range(65f, 105f)), ForceMode.Impulse);
            }

            if (_sparkPs != null) _sparkPs.Emit(40);
            if (_dustPs != null) _dustPs.Emit(48);

            if (_sfxSource != null && _ripCrashClip != null)
            {
                _sfxSource.PlayOneShot(_ripCrashClip, 1.0f);
            }

            AcousticBus.Emit(AcousticEventId.ACT_DOLLY_DROP, transform.position, 32f, 0, 0);
            TraumaCamera.AddTraumaAt(0.72f, transform.position, 32f);
            Debug.Log("[KLAXON] Sealed ventilation grate sheared open by Geiger Hunter!");
        }

        public void ResetGrate()
        {
            _isBroken = false;
            _settleTimer = 0f;
            _ambientThudTimer = Random.Range(6f, 11f);
            if (blockingSealCollider != null) blockingSealCollider.enabled = true;
            if (_grateRb != null)
            {
                if (!_grateRb.isKinematic)
                {
                    _grateRb.linearVelocity = Vector3.zero;
                    _grateRb.angularVelocity = Vector3.zero;
                }

                _grateRb.isKinematic = true;
            }

            if (grateLeafObject != null)
            {
                grateLeafObject.transform.localPosition = _initialLeafLocalPos;
                grateLeafObject.transform.localRotation = _initialLeafLocalRot;
                Collider[] cols = grateLeafObject.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null) cols[i].enabled = true;
                }
            }
        }

        private void Update()
        {
            if (!_isBroken)
            {
                _ambientThudTimer -= Time.deltaTime;
                if (_ambientThudTimer <= 0f)
                {
                    _ambientThudTimer = Random.Range(9f, 16f);
                    if (_sfxSource != null && _distantThudClip != null)
                    {
                        _sfxSource.pitch = Random.Range(0.75f, 0.96f);
                        _sfxSource.PlayOneShot(_distantThudClip, 0.36f);
                    }
                }

                if (shaftCrimsonGlow != null)
                {
                    shaftCrimsonGlow.intensity = 1.05f + Mathf.Sin(Time.time * 1.4f) * 0.25f;
                }

                return;
            }

            if (_settleTimer > 0f)
            {
                _settleTimer -= Time.deltaTime;
                if (_settleTimer <= 0f && _grateRb != null)
                {
                    // Settle flat/mangled & non-blocking so BombDolly never gets snagged!
                    _grateRb.linearVelocity = Vector3.zero;
                    _grateRb.angularVelocity = Vector3.zero;
                    _grateRb.isKinematic = true;
                    if (grateLeafObject != null)
                    {
                        Collider[] cols = grateLeafObject.GetComponentsInChildren<Collider>(true);
                        for (int i = 0; i < cols.Length; i++)
                        {
                            if (cols[i] != null) cols[i].enabled = false;
                        }
                    }
                }
            }
        }

        private void EnsureAudioAndVfx()
        {
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 1f;
            _sfxSource.minDistance = 4f;
            _sfxSource.maxDistance = 40f;
            KlaxonAudioGroups.Route(_sfxSource, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            var rng = new System.Random(1987);

            // Booming metallic bolt-shear RIP + CRASH
            int rLen = (int)(sr * 1.65f);
            float[] rBuf = new float[rLen];
            float lp = 0f;
            for (int i = 0; i < rLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.20f);
                float rip = Mathf.Sin(t * Mathf.PI * 2f * (520f - t * 240f)) * Mathf.Exp(-t * 3.8f) * 0.45f;
                float bolts = (t < 0.22f ? (Mathf.Sin(t * Mathf.PI * 2f * 1350f) * n) : 0f) * 0.65f;
                float crash = t > 0.35f
                    ? (Mathf.Sin((t - 0.35f) * Mathf.PI * 2f * 54f) * Mathf.Exp(-(t - 0.35f) * 6.5f) * 0.9f + lp * Mathf.Exp(-(t - 0.35f) * 4.5f) * 0.7f)
                    : 0f;
                float screech = lp * Mathf.Exp(-t * 2.4f) * 0.48f;
                rBuf[i] = Mathf.Clamp(rip + bolts + crash + screech, -1f, 1f);
            }

            _ripCrashClip = AudioClip.Create("Greybox_GrateRipCrash", rLen, 1, sr, false);
            _ripCrashClip.SetData(rBuf, 0);

            // Occasional distant metallic settle/thud behind the bars
            int tLen = (int)(sr * 0.42f);
            float[] tBuf = new float[tLen];
            for (int i = 0; i < tLen; i++)
            {
                float t = i / (float)sr;
                float thud = Mathf.Sin(t * Mathf.PI * 2f * 46f) * Mathf.Exp(-t * 10f) * 0.8f;
                float ring = Mathf.Sin(t * Mathf.PI * 2f * 195f) * Mathf.Exp(-t * 16f) * 0.25f;
                tBuf[i] = Mathf.Clamp(thud + ring, -1f, 1f);
            }

            _distantThudClip = AudioClip.Create("Greybox_GrateDistantThud", tLen, 1, sr, false);
            _distantThudClip.SetData(tBuf, 0);

            Shader pSh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");

            // Bolt-shear sparks
            GameObject spGo = new GameObject("GrateShearSparks");
            spGo.transform.SetParent(transform, false);
            spGo.transform.localPosition = new Vector3(0f, 1.4f, 0f);
            _sparkPs = spGo.AddComponent<ParticleSystem>();
            var sm = _sparkPs.main;
            sm.playOnAwake = false; sm.loop = false; sm.maxParticles = 64;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 8.5f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.05f);
            sm.startColor = new Color(1f, 0.82f, 0.34f, 1f);
            sm.gravityModifier = 1.6f;
            var sem = _sparkPs.emission; sem.enabled = false;
            if (pSh != null)
            {
                Material m = new Material(pSh);
                m.SetColor("_BaseColor", new Color(1f, 0.82f, 0.34f, 1f));
                spGo.GetComponent<ParticleSystemRenderer>().material = m;
            }

            // Concrete dust burst
            GameObject duGo = new GameObject("GrateBreakDust");
            duGo.transform.SetParent(transform, false);
            duGo.transform.localPosition = new Vector3(0f, 1.3f, 0f);
            _dustPs = duGo.AddComponent<ParticleSystem>();
            var dm = _dustPs.main;
            dm.playOnAwake = false; dm.loop = false; dm.maxParticles = 64;
            dm.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.9f);
            dm.startSpeed = new ParticleSystem.MinMaxCurve(1.0f, 3.2f);
            dm.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.58f);
            dm.startColor = new Color(0.55f, 0.58f, 0.56f, 0.42f);
            dm.gravityModifier = 0.18f;
            var dem = _dustPs.emission; dem.enabled = false;
            if (pSh != null)
            {
                Material m = new Material(pSh);
                m.SetFloat("_Surface", 1f);
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.renderQueue = 3000;
                m.SetColor("_BaseColor", new Color(0.55f, 0.58f, 0.56f, 0.42f));
                duGo.GetComponent<ParticleSystemRenderer>().material = m;
            }
        }
    }
}
