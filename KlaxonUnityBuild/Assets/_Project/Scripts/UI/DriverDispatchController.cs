using System;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Klaxon.UI
{
    /// <summary>
    /// UI Toolkit destination picker shown while talking to the Ural/ZiL cab driver through the rear pass-through window.
    /// Keeps driver &amp; backup mirror clearly visible. Confirming slams CabDividerGate shut, plays driver bark + grunt,
    /// syncs chosen BunkerDestination via KlaxonLobbyNetSync (when networked), and triggers bay fade -> Phase1_GreyboxTest.
    /// </summary>
    public sealed class DriverDispatchController : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private TruckDriverNPC driverNpc;
        [SerializeField] private CabDividerGate cabDivider;
        [SerializeField] private LobbyDeployStation deployStation;
        [SerializeField] private GreyboxPlayerController player;

        private VisualElement _root;
        private Label _barkLabel;
        private Label _selectedLabel;
        private Button _btnSalt;
        private Button _btnPump;
        private Button _btnReactor;

        private BunkerDestination _selected;
        private bool _isOpen;
        private bool _dispatching;
        private VisualElement _boundRoot;

        public bool IsOpen => _isOpen;
        public bool IsDispatching => _dispatching;
        public BunkerDestination SelectedDestination => _selected;

        public Action<BunkerDestination> ExternalDestinationChangedHandler { get; set; }
        public Action<BunkerDestination> ExternalConfirmDispatchHandler { get; set; }

        public void SetReferences(
            UIDocument doc,
            TruckDriverNPC driver,
            CabDividerGate divider,
            LobbyDeployStation deploy,
            GreyboxPlayerController p)
        {
            uiDocument = doc;
            driverNpc = driver;
            cabDivider = divider;
            deployStation = deploy;
            player = p;
            BindUi();
        }

        private void Awake()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (driverNpc == null) driverNpc = FindAnyObjectByType<TruckDriverNPC>();
            if (cabDivider == null) cabDivider = FindAnyObjectByType<CabDividerGate>();
            if (deployStation == null) deployStation = FindAnyObjectByType<LobbyDeployStation>();
            if (player == null) player = FindAnyObjectByType<GreyboxPlayerController>();
            _selected = ContractCycleState.SelectedDestination;
        }

        private void OnEnable()
        {
            _dispatching = false;
            ContractCycleState.OnContractChanged += HandleContractChanged;
            BindUi();
        }

        private void OnDisable()
        {
            _dispatching = false;
            ContractCycleState.OnContractChanged -= HandleContractChanged;
            if (_isOpen) Close();
        }

        private void HandleContractChanged()
        {
            _selected = ContractCycleState.SelectedDestination;
            RefreshSelectionVisuals();
        }

        public void Open()
        {
            if (_dispatching) return;
            BindUi();
            _selected = ContractCycleState.SelectedDestination;
            _isOpen = true;
            _root?.RemoveFromClassList("hidden");

            string bark = driverNpc != null ? driverNpc.OnInteractOpen() : "Pick a hole.";
            if (_barkLabel != null) _barkLabel.text = $"“{bark}”";
            RefreshSelectionVisuals();

            if (player != null)
            {
                player.SetExternalMovementLock(true);
                player.SetCursorUnlockedByUi(true);
            }
        }

        public void Close()
        {
            if (!_isOpen) return;
            _isOpen = false;
            PauseAndSummaryController.NotifySubModalClosed();
            _root?.AddToClassList("hidden");
            if (player != null)
            {
                player.SetCursorUnlockedByUi(false);
                player.SetExternalMovementLock(false);
            }
        }

        public void SelectDestination(BunkerDestination dest, bool notifyNetwork = true)
        {
            _selected = dest;
            ContractCycleState.SetSelectedDestination(dest);
            RefreshSelectionVisuals();
            if (notifyNetwork) ExternalDestinationChangedHandler?.Invoke(dest);
        }

        public void ConfirmDispatch()
        {
            if (_dispatching) return;
            _dispatching = true;

            ContractCycleState.SetSelectedDestination(_selected);
            string bark = driverNpc != null ? driverNpc.OnConfirmDispatch(_selected) : "Don't drop the cargo.";
            if (_barkLabel != null) _barkLabel.text = $"“{bark}”";

            Close();

            // Trigger steel cab divider slam immediately locally (also mirrored over RPC when networked!).
            cabDivider?.SlamClosed(playAudio: true);

            if (ExternalConfirmDispatchHandler != null)
            {
                ExternalConfirmDispatchHandler(_selected);
            }
            else if (deployStation != null)
            {
                deployStation.ExecuteLocalDeploySequence();
            }
        }

        private void Update()
        {
            if (!_isOpen) return;
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Close();
            }
        }

        private void BindUi()
        {
            if (uiDocument == null || uiDocument.rootVisualElement == null) return;
            VisualElement root = uiDocument.rootVisualElement;
            _root = root.Q<VisualElement>("dispatch-root");
            _barkLabel = root.Q<Label>("driver-bark-label");
            _selectedLabel = root.Q<Label>("dispatch-selected-label");
            _btnSalt = root.Q<Button>("btn-dest-salt");
            _btnPump = root.Q<Button>("btn-dest-pump");
            _btnReactor = root.Q<Button>("btn-dest-reactor");

            if (_boundRoot != root)
            {
                _boundRoot = root;
                if (_btnSalt != null) _btnSalt.clicked += () => SelectDestination(BunkerDestination.SaltDepot);
                if (_btnPump != null) _btnPump.clicked += () => SelectDestination(BunkerDestination.PumpHouse);
                if (_btnReactor != null) _btnReactor.clicked += () => SelectDestination(BunkerDestination.ReactorAnnex);

                Button confirmBtn = root.Q<Button>("btn-dispatch-confirm");
                if (confirmBtn != null) confirmBtn.clicked += ConfirmDispatch;

                Button closeBtn = root.Q<Button>("btn-dispatch-close");
                if (closeBtn != null) closeBtn.clicked += Close;
            }

            RefreshSelectionVisuals();
        }

        private void RefreshSelectionVisuals()
        {
            SetBtnSelected(_btnSalt, _selected == BunkerDestination.SaltDepot);
            SetBtnSelected(_btnPump, _selected == BunkerDestination.PumpHouse);
            SetBtnSelected(_btnReactor, _selected == BunkerDestination.ReactorAnnex);

            if (_selectedLabel != null)
            {
                float mult = ContractCycleState.ComputeDestinationMultiplier(_selected);
                _selectedLabel.text = $"SELECTED: {ContractCycleState.FormatDestinationLabel(_selected)} ({mult:0.00}x)";
            }
        }

        private static void SetBtnSelected(Button btn, bool selected)
        {
            if (btn == null) return;
            if (selected) btn.AddToClassList("dest-btn-selected");
            else btn.RemoveFromClassList("dest-btn-selected");
        }
    }
}
