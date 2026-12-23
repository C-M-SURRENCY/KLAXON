using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using Klaxon.Core;
using Klaxon.Data;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Klaxon.Networking
{
    /// <summary>
    /// FishNet NetworkPlayer serving two seamless roles:
    /// 1. In StagingLobby &amp; Phase1_GreyboxTest (when driven by KlaxonPlayerNetBridge / GreyboxPlayerController):
    ///    - Hides own remote avatar body from FP camera while pushing quantized pose/crouch/flashlight/held-item/HP/appearance.
    ///    - Renders teammates' full customized KlaxonCrewAvatar rig (helmet, color, visor, suit, patch, stencil 01-04),
    ///      remote flashlight cone (LightShadows.None), crouch pose, seated truck pose, held item, and lean/waddle/head-look.
    /// 2. In standalone Phase2_NetworkTest (no GreyboxPlayerController in scene):
    ///    - Runs its self-contained WASD + RMB look + E grab + Q steam test controller cleanly.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class NetworkPlayer : NetworkBehaviour
    {
        private static readonly Color[] TapePalette =
        {
            new Color(0.45f, 0.52f, 0.32f, 1f), // 01 olive_default
            new Color(0.92f, 0.65f, 0.14f, 1f), // 02 amber_hazard
            new Color(0.86f, 0.88f, 0.86f, 1f), // 03 white_arctic
            new Color(0.82f, 0.24f, 0.20f, 1f)  // 04 red_lead
        };

        private static readonly Dictionary<int, int> ServerAssignedSlots = new Dictionary<int, int>(4);

        [Header("References")]
        [SerializeField] private Camera ownerCamera;
        [SerializeField] private AudioListener ownerListener;
        [SerializeField] private GameObject remoteSuitVisualRoot;
        [SerializeField] private Renderer helmetTapeRenderer;
        [SerializeField] private Transform remoteHeadPivot;
        [SerializeField] private Transform remoteHeldItemSocket;
        [SerializeField] private Renderer remoteHeldItemRenderer;
        [SerializeField] private Light remoteFlashlight;
        [SerializeField] private CharacterAppearanceApplier appearanceApplier;
        [SerializeField] private CharacterCustomizationCatalogSO customizationCatalog;
        [SerializeField] private float walkSpeedMps = 4.2f;
        [SerializeField] private float mouseSensitivity = 0.14f;

        // FishNet SyncVar<T> class fields (INV-06 compliant)
        public readonly SyncVar<int> StencilSlot = new SyncVar<int>(1); // 01..04 unique server-assigned
        public readonly SyncVar<int> SyncSeatIndex = new SyncVar<int>(0); // 0..3 truck bench seat
        public readonly SyncVar<bool> SyncReady = new SyncVar<bool>(false);
        public readonly SyncVar<int> HeldHandleIndex = new SyncVar<int>(-1);
        public readonly SyncVar<Vector3> GripWorldTarget = new SyncVar<Vector3>();
        public readonly SyncVar<bool> HasTwoHandItem = new SyncVar<bool>(false);
        public readonly SyncVar<string> CarriedLootId = new SyncVar<string>(string.Empty);
        public readonly SyncVar<int> HeldItemKind = new SyncVar<int>(0);
        public readonly SyncVar<Vector3> SyncPos = new SyncVar<Vector3>();
        public readonly SyncVar<Quaternion> SyncRot = new SyncVar<Quaternion>(Quaternion.identity);
        public readonly SyncVar<bool> SyncCrouch = new SyncVar<bool>(false);
        public readonly SyncVar<bool> SyncFlashlightOn = new SyncVar<bool>(true);
        public readonly SyncVar<bool> SyncSeatedInTruck = new SyncVar<bool>(false);
        public readonly SyncVar<float> SyncLookPitch = new SyncVar<float>(0f);
        public readonly SyncVar<float> SyncLookYawOffset = new SyncVar<float>(0f);
        public readonly SyncVar<float> SyncMoveSpeed01 = new SyncVar<float>(0f);
        public readonly SyncVar<float> SyncHp = new SyncVar<float>(100f);
        public readonly SyncVar<bool> SyncIsDead = new SyncVar<bool>(false);
        public readonly SyncVar<CharacterAppearanceState> AppearanceState = new SyncVar<CharacterAppearanceState>(CharacterAppearanceState.Default);

        public static event Action<int, string, Vector3> OnServerLootDropped; // (clientId, lootId, dropPos)
        public static readonly List<NetworkPlayer> ActivePlayers = new List<NetworkPlayer>(4);

        private CharacterController _controller;
        private NetworkBombDolly _netDolly;
        private float _pitchDeg;
        private float _inputSendTimer;
        private float _headSendTimer;
        private float _waddlePhase;
        private float _torsoLeanCur;
        private bool _isRagdolled;
        private bool _pendingClaim;
        private bool _externallyDriven;
        private Vector3 _baseSuitScale = Vector3.one;
        private float _remoteGestureTimer;
        private byte _remoteGestureId;
        private Transform _remoteLeftHandProxy;
        private Transform _remoteRightHandProxy;

        public bool IsExternallyDriven => _externallyDriven;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (remoteSuitVisualRoot != null) _baseSuitScale = remoteSuitVisualRoot.transform.localScale;
            if (appearanceApplier == null) appearanceApplier = GetComponentInChildren<CharacterAppearanceApplier>(true);

            StencilSlot.OnChange += (_, next, __) => ApplyHelmetTapeColor(next);
            HeldItemKind.OnChange += (_, next, __) => ApplyRemoteHeldItemVisual((WorldItemKind)next);
            AppearanceState.OnChange += (_, next, __) => ApplyCharacterAppearance(next);
            SyncFlashlightOn.OnChange += (_, next, __) => ApplyRemoteFlashlight(next);
            SyncSeatedInTruck.OnChange += (_, next, __) => ApplyRemoteSeatedPose(next);
            SyncIsDead.OnChange += HandleIsDeadChanged;
        }

        private void HandleIsDeadChanged(bool prev, bool next, bool asServer)
        {
            if (!asServer && next && !IsOwner)
            {
                TriggerRagdollDeath(Vector3.up * 2f + transform.forward * -3f);
            }
        }

        private void OnEnable()
        {
            if (!ActivePlayers.Contains(this)) ActivePlayers.Add(this);
        }

        private void OnDestroy()
        {
            if (_remoteLeftHandProxy != null) Destroy(_remoteLeftHandProxy.gameObject);
            if (_remoteRightHandProxy != null) Destroy(_remoteRightHandProxy.gameObject);
        }

        private void OnDisable()
        {
            ActivePlayers.Remove(this);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            int assignedIdx = AllocateServerSlot(OwnerId);
            SyncSeatIndex.Value = assignedIdx;
            StencilSlot.Value = Mathf.Clamp(assignedIdx + 1, 1, 4);
            SyncPos.Value = transform.position;
            SyncRot.Value = transform.rotation;
            SyncHp.Value = 100f;
            SyncIsDead.Value = false;
            SyncReady.Value = false;
            LobbySessionState.TotalConnectedPlayers = Mathf.Max(1, ServerManager != null ? ServerManager.Clients.Count : 1);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            ServerAssignedSlots.Remove(OwnerId);

            if (!string.IsNullOrEmpty(CarriedLootId.Value))
            {
                OnServerLootDropped?.Invoke(OwnerId, CarriedLootId.Value, transform.position + Vector3.up * 0.5f);
                CarriedLootId.Value = string.Empty;
            }

            NetworkBombDolly dolly = FindDolly();
            if (dolly != null) dolly.ServerForceReleaseForClient(OwnerId);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            bool isLocal = IsOwner;

            if (ownerCamera != null) ownerCamera.gameObject.SetActive(isLocal && !_externallyDriven);
            if (ownerListener != null) ownerListener.enabled = isLocal && !_externallyDriven;
            if (remoteSuitVisualRoot != null) remoteSuitVisualRoot.SetActive(!isLocal);

            EnsureRemoteFlashlight();
            ApplyHelmetTapeColor(StencilSlot.Value);
            ApplyRemoteHeldItemVisual((WorldItemKind)HeldItemKind.Value);
            ApplyCharacterAppearance(AppearanceState.Value);
            ApplyRemoteFlashlight(SyncFlashlightOn.Value);
            ApplyRemoteSeatedPose(SyncSeatedInTruck.Value);

            if (isLocal)
            {
                CharacterAppearanceState localState = AppearancePersistence.Load();
                if (IsServerInitialized) AppearanceState.Value = localState;
                else ServerSetAppearanceRpc(localState);

                LobbySessionState.SelectedSeatIndex = SyncSeatIndex.Value;
                _netDolly = FindDolly();
                if (_netDolly != null) _netDolly.OnLocalHandleClaimResult += HandleClaimResult;
            }
            else if (remoteSuitVisualRoot != null)
            {
                KlaxonLayers.SetLayerRecursive(remoteSuitVisualRoot, KlaxonLayers.Default);
            }
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (IsOwner && _netDolly != null)
            {
                _netDolly.OnLocalHandleClaimResult -= HandleClaimResult;
            }
        }

        /// <summary>
        /// Called by KlaxonPlayerNetBridge when StagingLobby / Phase1_GreyboxTest supplies its own
        /// full GreyboxPlayerController FPS rig so both rigs never fight over Camera/AudioListener/CharacterController.
        /// </summary>
        public void SetExternalDriver(bool driven)
        {
            _externallyDriven = driven;
            if (!IsOwner) return;

            if (ownerCamera != null) ownerCamera.gameObject.SetActive(!driven);
            if (ownerListener != null) ownerListener.enabled = !driven;
            if (remoteSuitVisualRoot != null) remoteSuitVisualRoot.SetActive(false);
            if (_controller != null) _controller.enabled = !driven;
            if (remoteFlashlight != null) remoteFlashlight.enabled = false;
            if (_remoteLeftHandProxy != null) _remoteLeftHandProxy.gameObject.SetActive(false);
            if (_remoteRightHandProxy != null) _remoteRightHandProxy.gameObject.SetActive(false);
        }

        /// <summary>
        /// Pushes local GreyboxPlayerController state across FishNet (unreliable ~20 Hz).
        /// </summary>
        public void PushExternalState(
            Vector3 worldPos,
            Quaternion worldRot,
            float lookPitchDeg,
            float lookYawOffsetDeg,
            float speed01,
            bool crouching,
            bool flashlightOn,
            bool seatedInTruck,
            int itemKind,
            bool isTwoHand,
            string lootId,
            float hp,
            bool isDead)
        {
            if (!IsOwner || !IsClientInitialized) return;
            transform.SetPositionAndRotation(worldPos, worldRot);
            ServerPushExternalStateRpc(
                worldPos, worldRot, lookPitchDeg, lookYawOffsetDeg,
                speed01, crouching, flashlightOn, seatedInTruck,
                itemKind, isTwoHand, lootId ?? string.Empty, hp, isDead, Channel.Unreliable);
        }

        [ServerRpc]
        private void ServerPushExternalStateRpc(
            Vector3 worldPos,
            Quaternion worldRot,
            float lookPitchDeg,
            float lookYawOffsetDeg,
            float speed01,
            bool crouching,
            bool flashlightOn,
            bool seatedInTruck,
            int itemKind,
            bool isTwoHand,
            string lootId,
            float hp,
            bool isDead,
            Channel channel = Channel.Unreliable)
        {
            SyncPos.Value = worldPos;
            SyncRot.Value = worldRot;
            SyncLookPitch.Value = Mathf.Clamp(lookPitchDeg, -75f, 75f);
            SyncLookYawOffset.Value = Mathf.Clamp(lookYawOffsetDeg, -85f, 85f);
            SyncMoveSpeed01.Value = Mathf.Clamp01(speed01);
            SyncCrouch.Value = crouching;
            SyncFlashlightOn.Value = flashlightOn;
            SyncSeatedInTruck.Value = seatedInTruck;
            HeldItemKind.Value = itemKind;
            HasTwoHandItem.Value = isTwoHand;
            CarriedLootId.Value = lootId ?? string.Empty;
            SyncHp.Value = Mathf.Clamp(hp, 0f, 100f);
            SyncIsDead.Value = isDead;
        }

        [ServerRpc]
        public void ServerSetReadyRpc(bool ready)
        {
            SyncReady.Value = ready;
        }

        [ServerRpc]
        public void ServerSetAppearanceRpc(CharacterAppearanceState state)
        {
            if (customizationCatalog != null) state = customizationCatalog.Sanitize(state);
            AppearanceState.Value = state;
        }

        [ServerRpc]
        private void ServerSetHeldHandle(int handleIdx)
        {
            HeldHandleIndex.Value = handleIdx;
        }

        [ServerRpc]
        public void ServerSetHeldItem(int itemKind, bool isTwoHand, string lootId)
        {
            HeldItemKind.Value = itemKind;
            HasTwoHandItem.Value = isTwoHand;
            CarriedLootId.Value = lootId ?? string.Empty;
        }

        [ServerRpc]
        private void ServerUpdatePoseFeel(float pitchDeg, float yawOffsetDeg, float speed01, Channel channel = Channel.Unreliable)
        {
            SyncLookPitch.Value = Mathf.Clamp(pitchDeg, -70f, 70f);
            SyncLookYawOffset.Value = Mathf.Clamp(yawOffsetDeg, -80f, 80f);
            SyncMoveSpeed01.Value = Mathf.Clamp01(speed01);
        }

        public void TriggerRemoteGestureVisual(byte gestureId)
        {
            _remoteGestureId = gestureId;
            _remoteGestureTimer = 0.72f;
        }

        private void EnsureRemoteHandIKProxies()
        {
            if (_remoteLeftHandProxy != null && _remoteRightHandProxy != null) return;
            if (remoteSuitVisualRoot == null) return;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material m = new Material(sh);
            m.SetColor("_BaseColor", new Color(0.14f, 0.15f, 0.16f, 1f));
            m.SetFloat("_Smoothness", 0.22f);

            GameObject lh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lh.name = "RemoteGripHand_L";
            Destroy(lh.GetComponent<Collider>());
            lh.transform.localScale = new Vector3(0.14f, 0.12f, 0.15f);
            lh.GetComponent<Renderer>().sharedMaterial = m;
            lh.SetActive(false);
            _remoteLeftHandProxy = lh.transform;

            GameObject rh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rh.name = "RemoteGripHand_R";
            Destroy(rh.GetComponent<Collider>());
            rh.transform.localScale = new Vector3(0.14f, 0.12f, 0.15f);
            rh.GetComponent<Renderer>().sharedMaterial = m;
            rh.SetActive(false);
            _remoteRightHandProxy = rh.transform;
        }

        private void UpdateRemoteGripAndGestureVisuals()
        {
            if (_remoteGestureTimer > 0f)
            {
                _remoteGestureTimer = Mathf.Max(0f, _remoteGestureTimer - Time.deltaTime);
                if (remoteSuitVisualRoot != null && _remoteGestureId == 5) // Salute lean
                {
                    remoteSuitVisualRoot.transform.localRotation *= Quaternion.Euler(-4f, 0f, 6f);
                }
            }

            bool gripping = HeldHandleIndex.Value >= 0 && !SyncIsDead.Value;
            if (!gripping)
            {
                if (_remoteLeftHandProxy != null) _remoteLeftHandProxy.gameObject.SetActive(false);
                if (_remoteRightHandProxy != null) _remoteRightHandProxy.gameObject.SetActive(false);
                return;
            }

            EnsureRemoteHandIKProxies();
            if (_remoteLeftHandProxy == null || _remoteRightHandProxy == null) return;

            Vector3 anchorCenter = GripWorldTarget.Value.sqrMagnitude > 0.01f
                ? GripWorldTarget.Value
                : transform.position + transform.forward * 0.65f + Vector3.up * 0.96f;
            Vector3 rightAxis = transform.right * 0.24f;
            _remoteLeftHandProxy.gameObject.SetActive(true);
            _remoteRightHandProxy.gameObject.SetActive(true);
            _remoteLeftHandProxy.SetPositionAndRotation(anchorCenter - rightAxis, transform.rotation);
            _remoteRightHandProxy.SetPositionAndRotation(anchorCenter + rightAxis, transform.rotation);
        }

        private void Update()
        {
            if (_isRagdolled) return;

            if (!IsOwner)
            {
                // Smooth remote interpolation of position, rotation, crouch, waddle & head-look!
                float t = 1f - Mathf.Exp(-14f * Time.deltaTime);
                if ((SyncPos.Value - transform.position).sqrMagnitude > 25f)
                {
                    transform.SetPositionAndRotation(SyncPos.Value, SyncRot.Value);
                }
                else
                {
                    transform.SetPositionAndRotation(
                        Vector3.Lerp(transform.position, SyncPos.Value, t),
                        Quaternion.Slerp(transform.rotation, SyncRot.Value, t));
                }

                if (appearanceApplier != null)
                {
                    appearanceApplier.UpdateAlivePose(
                        Time.deltaTime,
                        Time.time,
                        SyncCrouch.Value,
                        SyncSeatedInTruck.Value ? 0f : SyncMoveSpeed01.Value,
                        SyncLookPitch.Value,
                        SyncLookYawOffset.Value,
                        isDancingJig: false,
                        jigBeatPhase01: 0f,
                        lookingAtMirror: false);
                }
                else if (remoteSuitVisualRoot != null)
                {
                    float targetYScale = SyncCrouch.Value ? 0.68f : 1.0f;
                    Vector3 s = _baseSuitScale;
                    s.y *= targetYScale;
                    remoteSuitVisualRoot.transform.localScale = Vector3.Lerp(remoteSuitVisualRoot.transform.localScale, s, t);

                    float spd = SyncSeatedInTruck.Value ? 0f : SyncMoveSpeed01.Value;
                    _waddlePhase += Time.deltaTime * (spd > 0.1f ? Mathf.Lerp(5f, 11f, spd) : 1.5f);
                    float waddle = Mathf.Sin(_waddlePhase) * (spd * 3.4f);
                    _torsoLeanCur = Mathf.Lerp(_torsoLeanCur, spd * 8.5f, Time.deltaTime * 7f);
                    remoteSuitVisualRoot.transform.localRotation = Quaternion.Euler(_torsoLeanCur, 0f, waddle);
                }

                Transform head = remoteHeadPivot != null ? remoteHeadPivot : (helmetTapeRenderer != null ? helmetTapeRenderer.transform : null);
                if (head != null)
                {
                    head.localRotation = Quaternion.Slerp(
                        head.localRotation,
                        Quaternion.Euler(Mathf.Clamp(SyncLookPitch.Value, -65f, 65f), Mathf.Clamp(SyncLookYawOffset.Value, -75f, 75f), 0f),
                        Time.deltaTime * 12f);
                }

                if (remoteFlashlight != null)
                {
                    remoteFlashlight.transform.localRotation = Quaternion.Euler(Mathf.Clamp(SyncLookPitch.Value, -65f, 65f), 0f, 0f);
                }

                UpdateRemoteGripAndGestureVisuals();
                return;
            }

            // When driven by GreyboxPlayerController, KlaxonPlayerNetBridge feeds all updates!
            if (_externallyDriven) return;

            // Standalone Phase2_NetworkTest fallback controls
            if (_netDolly == null)
            {
                _netDolly = FindDolly();
                if (_netDolly != null) _netDolly.OnLocalHandleClaimResult += HandleClaimResult;
            }

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null) return;

            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                transform.Rotate(Vector3.up, delta.x * mouseSensitivity, Space.Self);
                _pitchDeg = Mathf.Clamp(_pitchDeg - delta.y * mouseSensitivity, -75f, 75f);
                if (ownerCamera != null) ownerCamera.transform.localRotation = Quaternion.Euler(_pitchDeg, 0f, 0f);
            }

            Vector2 moveInput = new Vector2(
                (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f),
                (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f));
            if (moveInput.sqrMagnitude > 1f) moveInput.Normalize();

            if (kb.eKey.wasPressedThisFrame && _netDolly != null && !_pendingClaim)
            {
                if (HeldHandleIndex.Value >= 0)
                {
                    _netDolly.ServerRequestReleaseHandle(HeldHandleIndex.Value);
                    ServerSetHeldHandle(-1);
                }
                else if (Vector3.Distance(transform.position, _netDolly.transform.position) <= 3.6f)
                {
                    _pendingClaim = true;
                    _netDolly.ServerRequestClaimHandle(-1, preferFrontBar: false);
                }
            }

            if (kb.qKey.wasPressedThisFrame && _netDolly != null &&
                Vector3.Distance(transform.position, _netDolly.transform.position) <= 4.2f)
            {
                _netDolly.ServerTriggerCanteenSteam(_netDolly.transform.position);
            }

            if (HeldHandleIndex.Value >= 0 && _netDolly != null)
            {
                _inputSendTimer += Time.deltaTime;
                if (_inputSendTimer >= 0.04f)
                {
                    _inputSendTimer = 0f;
                    sbyte qx = (sbyte)Mathf.RoundToInt(moveInput.x * 127f);
                    sbyte qy = (sbyte)Mathf.RoundToInt(moveInput.y * 127f);
                    short qYaw = (short)Mathf.RoundToInt(Mathf.DeltaAngle(0f, transform.eulerAngles.y) * 10f);
                    Keyboard kbGrip = Keyboard.current;
                    bool brakeHeld = kbGrip != null && (kbGrip.leftShiftKey.isPressed || kbGrip.spaceKey.isPressed);
                    float rotIn = 0f;
                    if (kbGrip != null)
                    {
                        if (kbGrip.qKey.isPressed) rotIn -= 1f;
                        if (kbGrip.rKey.isPressed) rotIn += 1f;
                    }

                    sbyte qRot = (sbyte)Mathf.RoundToInt(rotIn * 127f);
                    _netDolly.ServerSendGripInput(qx, qy, qYaw, brakeHeld, (byte)Mathf.Clamp(HeldHandleIndex.Value, 0, 255), qRot, Channel.Unreliable);
                }

                Vector3 followTarget = _netDolly.transform.position - transform.forward * 1.9f;
                Vector3 delta = new Vector3(followTarget.x - transform.position.x, 0f, followTarget.z - transform.position.z);
                _controller.Move((delta * 7.5f + Vector3.down * 4f) * Time.deltaTime);
            }
            else
            {
                Vector3 moveDir = (transform.forward * moveInput.y + transform.right * moveInput.x) * walkSpeedMps;
                moveDir.y = _controller.isGrounded ? -1f : -9.81f;
                _controller.Move(moveDir * Time.deltaTime);
            }

            _headSendTimer += Time.deltaTime;
            if (_headSendTimer >= 0.06f)
            {
                _headSendTimer = 0f;
                ServerPushExternalStateRpc(
                    transform.position, transform.rotation, _pitchDeg, 0f,
                    Mathf.Clamp01(moveInput.magnitude), false, true, false,
                    HeldItemKind.Value, HasTwoHandItem.Value, CarriedLootId.Value,
                    SyncHp.Value, SyncIsDead.Value, Channel.Unreliable);
            }
        }

        public void TriggerRagdollDeath(Vector3 blastImpulse)
        {
            if (_isRagdolled || remoteSuitVisualRoot == null) return;
            _isRagdolled = true;
            if (_controller != null) _controller.enabled = false;
            remoteSuitVisualRoot.SetActive(true);
            Rigidbody rb = remoteSuitVisualRoot.GetComponent<Rigidbody>() ?? remoteSuitVisualRoot.AddComponent<Rigidbody>();
            rb.mass = 78f;
            rb.maxLinearVelocity = 11f;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            rb.AddForce(Vector3.ClampMagnitude(blastImpulse, 18f), ForceMode.Impulse);
        }

        private void HandleClaimResult(int handleIdx, bool granted)
        {
            _pendingClaim = false;
            if (granted) ServerSetHeldHandle(handleIdx);
        }

        private void EnsureRemoteFlashlight()
        {
            if (remoteFlashlight != null || IsOwner || remoteSuitVisualRoot == null) return;
            GameObject flGo = new GameObject("RemoteHelmetFlashlight");
            flGo.transform.SetParent(remoteSuitVisualRoot.transform, false);
            flGo.transform.localPosition = new Vector3(0.18f, 1.54f, 0.24f);
            remoteFlashlight = flGo.AddComponent<Light>();
            remoteFlashlight.type = LightType.Spot;
            remoteFlashlight.color = new Color(0.98f, 0.94f, 0.84f, 1f);
            remoteFlashlight.spotAngle = 56f;
            remoteFlashlight.innerSpotAngle = 24f;
            remoteFlashlight.range = 18f;
            remoteFlashlight.intensity = 28f;
            // Zero shadow cost so BunkerLightManager's 3-shadow-map budget is strictly respected!
            remoteFlashlight.shadows = LightShadows.None;
            remoteFlashlight.enabled = SyncFlashlightOn.Value;
        }

        private void ApplyRemoteFlashlight(bool on)
        {
            if (remoteFlashlight != null) remoteFlashlight.enabled = !IsOwner && on && !SyncIsDead.Value;
        }

        private void ApplyRemoteSeatedPose(bool seated)
        {
            if (appearanceApplier != null && !IsOwner) appearanceApplier.SetSeatedPose(seated);
        }

        private void ApplyRemoteHeldItemVisual(WorldItemKind kind)
        {
            if (remoteHeldItemSocket == null && remoteSuitVisualRoot != null)
            {
                GameObject sock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                sock.name = "RemoteHeldItemSocket";
                Collider c = sock.GetComponent<Collider>();
                if (c != null) Destroy(c);
                sock.transform.SetParent(remoteSuitVisualRoot.transform, false);
                sock.transform.localPosition = new Vector3(0.42f, 1.05f, 0.48f);
                sock.transform.localScale = new Vector3(0.24f, 0.24f, 0.24f);
                remoteHeldItemSocket = sock.transform;
                remoteHeldItemRenderer = sock.GetComponent<Renderer>();
            }

            if (remoteHeldItemSocket == null) return;
            bool show = kind != WorldItemKind.None && !IsOwner;
            remoteHeldItemSocket.gameObject.SetActive(show);
            if (!show || remoteHeldItemRenderer == null) return;

            Color cItem = kind switch
            {
                WorldItemKind.Canteen => new Color(0.24f, 0.62f, 0.78f, 1f),
                WorldItemKind.SignalFlare => new Color(0.92f, 0.20f, 0.16f, 1f),
                WorldItemKind.WindUpTimer => new Color(0.84f, 0.78f, 0.56f, 1f),
                WorldItemKind.WheelGrease => new Color(0.32f, 0.34f, 0.26f, 1f),
                WorldItemKind.CoolantPatch => new Color(0.28f, 0.84f, 0.72f, 1f),
                WorldItemKind.Co2Extinguisher => new Color(0.82f, 0.14f, 0.14f, 1f),
                WorldItemKind.IsotopeVial => new Color(0.35f, 0.96f, 0.42f, 1f),
                WorldItemKind.TelemetryCore => new Color(0.96f, 0.74f, 0.18f, 1f),
                WorldItemKind.ClassifiedDossier => new Color(0.76f, 0.68f, 0.48f, 1f),
                _ => new Color(0.28f, 0.28f, 0.30f, 1f)
            };
            Vector3 s = kind == WorldItemKind.TelemetryCore ? new Vector3(0.42f, 0.32f, 0.42f)
                : kind == WorldItemKind.Co2Extinguisher ? new Vector3(0.22f, 0.48f, 0.22f)
                : kind == WorldItemKind.SignalFlare ? new Vector3(0.10f, 0.34f, 0.10f)
                : kind == WorldItemKind.NagantRevolver ? new Vector3(0.055f, 0.14f, 0.28f)
                : new Vector3(0.24f, 0.24f, 0.24f);
            remoteHeldItemSocket.localScale = s;
            remoteHeldItemSocket.localPosition = (kind == WorldItemKind.TelemetryCore || kind == WorldItemKind.Co2Extinguisher)
                ? new Vector3(0f, 1.02f, 0.52f)
                : new Vector3(0.42f, 1.05f, 0.48f);
            remoteHeldItemRenderer.material.color = cItem;
        }

        private void ApplyCharacterAppearance(CharacterAppearanceState state)
        {
            if (appearanceApplier != null) appearanceApplier.Apply(state, customizationCatalog);
        }

        private void ApplyHelmetTapeColor(int slot)
        {
            if (helmetTapeRenderer == null) return;
            int idx = Mathf.Clamp(slot - 1, 0, TapePalette.Length - 1);
            helmetTapeRenderer.material.color = TapePalette[idx];
        }

        private static int AllocateServerSlot(int clientId)
        {
            if (ServerAssignedSlots.TryGetValue(clientId, out int existing)) return existing;
            for (int candidate = 0; candidate < GameConstants.MAX_PLAYERS; candidate++)
            {
                if (!ServerAssignedSlots.ContainsValue(candidate))
                {
                    ServerAssignedSlots[clientId] = candidate;
                    return candidate;
                }
            }

            int fallback = Mathf.Abs(clientId) % GameConstants.MAX_PLAYERS;
            ServerAssignedSlots[clientId] = fallback;
            return fallback;
        }

        private static NetworkBombDolly FindDolly() => FindAnyObjectByType<NetworkBombDolly>();
    }
}
