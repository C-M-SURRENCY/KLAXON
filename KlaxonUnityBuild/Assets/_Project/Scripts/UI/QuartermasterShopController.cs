using Klaxon.Core;
using Klaxon.Data;
using Klaxon.Items;
using Klaxon.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Klaxon.UI
{
    /// <summary>
    /// Brutalist UI Toolkit requisition slip controller for the grumpy Soviet Quartermaster Store.
    /// Keeps the clerk completely visible behind the wire-mesh window reacting to every click.
    /// Spawns real physical WorldItemPickup objects onto the steel Delivery Tray with a gentle toss!
    /// Purchase validation lives inside TryRequestPurchase() so FishNet server authority wraps it cleanly later.
    /// </summary>
    public sealed class QuartermasterShopController : MonoBehaviour
    {
        public readonly struct CatalogItem
        {
            public readonly string ButtonName;
            public readonly WorldItemKind Kind;
            public readonly int PriceRub;
            public CatalogItem(string btn, WorldItemKind kind, int price) { ButtonName = btn; Kind = kind; PriceRub = price; }
        }

        public static readonly CatalogItem[] LobbyCatalog =
        {
            new CatalogItem("btn-buy-wedge",      WorldItemKind.RubberDoorWedge, 30),
            new CatalogItem("btn-buy-bell",       WorldItemKind.CartBell,        35),
            new CatalogItem("btn-buy-vodka",      WorldItemKind.VodkaFlask,      40),
            new CatalogItem("btn-buy-flashlight", WorldItemKind.SovietFlashlight,45),
            new CatalogItem("btn-buy-flare",      WorldItemKind.SignalFlare,     50),
            new CatalogItem("btn-buy-tape",       WorldItemKind.DuctTape,        55),
            new CatalogItem("btn-buy-canteen",    WorldItemKind.Canteen,         60),
            new CatalogItem("btn-buy-grease",     WorldItemKind.WheelGrease,     65),
            new CatalogItem("btn-buy-thermite",   WorldItemKind.ThermiteFlare,   70),
            new CatalogItem("btn-buy-patch",      WorldItemKind.CoolantPatch,    75),
            new CatalogItem("btn-buy-timer",      WorldItemKind.WindUpTimer,     85),
            new CatalogItem("btn-buy-radio",      WorldItemKind.GramophoneRadio, 95),
            new CatalogItem("btn-buy-co2",        WorldItemKind.Co2Extinguisher, 120),
            new CatalogItem("btn-buy-nagant",     WorldItemKind.NagantRevolver,  180)
        };

        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private QuartermasterNPC clerkNpc;
        [SerializeField] private Transform deliveryTraySpawn;
        [SerializeField] private GreyboxPlayerController player;

        private VisualElement _root;
        private Label _balanceLabel;
        private Button[] _buyButtons = new Button[LobbyCatalog.Length];
        private bool _isOpen;
        private bool _uiBound;
        private int _spawnSeq;

        public bool IsOpen => _isOpen;

        public void SetReferences(UIDocument doc, QuartermasterNPC npc, Transform traySpawn, GreyboxPlayerController p)
        {
            uiDocument = doc;
            clerkNpc = npc;
            deliveryTraySpawn = traySpawn;
            player = p;
            BindUi();
        }

        private void Awake()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (clerkNpc == null) clerkNpc = FindAnyObjectByType<QuartermasterNPC>();
            if (player == null) player = FindAnyObjectByType<GreyboxPlayerController>();
        }

        private void OnEnable()
        {
            CrewWalletPersistence.OnBalanceChanged += HandleBalanceChanged;
            BindUi();
        }

        private void OnDisable()
        {
            CrewWalletPersistence.OnBalanceChanged -= HandleBalanceChanged;
            if (_isOpen) Close();
        }

        public void Open()
        {
            BindUi();
            _isOpen = true;
            _root?.RemoveFromClassList("hidden");
            RefreshBalanceAndButtons();
            clerkNpc?.OnGreet();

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

        public System.Func<WorldItemKind, bool> ExternalPurchaseHandler { get; set; }
        public System.Action ExternalDevGrantHandler { get; set; }

        /// <summary>
        /// Server-authority-ready purchase handler. Returns true if purchased and physically delivered.
        /// Routes through FishNet server RPC when KlaxonLobbyNetSync is active.
        /// </summary>
        public bool TryRequestPurchase(WorldItemKind kind)
        {
            if (ExternalPurchaseHandler != null)
            {
                return ExternalPurchaseHandler(kind);
            }

            int price = GetPrice(kind);
            if (price < 0) return false;

            if (!CrewWalletPersistence.TrySpend(price))
            {
                clerkNpc?.OnPurchaseBroke();
                RefreshBalanceAndButtons();
                return false;
            }

            SpawnOnDeliveryTray(kind);
            clerkNpc?.OnPurchaseOk();
            RefreshBalanceAndButtons();
            return true;
        }

        public static int GetPrice(WorldItemKind kind)
        {
            for (int i = 0; i < LobbyCatalog.Length; i++)
            {
                if (LobbyCatalog[i].Kind == kind) return LobbyCatalog[i].PriceRub;
            }

            return -1;
        }

        public void SpawnOnDeliveryTrayPublic(WorldItemKind kind) => SpawnOnDeliveryTray(kind);

        private void SpawnOnDeliveryTray(WorldItemKind kind)
        {
            Vector3 basePos = deliveryTraySpawn != null ? deliveryTraySpawn.position : transform.position + Vector3.up;
            float ox = ((_spawnSeq % 3) - 1) * 0.16f;
            float oz = (((_spawnSeq / 3) % 2) - 0.5f) * 0.14f;
            _spawnSeq++;

            WorldItemPickup item = WorldItemFactory.Spawn(kind, basePos + new Vector3(ox, 0.18f, oz), null, startDynamic: true);
            Rigidbody rb = item.GetComponent<Rigidbody>();
            if (rb != null)
            {
                // Mass-independent gentle toss so both 0.3kg tape and 6kg CO2 land cleanly on the steel tray!
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                Vector3 tossDir = deliveryTraySpawn != null ? deliveryTraySpawn.forward : Vector3.left;
                rb.AddForce(tossDir * 0.72f + Vector3.up * 0.82f, ForceMode.VelocityChange);
            }
        }

        private void Update()
        {
            if (_isOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Close();
            }

#if UNITY_EDITOR || DEBUG_CHEATS
            if (Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame)
            {
                if (ExternalDevGrantHandler != null) ExternalDevGrantHandler();
                else CrewWalletPersistence.Credit(250);
            }
#endif
        }

        private void HandleBalanceChanged(int _) => RefreshBalanceAndButtons();

        private void RefreshBalanceAndButtons()
        {
            int bal = CrewWalletPersistence.Balance;
            if (_balanceLabel != null) _balanceLabel.text = $"CASH: {bal}₽";
            for (int i = 0; i < LobbyCatalog.Length; i++)
            {
                Button b = _buyButtons[i];
                if (b == null) continue;
                if (bal < LobbyCatalog[i].PriceRub) b.AddToClassList("qm-buy-muted");
                else b.RemoveFromClassList("qm-buy-muted");
            }
        }

        private void BindUi()
        {
            if (_uiBound) return;
            if (uiDocument == null || uiDocument.rootVisualElement == null) return;
            _uiBound = true;
            VisualElement root = uiDocument.rootVisualElement;
            _root = root.Q<VisualElement>("qm-root");
            _balanceLabel = root.Q<Label>("qm-balance");

            ItemIconCatalogSO icons = ItemIconCatalogSO.Instance;
            for (int i = 0; i < LobbyCatalog.Length; i++)
            {
                CatalogItem entry = LobbyCatalog[i];
                Button btn = root.Q<Button>(entry.ButtonName);
                _buyButtons[i] = btn;
                if (btn != null)
                {
                    btn.clicked += () => TryRequestPurchase(entry.Kind);
                }

                // Populate bespoke 32x32 stencil icon beside each buyable row!
                string iconName = entry.ButtonName.Replace("btn-", "icon-");
                VisualElement iconEl = root.Q<VisualElement>(iconName);
                if (iconEl != null && icons != null)
                {
                    Sprite sp = icons.GetIcon(entry.Kind);
                    if (sp != null) iconEl.style.backgroundImage = new StyleBackground(sp);
                }
            }

            Button closeBtn = root.Q<Button>("btn-qm-close");
            if (closeBtn != null)
            {
                closeBtn.clicked -= Close;
                closeBtn.clicked += Close;
            }

            Button devBtn = root.Q<Button>("btn-qm-dev-grant");
            if (devBtn != null)
            {
#if UNITY_EDITOR || DEBUG_CHEATS
                devBtn.RemoveFromClassList("hidden");
                devBtn.clicked += () =>
                {
                    if (ExternalDevGrantHandler != null) ExternalDevGrantHandler();
                    else CrewWalletPersistence.Credit(250);
                };
#else
                devBtn.AddToClassList("hidden");
#endif
            }

            RefreshBalanceAndButtons();
        }
    }
}
