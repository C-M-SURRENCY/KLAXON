using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Items
{
    /// <summary>
    /// Greybox steam cloud primitive spawned by canteen cooling.
    /// Lasts CANTEEN_STEAM_DURATION_SEC (6.0s) and represents the 4.5m blind radius.
    /// </summary>
    public sealed class SteamCloud : MonoBehaviour
    {
        [SerializeField] private float durationSec = GameConstants.CANTEEN_STEAM_DURATION_SEC;
        [SerializeField] private float maxRadiusM = GameConstants.CANTEEN_STEAM_BLIND_RADIUS_M;

        private float _elapsed;

        public float DurationSec => durationSec;
        public float MaxRadiusM => maxRadiusM;
        public float RemainingSec => Mathf.Max(0f, durationSec - _elapsed);

        public void Initialize(float duration, float blindRadius)
        {
            durationSec = duration;
            maxRadiusM = blindRadius;
            _elapsed = 0f;
            transform.localScale = Vector3.one * 0.4f;
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / Mathf.Max(0.01f, durationSec));
            float scale;
            if (t < 0.25f)
            {
                scale = Mathf.Lerp(0.4f, maxRadiusM * 1.4f, t / 0.25f);
            }
            else
            {
                scale = Mathf.Lerp(maxRadiusM * 1.4f, maxRadiusM * 0.35f, (t - 0.25f) / 0.75f);
            }

            transform.localScale = new Vector3(scale, scale * 0.65f, scale);

            if (_elapsed >= durationSec)
            {
                Destroy(gameObject);
            }
        }
    }
}
