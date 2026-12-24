using Klaxon.Networking;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Klaxon.UI
{
    /// <summary>
    /// Minimal pure UI Toolkit network overlay / corner readout.
    /// Shows Role (HOST/CLIENT), Ping (ms), Players (X/4), Copy Lobby ID, Invite Steam, Disconnect.
    /// Toggled with F9 in StagingLobby / Phase1_GreyboxTest (stays always visible in Phase2_NetworkTest).
    /// </summary>
    public sealed class NetworkOverlayController : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private KlaxonNetworkBootstrap bootstrap;
        [SerializeField] private NetworkBombDolly netDolly;
        [SerializeField] private bool startHidden;

        private VisualElement _root;
        private VisualElement _panel;
        private Label _roleLabel;
        private Label _pingLabel;
        private Label _heatLabel;
        private Label _statusLabel;
        private Button _copyIdButton;
        private float _copyToastTimer;
        private Label[] _handlePips = new Label[4];
        private bool _visible = true;

        public void SetReferences(UIDocument doc, KlaxonNetworkBootstrap netBootstrap, NetworkBombDolly dolly, bool hiddenInitially = false)
        {
            uiDocument = doc;
            bootstrap = netBootstrap;
            netDolly = dolly;
            startHidden = hiddenInitially;
            _visible = !hiddenInitially;
            BindUi();
        }

        private void Awake()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (bootstrap == null) bootstrap = KlaxonNetworkBootstrap.Instance ?? FindAnyObjectByType<KlaxonNetworkBootstrap>();
            if (netDolly == null) netDolly = FindAnyObjectByType<NetworkBombDolly>();
            _visible = !startHidden;
        }

        private void OnEnable() => BindUi();
        private void Start() => BindUi();

        private void BindUi()
        {
            if (uiDocument == null || uiDocument.rootVisualElement == null) return;
            _root = uiDocument.rootVisualElement;
            _panel = _root.Q<VisualElement>("net-overlay-root");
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

            _copyIdButton = _root.Q<Button>("btn-copy-id");
            BindButton("btn-host-local", () => bootstrap?.HostLocal());
            BindButton("btn-join-local", () => bootstrap?.JoinLocal());
            BindButton("btn-host-steam", () => bootstrap?.HostSteamLobby());
            BindButton("btn-invite-steam", () => bootstrap?.OpenInviteOverlay());
            BindButton("btn-copy-id", HandleCopyLobbyId);
            BindButton("btn-disconnect", () => bootstrap?.Disconnect(returnToTitle: true));

            if (_panel != null)
            {
                _panel.style.display = _visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void HandleCopyLobbyId()
        {
            if (bootstrap == null) bootstrap = KlaxonNetworkBootstrap.Instance ?? FindAnyObjectByType<KlaxonNetworkBootstrap>();
            bool hasId = bootstrap != null && !string.IsNullOrEmpty(bootstrap.ActiveLobbyIdString);
            if (hasId)
            {
                bootstrap.CopyLobbyIdToClipboard();
            }

            if (_copyIdButton != null)
            {
                _copyIdButton.text = hasId ? "COPIED!" : "NO LOBBY ID";
                _copyToastTimer = 1.8f;
            }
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

            if (Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame)
            {
                _visible = !_visible;
                if (_panel != null) _panel.style.display = _visible ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (!_visible) return;
            if (_copyToastTimer > 0f)
            {
                _copyToastTimer -= Time.unscaledDeltaTime;
                if (_copyToastTimer <= 0f && _copyIdButton != null)
                {
                    _copyIdButton.text = "COPY LOBBY ID";
                }
            }
            if (bootstrap == null) bootstrap = KlaxonNetworkBootstrap.Instance ?? FindAnyObjectByType<KlaxonNetworkBootstrap>();
            if (netDolly == null) netDolly = FindAnyObjectByType<NetworkBombDolly>();

            if (bootstrap != null)
            {
                if (_roleLabel != null)
                {
                    _roleLabel.text = $"ROLE: {bootstrap.RoleLabel} | {bootstrap.ActiveTransportName}";
                }

                if (_pingLabel != null)
                {
                    _pingLabel.text = $"PING: {bootstrap.PingMs} ms | PLAYERS: {bootstrap.ConnectedClientCount}/4";
                }

                if (_statusLabel != null)
                {
                    string idSuffix = !string.IsNullOrEmpty(bootstrap.ActiveLobbyIdString) ? $" | ID: {bootstrap.ActiveLobbyIdString}" : string.Empty;
                    _statusLabel.text = $"STATUS: {bootstrap.StatusMessage}{idSuffix}";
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
            else if (_heatLabel != null)
            {
                _heatLabel.text = "BOMB: IN-SCENE / DIEGETIC PANEL";
            }
        }
    }
}
