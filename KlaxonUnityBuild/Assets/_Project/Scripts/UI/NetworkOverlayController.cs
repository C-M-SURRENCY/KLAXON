using Klaxon.Networking;
using UnityEngine;
using UnityEngine.UIElements;

namespace Klaxon.UI
{
    /// <summary>
    /// Minimal pure UI Toolkit connection overlay for Phase 2 netcode testing.
    /// Host Local / Join Local / Host Steam Lobby / Invite / Disconnect + live ping/role/heat/handle-mask readout.
    /// </summary>
    public sealed class NetworkOverlayController : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private KlaxonNetworkBootstrap bootstrap;
        [SerializeField] private NetworkBombDolly netDolly;

        private VisualElement _root;
        private Label _roleLabel;
        private Label _pingLabel;
        private Label _heatLabel;
        private Label _statusLabel;
        private Label[] _handlePips = new Label[4];

        public void SetReferences(UIDocument doc, KlaxonNetworkBootstrap netBootstrap, NetworkBombDolly dolly)
        {
            uiDocument = doc;
            bootstrap = netBootstrap;
            netDolly = dolly;
            BindUi();
        }

        private void Awake()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (bootstrap == null) bootstrap = FindAnyObjectByType<KlaxonNetworkBootstrap>();
            if (netDolly == null) netDolly = FindAnyObjectByType<NetworkBombDolly>();
        }

        private void OnEnable()
        {
            BindUi();
        }

        private void Start()
        {
            BindUi();
        }

        private void BindUi()
        {
            if (uiDocument == null || uiDocument.rootVisualElement == null)
            {
                return;
            }

            _root = uiDocument.rootVisualElement;
            _roleLabel = _root.Q<Label>("net-role");
            _pingLabel = _root.Q<Label>("net-ping");
            _heatLabel = _root.Q<Label>("net-heat");
            _statusLabel = _root.Q<Label>("net-status");
            _handlePips = new[]
            {
                _root.Q<Label>("net-pip-fl"),
                _root.Q<Label>("net-pip-fr"),
                _root.Q<Label>("net-pip-rl"),
                _root.Q<Label>("net-pip-rr")
            };

            BindButton("btn-host-local", () => bootstrap?.HostLocal());
            BindButton("btn-join-local", () => bootstrap?.JoinLocal());
            BindButton("btn-host-steam", () => bootstrap?.HostSteamLobby());
            BindButton("btn-invite-steam", () => bootstrap?.SteamLobby?.OpenInviteOverlay());
            BindButton("btn-disconnect", () => bootstrap?.Disconnect());
        }

        private void BindButton(string name, System.Action onClick)
        {
            Button btn = _root?.Q<Button>(name);
            if (btn != null)
            {
                btn.clicked -= onClick;
                btn.clicked += onClick;
            }
        }

        private void Update()
        {
            if (_root == null)
            {
                BindUi();
                if (_root == null) return;
            }

            if (bootstrap == null) bootstrap = FindAnyObjectByType<KlaxonNetworkBootstrap>();
            if (netDolly == null) netDolly = FindAnyObjectByType<NetworkBombDolly>();

            if (bootstrap != null)
            {
                if (_roleLabel != null)
                {
                    _roleLabel.text = $"ROLE: {bootstrap.RoleLabel} | {bootstrap.ActiveTransportName}";
                }

                if (_pingLabel != null)
                {
                    _pingLabel.text = $"PING: {bootstrap.PingMs} ms | CLIENTS: {bootstrap.ConnectedClientCount}";
                }

                if (_statusLabel != null)
                {
                    _statusLabel.text = $"STATUS: {bootstrap.StatusMessage}";
                }
            }

            if (netDolly != null)
            {
                if (_heatLabel != null)
                {
                    _heatLabel.text = $"BOMB HEAT: {netDolly.BombHeat.Value:0.00}% | {netDolly.State.Value} | T{(int)netDolly.IntegrityTier.Value}";
                }

                int mask = netDolly.ActiveHandlesBitmask.Value;
                for (int i = 0; i < _handlePips.Length; i++)
                {
                    Label pip = _handlePips[i];
                    if (pip == null) continue;
                    bool occupied = (mask & (1 << i)) != 0;
                    if (occupied) pip.AddToClassList("net-pip-active");
                    else pip.RemoveFromClassList("net-pip-active");
                }
            }
        }
    }
}
