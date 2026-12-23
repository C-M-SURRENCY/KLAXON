using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Tracks generous battery runtime (~7 min / 420s) for buyable SovietFlashlight pickups.
    /// Dims smoothly as battery drops — never abruptly cheap.
    /// </summary>
    public sealed class SovietFlashlightItem : MonoBehaviour
    {
        public const float DefaultBatterySec = 420f;

        [SerializeField] private float maxBatterySec = DefaultBatterySec;
        [SerializeField] private float remainingBatterySec = DefaultBatterySec;

        public float Battery01 => maxBatterySec > 0.1f ? Mathf.Clamp01(remainingBatterySec / maxBatterySec) : 0f;
        public bool HasPower => remainingBatterySec > 0.5f;

        /// <summary>
        /// Smooth brightness multiplier: holds crisp 1.0 above 25%, dims smoothly down to 0.20 near empty.
        /// </summary>
        public float BrightnessMult
        {
            get
            {
                if (!HasPower) return 0f;
                float b = Battery01;
                if (b >= 0.25f) return 1.0f;
                return Mathf.Lerp(0.18f, 1.0f, b / 0.25f);
            }
        }

        public void Consume(float dt)
        {
            if (remainingBatterySec > 0f)
            {
                remainingBatterySec = Mathf.Max(0f, remainingBatterySec - Mathf.Max(0f, dt));
            }
        }

        public void RechargeFull()
        {
            remainingBatterySec = maxBatterySec;
        }
    }
}
