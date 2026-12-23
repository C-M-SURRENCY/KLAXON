using Klaxon.Core;
using UnityEngine;

namespace Klaxon.UI
{
    public sealed class QuartermasterCounterInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private QuartermasterShopController shopController;
        public float HoldDurationSec => 0f;
        public string PromptKey => "[E] Quartermaster Store";

        public void Configure(QuartermasterShopController shop)
        {
            shopController = shop;
        }

        public bool CanInteract(PlayerContext ctx) => shopController == null || !shopController.IsOpen;

        public void OnInteractStart(PlayerContext ctx)
        {
            if (shopController == null) shopController = FindAnyObjectByType<QuartermasterShopController>();
            shopController?.Open();
        }

        public void OnInteractTick(PlayerContext ctx, float dt) { }
        public void OnInteractComplete(PlayerContext ctx) { }
        public void OnInteractCancel(PlayerContext ctx) { }
    }
}
