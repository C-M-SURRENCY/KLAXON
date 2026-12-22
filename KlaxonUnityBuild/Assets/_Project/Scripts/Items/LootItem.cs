using System;
using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    public enum LootType
    {
        FilmReel,           // 100 RUB, 1-hand
        ClassifiedDossier,  // 150-250 RUB, pocket
        IsotopeVial,        // 300-400 RUB, 1-hand, fragile
        TelemetryCore       // 500-650 RUB, 2-hand (locks dolly handles)
    }

    /// <summary>
    /// Pickup/drop loot valuable implementing Section 3.5 exact values, carry rules,
    /// Fragile Isotope Vial impact shatter (+18% heat + 28m acoustic), and Telemetry Core 2-hand handle lock.
    /// </summary>
    public sealed class LootItem : MonoBehaviour, IInteractable
    {
        [SerializeField] private LootType lootType = LootType.FilmReel;
        [SerializeField] private int resolvedValueRub = 100;
        [SerializeField] private bool isFragile;
        [SerializeField] private float shatterSpeedMps = 3.8f;

        private bool _shattered;
        private bool _held;

        public static event Action<LootItem> OnLootPickedUp;
        public static event Action<LootItem> OnIsotopeVialShattered;

        public LootType Type => lootType;
        public int ValueRub => _shattered ? 0 : resolvedValueRub;
        public bool IsShattered => _shattered;
        public CarryType CarryType => lootType switch
        {
            LootType.ClassifiedDossier => CarryType.Pocket,
            LootType.TelemetryCore => CarryType.TwoHand,
            _ => CarryType.OneHand
        };
        public bool LocksDollyHandles => lootType == LootType.TelemetryCore;
        public string PromptKey => _shattered
            ? "SHATTERED VIAL"
            : $"[E] PICK UP {lootType.ToString().ToUpperInvariant()} ({resolvedValueRub} ₽)";
        public float HoldDurationSec => 0f;

        public void Configure(LootType type, int seed = 0)
        {
            lootType = type;
            var rng = seed != 0 ? new System.Random(seed) : new System.Random(System.Environment.TickCount);
            switch (type)
            {
                case LootType.FilmReel:
                    resolvedValueRub = 100;
                    isFragile = false;
                    break;
                case LootType.ClassifiedDossier:
                    resolvedValueRub = rng.Next(150, 251);
                    isFragile = false;
                    break;
                case LootType.IsotopeVial:
                    resolvedValueRub = rng.Next(300, 401);
                    isFragile = true;
                    break;
                case LootType.TelemetryCore:
                    resolvedValueRub = rng.Next(500, 651);
                    isFragile = false;
                    break;
            }
        }

        public bool CanInteract(PlayerContext ctx) => !_shattered && !_held;

        public void OnInteractStart(PlayerContext ctx)
        {
            if (ctx == null || _shattered || _held) return;
            _held = true;
            if (LocksDollyHandles) ctx.HasTwoHandItem = true;
            gameObject.SetActive(false);
            OnLootPickedUp?.Invoke(this);
        }

        public void OnInteractTick(PlayerContext ctx, float dt) { }
        public void OnInteractComplete(PlayerContext ctx) { }
        public void OnInteractCancel(PlayerContext ctx) { }

        public void DropAt(Vector3 pos, Vector3 impulse, PlayerContext ctx = null)
        {
            _held = false;
            if (ctx != null && LocksDollyHandles) ctx.HasTwoHandItem = false;
            transform.position = pos;
            gameObject.SetActive(true);
            Rigidbody rb = GetComponent<Rigidbody>() ?? gameObject.AddComponent<Rigidbody>();
            rb.AddForce(impulse, ForceMode.Impulse);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!isFragile || _shattered) return;
            if (collision.relativeVelocity.magnitude >= shatterSpeedMps)
            {
                _shattered = true;
                AcousticBus.Emit(AcousticEventId.ACT_VIAL_SHATTER, transform.position, 28.0f, 1, 0);
                BombDollyController dolly = FindAnyObjectByType<BombDollyController>();
                if (dolly != null)
                {
                    dolly.ApplyHeatDelta(18.0f);
                }

                OnIsotopeVialShattered?.Invoke(this);
                gameObject.SetActive(false);
            }
        }
    }
}
