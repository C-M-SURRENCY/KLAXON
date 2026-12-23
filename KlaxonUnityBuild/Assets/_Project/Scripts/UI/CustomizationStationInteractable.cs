using Klaxon.Core;
using UnityEngine;

namespace Klaxon.UI
{
    /// <summary>
    /// Physical mirror/locker station interactable in StagingLobby.
    /// Pressing [E] opens the side-mounted CustomizationScreen drawer framing the player live in the simulated mirror.
    /// </summary>
    public sealed class CustomizationStationInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private CustomizationScreenController screenController;
        [SerializeField] private Transform framingStandSpot;

        public float HoldDurationSec => 0f;
        public string PromptKey => "[E] Customize Gear";

        public void Configure(CustomizationScreenController screen, Transform standSpot)
        {
            screenController = screen;
            framingStandSpot = standSpot;
        }

        public bool CanInteract(PlayerContext ctx) => screenController == null || !screenController.IsOpen;

        public void OnInteractStart(PlayerContext ctx)
        {
            if (screenController == null) screenController = FindAnyObjectByType<CustomizationScreenController>();
            screenController?.Open(framingStandSpot);
        }

        public void OnInteractTick(PlayerContext ctx, float dt) { }
        public void OnInteractComplete(PlayerContext ctx) { }
        public void OnInteractCancel(PlayerContext ctx) { }
    }
}
