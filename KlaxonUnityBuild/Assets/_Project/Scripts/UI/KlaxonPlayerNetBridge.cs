using Klaxon.Core;
using Klaxon.Items;
using Klaxon.Networking;
using Klaxon.Player;
using UnityEngine;

namespace Klaxon.UI
{
    /// <summary>
    /// Bridges the local GreyboxPlayerController FPS rig in StagingLobby / Phase1_GreyboxTest
    /// to the owner's spawned FishNet NetworkPlayer puppet (~20 Hz unreliable updates).
    /// Also pushes CharacterAppearanceState whenever customization changes.
    /// </summary>
    public sealed class KlaxonPlayerNetBridge : MonoBehaviour
    {
        [SerializeField] private GreyboxPlayerController localPlayer;
        [SerializeField] private PlayerInventory inventory;
        [SerializeField] private CustomizationScreenController customizationScreen;

        private NetworkPlayer _ownedNetPlayer;
        private float _sendTimer;
        private Vector3 _lastPos;
        private float _lastSpeed01;

        public NetworkPlayer OwnedNetworkPlayer => _ownedNetPlayer;

        private void Awake()
        {
            if (localPlayer == null) localPlayer = GetComponent<GreyboxPlayerController>() ?? FindAnyObjectByType<GreyboxPlayerController>();
            if (inventory == null && localPlayer != null) inventory = localPlayer.GetComponent<PlayerInventory>();
            if (customizationScreen == null) customizationScreen = FindAnyObjectByType<CustomizationScreenController>();
            _lastPos = transform.position;
        }

        private void OnEnable()
        {
            if (customizationScreen != null) customizationScreen.OnAppearanceChanged += HandleAppearanceChanged;
        }

        private void OnDisable()
        {
            if (customizationScreen != null) customizationScreen.OnAppearanceChanged -= HandleAppearanceChanged;
        }

        private void HandleAppearanceChanged(CharacterAppearanceState state)
        {
            if (_ownedNetPlayer != null && _ownedNetPlayer.IsOwner && _ownedNetPlayer.IsClientInitialized)
            {
                _ownedNetPlayer.ServerSetAppearanceRpc(state);
            }
        }

        private void Update()
        {
            if (localPlayer == null) return;

            if (_ownedNetPlayer == null || !_ownedNetPlayer.IsOwner)
            {
                for (int i = 0; i < NetworkPlayer.ActivePlayers.Count; i++)
                {
                    NetworkPlayer np = NetworkPlayer.ActivePlayers[i];
                    if (np != null && np.IsOwner && np.IsClientInitialized)
                    {
                        _ownedNetPlayer = np;
                        _ownedNetPlayer.SetExternalDriver(true);
                        _ownedNetPlayer.ServerSetAppearanceRpc(AppearancePersistence.Load());
                        break;
                    }
                }
            }

            if (_ownedNetPlayer == null || !_ownedNetPlayer.IsClientInitialized) return;

            _sendTimer += Time.deltaTime;
            if (_sendTimer < 0.05f) return; // 20 Hz unreliable
            float dt = _sendTimer;
            _sendTimer = 0f;

            Vector3 pos = localPlayer.transform.position;
            float speed = new Vector3(pos.x - _lastPos.x, 0f, pos.z - _lastPos.z).magnitude / Mathf.Max(0.01f, dt);
            _lastPos = pos;
            _lastSpeed01 = Mathf.Clamp01(speed / 6.0f);

            float pitchDeg = localPlayer.PlayerCamera != null
                ? Mathf.DeltaAngle(0f, localPlayer.PlayerCamera.transform.localEulerAngles.x)
                : 0f;

            WorldItemKind heldKind = inventory != null ? inventory.ActiveKind : WorldItemKind.None;
            bool twoHand = inventory != null && inventory.HasTwoHandEquipped;
            string lootId = heldKind != WorldItemKind.None ? heldKind.ToString() : string.Empty;

            Klaxon.Voice.FishNetProximityVoiceSystem.IsLocalPlayerDead = localPlayer.IsDead;

            _ownedNetPlayer.PushExternalState(
                pos,
                localPlayer.transform.rotation,
                pitchDeg,
                0f,
                _lastSpeed01,
                localPlayer.IsCrouching,
                localPlayer.IsFlashlightOn,
                localPlayer.IsSeatedRide,
                (int)heldKind,
                twoHand,
                lootId,
                localPlayer.PlayerHp,
                localPlayer.IsDead);
        }
    }
}
