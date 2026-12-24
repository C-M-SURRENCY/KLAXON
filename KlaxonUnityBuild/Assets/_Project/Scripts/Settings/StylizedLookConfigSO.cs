using UnityEngine;

namespace Klaxon.Settings
{
    /// <summary>
    /// Tunable Soviet Constructivist Cel-Dither &amp; Ink-Outline look profile (Phase 5 micro-tuned).
    /// Applied cleanly at runtime to KlaxonPosterizeDither.mat (live F4 A/B toggle supported).
    /// </summary>
    [CreateAssetMenu(fileName = "StylizedLookConfig", menuName = "Klaxon/Stylized Look Config")]
    public sealed class StylizedLookConfigSO : ScriptableObject
    {
        [Header("Master Toggle (F4 Live A/B in Play Mode)")]
        public bool enabledByDefault = true;

        [Header("Hue-Preserving Luminance Posterization (Phase 5 Tightened Band)")]
        [Range(4, 24)] public float posterizeSteps = 10f;
        [Range(0f, 1f)] public float posterizeStrength = 0.56f;
        [Range(0.02f, 0.30f)] public float bandSharpness = 0.11f;

        [Header("4x4 Ordered Bayer Dither (+0.08 on mid-to-shadow transitions)")]
        [Range(0f, 1f)] public float ditherStrength = 0.44f;

        [Header("Stepped Metallic / Edge Rim Crispness (+0.05)")]
        [Range(0f, 0.25f)] public float rimCrispness = 0.05f;

        [Header("Deep Charcoal Anchor (#161514 — strictly >= #141312, zero #000000 crush!)")]
        [Range(0f, 1f)] public float darkAnchorStrength = 0.18f;
        public Color deepShadowAnchorColor = new Color(22f / 255f, 21f / 255f, 20f / 255f, 1f);

        [Header("Distance-Faded Charcoal Ink Outlines (+20% weight, #181615)")]
        [Range(0f, 1f)] public float outlineStrength = 0.90f;
        [Range(0.01f, 0.5f)] public float outlineDepthThreshold = 0.064f;
        [Range(0.05f, 1.2f)] public float outlineNormalThreshold = 0.304f;
        public float outlineFadeStartM = 4.0f;
        public float outlineFadeEndM = 19.0f;
        public Color inkColor = new Color(24f / 255f, 22f / 255f, 21f / 255f, 1f);
    }
}
