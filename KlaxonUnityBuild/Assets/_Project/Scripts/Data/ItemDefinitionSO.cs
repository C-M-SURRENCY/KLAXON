using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Data
{
    [CreateAssetMenu(fileName = "ItemDefinition", menuName = "Klaxon/Item Definition")]
    public sealed class ItemDefinitionSO : ScriptableObject
    {
        [SerializeField] private string itemId = "canteen";
        [SerializeField] private string displayName = "Cooling Canteen";
        [SerializeField] private CarryType carryType = CarryType.OneHand;
        [SerializeField] private int shopCostRub = 120;
        [SerializeField] private int valueMinRub;
        [SerializeField] private int valueMaxRub;
        [SerializeField] private float heatDelta = GameConstants.CANTEEN_STEAM_HEAT_DELTA;
        [SerializeField] private float durationSec = GameConstants.CANTEEN_STEAM_DURATION_SEC;
        [SerializeField] private GameObject worldPrefab;
        [SerializeField] private Sprite iconSprite;
        [SerializeField] private AudioClip useClip;

        public string ItemId => itemId;
        public string DisplayName => displayName;
        public CarryType CarryType => carryType;
        public int ShopCostRub => shopCostRub;
        public int ValueMinRub => valueMinRub;
        public int ValueMaxRub => valueMaxRub;
        public float HeatDelta => heatDelta;
        public float DurationSec => durationSec;
        public GameObject WorldPrefab => worldPrefab;
        public Sprite IconSprite => iconSprite;
        public AudioClip UseClip => useClip;
    }
}
