using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using Klaxon.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Klaxon.Networking
{
    /// <summary>
    /// FishNet NetworkPlayer with owner-only camera/input, remote greybox EOD suit placeholder
    /// + helmet tape/stencil slot 01–04, throttled 25 Hz unreliable quantized grip input to
    /// NetworkBombDolly, canteen steam RPC trigger, and safe loot/handle cleanup on disconnect.
    /// Uses Unity New Input System and FishNet SyncVar&lt;T&gt; class fields exclusively.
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

        [Header("References")]
        [SerializeField] private Camera ownerCamera;
        [SerializeField] private AudioListener ownerListener;
        [SerializeField] private GameObject remoteSuitVisualRoot;
        [SerializeField] private Renderer helmetTapeRenderer;
        [SerializeField] private Transform remoteHeldItemSocket;
        [SerializeField] private Renderer remoteHeldItemRenderer;
        [SerializeField] private float walkSpeedMps = 4.2f;
        [SerializeField] private float mouseSensitivity = 0.14f;

        // FishNet SyncVar<T> class fields (INV-06 compliant)
        public readonly SyncVar<int> StencilSlot = new SyncVar<int>(1); // 01..04
        public readonly SyncVar<int> HeldHandleIndex = new SyncVar<int>(-1);
        public readonly SyncVar<Vector3> GripWorldTarget = new SyncVar<Vector3>();
        public readonly SyncVar<bool> HasTwoHandItem = new SyncVar<bool>(false);
        public readonly SyncVar<string> CarriedLootId = new SyncVar<string>(string.Empty);
        public readonly SyncVar<int> HeldItemKind = new SyncVar<int>(0);

        public static event Action<int, string, Vector3> OnServerLootDropped; // (clientId, lootId, dropPos)

        private CharacterController _controller;
        private NetworkBombDolly _netDolly;
        private float _pitchDeg;
        private float _inputSendTimer;
        private bool _pendingClaim;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            StencilSlot.OnChange += (_, next, __) => ApplyHelmetTapeColor(next);
            HeldItemKind.OnChange += (_, next, __) => ApplyRemoteHeldItemVisual((WorldItemKind)next);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            int slot = ((OwnerId) % GameConstants.MAX_PLAYERS) + 1;
            StencilSlot.Value = Mathf.Clamp(slot, 1, 4);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            // Safe drop of carried loot on disconnect.
            if (!string.IsNullOrEmpty(CarriedLootId.Value))
            {
                OnServerLootDropped?.Invoke(OwnerId, CarriedLootId.Value, transform.position + Vector3.up * 0.5f);
                CarriedLootId.Value = string.Empty;
            }

            // Guarantee held handle is released cleanly on server without invoking a ServerRpc.
            NetworkBombDolly dolly = FindDolly();
            if (dolly != null)
            {
                dolly.ServerForceReleaseForClient(OwnerId);
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            bool isLocal = IsOwner;

            if (ownerCamera != null) ownerCamera.gameObject.SetActive(isLocal);
            if (ownerListener != null) ownerListener.enabled = isLocal;
            if (remoteSuitVisualRoot != null) remoteSuitVisualRoot.SetActive(!isLocal);

            ApplyHelmetTapeColor(StencilSlot.Value);
            ApplyRemoteHeldItemVisual((WorldItemKind)HeldItemKind.Value);

            if (isLocal)
            {
                _netDolly = FindDolly();
                if (_netDolly != null)
                {
                    _netDolly.OnLocalHandleClaimResult += HandleClaimResult;
                }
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

        private void Update()
        {
            if (!IsOwner)
            {
                return;
            }

            if (_netDolly == null)
            {
                _netDolly = FindDolly();
                if (_netDolly != null)
                {
                    _netDolly.OnLocalHandleClaimResult += HandleClaimResult;
                }
            }

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null)
            {
                return;
            }

            // Owner look (hold Right Mouse or use unlocked mouse cleanly with overlay buttons).
            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                transform.Rotate(Vector3.up, delta.x * mouseSensitivity, Space.Self);
                _pitchDeg = Mathf.Clamp(_pitchDeg - delta.y * mouseSensitivity, -75f, 75f);
                if (ownerCamera != null)
                {
                    ownerCamera.transform.localRotation = Quaternion.Euler(_pitchDeg, 0f, 0f);
                }
            }

            Vector2 moveInput = new Vector2(
                (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f),
                (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f));
            if (moveInput.sqrMagnitude > 1f)
            {
                moveInput.Normalize();
            }

            // Toggle grab / release nearest dolly handle with E.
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

            // Trigger canteen steam cloud replicated to all screens with Q.
            if (kb.qKey.wasPressedThisFrame && _netDolly != null &&
                Vector3.Distance(transform.position, _netDolly.transform.position) <= 4.2f)
            {
                _netDolly.ServerTriggerCanteenSteam(_netDolly.transform.position);
            }

            // Owner local walking when free; follow-standoff feel + 25 Hz quantized input when gripping.
            if (HeldHandleIndex.Value >= 0 && _netDolly != null)
            {
                _inputSendTimer += Time.deltaTime;
                if (_inputSendTimer >= 0.04f) // 25 Hz unreliable quantized input
                {
                    _inputSendTimer = 0f;
                    sbyte qx = (sbyte)Mathf.RoundToInt(moveInput.x * 127f);
                    sbyte qy = (sbyte)Mathf.RoundToInt(moveInput.y * 127f);
                    short qYaw = (short)Mathf.RoundToInt(Mathf.DeltaAngle(0f, transform.eulerAngles.y) * 10f);
                    _netDolly.ServerSendGripInput(qx, qy, qYaw, Channel.Unreliable);
                }

                // Follow behind dolly smoothly on client so there is zero fighting or rubber-banding.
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
        }

        private void HandleClaimResult(int handleIdx, bool granted)
        {
            _pendingClaim = false;
            if (granted)
            {
                ServerSetHeldHandle(handleIdx);
            }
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

        private void ApplyRemoteHeldItemVisual(WorldItemKind kind)
        {
            if (remoteHeldItemSocket == null && remoteSuitVisualRoot != null)
            {
                GameObject sock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                sock.name = "RemoteHeldItemSocket";
                Collider c = sock.GetComponent<Collider>();
                if (c != null) Destroy(c);
                sock.transform.SetParent(remoteSuitVisualRoot.transform, false);
                sock.transform.localPosition = new Vector3(0.42f, 0.08f, 0.48f);
                sock.transform.localScale = new Vector3(0.24f, 0.24f, 0.24f);
                remoteHeldItemSocket = sock.transform;
                remoteHeldItemRenderer = sock.GetComponent<Renderer>();
            }

            if (remoteHeldItemSocket == null)
            {
                return;
            }

            bool show = kind != WorldItemKind.None && !IsOwner;
            remoteHeldItemSocket.gameObject.SetActive(show);
            if (!show || remoteHeldItemRenderer == null)
            {
                return;
            }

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
                : new Vector3(0.24f, 0.24f, 0.24f);
            remoteHeldItemSocket.localScale = s;
            remoteHeldItemSocket.localPosition = (kind == WorldItemKind.TelemetryCore || kind == WorldItemKind.Co2Extinguisher)
                ? new Vector3(0f, 0.08f, 0.52f)
                : new Vector3(0.42f, 0.08f, 0.48f);
            remoteHeldItemRenderer.material.color = cItem;
        }

        private void ApplyHelmetTapeColor(int slot)
        {
            if (helmetTapeRenderer == null)
            {
                return;
            }

            int idx = Mathf.Clamp(slot - 1, 0, TapePalette.Length - 1);
            helmetTapeRenderer.material.color = TapePalette[idx];
        }

        private static NetworkBombDolly FindDolly()
        {
            return FindAnyObjectByType<NetworkBombDolly>();
        }
    }
}
