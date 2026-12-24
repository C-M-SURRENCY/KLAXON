using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Containment
{
    public enum ManualDoorLeafRole
    {
        Left,
        Right,
        Single
    }

    public enum ManualDoorLeafState
    {
        Closed,
        Opening,
        HoldingOpen,
        Closing
    }

    /// <summary>
    /// Individual manual hinged bunker door leaf (either half of a ManualDoubleDoor, or a single side-room door).
    /// - Players must manually open ONE leaf at a time with [E] (no auto walk-through magic).
    /// - Opening swings smoothly to ~96°, holds ~1.25s, then slowly closes under heavy hydraulic damping (~15 deg/s, ~6.4s).
    /// - [E] mid-close immediately catches and re-opens the leaf.
    /// - Re-enables solid leaf collider below ~72°: closing onto the moving BombDolly triggers a metallic bump
    ///   (+4% heat, -6 HP via TriggerDoorBump cooldown 1.25s) and rebounds the leaf backward ~26° so it NEVER wedges/softlocks!
    /// - Hunter can violently slam a closed leaf open during DoorBanging.
    /// </summary>
    public sealed class ManualDoorLeaf : MonoBehaviour, IInteractable, IVoiceOccluder
    {
        [Header("Geometry & Colliders")]
        [SerializeField] private ManualDoorLeafRole leafRole = ManualDoorLeafRole.Single;
        [SerializeField] private Transform hingePivot;
        [SerializeField] private Collider leafSolidCollider;
        [SerializeField] private BoxCollider bumpCheckProxy;
        [SerializeField] private string doorLabel = "Door";

        [Header("Hydraulics")]
        [SerializeField] private float openAngleDeg = 96f;
        [SerializeField] private float openSpeedDegPerSec = 150f;
        [SerializeField] private float holdOpenSec = 1.25f;
        [SerializeField] private float closeSpeedDegPerSec = 15f; // ~6.4s slow hydraulic close
        [SerializeField] private float reboundAngleDeg = 26f;
        [SerializeField] private float solidEnableThresholdDeg = 72f;
        [SerializeField] private float defaultOpenSign = 1f;

        private ManualDoorLeafState _state = ManualDoorLeafState.Closed;
        private float _angleDeg;
        private float _targetOpenSign = 1f;
        private float _holdTimer;
        private float _reboundPauseTimer;
        private float _bumpCooldownTimer;
        private bool _wasClosed = true;
        private float _hissTargetVol;
        private SecondOrderDynamicsFloat _hingeBounceDyn = new SecondOrderDynamicsFloat(2.8f, 0.58f, 0.9f, 0f);

        private AudioSource _hissSource;
        private AudioSource _sfxSource;
        private AudioClip _pneumaticHissLoop;
        private AudioClip _latchClackClip;
        private AudioClip _slamOpenClip;
        private ParticleSystem _bangSparkPs;
        private ParticleSystem _pneumaticMistPs;

        public ManualDoorLeafRole Role => leafRole;
        public ManualDoorLeafState LeafState => _state;
        public float AngleDeg => _angleDeg;
        public bool IsClosed => Mathf.Abs(_angleDeg) < 6f;
        public bool IsOccluding => Mathf.Abs(_angleDeg) < 28f;
        public float OcclusionCutoffHz => 900f;
        public float OcclusionVolumeMult => 0.62f;
        public bool IsOpenEnoughForPlayer => Mathf.Abs(_angleDeg) >= 62f;
        public bool IsFullyOpen => Mathf.Abs(_angleDeg) >= openAngleDeg - 8f;
        public bool IsWedgedOpen { get; private set; }

        public float HoldDurationSec => 0f;

        public string PromptKey
        {
            get
            {
                if (_state == ManualDoorLeafState.Closing)
                {
                    return $"[E] Push {doorLabel}";
                }

                if (_state == ManualDoorLeafState.Opening || _state == ManualDoorLeafState.HoldingOpen)
                {
                    return $"[E] Push {doorLabel}";
                }

                return $"[E] Open {doorLabel}";
            }
        }

        private void Awake()
        {
            if (hingePivot == null) hingePivot = transform;
            EnsureAudioAndVfx();
            ApplyRotation();
            UpdateColliderState();
        }

        private void OnDestroy()
        {
            if (_pneumaticHissLoop != null) Destroy(_pneumaticHissLoop);
            if (_latchClackClip != null) Destroy(_latchClackClip);
            if (_slamOpenClip != null) Destroy(_slamOpenClip);
        }

        public void Configure(
            ManualDoorLeafRole role,
            Transform hinge,
            Collider solidCol,
            BoxCollider bumpBox,
            string label,
            float openSign = 1f,
            float openDeg = 96f,
            float closeDegPerSec = 15f)
        {
            leafRole = role;
            hingePivot = hinge;
            leafSolidCollider = solidCol;
            bumpCheckProxy = bumpBox;
            doorLabel = string.IsNullOrEmpty(label) ? "Door" : label;
            defaultOpenSign = openSign >= 0f ? 1f : -1f;
            openAngleDeg = openDeg;
            closeSpeedDegPerSec = closeDegPerSec;
            ApplyRotation();
            UpdateColliderState();
        }

        public bool CanInteract(PlayerContext ctx) => true;

        public void OnInteractStart(PlayerContext ctx)
        {
            Vector3 interactorPos = (ctx != null && ctx.PlayerObject != null) ? ctx.PlayerObject.transform.position : transform.position;
            TriggerOpenFrom(interactorPos);
        }

        public void OnInteractTick(PlayerContext ctx, float dt) { }
        public void OnInteractComplete(PlayerContext ctx) { }
        public void OnInteractCancel(PlayerContext ctx) { }

        public void TriggerOpenFrom(Vector3 worldActorPos)
        {
            // Push away from whoever pressed [E] so leaves always swing cleanly forward along travel.
            Vector3 localActor = transform.root != null
                ? (hingePivot.parent != null ? hingePivot.parent.InverseTransformPoint(worldActorPos) : hingePivot.InverseTransformPoint(worldActorPos))
                : hingePivot.InverseTransformPoint(worldActorPos);

            float pushSign = localActor.z <= 0f ? defaultOpenSign : -defaultOpenSign;
            if (Mathf.Abs(_angleDeg) > 12f)
            {
                // Preserve existing swing side when catching mid-close so leaf never teleports through player.
                pushSign = Mathf.Sign(_angleDeg);
            }

            _targetOpenSign = pushSign;
            _state = ManualDoorLeafState.Opening;
            _holdTimer = holdOpenSec;
            _reboundPauseTimer = 0f;

            if (_wasClosed && _sfxSource != null && _latchClackClip != null)
            {
                _sfxSource.pitch = Random.Range(0.92f, 1.06f);
                _sfxSource.PlayOneShot(_latchClackClip, 0.72f);
            }

            if (_pneumaticMistPs != null)
            {
                _pneumaticMistPs.Emit(7);
            }

            AcousticBus.Emit(AcousticEventId.ACT_BLAST_DOOR_WHEEL, hingePivot.position, 9.5f, 0, 0);
        }

        public void HunterForceOpen(float signDir = 1f)
        {
            float s = signDir == 0f ? defaultOpenSign : Mathf.Sign(signDir);

            // Check for physical DoorWedgeProp / junk doorstop! Heavy Rubber Wedges absorb 1 kick before flying out on #2!
            if (CheckWedgeProp(out Klaxon.Items.DoorWedgeProp wedge, out _))
            {
                Vector3 kickDir = (hingePivot != null ? hingePivot.forward : transform.forward) * s;
                bool dislodged = wedge.TryMonsterKick(kickDir);
                if (!dislodged)
                {
                    _hingeBounceDyn.AddImpulse(s * 65f);
                    TraumaCamera.AddTraumaAt(0.24f, hingePivot.position, 18f);
                    if (_sfxSource != null && _latchClackClip != null) _sfxSource.PlayOneShot(_latchClackClip, 0.9f);
                    return;
                }
            }

            IsWedgedOpen = false;
            _targetOpenSign = s;
            _angleDeg = s * Mathf.Min(102f, openAngleDeg + 4f);
            _state = ManualDoorLeafState.HoldingOpen;
            _holdTimer = 3.2f;
            _reboundPauseTimer = 0f;
            _wasClosed = false;
            ApplyRotation();
            UpdateColliderState();

            if (_sfxSource != null && _slamOpenClip != null)
            {
                _sfxSource.pitch = Random.Range(0.88f, 1.02f);
                _sfxSource.PlayOneShot(_slamOpenClip, 0.95f);
            }

            if (_bangSparkPs != null)
            {
                _bangSparkPs.Emit(18);
            }
            if (_pneumaticMistPs != null)
            {
                _pneumaticMistPs.Emit(12);
            }

            AcousticBus.Emit(AcousticEventId.ACT_DOLLY_WALL_SCRAPE, hingePivot.position, 22f, 0, 0);
            TraumaCamera.AddTraumaAt(0.32f, hingePivot.position, 22f);
            _hingeBounceDyn.AddImpulse(s * 120f);
        }

        public void ResetClosed()
        {
            _angleDeg = 0f;
            _targetOpenSign = defaultOpenSign;
            _state = ManualDoorLeafState.Closed;
            _holdTimer = 0f;
            _reboundPauseTimer = 0f;
            _bumpCooldownTimer = 0f;
            _wasClosed = true;
            IsWedgedOpen = false;
            _hissTargetVol = 0f;
            _hingeBounceDyn.Reset(0f);
            if (_hissSource != null) _hissSource.volume = 0f;
            ApplyRotation();
            UpdateColliderState();
        }

        public void ApplyNetworkState(ManualDoorLeafState state, float angleDeg, float targetSign)
        {
            _state = state;
            _angleDeg = angleDeg;
            _targetOpenSign = targetSign >= 0f ? 1f : -1f;
            _wasClosed = Mathf.Abs(_angleDeg) < 4f;
            ApplyRotation();
            UpdateColliderState();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_bumpCooldownTimer > 0f) _bumpCooldownTimer -= dt;
            if (_reboundPauseTimer > 0f) _reboundPauseTimer -= dt;

            _hissTargetVol = 0f;

            switch (_state)
            {
                case ManualDoorLeafState.Opening:
                {
                    float target = _targetOpenSign * openAngleDeg;
                    _angleDeg = Mathf.MoveTowards(_angleDeg, target, openSpeedDegPerSec * dt);
                    _hissTargetVol = 0.24f;
                    if (Mathf.Abs(_angleDeg - target) < 0.25f)
                    {
                        _angleDeg = target;
                        _state = ManualDoorLeafState.HoldingOpen;
                        _holdTimer = holdOpenSec;
                    }
                    break;
                }
                case ManualDoorLeafState.HoldingOpen:
                {
                    _holdTimer -= dt;
                    if (_holdTimer <= 0f)
                    {
                        _state = ManualDoorLeafState.Closing;
                    }
                    break;
                }
                case ManualDoorLeafState.Closing:
                {
                    IsWedgedOpen = false;
                    if (_reboundPauseTimer <= 0f)
                    {
                        // Check physical junk/rubber DoorWedgeProp blocking closing arc first!
                        if (Mathf.Abs(_angleDeg) > 12f && CheckWedgeProp(out Klaxon.Items.DoorWedgeProp wedge, out _))
                        {
                            IsWedgedOpen = true;
                            wedge.NotifyWedgingDoor();
                            // Creak & tremble slightly against the prop under pneumatic pressure!
                            _hingeBounceDyn.AddImpulse(Mathf.Sin(Time.time * 24f) * 8f);
                            _hissTargetVol = 0.16f;
                            break;
                        }

                        // Check BombDolly overlap while closing so shutting leaves bump & rebound off the cart!
                        if (CheckDollyBump(out BombDollyController dolly, out Vector3 hitPoint))
                        {
                            if (_bumpCooldownTimer <= 0f)
                            {
                                _bumpCooldownTimer = 1.25f;
                                dolly.TriggerDoorBump(hitPoint, 4.0f, 6.0f);
                                if (_bangSparkPs != null)
                                {
                                    _bangSparkPs.transform.position = hitPoint;
                                    _bangSparkPs.Emit(12);
                                }
                            }

                            // Rebound leaf backward ~26° so the dolly is NEVER trapped/wedged!
                            float sign = Mathf.Abs(_angleDeg) > 0.5f ? Mathf.Sign(_angleDeg) : _targetOpenSign;
                            _angleDeg = Mathf.Clamp(_angleDeg + sign * reboundAngleDeg, -openAngleDeg, openAngleDeg);
                            _hingeBounceDyn.AddImpulse(sign * 85f);
                            TraumaCamera.AddTraumaAt(0.26f, hitPoint, 18f);
                            _reboundPauseTimer = 0.65f;
                            _hissTargetVol = 0.34f;
                        }
                        else
                        {
                            _angleDeg = Mathf.MoveTowards(_angleDeg, 0f, closeSpeedDegPerSec * dt);
                            _hissTargetVol = 0.20f;
                            if (Mathf.Abs(_angleDeg) < 0.25f)
                            {
                                _angleDeg = 0f;
                                _state = ManualDoorLeafState.Closed;
                                if (!_wasClosed && _sfxSource != null && _latchClackClip != null)
                                {
                                    _sfxSource.pitch = 0.84f;
                                    _sfxSource.PlayOneShot(_latchClackClip, 0.78f);
                                    _hingeBounceDyn.AddImpulse(-_targetOpenSign * 40f);
                                }
                            }
                        }
                    }
                    break;
                }
            }

            _wasClosed = Mathf.Abs(_angleDeg) < 4f;
            ApplyRotation();
            UpdateColliderState();

            if (_hissSource != null)
            {
                _hissSource.volume = Mathf.Lerp(_hissSource.volume, _hissTargetVol, dt * 8f);
                if (_hissSource.volume > 0.01f && !_hissSource.isPlaying) _hissSource.Play();
                else if (_hissSource.volume <= 0.005f && _hissSource.isPlaying) _hissSource.Stop();
            }
        }

        private bool CheckDollyBump(out BombDollyController dolly, out Vector3 hitPoint)
        {
            dolly = null;
            hitPoint = hingePivot != null ? hingePivot.position : transform.position;
            if (bumpCheckProxy == null || Mathf.Abs(_angleDeg) > solidEnableThresholdDeg + 4f) return false;

            Vector3 center = bumpCheckProxy.transform.TransformPoint(bumpCheckProxy.center);
            Vector3 halfExt = Vector3.Scale(bumpCheckProxy.size * 0.5f, bumpCheckProxy.transform.lossyScale);
            halfExt = new Vector3(Mathf.Abs(halfExt.x) + 0.06f, Mathf.Abs(halfExt.y), Mathf.Abs(halfExt.z) + 0.08f);

            Collider[] hits = Physics.OverlapBox(center, halfExt, bumpCheckProxy.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider h = hits[i];
                if (h == null || h.transform.IsChildOf(transform)) continue;
                BombDollyController found = h.GetComponentInParent<BombDollyController>();
                if (found != null)
                {
                    dolly = found;
                    hitPoint = h.ClosestPoint(center);
                    return true;
                }
            }

            return false;
        }

        private bool CheckWedgeProp(out Klaxon.Items.DoorWedgeProp wedge, out Vector3 hitPoint)
        {
            wedge = null;
            hitPoint = hingePivot != null ? hingePivot.position : transform.position;
            if (bumpCheckProxy == null) return false;

            Vector3 center = bumpCheckProxy.transform.TransformPoint(bumpCheckProxy.center);
            Vector3 halfExt = Vector3.Scale(bumpCheckProxy.size * 0.5f, bumpCheckProxy.transform.lossyScale);
            halfExt = new Vector3(Mathf.Abs(halfExt.x) + 0.18f, Mathf.Abs(halfExt.y), Mathf.Abs(halfExt.z) + 0.24f);

            Collider[] hits = Physics.OverlapBox(center, halfExt, bumpCheckProxy.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider h = hits[i];
                if (h == null || h.transform.IsChildOf(transform)) continue;
                Klaxon.Items.DoorWedgeProp found = h.GetComponentInParent<Klaxon.Items.DoorWedgeProp>();
                if (found != null)
                {
                    wedge = found;
                    hitPoint = h.ClosestPoint(center);
                    return true;
                }
            }

            return false;
        }

        private void ApplyRotation()
        {
            if (hingePivot == null) return;
            // Subtle pneumatic bounce overshoot via SecondOrderDynamicsFloat (zero GC!).
            float smoothedAngle = _hingeBounceDyn.Update(Time.deltaTime, _angleDeg);
            // Mirror yaw sign for Left vs Right leaf so both open cleanly outward together without colliding.
            float yaw = leafRole == ManualDoorLeafRole.Left ? -smoothedAngle : smoothedAngle;
            hingePivot.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private void UpdateColliderState()
        {
            if (leafSolidCollider == null) return;
            bool solid = Mathf.Abs(_angleDeg) < solidEnableThresholdDeg;
            leafSolidCollider.enabled = solid;
        }

        private void EnsureAudioAndVfx()
        {
            _hissSource = gameObject.AddComponent<AudioSource>();
            _hissSource.playOnAwake = false;
            _hissSource.loop = true;
            _hissSource.spatialBlend = 1f;
            _hissSource.minDistance = 1.5f;
            _hissSource.maxDistance = 16f;
            _hissSource.volume = 0f;
            KlaxonAudioGroups.Route(_hissSource, KlaxonAudioChannel.SFX);

            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 1f;
            _sfxSource.minDistance = 1.8f;
            _sfxSource.maxDistance = 24f;
            KlaxonAudioGroups.Route(_sfxSource, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            // Soft hydraulic hiss + subtle metallic creak loop
            int hLen = sr;
            float[] hBuf = new float[hLen];
            var rng = new System.Random(4109);
            float lp = 0f;
            for (int i = 0; i < hLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.28f);
                float hiss = (n - lp) * 0.22f;
                float creak = Mathf.Sin(t * Mathf.PI * 2f * (175f + Mathf.Sin(t * Mathf.PI * 2f * 2f) * 28f)) * 0.045f * (0.5f + 0.5f * Mathf.Sin(t * 9f));
                hBuf[i] = Mathf.Clamp(hiss + creak, -1f, 1f);
            }

            _pneumaticHissLoop = AudioClip.Create("Greybox_ManualDoorHiss", hLen, 1, sr, false);
            _pneumaticHissLoop.SetData(hBuf, 0);
            _hissSource.clip = _pneumaticHissLoop;

            // Soft steel latch clack
            int cLen = (int)(sr * 0.14f);
            float[] cBuf = new float[cLen];
            for (int i = 0; i < cLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float clack = Mathf.Sin(t * Mathf.PI * 2f * 320f) * Mathf.Exp(-t * 36f) * 0.55f;
                float thump = Mathf.Sin(t * Mathf.PI * 2f * 92f) * Mathf.Exp(-t * 26f) * 0.65f;
                float snap = n * Mathf.Exp(-t * 85f) * 0.5f;
                cBuf[i] = Mathf.Clamp(clack + thump + snap, -1f, 1f);
            }

            _latchClackClip = AudioClip.Create("Greybox_DoorLatchClack", cLen, 1, sr, false);
            _latchClackClip.SetData(cBuf, 0);

            // Violent Hunter slam open
            int sLen = (int)(sr * 0.45f);
            float[] sBuf = new float[sLen];
            for (int i = 0; i < sLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float bang = Mathf.Sin(t * Mathf.PI * 2f * 58f) * Mathf.Exp(-t * 9f) * 0.9f;
                float clang = Mathf.Sin(t * Mathf.PI * 2f * 420f) * Mathf.Exp(-t * 12f) * 0.35f;
                float rasp = n * Mathf.Exp(-t * 16f) * 0.7f;
                sBuf[i] = Mathf.Clamp(bang + clang + rasp, -1f, 1f);
            }

            _slamOpenClip = AudioClip.Create("Greybox_DoorSlamOpen", sLen, 1, sr, false);
            _slamOpenClip.SetData(sBuf, 0);

            GameObject psGo = new GameObject("DoorSparks");
            psGo.transform.SetParent(transform, false);
            _bangSparkPs = psGo.AddComponent<ParticleSystem>();
            var main = _bangSparkPs.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 24;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.036f);
            main.startColor = new Color(1f, 0.76f, 0.28f, 1f);
            main.gravityModifier = 1.4f;
            var em = _bangSparkPs.emission;
            em.enabled = false;
            var rend = psGo.GetComponent<ParticleSystemRenderer>();
            if (KlaxonVfxMaterials.ImpactSparks != null)
            {
                rend.sharedMaterial = KlaxonVfxMaterials.ImpactSparks;
            }

            // Pneumatic hydraulic release mist puff (saved URP SteamPuff asset!)
            GameObject mistGo = new GameObject("DoorPneumaticMist");
            mistGo.transform.SetParent(hingePivot != null ? hingePivot : transform, false);
            mistGo.transform.localPosition = new Vector3(0f, 1.78f, 0f);
            _pneumaticMistPs = mistGo.AddComponent<ParticleSystem>();
            var mm = _pneumaticMistPs.main;
            mm.playOnAwake = false;
            mm.loop = false;
            mm.maxParticles = 24;
            mm.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            mm.startSpeed = new ParticleSystem.MinMaxCurve(0.65f, 1.65f);
            mm.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.32f);
            mm.startColor = new Color(0.86f, 0.90f, 0.90f, 0.30f);
            mm.gravityModifier = -0.10f;
            mm.simulationSpace = ParticleSystemSimulationSpace.World;
            var mem = _pneumaticMistPs.emission;
            mem.enabled = false;
            var msh = _pneumaticMistPs.shape;
            msh.shapeType = ParticleSystemShapeType.Cone;
            msh.angle = 26f;
            msh.radius = 0.06f;
            if (KlaxonVfxMaterials.SteamPuff != null)
            {
                mistGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = KlaxonVfxMaterials.SteamPuff;
            }
        }
    }
}
