using Klaxon.Acoustics;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Data;
using Klaxon.Items;
using Klaxon.Player;
using UnityEngine;

namespace Klaxon.AI
{
    public enum WatchmanState : byte
    {
        Dormant = 0,
        Stalking = 1,
        LightLocked = 2,
        WindUp = 3,
        Staggered = 4
    }

    /// <summary>
    /// Second Creature: "THE WATCHMAN" — rigid, bulky-shouldered Soviet heavy hazmat / welding-hood
    /// stalker (~2.15m tall). Exact gameplay opposite of the blind acoustic Geiger Hunter:
    /// - Silent boots, zero vent crawling.
    /// - FREEZES RIGID whenever hit squarely by an active buyable SovietFlashlight, SignalFlare,
    ///   or ThermiteFlare!
    /// - The instant light breaks or players look away, stalks straight toward them (~2.7 m/s, 45 dmg).
    /// - Spawns on Run 2/3 &amp; Run 3/3 (or F7 dev toggle in Run 1/3 for instant testing).
    /// - Nagant M1895 shots chip visor sparks and push it back 2.5m.
    /// </summary>
    public sealed class WatchmanAI : MonoBehaviour
    {
        public static WatchmanAI ActiveInstance { get; private set; }

        [Header("Config & Rig")]
        [SerializeField] private PhysicsFeelConfigSO feelConfig;
        [SerializeField] private Transform bodyRigRoot;
        [SerializeField] private Transform visorMesh;
        [SerializeField] private Light visorGlowLight;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform rightArmPivot;

        [Header("Tuning Fallbacks")]
        [SerializeField] private float stalkSpeedMps = 2.70f;
        [SerializeField] private float attackDamage = 45.0f;
        [SerializeField] private float attackWindUpSec = 0.48f;
        [SerializeField] private float lightConeHalfAngleDeg = 28.0f;
        [SerializeField] private float lightMaxRangeM = 20.0f;

        private WatchmanState _state = WatchmanState.Dormant;
        private GreyboxPlayerController _player;
        private float _windUpTimer;
        private float _attackCooldown;
        private float _staggerTimer;
        private Vector3 _knockbackVel;
        private float _stepTimer;
        private float _stridePhase;
        private bool _isActiveForRun;
        private bool _clientNetMirror;
        private Vector3 _netPos;
        private float _netYaw;
        private WatchmanState _netState;

        private AudioSource _stepSrc;
        private AudioSource _sfxSrc;
        private AudioClip _bootScrapeClip;
        private AudioClip _freezeClickClip;
        private AudioClip _helmetChipClip;
        private ParticleSystem _chipSparksPs;
        private MaterialPropertyBlock _visorMpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public WatchmanState State => _state;
        public bool IsActiveForRun => _isActiveForRun;
        public bool IsLightLocked => _state == WatchmanState.LightLocked;
        public float CurrentSpeed => _state == WatchmanState.Stalking ? (feelConfig != null ? feelConfig.watchmanStalkSpeedMps : stalkSpeedMps) : 0f;

        private void Awake()
        {
#if !ENABLE_FULL_ROSTER
            // Demo / current build invariant: ONLY GeigerHunter is active. Archive Watchman cleanly.
            _isActiveForRun = false;
            _state = WatchmanState.Dormant;
            if (bodyRigRoot != null) bodyRigRoot.gameObject.SetActive(false);
            Collider c = GetComponent<Collider>();
            if (c != null) c.enabled = false;
            enabled = false;
            return;
#else
            ActiveInstance = this;
            _visorMpb = new MaterialPropertyBlock();
            EnsureAudioAndVfx();
#endif
        }

        private void OnDestroy()
        {
            if (ActiveInstance == this) ActiveInstance = null;
            if (_bootScrapeClip != null) Destroy(_bootScrapeClip);
            if (_freezeClickClip != null) Destroy(_freezeClickClip);
            if (_helmetChipClip != null) Destroy(_helmetChipClip);
        }

        public void ConfigureRig(Transform rig, Transform visor, Light glow, Transform armL, Transform armR, PhysicsFeelConfigSO cfg)
        {
            bodyRigRoot = rig;
            visorMesh = visor;
            visorGlowLight = glow;
            leftArmPivot = armL;
            rightArmPivot = armR;
            feelConfig = cfg;
        }

        public void SetActiveForRun(bool active, Vector3 spawnWorldPos)
        {
#if !ENABLE_FULL_ROSTER
            active = false;
#endif
            _isActiveForRun = active;
            transform.position = spawnWorldPos;
            _state = active ? WatchmanState.Stalking : WatchmanState.Dormant;
            if (bodyRigRoot != null) bodyRigRoot.gameObject.SetActive(active);
            Collider col = GetComponent<Collider>();
            if (col != null) col.enabled = active;
            _windUpTimer = 0f;
            _attackCooldown = 0f;
            _staggerTimer = 0f;
            _knockbackVel = Vector3.zero;
            UpdateVisorGlow(false);
        }

        public void ToggleDebugSpawn(Vector3 nearPos)
        {
            SetActiveForRun(!_isActiveForRun, nearPos);
            Debug.Log($"[KLAXON Watchman] Debug toggled -> {(_isActiveForRun ? "ACTIVE" : "DORMANT")} at {nearPos}");
        }

        public void ApplyNagantHit(Vector3 hitDir, Vector3 hitPoint)
        {
            if (!_isActiveForRun) return;
            Vector3 push = hitDir;
            push.y = 0f;
            if (push.sqrMagnitude < 0.01f) push = -transform.forward;
            push.Normalize();

            _knockbackVel = push * 10.5f; // cleanly pushes back ~2.5m!
            _staggerTimer = 0.85f;
            _windUpTimer = 0f;
            _state = WatchmanState.Staggered;

            if (_chipSparksPs != null)
            {
                _chipSparksPs.transform.position = hitPoint;
                _chipSparksPs.Emit(18);
            }

            if (_sfxSrc != null && _helmetChipClip != null)
            {
                _sfxSrc.pitch = Random.Range(0.92f, 1.12f);
                _sfxSrc.PlayOneShot(_helmetChipClip, 0.95f);
            }

            Debug.Log("[KLAXON Watchman] Helmet chipped by Nagant M1895 — knocked back 2.5m!");
        }

        public void SetClientNetworkMirror(bool mirror)
        {
            _clientNetMirror = mirror;
            if (mirror)
            {
                _netPos = transform.position;
                _netYaw = transform.eulerAngles.y;
            }
        }

        public void ApplyNetworkSnapshot(bool active, Vector3 pos, float yawDeg, WatchmanState state)
        {
            _isActiveForRun = active;
            _netPos = pos;
            _netYaw = yawDeg;
            _netState = state;
            if (bodyRigRoot != null) bodyRigRoot.gameObject.SetActive(active);
            Collider col = GetComponent<Collider>();
            if (col != null) col.enabled = active;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_clientNetMirror)
            {
                if (!_isActiveForRun) return;
                float t = 1f - Mathf.Exp(-12f * dt);
                transform.position = Vector3.Lerp(transform.position, _netPos, t);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _netYaw, 0f), t);
                _state = _netState;
                UpdateVisorGlow(_state == WatchmanState.LightLocked);
                return;
            }

            if (!_isActiveForRun) return;
            if (_player == null) _player = FindAnyObjectByType<GreyboxPlayerController>();
            if (_player == null || _player.IsDead) return;

            if (_attackCooldown > 0f) _attackCooldown -= dt;

            // Apply knockback decay (Nagant shots push Watchman back cleanly ~2.5m)
            if (_knockbackVel.sqrMagnitude > 0.01f)
            {
                transform.position += _knockbackVel * dt;
                _knockbackVel = Vector3.MoveTowards(_knockbackVel, Vector3.zero, 22f * dt);
            }

            if (_staggerTimer > 0f)
            {
                _staggerTimer -= dt;
                UpdateVisorGlow(false);
                if (_staggerTimer <= 0f) _state = WatchmanState.Stalking;
                return;
            }

            // CORE LIGHT-LOCK CHECK: frozen rigid whenever caught in active flashlight, signal flare, or thermite flare!
            bool litByPlayerOrFlare = IsIlluminatedByActiveLight(out bool thermiteSlow);
            if (litByPlayerOrFlare)
            {
                if (_state != WatchmanState.LightLocked)
                {
                    _state = WatchmanState.LightLocked;
                    _windUpTimer = 0f;
                    if (_sfxSrc != null && _freezeClickClip != null)
                    {
                        _sfxSrc.pitch = 0.85f;
                        _sfxSrc.PlayOneShot(_freezeClickClip, 0.55f);
                    }
                }

                UpdateVisorGlow(true);
                return;
            }

            Vector3 toPlayer = _player.transform.position - transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;

            if (_state == WatchmanState.WindUp)
            {
                UpdateVisorGlow(false);
                _windUpTimer -= dt;
                if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(-115f, 0f, -12f);
                if (_windUpTimer <= 0f)
                {
                    float dmg = feelConfig != null ? feelConfig.watchmanAttackDamage : attackDamage;
                    if (dist <= 2.3f)
                    {
                        Vector3 push = dist > 0.05f ? toPlayer / dist : transform.forward;
                        _player.TakeHunterDamage(dmg, push * 7.2f + Vector3.up * 1.8f, true);
                    }

                    _attackCooldown = 2.2f;
                    _state = WatchmanState.Stalking;
                    if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.identity;
                }

                return;
            }

            _state = WatchmanState.Stalking;
            UpdateVisorGlow(false);

            // Check blocking wedged/closed ManualDoorLeaf ahead and violently kick doorstop flying!
            if (TryBreakDoorAhead(toPlayer.normalized))
            {
                return;
            }

            if (dist <= 1.95f && _attackCooldown <= 0f)
            {
                _state = WatchmanState.WindUp;
                _windUpTimer = feelConfig != null ? feelConfig.watchmanAttackWindUpSec : attackWindUpSec;
                return;
            }

            if (dist > 0.2f)
            {
                Vector3 dir = toPlayer / dist;
                float spd = (feelConfig != null ? feelConfig.watchmanStalkSpeedMps : stalkSpeedMps) * (thermiteSlow ? 0.55f : 1.0f);
                transform.position += dir * (spd * dt);
                Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 8f);

                _stridePhase += dt * spd * 2.1f;
                float armSwing = Mathf.Sin(_stridePhase) * 14f;
                if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Euler(armSwing, 0f, 6f);
                if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(-armSwing, 0f, -6f);

                _stepTimer -= dt;
                if (_stepTimer <= 0f)
                {
                    _stepTimer = 0.65f;
                    if (_stepSrc != null && _bootScrapeClip != null)
                    {
                        _stepSrc.pitch = Random.Range(0.84f, 0.96f);
                        _stepSrc.PlayOneShot(_bootScrapeClip, 0.52f);
                    }
                }
            }
        }

        private bool IsIlluminatedByActiveLight(out bool thermiteNearby)
        {
            thermiteNearby = false;
            Vector3 chestPos = transform.position + Vector3.up * 1.35f;

            // 1. Active SignalFlare / ThermiteFlare burners
            for (int i = 0; i < WorldItemPickup.ActiveBurners.Count; i++)
            {
                WorldItemPickup b = WorldItemPickup.ActiveBurners[i];
                if (b == null || !b.IsActiveLightSource) continue;
                float d = Vector3.Distance(chestPos, b.transform.position);
                float maxR = b.IsThermiteBurning ? 14f : 10f;
                if (d <= maxR && HasLineOfSight(b.transform.position + Vector3.up * 0.2f, chestPos))
                {
                    if (b.IsThermiteBurning) thermiteNearby = true;
                    return true;
                }
            }

            // 2. Local Player's active buyable SovietFlashlight beam
            if (_player != null && _player.IsFlashlightOn && _player.PlayerCamera != null)
            {
                Vector3 origin = _player.PlayerCamera.transform.position;
                Vector3 toMe = chestPos - origin;
                float d = toMe.magnitude;
                if (d <= lightMaxRangeM)
                {
                    float angle = Vector3.Angle(_player.PlayerCamera.transform.forward, toMe / Mathf.Max(0.01f, d));
                    if (angle <= lightConeHalfAngleDeg && HasLineOfSight(origin, chestPos))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private bool HasLineOfSight(Vector3 from, Vector3 to)
        {
            Vector3 dir = to - from;
            float dist = dir.magnitude;
            if (dist < 0.2f) return true;
            if (Physics.Raycast(from, dir / dist, out RaycastHit hit, dist - 0.15f, ~((1 << KlaxonLayers.Player) | (1 << KlaxonLayers.LocalPlayerBody) | (1 << KlaxonLayers.PlayerFirstPersonArms)), QueryTriggerInteraction.Ignore))
            {
                return hit.collider.transform.IsChildOf(transform);
            }

            return true;
        }

        private bool TryBreakDoorAhead(Vector3 fwdDir)
        {
            if (fwdDir.sqrMagnitude < 0.01f) return false;
            if (Physics.Raycast(transform.position + Vector3.up * 1.1f, fwdDir, out RaycastHit hit, 1.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                ManualDoorLeaf leaf = hit.collider.GetComponentInParent<ManualDoorLeaf>();
                if (leaf != null && !leaf.IsOpenEnoughForPlayer)
                {
                    leaf.HunterForceOpen(1f);
                    return true;
                }
            }

            return false;
        }

        private void UpdateVisorGlow(bool frozen)
        {
            if (visorMesh == null) return;
            Renderer r = visorMesh.GetComponent<Renderer>();
            Color c = frozen ? new Color(1.0f, 0.94f, 0.62f, 1f) : new Color(0.95f, 0.68f, 0.12f, 1f);
            float em = frozen ? 4.8f : 1.8f;
            if (r != null)
            {
                if (_visorMpb == null) _visorMpb = new MaterialPropertyBlock();
                r.GetPropertyBlock(_visorMpb);
                _visorMpb.SetColor(BaseColorId, c);
                _visorMpb.SetColor(EmissionColorId, c * em);
                r.SetPropertyBlock(_visorMpb);
            }

            if (visorGlowLight != null)
            {
                visorGlowLight.color = c;
                visorGlowLight.intensity = frozen ? 2.4f : 0.7f;
            }
        }

        private void EnsureAudioAndVfx()
        {
            GameObject ao = new GameObject("WatchmanAudio");
            ao.transform.SetParent(transform, false);
            _stepSrc = ao.AddComponent<AudioSource>();
            _stepSrc.playOnAwake = false; _stepSrc.spatialBlend = 1f; _stepSrc.minDistance = 2.5f; _stepSrc.maxDistance = 20f;
            KlaxonAudioGroups.Route(_stepSrc, KlaxonAudioChannel.SFX);

            _sfxSrc = ao.AddComponent<AudioSource>();
            _sfxSrc.playOnAwake = false; _sfxSrc.spatialBlend = 1f; _sfxSrc.minDistance = 2.5f; _sfxSrc.maxDistance = 24f;
            KlaxonAudioGroups.Route(_sfxSrc, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            var rng = new System.Random(1988);
            int bLen = (int)(sr * 0.28f);
            float[] b = new float[bLen];
            for (int i = 0; i < bLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                b[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 58f) * 0.45f + n * 0.35f) * Mathf.Exp(-t * 14f), -1f, 1f);
            }
            _bootScrapeClip = AudioClip.Create("Greybox_WatchmanBoot", bLen, 1, sr, false);
            _bootScrapeClip.SetData(b, 0);

            int fLen = (int)(sr * 0.14f);
            float[] f = new float[fLen];
            for (int i = 0; i < fLen; i++)
            {
                float t = i / (float)sr;
                f[i] = Mathf.Clamp(Mathf.Sin(t * Mathf.PI * 2f * 680f) * Mathf.Exp(-t * 48f) * 0.55f, -1f, 1f);
            }
            _freezeClickClip = AudioClip.Create("Greybox_WatchmanFreeze", fLen, 1, sr, false);
            _freezeClickClip.SetData(f, 0);

            int cLen = (int)(sr * 0.26f);
            float[] c = new float[cLen];
            for (int i = 0; i < cLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                c[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 920f) * 0.6f + n * 0.5f) * Mathf.Exp(-t * 22f), -1f, 1f);
            }
            _helmetChipClip = AudioClip.Create("Greybox_WatchmanHelmetChip", cLen, 1, sr, false);
            _helmetChipClip.SetData(c, 0);

            GameObject sp = new GameObject("WatchmanChipSparks");
            sp.transform.SetParent(transform, false);
            _chipSparksPs = sp.AddComponent<ParticleSystem>();
            var sm = _chipSparksPs.main;
            sm.playOnAwake = false; sm.loop = false; sm.maxParticles = 32;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.48f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6.5f);
            sm.startSize = 0.025f;
            sm.startColor = new Color(1f, 0.85f, 0.35f, 1f);
            sm.gravityModifier = 1.5f;
            var em = _chipSparksPs.emission; em.enabled = false;
            if (KlaxonVfxMaterials.ImpactSparks != null)
            {
                sp.GetComponent<ParticleSystemRenderer>().sharedMaterial = KlaxonVfxMaterials.ImpactSparks;
            }
        }
    }
}
