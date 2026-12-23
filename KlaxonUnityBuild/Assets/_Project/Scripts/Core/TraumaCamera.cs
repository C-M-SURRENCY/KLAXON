using UnityEngine;

namespace Klaxon.Core
{
    /// <summary>
    /// Rotational Trauma Camera Shake (Squirrel Eiserloh model):
    /// Stores normalized trauma [0..1], decays linearly (~1.45/s), applies shake = trauma^2
    /// driving smooth Perlin-noise Pitch/Yaw/Roll (3–5 deg max) + subtle positional punch.
    /// Lives in Klaxon.Core with zero dependency on Klaxon.Settings via ShakeSettingMultiplier.
    /// </summary>
    public sealed class TraumaCamera : MonoBehaviour
    {
        public static TraumaCamera Active { get; private set; }
        public static float ShakeSettingMultiplier { get; set; } = 1.0f;

        [Header("Decay & Magnitude")]
        [SerializeField] private float decayPerSec = 1.45f;
        [SerializeField] private float maxPitchDeg = 3.2f;
        [SerializeField] private float maxYawDeg = 2.4f;
        [SerializeField] private float maxRollDeg = 4.5f;
        [SerializeField] private float maxPosOffsetM = 0.036f;
        [SerializeField] private float noiseFrequency = 22.0f;

        private float _trauma;
        private float _seedOffset;

        public float Trauma => _trauma;

        private void Awake()
        {
            _seedOffset = Random.Range(0f, 100f);
            Active = this;
        }

        private void OnEnable()
        {
            Active = this;
        }

        private void OnDisable()
        {
            if (Active == this) Active = null;
        }

        public static void AddTrauma(float amount)
        {
            if (Active != null) Active.AddLocalTrauma(amount);
        }

        public static void AddTraumaAt(float amount, Vector3 worldOrigin, float maxDistanceM = 28f)
        {
            if (Active == null) return;
            float dist = Vector3.Distance(Active.transform.position, worldOrigin);
            if (dist >= maxDistanceM) return;
            float falloff = 1f - Mathf.Clamp01(dist / Mathf.Max(0.1f, maxDistanceM));
            Active.AddLocalTrauma(amount * falloff * falloff);
        }

        public void AddLocalTrauma(float amount)
        {
            if (amount <= 0f) return;
            _trauma = Mathf.Clamp01(_trauma + amount);
        }

        public void ResetTrauma()
        {
            _trauma = 0f;
        }

        public void EvaluateOffsets(float dt, out Vector3 localPosOffset, out Vector3 localEulerOffset)
        {
            if (_trauma <= 0.0001f)
            {
                localPosOffset = Vector3.zero;
                localEulerOffset = Vector3.zero;
                return;
            }

            float shake = _trauma * _trauma * Mathf.Clamp01(ShakeSettingMultiplier);
            float t = Time.unscaledTime * noiseFrequency + _seedOffset;

            float nx = Mathf.PerlinNoise(t, 1.37f) * 2f - 1f;
            float ny = Mathf.PerlinNoise(t, 7.91f) * 2f - 1f;
            float nz = Mathf.PerlinNoise(t, 19.43f) * 2f - 1f;

            localEulerOffset = new Vector3(
                nx * maxPitchDeg * shake,
                ny * maxYawDeg * shake,
                nz * maxRollDeg * shake);

            localPosOffset = new Vector3(
                ny * maxPosOffsetM * shake,
                nx * maxPosOffsetM * 0.7f * shake,
                0f);

            _trauma = Mathf.Max(0f, _trauma - decayPerSec * Mathf.Max(0f, dt));
        }
    }
}
