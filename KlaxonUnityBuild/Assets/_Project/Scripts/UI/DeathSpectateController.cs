using System.Collections.Generic;
using Klaxon.Networking;
using Klaxon.Player;
using Klaxon.Settings;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Klaxon.UI
{
    /// <summary>
    /// Graceful Death Spectate controller (strictly hidden while alive):
    /// - Shows subtle monochrome/scanline visor overlay, teammate stencil badge (01-04), and [LMB/RMB] Switch hint.
    /// - Cycles cleanly across living NetworkPlayer teammates (or falls back to elevated bunker overview in Solo).
    /// </summary>
    public sealed class DeathSpectateController : MonoBehaviour
    {
        [SerializeField] private GreyboxPlayerController localPlayer;
        [SerializeField] private UIDocument hudDocument;

        private VisualElement _spectateOverlay;
        private Label _spectateBadge;
        private Label _spectateHint;
        private int _targetIdx;
        private bool _active;
        private readonly List<NetworkPlayer> _livingTargets = new List<NetworkPlayer>(4);

        private void Awake()
        {
            if (localPlayer == null) localPlayer = FindAnyObjectByType<GreyboxPlayerController>();
            if (hudDocument == null)
            {
                KlaxonHudController hud = FindAnyObjectByType<KlaxonHudController>();
                if (hud != null) hudDocument = hud.GetComponent<UIDocument>();
            }
        }

        private void OnDisable()
        {
            SetOverlayVisible(false);
        }

        private void Update()
        {
            if (localPlayer == null) localPlayer = FindAnyObjectByType<GreyboxPlayerController>();
            if (localPlayer == null) return;

            bool shouldSpectate = localPlayer.IsDead;
            if (shouldSpectate != _active)
            {
                _active = shouldSpectate;
                QueryUi();
                SetOverlayVisible(_active);
            }

            if (!_active) return;

            GatherLivingTeammates();

            Mouse m = Mouse.current;
            if (m != null && _livingTargets.Count > 1)
            {
                if (m.leftButton.wasPressedThisFrame) _targetIdx = (_targetIdx + 1) % _livingTargets.Count;
                else if (m.rightButton.wasPressedThisFrame) _targetIdx = (_targetIdx - 1 + _livingTargets.Count) % _livingTargets.Count;
            }

            Camera cam = localPlayer.PlayerCamera;
            if (_livingTargets.Count > 0)
            {
                _targetIdx = Mathf.Clamp(_targetIdx, 0, _livingTargets.Count - 1);
                NetworkPlayer target = _livingTargets[_targetIdx];
                if (target != null && cam != null)
                {
                    Vector3 desiredPos = target.transform.position - target.transform.forward * 2.4f + Vector3.up * 1.95f;
                    cam.transform.position = Vector3.Lerp(cam.transform.position, desiredPos, Time.unscaledDeltaTime * 7f);
                    Vector3 lookPt = target.transform.position + Vector3.up * 1.15f;
                    cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation((lookPt - cam.transform.position).normalized, Vector3.up), Time.unscaledDeltaTime * 8f);

                    int slot = Mathf.Clamp(target.StencilSlot.Value, 1, 4);
                    string sym = SettingsManager.Instance != null && SettingsManager.Instance.Current.colorblindTapeSymbols
                        ? SettingsManager.GetTapeSymbolForSlot(slot) + " "
                        : string.Empty;
                    if (_spectateBadge != null) _spectateBadge.text = $"SPECTATING  //  {sym}OP-0{slot}";
                    if (_spectateHint != null) _spectateHint.text = _livingTargets.Count > 1 ? "[LMB / RMB] SWITCH CREW" : "AWAITING EXTRACTION";
                }
            }
            else
            {
                if (_spectateBadge != null) _spectateBadge.text = "SIGNAL LOST  //  CREW DOWN";
                if (_spectateHint != null) _spectateHint.text = "STANDBY FOR DEBRIEF";
            }
        }

        private void GatherLivingTeammates()
        {
            _livingTargets.Clear();
            for (int i = 0; i < NetworkPlayer.ActivePlayers.Count; i++)
            {
                NetworkPlayer np = NetworkPlayer.ActivePlayers[i];
                if (np != null && !np.IsOwner && !np.SyncIsDead.Value)
                {
                    _livingTargets.Add(np);
                }
            }
        }

        private void QueryUi()
        {
            if (hudDocument == null)
            {
                KlaxonHudController hud = FindAnyObjectByType<KlaxonHudController>();
                if (hud != null) hudDocument = hud.GetComponent<UIDocument>();
            }
            if (hudDocument == null || hudDocument.rootVisualElement == null) return;
            VisualElement root = hudDocument.rootVisualElement;
            _spectateOverlay = root.Q<VisualElement>("spectate-overlay");
            _spectateBadge = root.Q<Label>("spectate-badge");
            _spectateHint = root.Q<Label>("spectate-hint");
        }

        private void SetOverlayVisible(bool visible)
        {
            if (_spectateOverlay == null) return;
            if (visible) _spectateOverlay.RemoveFromClassList("hidden");
            else _spectateOverlay.AddToClassList("hidden");
        }
    }
}
