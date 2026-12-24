using System.Collections.Generic;
using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Data;
using Klaxon.Player;
using UnityEngine;

namespace Klaxon.AI
{
    public enum HunterState
    {
        Dormant,
        Stalk,
        InvestigateNoise,
        ClosePursuit,
        DoorBanging,
        Stunned,
        Telegraph,
        RetreatToVent,
        InVentTransit,
        EmergingFromVent
    }

    /// <summary>
    /// Dread-inducing slow-stalking, vent-crawling Blind Geiger / Noise Hunter AI
    /// (demo-active; other archetypes remain strictly behind ENABLE_FULL_ROSTER).
    ///
    /// Tension-Director Cycle (zero face-camping!):
    /// - Phase A (Dormant / Duct Tease): Hidden behind giant sealed breakable vent grate >= 18–24m into spine;
    ///   emits occasional muffled overhead duct thumps. Awakens when BombDolly >= 38% spine progress OR noise >= 24m.
    /// - Phase B (Dread Stalk &amp; Telegraph): Stalk 1.35 m/s, Investigate 1.85 m/s. Spotting/hearing players within
    ///   ~14m triggers a 0.90–1.40s freeze telegraph (head cock ~18°, flared HDR eyes, Geiger rattle + inhale)
    ///   before beginning slow pursuit (2.45 m/s; Act 3 Enraged cap 2.85 m/s — always outrunnable on foot!).
    /// - Phase C (Fair 2-Hit Attack &amp; Mercy Retreat): Visible 0.55s wind-up claw raise before 55 dmg swipe (2 hits).
    ///   After landing a hit, OR failing to catch for 14s, OR losing detection for 9s -> RetreatToVent ->
    ///   InVentTransit for 22–38s cooldown emitting traveling overhead vent rattles along VentNode.Neighbors ->
    ///   EmergingFromVent out of a DIFFERENT vent 8–22m away from BombDolly (eyes peek out before crawling down!).
    /// </summary>
    public sealed class GeigerHunterAI : MonoBehaviour, IAcousticListener
    {
        [Header("Configuration")]
        [SerializeField] private PhysicsFeelConfigSO feelConfig;
        [SerializeField] private float awakenDepthZ = 18.0f;
        [SerializeField] private float stalkSpeedMps = 1.35f;
        [SerializeField] private float investigateSpeedMps = 1.85f;
        [SerializeField] private float closePursuitSpeedMps = 2.45f;
        [SerializeField] private float hearThreshold = 0.22f;
        [SerializeField] private float closePursuitDistM = 14.0f;
        [SerializeField] private float stunDurationSec = 2.0f;
        [SerializeField] private Transform[] patrolWaypoints;

        [Header("Procedural Rig & Human Swap Slot")]
        [SerializeField] private GameObject humanMeshSlot;
        [SerializeField] private Transform bodyRigRoot;
        [SerializeField] private Transform headPivot;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform rightArmPivot;
        [SerializeField] private Renderer[] sensorPinpointEyes;
        [SerializeField] private BunkerLightFixture offshootDoorLight;
        [SerializeField] private BreakableVentGrate ventGrate;
        [SerializeField] private Vector3 offshootExitPoint = new Vector3(0.2f, 0f, 7.8f);
        [SerializeField] private Vector3[] offshootExitWaypoints;

        [Header("Generated Navigation & Vent Network")]
        [SerializeField] private Vector3[] spineWaypoints;
        [SerializeField] private VentNode startingVentNode;
        [SerializeField] private float awakenSpineProgress = 0.38f;

        private HunterState _state = HunterState.Dormant;
        private Vector3 _investigateTarget;
        private int _investigatePriority = -1;
        private float _stateTimer;
        private int _waypointIdx;
        private int _spinePatrolIdx;
        private int _spinePatrolDir = 1;

        private float _stridePhase;
        private float _headTiltTargetDeg;
        private float _headTiltCurrentDeg;
        private float _headYawOffsetDeg;
        private float _geigerTimer;
        private float _stepTimer;
        private float _shoveCooldown;
        private float _dramaticPauseTimer;
        private float _windUpTimer = -1f;
        private float _bombSlashCooldown;
        private float _doorBangTickTimer;
        private ManualDoorLeaf _blockingDoorLeaf;
        private Vector3 _spawnPosition;

        // Tension-Director state (anti-spawn-camp invariants)
        private const float OpeningGraceSec = 25.0f;
        private const float LoudSpikeGraceSec = 15.0f;
        private const float EntrySafeZoneM = 18.0f;
        private float _timeSinceTailgateDropSec;
        private int _loudSpikeCountDuringGrace;
        private SovietTruckIntro _truckIntro;
        private float _chaseElapsedSec;
        private float _lostDetectionSec;
        private float _telegraphTimer;
        private float _ductTeaseTimer = 5.5f;
        private float _ventCooldownRemaining;
        private float _transitEdgeTimer;
        private VentNode _targetVent;
        private VentNode _lastEnteredVent;
        private VentNode _transitFromVent;
        private VentNode _transitToVent;
        private float _transitEdgeT;
        private float _emergeTimer;
        private float _recoilToRetreatTimer = -1f;
        private float _arrivalBoomDelayTimer = -1f;
        private bool _bodyHiddenInVent;

        private bool _clientNetMirror;
        private Vector3 _netTargetPos;
        private float _netTargetYaw;
        private bool _netCrawling;
        private bool _netHiddenInVent;

        private HunterEyeController _eyeController;
        private HunterWallScrapeIK _wallScrapeIk;
        private HunterCeilingHunchIK _ceilingHunch;
        private HunterVentCrawler _ventCrawler;
        private BoxCollider _bodyCollider;
        private BombDollyController _dolly;
        private GreyboxPlayerController _player;

        private AudioSource _geigerSource;
        private AudioSource _stepSource;
        private AudioLowPassFilter _geigerLpf;
        private AudioLowPassFilter _stepLpf;
        private AudioClip _geigerClickClip;
        private AudioClip _metalStepClip;
        private AudioClip _exhaleTelegraphClip;

        public HunterState State => _state;
        public bool IsAwakened => _state != HunterState.Dormant;
        public bool IsHiddenInVent => _bodyHiddenInVent;
        public bool IsCrawling => _ventCrawler != null && _ventCrawler.IsCrawling;
        public Vector3 InvestigateTarget => _investigateTarget;
        public float CurrentMoveSpeed { get; private set; }
        public float StridePhase => _stridePhase;
        public float VentCooldownRemaining => _ventCooldownRemaining;
        public float ChaseElapsedSec => _chaseElapsedSec;
        public float DistanceToPlayerM => _player != null ? Vector3.Distance(transform.position, _player.transform.position) : 999f;

        private void Awake()
        {
            _spawnPosition = transform.position;
            _eyeController = GetComponent<HunterEyeController>();
            _wallScrapeIk = GetComponent<HunterWallScrapeIK>();
            _ceilingHunch = GetComponent<HunterCeilingHunchIK>();
            _ventCrawler = GetComponent<HunterVentCrawler>();
            _bodyCollider = GetComponent<BoxCollider>();
            EnsureAudio();
        }

        private void Start()
        {
            _dolly = FindAnyObjectByType<BombDollyController>();
            _player = FindAnyObjectByType<GreyboxPlayerController>();
            if (_state == HunterState.Dormant && _ventCrawler != null)
            {
                _ventCrawler.ForceCrawlImmediate(startingVentNode != null || ventGrate != null);
            }
        }

        private void OnEnable()
        {
            AcousticBus.Register(this);
            BunkerLightFixture.OnAnyOverheadFixturePopped += HandleOverheadPopped;
        }

        private void OnDisable()
        {
            AcousticBus.Unregister(this);
            BunkerLightFixture.OnAnyOverheadFixturePopped -= HandleOverheadPopped;
        }

        private void HandleOverheadPopped(BunkerLightFixture fixture)
        {
            if (_state == HunterState.Dormant || _state == HunterState.InVentTransit) return;
            if (fixture != null && Vector3.Distance(fixture.transform.position, transform.position) <= 5.8f)
            {
                // 0.25s aura-farm beat: bulb snaps dead leaving ONLY hunched skull, HDR eyes & kick-light rim!
                _dramaticPauseTimer = 0.25f;
            }
        }

        private void OnDestroy()
        {
            if (_geigerClickClip != null) Destroy(_geigerClickClip);
            if (_metalStepClip != null) Destroy(_metalStepClip);
            if (_exhaleTelegraphClip != null) Destroy(_exhaleTelegraphClip);
        }

        public void ConfigureRig(
            PhysicsFeelConfigSO cfg,
            Transform rigRoot,
            Transform head,
            Transform armL,
            Transform armR,
            Renderer[] eyes,
            Transform[] waypoints,
            BunkerLightFixture lairLight = null,
            Vector3 exitPos = default,
            Vector3[] doglegExitWaypoints = null,
            BreakableVentGrate sealGrate = null)
        {
            feelConfig = cfg;
            bodyRigRoot = rigRoot;
            headPivot = head;
            leftArmPivot = armL;
            rightArmPivot = armR;
            sensorPinpointEyes = eyes;
            patrolWaypoints = waypoints;
            offshootDoorLight = lairLight;
            if (exitPos != default) offshootExitPoint = exitPos;
            offshootExitWaypoints = doglegExitWaypoints;
            ventGrate = sealGrate;
        }

        /// <summary>
        /// Dynamically wired by ProceduralBunkerRuntimeBuilder after generating each seed's geometry.
        /// Keeps Hunter navigating around corners, bends, and manual doors without slow NavMesh baking.
        /// </summary>
        public void SetGeneratedNavigation(
            Vector3[] generatedSpine,
            VentNode startVent,
            BreakableVentGrate startGrate,
            float spineAwakenFrac = 0.38f,
            BunkerLightFixture shaftLight = null)
        {
            spineWaypoints = generatedSpine;
            startingVentNode = startVent;
            ventGrate = startGrate;
            awakenSpineProgress = Mathf.Clamp(spineAwakenFrac, 0.20f, 0.70f);
            if (shaftLight != null) offshootDoorLight = shaftLight;
            if (startVent != null)
            {
                _spawnPosition = startVent.InsidePosition;
                offshootExitPoint = startVent.EntryPosition;
                offshootExitWaypoints = new[] { startVent.EntryPosition };
                transform.SetPositionAndRotation(_spawnPosition, Quaternion.LookRotation(startVent.ExitOutwardDir, Vector3.up));
            }

            _spinePatrolIdx = generatedSpine != null && generatedSpine.Length > 2 ? Mathf.Clamp(generatedSpine.Length / 2, 1, generatedSpine.Length - 2) : 0;
            ResetToDormant();
        }

        public void ResetToDormant()
        {
            _state = HunterState.Dormant;
            _investigatePriority = -1;
            _stateTimer = 0f;
            _waypointIdx = 0;
            _dramaticPauseTimer = 0f;
            _windUpTimer = -1f;
            _recoilToRetreatTimer = -1f;
            _arrivalBoomDelayTimer = -1f;
            _bombSlashCooldown = 0f;
            _doorBangTickTimer = 0f;
            _blockingDoorLeaf = null;
            _shoveCooldown = 0f;
            _chaseElapsedSec = 0f;
            _lostDetectionSec = 0f;
            _ventCooldownRemaining = 0f;
            _timeSinceTailgateDropSec = 0f;
            _loudSpikeCountDuringGrace = 0;
            _ductTeaseTimer = Random.Range(4.5f, 8.5f);
            _targetVent = startingVentNode;
            _lastEnteredVent = null;
            CurrentMoveSpeed = 0f;
            SetBodyHiddenInVent(false);
            if (_ventCrawler != null)
            {
                _ventCrawler.SetBlendDuration(feelConfig != null ? feelConfig.hunterCrawlBlendSec : 0.45f);
                _ventCrawler.ForceCrawlImmediate(startingVentNode != null || ventGrate != null);
            }

            if (_eyeController != null) _eyeController.SetExternalFlare(1f);
            transform.position = _spawnPosition;
        }

        public void ForceAwaken()
        {
            if (_state == HunterState.Dormant)
            {
                TriggerOffshootAwaken();
            }
        }

        public void ForceRetreatToVent()
        {
            if (_state != HunterState.Dormant && _state != HunterState.InVentTransit)
            {
                EnterRetreatToVent();
            }
        }

        private void TriggerOffshootAwaken()
        {
            if (_arrivalBoomDelayTimer >= 0f) return;

            // Dread Arrival Beat: 1.4s weaponized silence duck (-12 dB) -> faint heavy metallic scratch -> 0.45s BOOM!
            KlaxonAudioMixerHook.TriggerDreadSilenceDuckGlobal(1.40f, -12.0f);
            if (_stepSource != null && _exhaleTelegraphClip != null)
            {
                _stepSource.pitch = 0.72f;
                _stepSource.PlayOneShot(_exhaleTelegraphClip, 0.55f);
            }

            _arrivalBoomDelayTimer = 0.45f;
        }

        private void ExecuteGrateBoomAwaken()
        {
            VentNode start = startingVentNode != null ? startingVentNode : VentNode.FindNearest(transform.position);
            if (ventGrate != null && !ventGrate.IsBroken)
            {
                Vector3 burstDir = start != null ? start.ExitOutwardDir : (offshootExitPoint - ventGrate.transform.position);
                burstDir.y = 0f;
                if (burstDir.sqrMagnitude < 0.01f) burstDir = Vector3.left;
                ventGrate.BreakOpen(burstDir.normalized);
                TraumaCamera.AddTraumaAt(0.45f, ventGrate.transform.position, 28f);
            }

            offshootDoorLight?.ForceKillImmediate();
            if (start != null)
            {
                BeginEmergenceFromVent(start, peekDurationSec: 0.72f);
            }
            else
            {
                _ventCrawler?.SetCrawlTarget(false);
                _investigateTarget = new Vector3(offshootExitPoint.x, transform.position.y, offshootExitPoint.z);
                _investigatePriority = 0;
                _stateTimer = 10.0f;
                TriggerHeadSnap();
                _state = HunterState.InvestigateNoise;
            }
        }

        private void BeginEmergenceFromVent(VentNode node, float peekDurationSec)
        {
            _targetVent = node;
            SetBodyHiddenInVent(false);
            transform.SetPositionAndRotation(node.InsidePosition, Quaternion.LookRotation(node.ExitOutwardDir, Vector3.up));
            if (_ventCrawler != null)
            {
                _ventCrawler.ForceCrawlImmediate(true);
                _ventCrawler.TriggerVentTransitionBurst();
            }

            node.PlayLouverPop(0.90f);
            _emergeTimer = peekDurationSec + 1.15f; // eyes stare out from duct first, then crawl out onto corridor floor!
            _state = HunterState.EmergingFromVent;
            _stateTimer = 0f;
            _eyeController?.SetExternalFlare(1.35f);
            AcousticBus.Emit(AcousticEventId.ACT_DOLLY_WALL_SCRAPE, node.EntryPosition, 20f, 0, 0);
        }

        private void EnterTelegraph(Vector3 lookPos)
        {
            float minT = feelConfig != null ? feelConfig.hunterTelegraphMinSec : 0.90f;
            float maxT = feelConfig != null ? feelConfig.hunterTelegraphMaxSec : 1.40f;
            _telegraphTimer = Random.Range(minT, maxT);
            _investigateTarget = new Vector3(lookPos.x, transform.position.y, lookPos.z);
            _state = HunterState.Telegraph;
            _chaseElapsedSec = 0f;
            _lostDetectionSec = 0f;
            _headTiltTargetDeg = (Random.value > 0.5f ? 18f : -18f);
            _eyeController?.SetExternalFlare(1.75f);

            // Weaponized Dread Silence dips ambient noise right before pursuit begins!
            KlaxonAudioMixerHook.TriggerDreadSilenceDuckGlobal(1.45f, -11.5f);

            // Sharp Geiger rattle + metallic inhale telegraph!
            if (_geigerSource != null && _geigerClickClip != null)
            {
                _geigerSource.pitch = 1.32f;
                _geigerSource.PlayOneShot(_geigerClickClip, 0.92f);
            }

            if (_stepSource != null && _exhaleTelegraphClip != null)
            {
                _stepSource.pitch = 0.86f;
                _stepSource.PlayOneShot(_exhaleTelegraphClip, 0.95f);
            }
        }

        private void EnterRetreatToVent()
        {
            _windUpTimer = -1f;
            _recoilToRetreatTimer = -1f;
            _chaseElapsedSec = 0f;
            _lostDetectionSec = 0f;
            _eyeController?.SetExternalFlare(0.85f);
            _targetVent = VentNode.FindNearest(transform.position);
            if (_targetVent != null)
            {
                _state = HunterState.RetreatToVent;
                _stateTimer = 14.0f;
            }
            else
            {
                // Fallback if zero vent nodes exist in a test scene: step back to Stalk quietly.
                _state = HunterState.Stalk;
                _stateTimer = 6.0f;
            }
        }

        private void EnterVentTransit(VentNode enteredNode)
        {
            _lastEnteredVent = enteredNode;
            enteredNode.PlayLouverPop(0.85f);
            _ventCrawler?.TriggerVentTransitionBurst();
            SetBodyHiddenInVent(true);
            CurrentMoveSpeed = 0f;

            float minCd = Mathf.Max(25.0f, feelConfig != null ? feelConfig.hunterVentCooldownMinSec : 25.0f);
            float maxCd = Mathf.Max(minCd + 5.0f, feelConfig != null ? feelConfig.hunterVentCooldownMaxSec : 40.0f);
            _ventCooldownRemaining = Random.Range(minCd, Mathf.Min(40.0f, maxCd));
            _state = HunterState.InVentTransit;

            // Start audio-only duct travel along connected VentNode.Neighbors edges!
            _transitFromVent = enteredNode;
            _transitToVent = PickNextNeighbor(enteredNode, null);
            _transitEdgeT = 0f;
            _transitEdgeTimer = Random.Range(1.8f, 3.2f);
            transform.position = new Vector3(enteredNode.transform.position.x, 3.25f, enteredNode.transform.position.z);
            Debug.Log($"[KLAXON Hunter] Retreated into Vent #{enteredNode.VentId}; hidden for {_ventCooldownRemaining:0.0}s.");
        }

        private void SetBodyHiddenInVent(bool hidden)
        {
            _bodyHiddenInVent = hidden;
            if (bodyRigRoot != null) bodyRigRoot.gameObject.SetActive(!hidden);
            if (_bodyCollider != null) _bodyCollider.enabled = !hidden;
            if (hidden) _player?.SetFlashlightFlicker(0f);
        }

        public void OnAcousticEvent(in AcousticEvent evt)
        {
            if (_state == HunterState.Stunned || _state == HunterState.InVentTransit || _state == HunterState.RetreatToVent || _state == HunterState.EmergingFromVent)
            {
                return;
            }

            int walls = CountOccludingWalls(evt.Position + Vector3.up * 0.8f, transform.position + Vector3.up * 1.4f);
            float intensity = AcousticBus.ComputeAttenuatedIntensity(in evt, transform.position, walls);

            float loudAwakenRadius = feelConfig != null ? feelConfig.hunterAwakenLoudNoiseRadiusM : 24.0f;
            if (_state == HunterState.Dormant)
            {
                // Anti-spawn-camp: allow loud gunfire/spikes to accelerate awakening ONLY after 15s post-tailgate
                // with >= 2 loud events inside the bunker, and never while players are still on the exterior pad!
                if (evt.BaseRadiusM >= loudAwakenRadius && evt.Position.z >= 2.0f && _timeSinceTailgateDropSec >= LoudSpikeGraceSec)
                {
                    _loudSpikeCountDuringGrace++;
                    if (_loudSpikeCountDuringGrace >= 2)
                    {
                        TriggerOffshootAwaken();
                        _investigateTarget = new Vector3(evt.Position.x, transform.position.y, evt.Position.z);
                        _investigatePriority = evt.DecoyPriority;
                    }
                }

                return;
            }

            float thresh = feelConfig != null ? feelConfig.hunterHearThreshold : hearThreshold;
            if (intensity < thresh) return;

            if (_state == HunterState.Telegraph || _state == HunterState.ClosePursuit)
            {
                if (evt.DecoyPriority >= 2)
                {
                    // Flares / Timers reliably peel the Hunter off a pursuit!
                    _investigateTarget = new Vector3(evt.Position.x, transform.position.y, evt.Position.z);
                    _investigatePriority = evt.DecoyPriority;
                    _stateTimer = 8.0f;
                    _state = HunterState.InvestigateNoise;
                    _eyeController?.SetExternalFlare(1.1f);
                }

                return;
            }

            if (_state != HunterState.InvestigateNoise || evt.DecoyPriority >= _investigatePriority || intensity > 0.78f)
            {
                _investigateTarget = new Vector3(evt.Position.x, transform.position.y, evt.Position.z);
                _investigatePriority = evt.DecoyPriority;
                _stateTimer = 7.5f;
                TriggerHeadSnap();

                float closeDist = feelConfig != null ? feelConfig.hunterClosePursuitDistM : closePursuitDistM;
                float d = Vector3.Distance(transform.position, _investigateTarget);
                if (d <= closeDist && evt.DecoyPriority == 0 && intensity >= 0.55f)
                {
                    EnterTelegraph(_investigateTarget);
                }
                else
                {
                    _state = HunterState.InvestigateNoise;
                }
            }
        }

        public void ApplyStun(float sec = -1f)
        {
            _state = HunterState.Stunned;
            _stateTimer = sec > 0f ? sec : stunDurationSec;
        }

        public void NotifyBlockedBySealedDoor(Vector3 doorPos)
        {
            if (_state == HunterState.ClosePursuit || _state == HunterState.InvestigateNoise)
            {
                _state = HunterState.DoorBanging;
                _investigateTarget = doorPos;
                _stateTimer = 4.5f;
            }
        }

        private void TriggerHeadSnap()
        {
            _headTiltTargetDeg = Random.value > 0.5f ? 22f : -22f;
            _headYawOffsetDeg = Random.Range(-18f, 18f);
        }

        public bool IsClientNetworkMirror => _clientNetMirror;

        public void SetClientNetworkMirror(bool mirror)
        {
            _clientNetMirror = mirror;
            if (mirror)
            {
                _netTargetPos = transform.position;
                _netTargetYaw = transform.eulerAngles.y;
            }
        }

        public void ApplyNetworkSnapshot(Vector3 pos, float yawDeg, HunterState state, float moveSpeed, float stridePhase, bool crawling = false, bool hiddenInVent = false)
        {
            _netTargetPos = pos;
            _netTargetYaw = yawDeg;
            _state = state;
            CurrentMoveSpeed = moveSpeed;
            _stridePhase = stridePhase;
            _netCrawling = crawling;
            _netHiddenInVent = hiddenInVent;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_dolly == null) _dolly = FindAnyObjectByType<BombDollyController>();
            if (_player == null) _player = FindAnyObjectByType<GreyboxPlayerController>();

            if (_clientNetMirror)
            {
                float t = 1f - Mathf.Exp(-12f * dt);
                transform.position = Vector3.Lerp(transform.position, _netTargetPos, t);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _netTargetYaw, 0f), t);
                SetBodyHiddenInVent(_netHiddenInVent);
                _ventCrawler?.SetCrawlTarget(_netCrawling);
                if (!_netHiddenInVent)
                {
                    UpdateLimpingRigAndHead(CurrentMoveSpeed, dt);
                    UpdateSpatialAudioAndOcclusion(CurrentMoveSpeed, dt);
                }
                return;
            }

            if (_shoveCooldown > 0f) _shoveCooldown -= dt;
            if (_bombSlashCooldown > 0f) _bombSlashCooldown -= dt;

            // Phase A: Dormant behind giant breakable grate with muffled overhead duct teases!
            // Hard Opening Grace: strictly Dormant until BOTH >=25s since tailgate drop AND >=35% spine progress!
            if (_state == HunterState.Dormant)
            {
                if (_arrivalBoomDelayTimer >= 0f)
                {
                    _arrivalBoomDelayTimer -= dt;
                    if (_arrivalBoomDelayTimer <= 0f)
                    {
                        _arrivalBoomDelayTimer = -1f;
                        ExecuteGrateBoomAwaken();
                    }
                    return;
                }

                if (_truckIntro == null) _truckIntro = FindAnyObjectByType<SovietTruckIntro>();
                bool tailgateDropped = _truckIntro == null || !_truckIntro.IsPlayingIntro;
                if (tailgateDropped) _timeSinceTailgateDropSec += dt;

                _ductTeaseTimer -= dt;
                if (_ductTeaseTimer <= 0f)
                {
                    _ductTeaseTimer = Random.Range(6.5f, 11.5f);
                    EmitRandomDuctTease();
                }

                bool graceMet = _timeSinceTailgateDropSec >= OpeningGraceSec;
                bool awakenBySpine = false;
                if (graceMet && spineWaypoints != null && spineWaypoints.Length >= 2)
                {
                    float frac = Mathf.Max(0.35f, feelConfig != null ? feelConfig.hunterAwakenSpineProgress : awakenSpineProgress);
                    float dollyProg = _dolly != null ? ComputeSpineProgress01(_dolly.transform.position) : 0f;
                    float playerProg = _player != null ? ComputeSpineProgress01(_player.transform.position) : 0f;
                    awakenBySpine = Mathf.Max(dollyProg, playerProg) >= frac;
                }
                else if (graceMet && _dolly != null)
                {
                    float gateZ = Mathf.Max(EntrySafeZoneM, feelConfig != null ? feelConfig.hunterAwakenDepthZ : awakenDepthZ);
                    awakenBySpine = _dolly.transform.position.z >= gateZ;
                }

                if (awakenBySpine)
                {
                    TriggerOffshootAwaken();
                }

                return;
            }

            // Phase C cooldown: Hidden inside ceiling/wall vent network moving audio-only along edges!
            if (_state == HunterState.InVentTransit)
            {
                TickVentTransit(dt);
                return;
            }

            if (_recoilToRetreatTimer >= 0f)
            {
                _recoilToRetreatTimer -= dt;
                CurrentMoveSpeed = 0f;
                UpdateLimpingRigAndHead(0f, dt);
                if (_recoilToRetreatTimer <= 0f)
                {
                    EnterRetreatToVent();
                }

                return;
            }

            float stalkSpd = Mathf.Min(1.35f, feelConfig != null ? feelConfig.hunterStalkSpeedMps : stalkSpeedMps);
            float invSpd = Mathf.Min(1.85f, feelConfig != null ? feelConfig.hunterInvestigateSpeedMps : investigateSpeedMps);
            float chaseSpd = Mathf.Min(2.45f, feelConfig != null ? feelConfig.hunterPursuitSpeedMps : closePursuitSpeedMps);
            float enragedCap = Mathf.Min(2.85f, feelConfig != null ? feelConfig.hunterEnragedPursuitSpeedMps : 2.85f);
            float retreatSpd = feelConfig != null ? feelConfig.hunterRetreatToVentSpeedMps : 2.55f;

            if (EmergencyKlaxonSystem.IsEmergencyActive)
            {
                chaseSpd = Mathf.Min(enragedCap, chaseSpd * 1.16f);
                invSpd = Mathf.Min(enragedCap * 0.85f, invSpd * 1.12f);
            }

            float movedSpeed = 0f;

            if (_dramaticPauseTimer > 0f)
            {
                _dramaticPauseTimer -= dt;
                movedSpeed = 0f;
            }
            else
            {
                switch (_state)
                {
                    case HunterState.EmergingFromVent:
                        movedSpeed = TickEmergingFromVent(dt);
                        break;

                    case HunterState.Stalk:
                        _ventCrawler?.SetCrawlTarget(false);
                        _eyeController?.SetExternalFlare(1.0f);
                        movedSpeed = TickStalk(stalkSpd, dt);
                        CheckPlayerSightTriggerTelegraph();
                        break;

                    case HunterState.InvestigateNoise:
                        _ventCrawler?.SetCrawlTarget(false);
                        _eyeController?.SetExternalFlare(1.12f);
                        movedSpeed = MoveAlongPathToward(_investigateTarget, invSpd, dt);
                        _stateTimer -= dt;
                        if (_stateTimer <= 0f || Vector3.Distance(transform.position, _investigateTarget) < 1.3f)
                        {
                            _investigatePriority = -1;
                            _state = HunterState.Stalk;
                        }
                        CheckPlayerSightTriggerTelegraph();
                        break;

                    case HunterState.Telegraph:
                        _ventCrawler?.SetCrawlTarget(false);
                        movedSpeed = 0f;
                        if (_player != null)
                        {
                            Vector3 toP = _player.transform.position - transform.position;
                            toP.y = 0f;
                            if (toP.sqrMagnitude > 0.01f)
                            {
                                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toP.normalized, Vector3.up), dt * 6.5f);
                            }
                        }

                        _telegraphTimer -= dt;
                        if (_telegraphTimer <= 0f)
                        {
                            _state = HunterState.ClosePursuit;
                            _chaseElapsedSec = 0f;
                            _lostDetectionSec = 0f;
                            _eyeController?.SetExternalFlare(1.55f);
                        }
                        break;

                    case HunterState.ClosePursuit:
                        _ventCrawler?.SetCrawlTarget(false);
                        _chaseElapsedSec += dt;
                        bool canSeePlayer = HasLineOfSightToPlayer(18.0f);
                        if (canSeePlayer && _player != null)
                        {
                            _investigateTarget = _player.transform.position;
                            _lostDetectionSec = 0f;
                        }
                        else
                        {
                            _lostDetectionSec += dt;
                        }

                        movedSpeed = MoveAlongPathToward(_investigateTarget, chaseSpd, dt);

                        float giveUpChase = Mathf.Min(14.0f, feelConfig != null ? feelConfig.hunterChaseGiveUpSec : 14.0f);
                        float giveUpLost = Mathf.Min(8.0f, feelConfig != null ? feelConfig.hunterLostTargetGiveUpSec : 8.0f);
                        if (_chaseElapsedSec >= giveUpChase || _lostDetectionSec >= giveUpLost || (_player != null && _player.IsDead))
                        {
                            EnterRetreatToVent();
                        }
                        break;

                    case HunterState.RetreatToVent:
                        movedSpeed = TickRetreatToVent(retreatSpd, dt);
                        break;

                    case HunterState.DoorBanging:
                        _stateTimer -= dt;
                        _doorBangTickTimer -= dt;
                        if (_doorBangTickTimer <= 0f)
                        {
                            _doorBangTickTimer = 1.05f;
                            if (_stepSource != null && _metalStepClip != null)
                            {
                                _stepSource.pitch = 0.72f;
                                _stepSource.PlayOneShot(_metalStepClip, 0.95f);
                            }

                            AcousticBus.Emit(AcousticEventId.ACT_DOLLY_WALL_SCRAPE, transform.position, 22f, 0, 0);
                        }

                        if (_stateTimer <= 0f)
                        {
                            if (_blockingDoorLeaf != null)
                            {
                                float sign = Vector3.Dot(transform.forward, _blockingDoorLeaf.transform.forward) >= 0f ? 1f : -1f;
                                _blockingDoorLeaf.HunterForceOpen(sign);
                                ManualDoubleDoor dbl = _blockingDoorLeaf.GetComponentInParent<ManualDoubleDoor>();
                                if (dbl != null) dbl.ForceBangOpen(sign);
                                _blockingDoorLeaf = null;
                            }

                            _state = HunterState.InvestigateNoise;
                            _stateTimer = 4.5f;
                        }
                        break;

                    case HunterState.Stunned:
                        _stateTimer -= dt;
                        if (_stateTimer <= 0f)
                        {
                            _state = HunterState.InvestigateNoise;
                            _stateTimer = 3.0f;
                        }
                        break;
                }
            }

            // Phase C: Fair 2-hit attack with visible ~0.55s wind-up claw raise!
            // Landing a hit triggers an immediate anti-camping retreat into the vent network.
            if (_state == HunterState.ClosePursuit)
            {
                float windUpSec = feelConfig != null ? feelConfig.hunterAttackWindUpSec : 0.55f;
                float hitDmg = feelConfig != null ? feelConfig.hunterAttackDamage : 55.0f;

                if (_windUpTimer >= 0f)
                {
                    _windUpTimer -= dt;
                    if (_windUpTimer <= 0f)
                    {
                        _windUpTimer = -1f;
                        _shoveCooldown = 2.0f;
                        if (_player != null && Vector3.Distance(transform.position, _player.transform.position) <= 2.35f)
                        {
                            Vector3 push = _player.transform.position - transform.position;
                            push.y = 0f;
                            push = push.sqrMagnitude > 0.01f ? push.normalized : transform.forward;
                            _player.TakeHunterDamage(hitDmg, push * 8.4f + Vector3.up * 2.2f, true);
                            // Mercy/dread beat: break off after landing a hit so it never face-camps!
                            _recoilToRetreatTimer = 0.55f;
                        }
                    }
                }
                else if (_player != null && _shoveCooldown <= 0f &&
                         Vector3.Distance(transform.position, _player.transform.position) <= 2.05f)
                {
                    _windUpTimer = windUpSec;
                    if (_stepSource != null && _exhaleTelegraphClip != null)
                    {
                        _stepSource.pitch = Random.Range(0.92f, 1.08f);
                        _stepSource.PlayOneShot(_exhaleTelegraphClip, 0.90f);
                    }
                }
            }
            else
            {
                _windUpTimer = -1f;
            }

            // Bomb Slash interaction: unguarded BombDolly within 2.15m gets slashed (+12% heat, -18 HP, cooldown 3.5s)
            if (_dolly != null && !_dolly.IsTransportLocked && _bombSlashCooldown <= 0f &&
                (_state == HunterState.ClosePursuit || _state == HunterState.InvestigateNoise || _state == HunterState.Stalk) &&
                Vector3.Distance(transform.position, _dolly.transform.position) <= 2.15f)
            {
                _bombSlashCooldown = feelConfig != null ? feelConfig.hunterBombSlashCooldownSec : 3.5f;
                Vector3 contact = _dolly.transform.position + Vector3.up * 0.85f;
                _dolly.TriggerHunterSlash(contact);
                TriggerHeadSnap();
            }

            CurrentMoveSpeed = movedSpeed;
            UpdateLimpingRigAndHead(movedSpeed, dt);
            UpdateSpatialAudioAndOcclusion(movedSpeed, dt);
        }

        private float TickEmergingFromVent(float dt)
        {
            if (_targetVent == null)
            {
                _ventCrawler?.SetCrawlTarget(false);
                _state = HunterState.Stalk;
                return 0f;
            }

            _stateTimer += dt;
            // First 0.65s: glowing pinpoint eyes peek straight out of the dark vent before body finishes crawling out!
            if (_stateTimer < 0.65f)
            {
                _ventCrawler?.SetCrawlTarget(true);
                transform.position = Vector3.Lerp(_targetVent.InsidePosition, _targetVent.EntryPosition, (_stateTimer / 0.65f) * 0.25f);
                return 0.4f;
            }

            // Next 1.15s: contorted crawl straight onto the hallway floor, then stand up into hunched bipedal Stalk!
            float crawlU = Mathf.Clamp01((_stateTimer - 0.65f) / 1.15f);
            transform.position = Vector3.Lerp(_targetVent.InsidePosition, _targetVent.EntryPosition, Mathf.Lerp(0.25f, 1.0f, crawlU));
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(_targetVent.ExitOutwardDir, Vector3.up), dt * 6f);
            _ventCrawler?.SetCrawlTarget(crawlU < 0.82f);

            if (_stateTimer >= _emergeTimer)
            {
                _ventCrawler?.SetCrawlTarget(false);
                _eyeController?.SetExternalFlare(1.0f);
                _state = HunterState.Stalk;
                return 0f;
            }

            return 1.3f;
        }

        private float TickRetreatToVent(float speed, float dt)
        {
            _stateTimer -= dt;
            if (_targetVent == null) _targetVent = VentNode.FindNearest(transform.position);
            if (_targetVent == null)
            {
                _state = HunterState.Stalk;
                return 0f;
            }

            float dist = Vector3.Distance(new Vector3(transform.position.x, 0f, transform.position.z),
                                          new Vector3(_targetVent.EntryPosition.x, 0f, _targetVent.EntryPosition.z));
            // Drop into low crawl posture when within 2.4m of the vent opening!
            _ventCrawler?.SetCrawlTarget(dist < 2.4f);

            if (dist < 0.95f || _stateTimer <= 0f)
            {
                EnterVentTransit(_targetVent);
                return 0f;
            }

            return MoveAlongPathToward(_targetVent.EntryPosition, speed, dt);
        }

        private void TickVentTransit(float dt)
        {
            _ventCooldownRemaining -= dt;
            _transitEdgeTimer -= dt;

            if (_transitFromVent != null && _transitToVent != null)
            {
                float transitSpd = feelConfig != null ? feelConfig.hunterVentTransitSpeedMps : 5.5f;
                float edgeLen = Mathf.Max(4f, Vector3.Distance(_transitFromVent.transform.position, _transitToVent.transform.position));
                _transitEdgeT += (transitSpd * dt) / edgeLen;
                Vector3 overheadPos = Vector3.Lerp(_transitFromVent.transform.position, _transitToVent.transform.position, Mathf.Clamp01(_transitEdgeT));
                transform.position = new Vector3(overheadPos.x, 3.25f, overheadPos.z);

                if (_transitEdgeT >= 1f)
                {
                    VentNode prev = _transitFromVent;
                    _transitFromVent = _transitToVent;
                    _transitToVent = PickNextNeighbor(_transitFromVent, prev);
                    _transitEdgeT = 0f;
                }
            }

            // Traveling muffled overhead vent rattles so crew dreads WHICH vent it drops out of!
            if (_transitEdgeTimer <= 0f)
            {
                _transitEdgeTimer = Random.Range(2.4f, 4.1f);
                VentNode near = VentNode.FindNearest(transform.position);
                if (near != null) near.EmitDuctThump(0.55f);
            }

            if (_ventCooldownRemaining <= 0f)
            {
                Vector3 dollyPos = _dolly != null ? _dolly.transform.position : Vector3.zero;
                Vector3 playerPos = _player != null ? _player.transform.position : dollyPos;
                Vector3 playerFwd = _player != null ? _player.transform.forward : Vector3.forward;
                float minD = Mathf.Max(14.0f, feelConfig != null ? feelConfig.hunterVentExitMinDistM : 14.0f);
                float maxD = Mathf.Max(24.0f, feelConfig != null ? feelConfig.hunterVentExitMaxDistM : 28.0f);

                VentNode exitNode = VentNode.FindEmergenceCandidate(dollyPos, playerPos, playerFwd, minD, maxD, _lastEnteredVent);
                if (exitNode != null)
                {
                    BeginEmergenceFromVent(exitNode, peekDurationSec: 0.72f);
                }
                else
                {
                    // No vent is >=14m from living players & outside Entry Safe Zone -> wait 3s more in vents!
                    _ventCooldownRemaining = 3.0f;
                }
            }
        }

        private static VentNode PickNextNeighbor(VentNode current, VentNode avoid)
        {
            if (current == null || current.Neighbors.Count == 0) return current;
            if (current.Neighbors.Count == 1) return current.Neighbors[0];
            for (int tries = 0; tries < 4; tries++)
            {
                VentNode cand = current.Neighbors[Random.Range(0, current.Neighbors.Count)];
                if (cand != null && cand != avoid) return cand;
            }

            return current.Neighbors[0];
        }

        private void EmitRandomDuctTease()
        {
            VentNode src = startingVentNode;
            if (VentNode.ActiveRegistry.Count > 0 && Random.value > 0.45f)
            {
                src = VentNode.ActiveRegistry[Random.Range(0, VentNode.ActiveRegistry.Count)];
            }

            if (src != null) src.EmitDuctThump(0.42f);
        }

        private void CheckPlayerSightTriggerTelegraph()
        {
            if (_player == null) return;
            float detectDist = feelConfig != null ? feelConfig.hunterClosePursuitDistM : closePursuitDistM;
            float dist = Vector3.Distance(transform.position, _player.transform.position);
            if (dist <= detectDist && HasLineOfSightToPlayer(detectDist))
            {
                EnterTelegraph(_player.transform.position);
            }
        }

        private bool HasLineOfSightToPlayer(float maxDistM)
        {
            if (_player == null) return false;
            Vector3 from = transform.position + Vector3.up * 1.55f;
            Vector3 to = _player.transform.position + Vector3.up * 1.45f;
            float d = Vector3.Distance(from, to);
            if (d > maxDistM) return false;
            RaycastHit[] hits = Physics.RaycastAll(from, (to - from) / Mathf.Max(0.01f, d), d, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (c.CompareTag("Player")) continue;
                if (c.GetComponentInParent<SpringDoubleDoor>() != null) continue;
                if (c.GetComponentInParent<BreakableVentGrate>() != null) continue;
                if (c.transform.root.name == "BombDolly") continue;
                return false;
            }

            return true;
        }

        private float TickStalk(float speed, float dt)
        {
            if (spineWaypoints != null && spineWaypoints.Length > 0)
            {
                Vector3 wp = spineWaypoints[Mathf.Clamp(_spinePatrolIdx, 0, spineWaypoints.Length - 1)];
                float spd = MoveToward(wp, speed, dt);
                if (Vector3.Distance(new Vector3(transform.position.x, 0f, transform.position.z), new Vector3(wp.x, 0f, wp.z)) < 1.15f)
                {
                    _spinePatrolIdx += _spinePatrolDir;
                    if (_spinePatrolIdx >= spineWaypoints.Length)
                    {
                        _spinePatrolDir = -1;
                        _spinePatrolIdx = Mathf.Max(0, spineWaypoints.Length - 2);
                    }
                    else if (_spinePatrolIdx < 1) // never patrol onto the exterior pad past entry vestibule!
                    {
                        _spinePatrolDir = 1;
                        _spinePatrolIdx = Mathf.Min(spineWaypoints.Length - 1, 1);
                    }
                }

                return spd;
            }

            if (patrolWaypoints == null || patrolWaypoints.Length == 0) return 0f;
            Transform legacyWp = patrolWaypoints[_waypointIdx % patrolWaypoints.Length];
            if (legacyWp == null) return 0f;
            float lspd = MoveToward(legacyWp.position, speed, dt);
            if (Vector3.Distance(transform.position, legacyWp.position) < 1.1f)
            {
                _waypointIdx = (_waypointIdx + 1) % patrolWaypoints.Length;
            }

            return lspd;
        }

        private float MoveAlongPathToward(Vector3 target, float speed, float dt)
        {
            if (spineWaypoints != null && spineWaypoints.Length >= 2)
            {
                float directDist = Vector3.Distance(new Vector3(transform.position.x, 0f, transform.position.z), new Vector3(target.x, 0f, target.z));
                // If far or a wall sits between Hunter & target, step along the generated spine waypoint polyline!
                if (directDist > 4.2f && CountOccludingWalls(transform.position + Vector3.up * 1.4f, target + Vector3.up * 1.2f) > 0)
                {
                    int myIdx = FindNearestSpineIndex(transform.position);
                    int tgtIdx = FindNearestSpineIndex(target);
                    if (myIdx != tgtIdx)
                    {
                        int stepIdx = myIdx + (tgtIdx > myIdx ? 1 : -1);
                        return MoveToward(spineWaypoints[Mathf.Clamp(stepIdx, 0, spineWaypoints.Length - 1)], speed, dt);
                    }
                }
            }

            return MoveToward(target, speed, dt);
        }

        private int FindNearestSpineIndex(Vector3 worldPos)
        {
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < spineWaypoints.Length; i++)
            {
                float d = (new Vector3(spineWaypoints[i].x, 0f, spineWaypoints[i].z) - new Vector3(worldPos.x, 0f, worldPos.z)).sqrMagnitude;
                if (d < bestD)
                {
                    bestD = d;
                    best = i;
                }
            }

            return best;
        }

        private float ComputeSpineProgress01(Vector3 worldPos)
        {
            if (spineWaypoints == null || spineWaypoints.Length < 2) return 0f;
            float totalLen = 0f;
            float bestAlong = 0f;
            float bestDistSqr = float.MaxValue;
            for (int i = 0; i < spineWaypoints.Length - 1; i++)
            {
                Vector3 a = new Vector3(spineWaypoints[i].x, 0f, spineWaypoints[i].z);
                Vector3 b = new Vector3(spineWaypoints[i + 1].x, 0f, spineWaypoints[i + 1].z);
                Vector3 ab = b - a;
                float segLen = ab.magnitude;
                if (segLen < 0.001f) continue;
                Vector3 p = new Vector3(worldPos.x, 0f, worldPos.z);
                float u = Mathf.Clamp01(Vector3.Dot(p - a, ab) / (segLen * segLen));
                Vector3 proj = a + ab * u;
                float dSqr = (p - proj).sqrMagnitude;
                if (dSqr < bestDistSqr)
                {
                    bestDistSqr = dSqr;
                    bestAlong = totalLen + segLen * u;
                }

                totalLen += segLen;
            }

            return totalLen > 0.1f ? Mathf.Clamp01(bestAlong / totalLen) : 0f;
        }

        private float MoveToward(Vector3 target, float speed, float dt)
        {
            Vector3 flat = new Vector3(target.x - transform.position.x, 0f, target.z - transform.position.z);
            float dist = flat.magnitude;
            if (dist < 0.25f) return 0f;

            Vector3 dir = flat / dist;
            bool blocked = false;
            RaycastHit[] hits = Physics.RaycastAll(transform.position + Vector3.up * 1.0f, dir, 0.95f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (c.GetComponentInParent<SpringDoubleDoor>() != null) continue;
                ManualDoorLeaf leaf = c.GetComponentInParent<ManualDoorLeaf>();
                if (leaf != null)
                {
                    if (!leaf.IsOpenEnoughForPlayer && _state != HunterState.DoorBanging)
                    {
                        _blockingDoorLeaf = leaf;
                        _state = HunterState.DoorBanging;
                        _stateTimer = 4.5f;
                        _doorBangTickTimer = 0.25f;
                    }

                    blocked = !leaf.IsOpenEnoughForPlayer;
                    if (blocked) break;
                    continue;
                }

                if (c.GetComponentInParent<BreakableVentGrate>() != null) continue;
                if (c.CompareTag("Player")) continue;
                if (c.transform.root.name == "BombDolly") continue;
                blocked = true;
                break;
            }

            if (!blocked)
            {
                transform.position += dir * (speed * dt);
            }

            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), dt * 3.8f);
            return blocked ? 0f : speed;
        }

        private void UpdateLimpingRigAndHead(float movedSpeed, float dt)
        {
            if (movedSpeed > 0.1f)
            {
                _stridePhase += dt * (movedSpeed * 2.4f);
            }

            if (bodyRigRoot != null && _ceilingHunch == null && (_ventCrawler == null || _ventCrawler.CrawlWeight < 0.1f))
            {
                float limpRoll = Mathf.Sin(_stridePhase) * 6.5f + Mathf.Sin(_stridePhase * 0.5f) * 3.2f;
                float bob = Mathf.Abs(Mathf.Sin(_stridePhase)) * 0.08f;
                bodyRigRoot.localPosition = new Vector3(0f, bob, 0f);
                bodyRigRoot.localRotation = Quaternion.Euler(14f, 0f, limpRoll);
            }

            // Visible ~0.55s claw wind-up raise before swipe lands!
            float windUpRaise = _windUpTimer >= 0f ? -76f : 0f;
            bool skipArms = _ventCrawler != null && _ventCrawler.CrawlWeight > 0.25f;
            if (!skipArms)
            {
                if (leftArmPivot != null && (_wallScrapeIk == null || _wallScrapeIk.ActiveSide >= 0 || _wallScrapeIk.IkWeight < 0.1f))
                {
                    leftArmPivot.localRotation = Quaternion.Euler(-12f + Mathf.Sin(_stridePhase) * 14f + windUpRaise, 0f, 10f);
                }

                if (rightArmPivot != null && (_wallScrapeIk == null || _wallScrapeIk.ActiveSide <= 0 || _wallScrapeIk.IkWeight < 0.1f))
                {
                    rightArmPivot.localRotation = Quaternion.Euler(8f - Mathf.Sin(_stridePhase) * 18f + (leftArmPivot == null ? windUpRaise : 0f), 0f, -14f);
                }
            }

            if (headPivot != null && _eyeController == null)
            {
                _headTiltCurrentDeg = Mathf.Lerp(_headTiltCurrentDeg, _headTiltTargetDeg, dt * 4.5f);
                _headTiltTargetDeg = Mathf.Lerp(_headTiltTargetDeg, 0f, dt * 0.85f);
                _headYawOffsetDeg = Mathf.Lerp(_headYawOffsetDeg, 0f, dt * 1.1f);
                headPivot.localRotation = Quaternion.Euler(16f, _headYawOffsetDeg, _headTiltCurrentDeg);
            }
        }

        private void UpdateSpatialAudioAndOcclusion(float movedSpeed, float dt)
        {
            if (_player == null) return;
            float dist = Vector3.Distance(transform.position, _player.transform.position);
            int walls = CountOccludingWalls(transform.position + Vector3.up * 1.4f, _player.transform.position + Vector3.up * 1.5f);
            float clearHz = feelConfig != null ? feelConfig.hunterOcclusionClearCutoffHz : 22000f;
            float wallHz = feelConfig != null ? feelConfig.hunterOcclusionWallCutoffHz : 850f;
            float cutoff = walls > 0 ? Mathf.Lerp(wallHz, 320f, Mathf.Clamp01((walls - 1) * 0.5f)) : clearHz;

            if (_geigerLpf != null) _geigerLpf.cutoffFrequency = Mathf.Lerp(_geigerLpf.cutoffFrequency, cutoff, dt * 8f);
            if (_stepLpf != null) _stepLpf.cutoffFrequency = Mathf.Lerp(_stepLpf.cutoffFrequency, cutoff, dt * 8f);

            float flickStart = feelConfig != null ? feelConfig.hunterFlickerStartDistM : 11.0f;
            float flickMax = feelConfig != null ? feelConfig.hunterFlickerMaxDistM : 3.2f;
            float flick01 = Mathf.Clamp01(Mathf.InverseLerp(flickStart, flickMax, dist));
            _player.SetFlashlightFlicker(flick01);

            _geigerTimer -= dt;
            if (_geigerTimer <= 0f && dist < 24f)
            {
                float prox01 = Mathf.Clamp01(1f - dist / 22f);
                _geigerTimer = Mathf.Lerp(0.95f, 0.09f, prox01 * prox01) * Random.Range(0.75f, 1.3f);
                if (_geigerSource != null && _geigerClickClip != null)
                {
                    _geigerSource.pitch = Random.Range(0.88f, 1.24f);
                    _geigerSource.PlayOneShot(_geigerClickClip, Mathf.Lerp(0.18f, 0.85f, prox01));
                }
            }

            if (movedSpeed > 0.2f && dist < 26f && (_ventCrawler == null || _ventCrawler.CrawlWeight < 0.65f))
            {
                _stepTimer -= dt;
                if (_stepTimer <= 0f)
                {
                    _stepTimer = Mathf.Lerp(0.92f, 0.54f, Mathf.Clamp01(movedSpeed / 2.85f));
                    if (_stepSource != null && _metalStepClip != null)
                    {
                        _stepSource.pitch = Random.Range(0.78f, 0.96f);
                        _stepSource.PlayOneShot(_metalStepClip, 0.72f);
                    }
                }
            }
        }

        private static int CountOccludingWalls(Vector3 a, Vector3 b)
        {
            Vector3 dir = b - a;
            float dist = dir.magnitude;
            if (dist < 0.2f) return 0;
            RaycastHit[] hits = Physics.RaycastAll(a, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore);
            int walls = 0;
            for (int i = 0; i < hits.Length; i++)
            {
                string n = hits[i].collider.name;
                if (hits[i].collider.CompareTag("Player") || n.Contains("Geiger") || n.Contains("BombDolly") || n.Contains("Chassis"))
                {
                    continue;
                }

                walls++;
            }

            return Mathf.Min(walls, 4);
        }

        private void EnsureAudio()
        {
            const int sr = 22050;
            int gLen = (int)(sr * 0.025f);
            float[] g = new float[gLen];
            for (int i = 0; i < gLen; i++)
            {
                float t = i / (float)sr;
                g[i] = Mathf.Clamp(Mathf.Sin(t * Mathf.PI * 2f * 2600f) * Mathf.Exp(-t * 210f), -1f, 1f);
            }

            _geigerClickClip = AudioClip.Create("Greybox_HunterGeigerClick", gLen, 1, sr, false);
            _geigerClickClip.SetData(g, 0);

            int sLen = (int)(sr * 0.28f);
            float[] s = new float[sLen];
            var rng = new System.Random(8842);
            float lp = 0f;
            for (int i = 0; i < sLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.14f);
                float thud = Mathf.Sin(t * Mathf.PI * 2f * 52f) * Mathf.Exp(-t * 14f);
                float scrape = lp * Mathf.Exp(-t * 9f) * 0.45f;
                s[i] = Mathf.Clamp(thud * 0.7f + scrape, -1f, 1f);
            }

            _metalStepClip = AudioClip.Create("Greybox_HunterHeavyStep", sLen, 1, sr, false);
            _metalStepClip.SetData(s, 0);

            int eLen = (int)(sr * 0.48f);
            float[] e = new float[eLen];
            float elp = 0f;
            for (int i = 0; i < eLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                elp = Mathf.Lerp(elp, n, 0.25f);
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.48f) * Mathf.PI);
                float metallic = Mathf.Sin(t * Mathf.PI * 2f * (380f - t * 140f)) * 0.35f;
                e[i] = Mathf.Clamp((elp * 0.6f + metallic) * env, -1f, 1f);
            }

            _exhaleTelegraphClip = AudioClip.Create("Greybox_HunterExhale", eLen, 1, sr, false);
            _exhaleTelegraphClip.SetData(e, 0);

            _geigerSource = gameObject.AddComponent<AudioSource>();
            _geigerSource.playOnAwake = false;
            _geigerSource.spatialBlend = 1.0f;
            _geigerSource.minDistance = 2.0f;
            _geigerSource.maxDistance = 24.0f;
            _geigerSource.clip = _geigerClickClip;
            KlaxonAudioGroups.Route(_geigerSource, KlaxonAudioChannel.SFX);

            _stepSource = gameObject.AddComponent<AudioSource>();
            _stepSource.playOnAwake = false;
            _stepSource.spatialBlend = 1.0f;
            _stepSource.minDistance = 2.0f;
            _stepSource.maxDistance = 26.0f;
            _stepSource.clip = _metalStepClip;
            KlaxonAudioGroups.Route(_stepSource, KlaxonAudioChannel.SFX);

            _geigerLpf = gameObject.AddComponent<AudioLowPassFilter>();
            _geigerLpf.cutoffFrequency = 22000f;
            _stepLpf = _geigerLpf;
        }
    }

#if ENABLE_FULL_ROSTER
    // Strictly excluded from June 2027 Demo build (INV-10).
    public sealed class SoloLooterPunisherAI : MonoBehaviour { }
    public sealed class RadioImpostorAI : MonoBehaviour { }
#endif
}
