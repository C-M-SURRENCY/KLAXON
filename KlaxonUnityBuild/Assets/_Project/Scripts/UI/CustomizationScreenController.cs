using System;
using Klaxon.Core;
using Klaxon.Data;
using Klaxon.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Klaxon.UI
{
    /// <summary>
    /// Brutalist side-panel UI Toolkit controller for real-time locker mirror character customization.
    /// Keeps the center/right view completely open so players see live helmet/color/visor/suit/patch/stencil updates.
    /// </summary>
    public sealed class CustomizationScreenController : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private CharacterCustomizationCatalogSO catalog;
        [SerializeField] private GreyboxPlayerController player;
        [SerializeField] private MirrorCameraController mirrorController;

        private VisualElement _root;
        private Label _valHelm;
        private Label _valHCol;
        private Label _valVisor;
        private Label _valSuit;
        private Label _valPatch;
        private Label _valStencil;

        private CharacterAppearanceState _state;
        private bool _isOpen;
        private System.Random _rng = new System.Random();

        public bool IsOpen => _isOpen;
        public CharacterAppearanceState CurrentState => _state;
        public event Action<CharacterAppearanceState> OnAppearanceChanged;

        private void Awake()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (player == null) player = FindAnyObjectByType<GreyboxPlayerController>();
            if (mirrorController == null) mirrorController = FindAnyObjectByType<MirrorCameraController>();
            _state = AppearancePersistence.Load();
            if (catalog != null) _state = catalog.Sanitize(_state);
        }

        private void OnEnable() => BindUi();
        private void Start()
        {
            BindUi();
            ApplyLiveAndRefreshLabels();
        }

        public void SetReferences(UIDocument doc, CharacterCustomizationCatalogSO cat, GreyboxPlayerController p, MirrorCameraController mirror)
        {
            uiDocument = doc;
            catalog = cat;
            player = p;
            mirrorController = mirror;
            BindUi();
            ApplyLiveAndRefreshLabels();
        }

        public void Open(Transform mirrorViewSpot = null)
        {
            BindUi();
            _isOpen = true;
            _state = AppearancePersistence.Load();
            if (catalog != null) _state = catalog.Sanitize(_state);

            if (player != null)
            {
                if (mirrorViewSpot != null)
                {
                    player.TeleportPlayer(mirrorViewSpot.position, mirrorViewSpot.eulerAngles.y);
                }

                player.SetExternalMovementLock(true);
                // Keep playerCamera active while looking at the world-space mirror quad so Display 1 always renders!
                player.SetExternalCameraOverride(false);
                player.SetCursorUnlockedByUi(true);
            }

            mirrorController?.SetForceActive(true);
            _root?.RemoveFromClassList("hidden");
            ApplyLiveAndRefreshLabels();
        }

        public void Close()
        {
            if (!_isOpen) return;
            _isOpen = false;
            PauseAndSummaryController.NotifySubModalClosed();
            AppearancePersistence.Save(_state);
            LobbySessionState.SelectedSeatIndex = _state.stencilNumber;
            _root?.AddToClassList("hidden");
            mirrorController?.SetForceActive(false);

            if (player != null)
            {
                player.SetCursorUnlockedByUi(false);
                player.SetExternalCameraOverride(false);
                player.SetExternalMovementLock(false);
            }
        }

        private void Update()
        {
            if (!_isOpen) return;
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Close();
            }

            if (player != null && player.MirrorBodyApplier != null)
            {
                player.MirrorBodyApplier.UpdateAlivePose(Time.deltaTime, Time.time, false, 0f, 0f, 0f, false, 0f, lookingAtMirror: true);
            }
        }

        private void BindUi()
        {
            if (uiDocument == null || uiDocument.rootVisualElement == null) return;
            VisualElement root = uiDocument.rootVisualElement;
            _root = root.Q<VisualElement>("custom-root");
            _valHelm = root.Q<Label>("val-helm");
            _valHCol = root.Q<Label>("val-hcol");
            _valVisor = root.Q<Label>("val-visor");
            _valSuit = root.Q<Label>("val-suit");
            _valPatch = root.Q<Label>("val-patch");
            _valStencil = root.Q<Label>("val-stencil");

            BindBtn(root, "btn-helm-prev", () => { Cycle(ref _state.helmetStyleIndex, -1, catalog != null ? catalog.HelmetStyleCount : 4); player?.MirrorBodyApplier?.TriggerSwapBounce(AvatarSwapPart.Helmet); });
            BindBtn(root, "btn-helm-next", () => { Cycle(ref _state.helmetStyleIndex, +1, catalog != null ? catalog.HelmetStyleCount : 4); player?.MirrorBodyApplier?.TriggerSwapBounce(AvatarSwapPart.Helmet); });
            BindBtn(root, "btn-hcol-prev", () => { Cycle(ref _state.helmetColorIndex, -1, catalog != null ? catalog.HelmetColorCount : 6); player?.MirrorBodyApplier?.TriggerSwapBounce(AvatarSwapPart.Helmet); });
            BindBtn(root, "btn-hcol-next", () => { Cycle(ref _state.helmetColorIndex, +1, catalog != null ? catalog.HelmetColorCount : 6); player?.MirrorBodyApplier?.TriggerSwapBounce(AvatarSwapPart.Helmet); });
            BindBtn(root, "btn-visor-prev", () => { Cycle(ref _state.visorTintIndex, -1, catalog != null ? catalog.VisorTintCount : 4); player?.MirrorBodyApplier?.TriggerSwapBounce(AvatarSwapPart.Visor); });
            BindBtn(root, "btn-visor-next", () => { Cycle(ref _state.visorTintIndex, +1, catalog != null ? catalog.VisorTintCount : 4); player?.MirrorBodyApplier?.TriggerSwapBounce(AvatarSwapPart.Visor); });
            BindBtn(root, "btn-suit-prev", () => { Cycle(ref _state.suitColorIndex, -1, catalog != null ? catalog.SuitColorCount : 5); player?.MirrorBodyApplier?.TriggerSwapBounce(AvatarSwapPart.Suit); });
            BindBtn(root, "btn-suit-next", () => { Cycle(ref _state.suitColorIndex, +1, catalog != null ? catalog.SuitColorCount : 5); player?.MirrorBodyApplier?.TriggerSwapBounce(AvatarSwapPart.Suit); });
            BindBtn(root, "btn-patch-prev", () => { Cycle(ref _state.patchStyleIndex, -1, catalog != null ? catalog.PatchStyleCount : 4); player?.MirrorBodyApplier?.TriggerSwapBounce(AvatarSwapPart.Patch); });
            BindBtn(root, "btn-patch-next", () => { Cycle(ref _state.patchStyleIndex, +1, catalog != null ? catalog.PatchStyleCount : 4); player?.MirrorBodyApplier?.TriggerSwapBounce(AvatarSwapPart.Patch); });
            BindBtn(root, "btn-stencil-prev", () => Cycle(ref _state.stencilNumber, -1, 4));
            BindBtn(root, "btn-stencil-next", () => Cycle(ref _state.stencilNumber, +1, 4));

            BindBtn(root, "btn-custom-random", () =>
            {
                _state.helmetStyleIndex = (byte)_rng.Next(catalog != null ? catalog.HelmetStyleCount : 4);
                _state.helmetColorIndex = (byte)_rng.Next(catalog != null ? catalog.HelmetColorCount : 6);
                _state.visorTintIndex = (byte)_rng.Next(catalog != null ? catalog.VisorTintCount : 4);
                _state.suitColorIndex = (byte)_rng.Next(catalog != null ? catalog.SuitColorCount : 5);
                _state.patchStyleIndex = (byte)_rng.Next(catalog != null ? catalog.PatchStyleCount : 4);
                ApplyLiveAndRefreshLabels();
                player?.MirrorBodyApplier?.TriggerSwapBounce(AvatarSwapPart.Helmet);
            });

            BindBtn(root, "btn-custom-reset", () =>
            {
                _state = CharacterAppearanceState.Default;
                ApplyLiveAndRefreshLabels();
                player?.MirrorBodyApplier?.TriggerSwapBounce(AvatarSwapPart.Helmet);
            });

            BindBtn(root, "btn-custom-done", Close);
        }

        private void Cycle(ref byte field, int delta, int count)
        {
            if (count <= 0) return;
            field = (byte)(((int)field + delta + count) % count);
            ApplyLiveAndRefreshLabels();
        }

        public void ApplyLiveAndRefreshLabels()
        {
            if (catalog != null) _state = catalog.Sanitize(_state);
            player?.ApplyAppearanceLive(_state, catalog);
            AppearancePersistence.Save(_state);
            OnAppearanceChanged?.Invoke(_state);

            if (_valHelm != null) _valHelm.text = catalog != null ? catalog.GetHelmetStyleName(_state.helmetStyleIndex) : $"Style {_state.helmetStyleIndex}";
            if (_valHCol != null) _valHCol.text = catalog != null ? catalog.GetHelmetColorName(_state.helmetColorIndex) : $"Color {_state.helmetColorIndex}";
            if (_valVisor != null) _valVisor.text = catalog != null ? catalog.GetVisorColorName(_state.visorTintIndex) : $"Visor {_state.visorTintIndex}";
            if (_valSuit != null) _valSuit.text = catalog != null ? catalog.GetSuitColorName(_state.suitColorIndex) : $"Suit {_state.suitColorIndex}";
            if (_valPatch != null) _valPatch.text = catalog != null ? catalog.GetPatchStyleName(_state.patchStyleIndex) : $"Patch {_state.patchStyleIndex}";
            if (_valStencil != null) _valStencil.text = _state.StencilDisplay;
        }

        private static void BindBtn(VisualElement root, string name, Action cb)
        {
            Button btn = root.Q<Button>(name);
            if (btn != null)
            {
                btn.clicked -= cb;
                btn.clicked += cb;
            }
        }
    }
}
