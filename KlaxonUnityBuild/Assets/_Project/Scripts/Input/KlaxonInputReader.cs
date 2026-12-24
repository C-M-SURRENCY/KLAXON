using UnityEngine;
using UnityEngine.InputSystem;

namespace Klaxon.Input
{
    /// <summary>
    /// Thin wrapper over Unity's New Input System (KlaxonInputActions.inputactions).
    /// Creates safe runtime fallback actions if an asset reference is not assigned in the scene.
    /// Zero references to the legacy input manager.
    /// </summary>
    public sealed class KlaxonInputReader : MonoBehaviour
    {
        [SerializeField] private InputActionAsset inputActionsAsset;

        private InputAction _moveAction;
        private InputAction _lookAction;
        private InputAction _sprintAction;
        private InputAction _interactAction;
        private InputAction _useItemAction;
        private InputAction _toggleCursorAction;
        private InputAction _jumpAction;
        private InputAction _pauseAction;
        private InputAction _pickupItemAction;
        private InputAction _throwItemAction;
        private InputAction _dropItemAction;
        private InputAction _crouchAction;
        private InputAction _pttAction;
        private InputAction _flashlightAction;

        private InputAction _debugToggleAction;
        private InputAction _debugSimHandlesAction;
        private InputAction _debugCycleHeatAction;
        private InputAction _debugScrapeAction;
        private InputAction _debugDropAction;
        private InputAction _debugPhysicsAction;

        private bool _createdFallbackAsset;

        public Vector2 Move => _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;
        public Vector2 Look => _lookAction != null ? _lookAction.ReadValue<Vector2>() : Vector2.zero;
        public bool SprintHeld => _sprintAction != null && _sprintAction.IsPressed();
        public bool SprintPressedThisFrame => _sprintAction != null && _sprintAction.WasPressedThisFrame();
        public bool InteractHeld => _interactAction != null && _interactAction.IsPressed();
        public bool InteractPressedThisFrame => _interactAction != null && _interactAction.WasPressedThisFrame();
        public bool InteractReleasedThisFrame => _interactAction != null && _interactAction.WasReleasedThisFrame();
        public bool UseItemPressedThisFrame => _useItemAction != null && _useItemAction.WasPressedThisFrame();
        public bool ToggleCursorPressedThisFrame => _toggleCursorAction != null && _toggleCursorAction.WasPressedThisFrame();
        public bool JumpPressedThisFrame => _jumpAction != null && _jumpAction.WasPressedThisFrame();
        public bool PausePressedThisFrame => _pauseAction != null && _pauseAction.WasPressedThisFrame();
        public bool PickupItemPressedThisFrame => _pickupItemAction != null && _pickupItemAction.WasPressedThisFrame();
        public InputActionAsset ActiveAsset => inputActionsAsset;
        public bool ThrowItemPressedThisFrame => _throwItemAction != null && _throwItemAction.WasPressedThisFrame();
        public bool ThrowItemHeld => _throwItemAction != null && _throwItemAction.IsPressed();
        public bool ThrowItemReleasedThisFrame => _throwItemAction != null && _throwItemAction.WasReleasedThisFrame();
        public bool DropItemPressedThisFrame => _dropItemAction != null && _dropItemAction.WasPressedThisFrame();
        public bool DropItemHeld => _dropItemAction != null && _dropItemAction.IsPressed();
        public bool DropItemReleasedThisFrame => _dropItemAction != null && _dropItemAction.WasReleasedThisFrame();
        public bool CrouchHeld => _crouchAction != null && _crouchAction.IsPressed();
        public bool CrouchPressedThisFrame => _crouchAction != null && _crouchAction.WasPressedThisFrame();
        public bool PushToTalkHeld => _pttAction != null && _pttAction.IsPressed();
        public bool FlashlightPressedThisFrame => (_flashlightAction != null && _flashlightAction.WasPressedThisFrame()) ||
                                                  (Keyboard.current != null && _flashlightAction == null && Keyboard.current.fKey.wasPressedThisFrame);

        /// <summary>Returns 0..3 when keys 1–4 are pressed this frame, else -1.</summary>
        public int HotbarSlotPressedThisFrame
        {
            get
            {
                Keyboard kb = Keyboard.current;
                if (kb == null) return -1;
                if (kb.digit1Key.wasPressedThisFrame) return 0;
                if (kb.digit2Key.wasPressedThisFrame) return 1;
                if (kb.digit3Key.wasPressedThisFrame) return 2;
                if (kb.digit4Key.wasPressedThisFrame) return 3;
                return -1;
            }
        }

        public float ScrollDeltaY
        {
            get
            {
                Mouse m = Mouse.current;
                return m != null ? m.scroll.ReadValue().y : 0f;
            }
        }

        public bool DebugTogglePressedThisFrame => _debugToggleAction != null && _debugToggleAction.WasPressedThisFrame();
        public bool DebugSimHandlesPressedThisFrame => _debugSimHandlesAction != null && _debugSimHandlesAction.WasPressedThisFrame();
        public bool DebugCycleHeatPressedThisFrame => _debugCycleHeatAction != null && _debugCycleHeatAction.WasPressedThisFrame();
        public bool DebugScrapePressedThisFrame => _debugScrapeAction != null && _debugScrapeAction.WasPressedThisFrame();
        public bool DebugDropPressedThisFrame => _debugDropAction != null && _debugDropAction.WasPressedThisFrame();
        public bool DebugPhysicsPressedThisFrame => _debugPhysicsAction != null && _debugPhysicsAction.WasPressedThisFrame();

        private void Awake()
        {
            InitializeActions();
        }

        private void OnEnable()
        {
            if (inputActionsAsset != null)
            {
                inputActionsAsset.Enable();
            }
        }

        private void OnDisable()
        {
            if (inputActionsAsset != null)
            {
                inputActionsAsset.Disable();
            }
        }

        private void OnDestroy()
        {
            if (_createdFallbackAsset && inputActionsAsset != null)
            {
                Destroy(inputActionsAsset);
                inputActionsAsset = null;
            }
        }

        public void SetInputActionAsset(InputActionAsset asset)
        {
            if (inputActionsAsset != null)
            {
                inputActionsAsset.Disable();
            }

            if (_createdFallbackAsset && inputActionsAsset != null)
            {
                Destroy(inputActionsAsset);
                _createdFallbackAsset = false;
            }

            inputActionsAsset = asset;
            InitializeActions();
            if (isActiveAndEnabled && inputActionsAsset != null)
            {
                inputActionsAsset.Enable();
            }
        }

        private void InitializeActions()
        {
            if (inputActionsAsset == null)
            {
                inputActionsAsset = BuildFallbackAsset();
                _createdFallbackAsset = true;
            }

            InputActionMap gameplayMap = inputActionsAsset.FindActionMap("Gameplay", false);
            if (gameplayMap != null)
            {
                _moveAction = gameplayMap.FindAction("Move", false);
                _lookAction = gameplayMap.FindAction("Look", false);
                _sprintAction = gameplayMap.FindAction("Sprint", false);
                _interactAction = gameplayMap.FindAction("Interact", false);
                _useItemAction = gameplayMap.FindAction("UseItem", false);
                _toggleCursorAction = gameplayMap.FindAction("ToggleCursor", false);
                _jumpAction = gameplayMap.FindAction("Jump", false);
                _pauseAction = gameplayMap.FindAction("Pause", false);
                _pickupItemAction = gameplayMap.FindAction("PickupItem", false);
                _throwItemAction = gameplayMap.FindAction("ThrowItem", false);
                _dropItemAction = gameplayMap.FindAction("DropItem", false);
                _crouchAction = gameplayMap.FindAction("Crouch", false);
                _pttAction = gameplayMap.FindAction("PushToTalk", false);
                _flashlightAction = gameplayMap.FindAction("Flashlight", false);
            }

            InputActionMap debugMap = inputActionsAsset.FindActionMap("Debug", false);
            if (debugMap != null)
            {
                _debugToggleAction = debugMap.FindAction("ToggleOverlay", false);
                _debugSimHandlesAction = debugMap.FindAction("CycleSimHandles", false);
                _debugCycleHeatAction = debugMap.FindAction("CycleHeat", false);
                _debugScrapeAction = debugMap.FindAction("TriggerScrape", false);
                _debugDropAction = debugMap.FindAction("TriggerDrop", false);
                _debugPhysicsAction = debugMap.FindAction("TogglePhysicsDebug", false);
            }
        }

        private static InputActionAsset BuildFallbackAsset()
        {
            InputActionAsset asset = ScriptableObject.CreateInstance<InputActionAsset>();
            asset.name = "KlaxonInputActions_RuntimeFallback";

            InputActionMap gameplay = new InputActionMap("Gameplay");
            InputAction move = gameplay.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");

            gameplay.AddAction("Look", InputActionType.Value, "<Mouse>/delta", expectedControlLayout: "Vector2");
            gameplay.AddAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
            gameplay.AddAction("Interact", InputActionType.Button, "<Keyboard>/e");
            gameplay.AddAction("UseItem", InputActionType.Button, "<Keyboard>/q");
            gameplay.AddAction("ToggleCursor", InputActionType.Button, "<Keyboard>/escape");
            gameplay.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            gameplay.AddAction("Pause", InputActionType.Button, "<Keyboard>/p");
            gameplay.AddAction("PickupItem", InputActionType.Button, "<Keyboard>/e");
            gameplay.AddAction("ThrowItem", InputActionType.Button, "<Keyboard>/x");
            gameplay.AddAction("DropItem", InputActionType.Button, "<Keyboard>/g");
            gameplay.AddAction("Crouch", InputActionType.Button, "<Keyboard>/leftCtrl");
            gameplay.AddAction("PushToTalk", InputActionType.Button, "<Keyboard>/t");
            gameplay.AddAction("Flashlight", InputActionType.Button, "<Keyboard>/f");
            InputAction use = gameplay.FindAction("UseItem", false);
            use?.AddBinding("<Mouse>/leftButton");
            asset.AddActionMap(gameplay);

            InputActionMap debug = new InputActionMap("Debug");
            debug.AddAction("ToggleOverlay", InputActionType.Button, "<Keyboard>/f1");
            debug.AddAction("CycleSimHandles", InputActionType.Button, "<Keyboard>/f2");
            debug.AddAction("CycleHeat", InputActionType.Button, "<Keyboard>/f3");
            debug.AddAction("TriggerScrape", InputActionType.Button, "<Keyboard>/f4");
            debug.AddAction("TriggerDrop", InputActionType.Button, "<Keyboard>/f5");
            debug.AddAction("TogglePhysicsDebug", InputActionType.Button, "<Keyboard>/f6");
            asset.AddActionMap(debug);

            return asset;
        }
    }
}
