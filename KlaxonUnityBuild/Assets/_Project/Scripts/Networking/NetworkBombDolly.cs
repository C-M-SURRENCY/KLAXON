using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using Klaxon.Core;
using Klaxon.Data;
using UnityEngine;

namespace Klaxon.Networking
{
    /// <summary>
    /// Server-authoritative FishNet NetworkBehaviour for the 4-handle raycast/spring-suspension bomb dolly.
    /// Only the server runs physics, heat/integrity, detonation, and atomic handle locking (HandleGripNet).
    /// Clients receive smooth interpolated transforms + SyncVar&lt;T&gt; state + ObserversRpc juice events.
    /// Uses FishNet SyncVar&lt;T&gt; class fields exclusively (no legacy attribute syntax).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class NetworkBombDolly : NetworkBehaviour
    {
        private static readonly Vector3[] CanonicalHandleLocalOffsets =
        {
            new Vector3(-0.62f, 0.92f, +1.08f), // FL (0)
            new Vector3(+0.62f, 0.92f, +1.08f), // FR (1)
            new Vector3(-0.62f, 0.92f, -1.08f), // RL (2)
            new Vector3(+0.62f, 0.92f, -1.08f)  // RR (3)
        };

        [Header("Configuration")]
        [SerializeField] private BombDollyConfigSO config;
        [SerializeField] private Rigidbody body;
        [SerializeField] private float clientInterpSpeed = 14f;
        [SerializeField] private float heatSyncIntervalSec = 0.10f; // 10 Hz quantized to 0.25%

        // FishNet SyncVar<T> class fields (INV-06 compliant)
        public readonly SyncVar<float> BombHeat = new SyncVar<float>(GameConstants.BOMB_HEAT_START);
        public readonly SyncVar<float> IntegrityHp = new SyncVar<float>(GameConstants.INTEGRITY_START_HP);
        public readonly SyncVar<IntegrityTier> IntegrityTier = new SyncVar<IntegrityTier>(Klaxon.Core.IntegrityTier.Tier0_Nominal);
        public readonly SyncVar<DollyState> State = new SyncVar<DollyState>(DollyState.Idle);
        public readonly SyncVar<int> ActiveHandlesBitmask = new SyncVar<int>(0);
        public readonly SyncVar<int> CurrentSector = new SyncVar<int>(1);
        public readonly SyncVar<float> PhaseCountdown = new SyncVar<float>(0f);
        public readonly SyncVar<int> SectorSeed = new SyncVar<int>(0);

        // Server-only authoritative state
        private readonly HandleGripNet _handleLocks = new HandleGripNet();
        private readonly Dictionary<int, (Vector2 move, float yawDeg)> _clientInputs = new Dictionary<int, (Vector2, float)>(4);
        private float _serverHeatAccum = GameConstants.BOMB_HEAT_START;
        private float _heatSyncTimer;
        private float _scrapeCooldownTimer;
        private float _runawayFuseTimer;
        private bool _serverSubscribed;

        // Replicated pose for smooth client interpolation
        private readonly SyncVar<Vector3> _netPos = new SyncVar<Vector3>();
        private readonly SyncVar<Quaternion> _netRot = new SyncVar<Quaternion>(Quaternion.identity);
        private float _poseSyncTimer;

        // Client & observer juice events
        public event Action<Vector3, float> OnScrapeFeedback;
        public event Action<Vector3, float> OnSteamCloudEvent;
        public event Action<Vector3, float> OnPuddleSpawnEvent;
        public event Action<Vector3> OnDetonationEvent;
        public event Action<int, bool> OnLocalHandleClaimResult; // (handleIdx, granted)

        public HandleGripNet HandleLocks => _handleLocks;
        public BombDollyConfigSO Config => config;
        public int ActiveGripCount => CountBits(ActiveHandlesBitmask.Value);

        private void Awake()
        {
            if (body == null)
            {
                body = GetComponent<Rigidbody>();
            }

            if (config == null)
            {
                config = ScriptableObject.CreateInstance<BombDollyConfigSO>();
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ConfigureServerPhysics();
            _serverHeatAccum = GameConstants.BOMB_HEAT_START;
            BombHeat.Value = _serverHeatAccum;
            IntegrityHp.Value = GameConstants.INTEGRITY_START_HP;
            IntegrityTier.Value = Klaxon.Core.IntegrityTier.Tier0_Nominal;
            State.Value = DollyState.Idle;
            ActiveHandlesBitmask.Value = 0;
            _netPos.Value = transform.position;
            _netRot.Value = transform.rotation;

            if (!_serverSubscribed && ServerManager != null)
            {
                ServerManager.OnRemoteConnectionState += HandleRemoteConnectionState;
                _serverSubscribed = true;
            }
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (_serverSubscribed && ServerManager != null)
            {
                ServerManager.OnRemoteConnectionState -= HandleRemoteConnectionState;
                _serverSubscribed = false;
            }

            _handleLocks.ClearAll();
            _clientInputs.Clear();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!IsServerInitialized && body != null)
            {
                body.isKinematic = true;
                body.interpolation = RigidbodyInterpolation.None;
            }
        }

        private void ConfigureServerPhysics()
        {
            if (body == null)
            {
                return;
            }

            body.isKinematic = false;
            body.constraints = RigidbodyConstraints.None;
            body.mass = config.massKg;
            body.linearDamping = config.linearAirDamping;
            body.angularDamping = config.angularAirDamping;
            body.centerOfMass = config.centerOfMassOffset;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        private void HandleRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState != RemoteConnectionState.Stopped || conn == null)
            {
                return;
            }

            // Guarantee zero ghost hands locked to the cart on abrupt client disconnect.
            int released = _handleLocks.ReleaseAllForClient(conn.ClientId);
            _clientInputs.Remove(conn.ClientId);
            if (released > 0)
            {
                ActiveHandlesBitmask.Value = _handleLocks.ActiveBitmask;
                if (_handleLocks.ActiveCount == 0 && State.Value == DollyState.Hauled)
                {
                    State.Value = DollyState.Idle;
                }

                Debug.Log($"[KLAXON] Freed {released} handle slot(s) from disconnected client #{conn.ClientId}.");
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestClaimHandle(int handleIdx, bool preferFrontBar, NetworkConnection sender = null)
        {
            if (sender == null)
            {
                return;
            }

            bool granted = false;
            int assignedIdx = -1;

            if (State.Value != DollyState.Dropped && State.Value != DollyState.Detonated && State.Value != DollyState.Disarmed)
            {
                if (handleIdx >= 0 && handleIdx < HandleGripNet.HandleCount)
                {
                    granted = _handleLocks.TryClaim(handleIdx, sender.ClientId);
                    assignedIdx = granted ? handleIdx : -1;
                }
                else
                {
                    granted = _handleLocks.TryClaimNearestFree(sender.ClientId, preferFrontBar, out assignedIdx);
                }
            }

            if (granted)
            {
                ActiveHandlesBitmask.Value = _handleLocks.ActiveBitmask;
                if (State.Value == DollyState.Idle)
                {
                    State.Value = DollyState.Hauled;
                }

                body?.WakeUp();
            }

            TargetHandleClaimResult(sender, assignedIdx, granted);
        }

        [Server]
        public void ServerForceReleaseForClient(int clientId)
        {
            int released = _handleLocks.ReleaseAllForClient(clientId);
            _clientInputs.Remove(clientId);
            if (released > 0)
            {
                ActiveHandlesBitmask.Value = _handleLocks.ActiveBitmask;
                if (_handleLocks.ActiveCount == 0 && State.Value == DollyState.Hauled)
                {
                    State.Value = DollyState.Idle;
                }
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestReleaseHandle(int handleIdx, NetworkConnection sender = null)
        {
            if (sender == null)
            {
                return;
            }

            bool released = handleIdx >= 0
                ? _handleLocks.Release(handleIdx, sender.ClientId)
                : _handleLocks.ReleaseAllForClient(sender.ClientId) > 0;

            _clientInputs.Remove(sender.ClientId);

            if (released)
            {
                ActiveHandlesBitmask.Value = _handleLocks.ActiveBitmask;
                if (_handleLocks.ActiveCount == 0 && State.Value == DollyState.Hauled)
                {
                    State.Value = DollyState.Idle;
                }
            }
        }

        /// <summary>
        /// Lightweight quantized input sent at 20–30 Hz unreliable while gripping a handle.
        /// moveX/moveY quantized to [-127..127], lookYawTenths quantized to degrees * 10.
        /// </summary>
        [ServerRpc(RequireOwnership = false)]
        public void ServerSendGripInput(sbyte moveX, sbyte moveY, short lookYawTenths, Channel channel = Channel.Unreliable, NetworkConnection sender = null)
        {
            if (sender == null || _handleLocks.FindSlotHeldBy(sender.ClientId) < 0)
            {
                return;
            }

            Vector2 move = new Vector2(moveX / 127f, moveY / 127f);
            if (move.sqrMagnitude > 1f)
            {
                move.Normalize();
            }

            float yawDeg = lookYawTenths * 0.1f;
            _clientInputs[sender.ClientId] = (move, yawDeg);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerTriggerCanteenSteam(Vector3 worldPos, NetworkConnection sender = null)
        {
            if (State.Value == DollyState.Runaway || State.Value == DollyState.Detonated || State.Value == DollyState.Disarmed)
            {
                return;
            }

            ServerApplyHeatDelta(GameConstants.CANTEEN_STEAM_HEAT_DELTA);
            RpcCanteenSteamCloud(worldPos + Vector3.up * 0.9f, GameConstants.CANTEEN_STEAM_DURATION_SEC);
            RpcSpawnPuddle(new Vector3(worldPos.x, 0.015f, worldPos.z), GameConstants.PUDDLE_RADIUS_M);
        }

        [TargetRpc]
        private void TargetHandleClaimResult(NetworkConnection target, int handleIdx, bool granted)
        {
            OnLocalHandleClaimResult?.Invoke(handleIdx, granted);
        }

        [ObserversRpc]
        public void RpcWallScrapeFeedback(Vector3 contactPos, float impactSpeed, Channel channel = Channel.Unreliable)
        {
            OnScrapeFeedback?.Invoke(contactPos, impactSpeed);
        }

        [ObserversRpc]
        public void RpcCanteenSteamCloud(Vector3 worldPos, float durationSec)
        {
            SpawnGreyboxSteamPrimitive(worldPos, durationSec);
            OnSteamCloudEvent?.Invoke(worldPos, durationSec);
        }

        [ObserversRpc]
        public void RpcSpawnPuddle(Vector3 worldPos, float radiusM)
        {
            SpawnGreyboxPuddlePrimitive(worldPos, radiusM);
            OnPuddleSpawnEvent?.Invoke(worldPos, radiusM);
        }

        [ObserversRpc]
        public void RpcDetonationSequence(Vector3 blastOrigin)
        {
            OnDetonationEvent?.Invoke(blastOrigin);
        }

        [Server]
        public void ServerApplyHeatDelta(float delta)
        {
            if (State.Value == DollyState.Detonated || State.Value == DollyState.Disarmed)
            {
                return;
            }

            if (State.Value == DollyState.Runaway && delta < 0f)
            {
                return;
            }

            _serverHeatAccum = Mathf.Clamp(_serverHeatAccum + delta, GameConstants.BOMB_HEAT_MIN, GameConstants.BOMB_HEAT_MAX);
            UpdateServerTierAndRunaway();
        }

        private void FixedUpdate()
        {
            if (!IsServerInitialized || body == null || config == null)
            {
                return;
            }

            float dt = Time.fixedDeltaTime;
            if (_scrapeCooldownTimer > 0f)
            {
                _scrapeCooldownTimer = Mathf.Max(0f, _scrapeCooldownTimer - dt);
            }

            TickServerSuspension(dt);
            TickServerHandleSprings(dt);
            TickServerHeatAndFsm(dt);

            // Replicate quantized pose smoothly (~30 Hz).
            _poseSyncTimer += dt;
            if (_poseSyncTimer >= 1f / GameConstants.NET_TICK_RATE_HZ)
            {
                _poseSyncTimer = 0f;
                _netPos.Value = transform.position;
                _netRot.Value = transform.rotation;
            }
        }

        private void Update()
        {
            if (IsServerInitialized || !IsClientInitialized)
            {
                return;
            }

            // Smooth client-side interpolation of server-authoritative dolly pose.
            float t = Mathf.Clamp01(Time.deltaTime * clientInterpSpeed);
            transform.SetPositionAndRotation(
                Vector3.Lerp(transform.position, _netPos.Value, t),
                Quaternion.Slerp(transform.rotation, _netRot.Value, t));
        }

        [Server]
        private void TickServerSuspension(float dt)
        {
            Vector3[] mounts = config.wheelMountLocalPositions;
            float maxRayLen = config.suspensionRestLengthM + config.wheelRadiusM;
            int contacts = 0;
            Vector3 avgNormal = Vector3.zero;

            for (int i = 0; i < mounts.Length; i++)
            {
                Vector3 mountW = transform.TransformPoint(mounts[i]);
                if (Physics.Raycast(mountW, -transform.up, out RaycastHit hit, maxRayLen, ~0, QueryTriggerInteraction.Ignore) &&
                    !hit.collider.transform.IsChildOf(transform))
                {
                    contacts++;
                    avgNormal += hit.normal;
                    float springLen = Mathf.Max(0f, hit.distance - config.wheelRadiusM);
                    float compression = Mathf.Clamp(config.suspensionRestLengthM - springLen, 0f, config.suspensionRestLengthM);
                    float vertVel = Vector3.Dot(body.GetPointVelocity(mountW), hit.normal);
                    float force = Mathf.Clamp(config.suspensionSpringK * compression - config.suspensionDamperC * vertVel, 0f, config.maxSuspensionForceN);
                    body.AddForceAtPosition(hit.normal * force, mountW, ForceMode.Force);
                }
            }

            if (contacts == 0)
            {
                return;
            }

            avgNormal.Normalize();
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, avgNormal).normalized;
            Vector3 right = Vector3.ProjectOnPlane(transform.right, avgNormal).normalized;
            float fwdSpeed = Vector3.Dot(body.linearVelocity, fwd);
            float latSpeed = Vector3.Dot(body.linearVelocity, right);
            float contactFrac = contacts / 4f;
            float rollCoeff = config.rollingFrictionCoeff * (_handleLocks.ActiveCount == 0 ? config.brakeSlideFactor : 1f);

            body.AddForce(-fwd * (fwdSpeed * rollCoeff * body.mass * contactFrac), ForceMode.Force);
            body.AddForce(-right * (latSpeed * config.lateralGripCoeff * body.mass * contactFrac), ForceMode.Force);

            // Soft self-righting stabilization.
            Vector3 tiltAxis = Vector3.Cross(transform.up, Vector3.up);
            float tiltRad = Vector3.Angle(transform.up, Vector3.up) * Mathf.Deg2Rad;
            if (tiltRad > 0.001f)
            {
                Vector3 righting = tiltAxis.normalized * (tiltRad * config.uprightSpringNm) - (body.angularVelocity * config.uprightDamperNm);
                righting.y = 0f;
                body.AddTorque(righting, ForceMode.Force);
            }
        }

        [Server]
        private void TickServerHandleSprings(float dt)
        {
            int count = _handleLocks.ActiveCount;
            if (count <= 0)
            {
                return;
            }

            float forceMult = count == 4 ? config.fourGripForceMult
                : count == 3 ? config.threeGripForceMult
                : count == 2 ? config.twoGripForceMult
                : config.soloForceMult;

            float maxSpeed = count == 4 ? config.fourGripMaxSpeedMps
                : count == 3 ? config.threeGripMaxSpeedMps
                : count == 2 ? config.twoGripMaxSpeedMps
                : config.soloMaxSpeedMps;

            for (int i = 0; i < HandleGripNet.HandleCount; i++)
            {
                int ownerId = _handleLocks.GetOwnerClientId(i);
                if (ownerId == HandleGripNet.NoOwnerClientId)
                {
                    continue;
                }

                if (!_clientInputs.TryGetValue(ownerId, out var inp) || inp.move.sqrMagnitude < 0.001f)
                {
                    continue;
                }

                Vector3 worldDir = Quaternion.Euler(0f, inp.yawDeg, 0f) * new Vector3(inp.move.x, 0f, inp.move.y);
                Vector3 anchorPos = transform.TransformPoint(CanonicalHandleLocalOffsets[i]);
                Vector3 error = worldDir * config.gripStrainLeadM;
                Vector3 relVel = body.GetPointVelocity(anchorPos);
                relVel.y = 0f;

                Vector3 pdForce = Vector3.ClampMagnitude((error * config.handleSpringK) - (relVel * config.handleDamperC), config.handleMaxForceN) * forceMult;
                body.AddForceAtPosition(pdForce, anchorPos, ForceMode.Force);
            }

            Vector3 planar = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z);
            if (planar.magnitude > maxSpeed)
            {
                Vector3 clamped = planar.normalized * maxSpeed;
                body.linearVelocity = new Vector3(clamped.x, body.linearVelocity.y, clamped.z);
            }
        }

        [Server]
        private void TickServerHeatAndFsm(float dt)
        {
            if (State.Value == DollyState.Runaway)
            {
                _runawayFuseTimer -= dt;
                PhaseCountdown.Value = Mathf.Max(0f, _runawayFuseTimer);
                if (_runawayFuseTimer <= 0f)
                {
                    State.Value = DollyState.Detonated;
                    IntegrityTier.Value = Klaxon.Core.IntegrityTier.Detonated;
                    RpcDetonationSequence(transform.position);
                }

                return;
            }

            if (State.Value == DollyState.Idle || State.Value == DollyState.Hauled || State.Value == DollyState.Cradled)
            {
                float tierMult = IntegrityTier.Value == Klaxon.Core.IntegrityTier.Tier2_Critical ? 1.25f
                    : IntegrityTier.Value == Klaxon.Core.IntegrityTier.Tier1_Elevated ? 1.10f
                    : 1f;
                _serverHeatAccum = Mathf.Clamp(
                    _serverHeatAccum + GameConstants.BASE_PASSIVE_HEAT_RATE_PER_SEC * config.sectorPassiveHeatScale * tierMult * dt,
                    GameConstants.BOMB_HEAT_MIN,
                    GameConstants.BOMB_HEAT_MAX);
            }

            _heatSyncTimer += dt;
            if (_heatSyncTimer >= heatSyncIntervalSec)
            {
                _heatSyncTimer = 0f;
                // Quantize HeatPct to 0.25% steps per Section 6.3.
                float quantized = Mathf.Round(_serverHeatAccum * 4f) * 0.25f;
                if (!Mathf.Approximately(BombHeat.Value, quantized))
                {
                    BombHeat.Value = quantized;
                }

                UpdateServerTierAndRunaway();
            }
        }

        [Server]
        private void UpdateServerTierAndRunaway()
        {
            if (_serverHeatAccum >= GameConstants.RUNAWAY_THRESHOLD_HEAT || IntegrityHp.Value <= 0f)
            {
                if (State.Value != DollyState.Runaway && State.Value != DollyState.Detonated)
                {
                    _runawayFuseTimer = GameConstants.RUNAWAY_FUSE_SEC;
                    State.Value = DollyState.Runaway;
                    IntegrityTier.Value = Klaxon.Core.IntegrityTier.Runaway;
                }

                return;
            }

            IntegrityTier next = (_serverHeatAccum >= GameConstants.INTEGRITY_TIER_2_MIN_HEAT || IntegrityHp.Value <= GameConstants.INTEGRITY_TIER_2_MAX_HP)
                ? Klaxon.Core.IntegrityTier.Tier2_Critical
                : (_serverHeatAccum >= GameConstants.INTEGRITY_TIER_1_MIN_HEAT || IntegrityHp.Value <= GameConstants.INTEGRITY_TIER_1_MAX_HP)
                    ? Klaxon.Core.IntegrityTier.Tier1_Elevated
                    : Klaxon.Core.IntegrityTier.Tier0_Nominal;

            if (IntegrityTier.Value != next)
            {
                IntegrityTier.Value = next;
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!IsServerInitialized || _scrapeCooldownTimer > 0f || collision.contactCount == 0)
            {
                return;
            }

            ContactPoint contact = collision.GetContact(0);
            if (contact.normal.y > 0.65f)
            {
                return;
            }

            float speed = collision.relativeVelocity.magnitude;
            if (speed >= config.wallScrapeMinSpeedMps)
            {
                _scrapeCooldownTimer = config.wallScrapeCooldownSec;
                IntegrityHp.Value = Mathf.Max(0f, IntegrityHp.Value - config.wallScrapeIntegrityDamage);
                ServerApplyHeatDelta(config.wallScrapeHeatPenalty);
                RpcWallScrapeFeedback(contact.point, speed);
            }
        }

        private static void SpawnGreyboxSteamPrimitive(Vector3 worldPos, float durationSec)
        {
            GameObject cloud = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cloud.name = "Net_GreyboxSteamCloud";
            cloud.transform.position = worldPos;
            cloud.transform.localScale = Vector3.one * 3.2f;
            Collider col = cloud.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Renderer r = cloud.GetComponent<Renderer>();
            if (r != null) r.material.color = new Color(0.86f, 0.90f, 0.94f, 0.4f);
            Destroy(cloud, durationSec);
        }

        private static void SpawnGreyboxPuddlePrimitive(Vector3 worldPos, float radiusM)
        {
            GameObject puddle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            puddle.name = "Net_GreyboxWaterPuddle";
            puddle.transform.position = worldPos;
            puddle.transform.localScale = new Vector3(radiusM * 2f, 0.02f, radiusM * 2f);
            Collider col = puddle.GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
            Renderer r = puddle.GetComponent<Renderer>();
            if (r != null) r.material.color = new Color(0.14f, 0.38f, 0.54f, 0.65f);
            Destroy(puddle, 25f);
        }

        private static int CountBits(int mask)
        {
            int c = 0;
            while (mask != 0)
            {
                c += mask & 1;
                mask >>= 1;
            }

            return c;
        }
    }
}
