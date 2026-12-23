using UnityEngine;

namespace Klaxon.AI
{
    /// <summary>
    /// Live-tunable configuration for the Geiger Hunter "Aura Farm" update:
    /// wall-scraping analytical 2-bone claw IK, dust/spark VFX, scuff queue,
    /// bloom-reactive HDR eyes, gaze-tracking, and slow blink timing.
    /// </summary>
    [CreateAssetMenu(fileName = "HunterAuraConfig", menuName = "Klaxon/Hunter Aura Config")]
    public sealed class HunterAuraConfigSO : ScriptableObject
    {
        [Header("Wall-Scraping Arm IK")]
        public float wallDetectRangeM = 1.68f;
        public float minMoveSpeedForScrapeMps = 0.25f;
        public float sideSwitchHysteresisSec = 2.5f;
        public float sideSwitchMarginM = 0.35f;
        public float ikBlendDampSec = 0.30f;
        public float wristWallOffsetM = 0.06f;
        public float torsoWallLeanDeg = 8.0f;
        public float dragNoiseAmplitude = 0.035f;
        public float dragNoiseFreq = 5.2f;

        [Header("Claw Audio & Pooled VFX")]
        public float concreteDustRatePerSec = 10f;
        public float metalSparkProbability = 0.38f;
        public int maxScratchScuffs = 24;
        public bool enableScratchScuffs = true;

        [Header("Bloom-Reactive HDR Eyes")]
        [Range(2.0f, 8.0f)] public float eyeHdrIntensity = 3.6f;
        public Color stalkEyeColor = new Color(0.76f, 0.92f, 1.0f, 1f);        // cold phosphor-white/pale-ice
        public Color investigateEyeColor = new Color(1.0f, 0.72f, 0.34f, 1f);  // harsh pale-amber
        public Color pursuitEyeColor = new Color(1.0f, 0.14f, 0.08f, 1f);      // sharp warning crimson
        public float eyeBrowLightRangeM = 1.45f;
        public float eyeBrowLightIntensity = 0.16f;

        [Header("Gaze Tracking & Blinking")]
        public float gazeMaxDistanceM = 18.0f;
        public float gazeMaxYawDeg = 68.0f;
        public float gazeMaxPitchDeg = 28.0f;
        public float headCockTiltMinDeg = 8.0f;
        public float headCockTiltMaxDeg = 14.0f;
        public float blinkIntervalMinSec = 7.0f;
        public float blinkIntervalMaxSec = 14.0f;
        public float blinkCloseSec = 0.08f;
        public float blinkReopenSec = 0.25f;

        [Header("Debug Gizmos (F3 toggles at runtime, OFF by default)")]
        public bool showDebugGizmos;
    }
}
