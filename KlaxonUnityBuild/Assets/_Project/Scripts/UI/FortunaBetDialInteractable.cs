using Klaxon.Core;
using UnityEngine;

namespace Klaxon.UI
{
    /// <summary>
    /// Secondary interactable on the FORTUNA-7 brass dial to cycle stake (25 / 50 / 100 RUB).
    /// Lives in its own script file so Unity cleanly serializes it onto the scene GameObject.
    /// </summary>
    public sealed class FortunaBetDialInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private FortunaSlotMachine machine;

        public float HoldDurationSec => 0f;
        public string PromptKey => machine != null ? $"[E] Bet: {machine.CurrentBetRub}₽" : "[E] Bet";

        public void Configure(FortunaSlotMachine m) => machine = m;
        public bool CanInteract(PlayerContext ctx) => machine != null && !machine.IsBusy;
        public void OnInteractStart(PlayerContext ctx) => machine?.CycleBet();
        public void OnInteractTick(PlayerContext ctx, float dt) { }
        public void OnInteractComplete(PlayerContext ctx) { }
        public void OnInteractCancel(PlayerContext ctx) { }
    }
}
