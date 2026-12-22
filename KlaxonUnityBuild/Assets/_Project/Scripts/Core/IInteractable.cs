using UnityEngine;

namespace Klaxon.Core
{
    public sealed class PlayerContext
    {
        public ulong PlayerId { get; }
        public GameObject PlayerObject { get; }
        public Transform HandTarget { get; }
        public bool HasTwoHandItem { get; set; }
        public object EquippedItem { get; set; }

        public PlayerContext(ulong playerId, GameObject playerObject, Transform handTarget)
        {
            PlayerId = playerId;
            PlayerObject = playerObject;
            HandTarget = handTarget;
        }
    }

    public interface IInteractable
    {
        string PromptKey { get; }
        float HoldDurationSec { get; }
        bool CanInteract(PlayerContext ctx);
        void OnInteractStart(PlayerContext ctx);
        void OnInteractTick(PlayerContext ctx, float dt);
        void OnInteractComplete(PlayerContext ctx);
        void OnInteractCancel(PlayerContext ctx);
    }

    /// <summary>
    /// Optional extension for hold-to-operate interactables (door wheels, leaking pipes,
    /// breakers, stabilizer rods) so the player controller and HUD can show live hold progress
    /// without coupling Klaxon.Player to gameplay assemblies.
    /// </summary>
    public interface IProgressInteractable : IInteractable
    {
        float HoldProgressNormalized { get; }
    }
}
