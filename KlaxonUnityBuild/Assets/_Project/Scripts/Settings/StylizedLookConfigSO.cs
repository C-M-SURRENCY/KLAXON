using UnityEngine;

namespace Klaxon.Settings
{
    /// <summary>
    /// Tunable Soviet Constructivist Cel-Dither &amp; Ink-Outline look profile.
    /// Applied cleanly at runtime to KlaxonPosterizeDither.mat (live F4 A/B toggle supported).
    /// </summary>
    [CreateAssetMenu(fileName = "StylizedLookConfig", menuName = "Klaxon/Stylized Look Config")]
    public sealed class StylizedLookConfigSO : ScriptableObject
    {
        [Header("Master Toggle (F4 Live A/B in Play Mode)")]
        public bool enabledByDefault = true;

        [Header("Hue-Preserving Luminance Posterization")]
        [Range(4, 24)] public float posterizeSteps = 12f;
        [Range(0f, 1f)] public float posterizeStrength = 0.58f;

        [Header("4x4 Ordered Bayer Dither")]
        [Range(0f, 1f)] public float ditherStrength = 0.40f;

        [Header("Deep Ink-Black Anchor (#101418 smoky charcoal)")]
        [Range(0f, 1f)] public float darkAnchorStrength = 0.58f;
        public Color deepShadowAnchorColor = new Color(16f / 255f, 20f / 255f, 24f / 255f, 1f);

        [Header("Thin Distance-Faded Edge Outlines (#0B0D0F)")]
        [Range(0f, 1f)] public float outlineStrength = 0.82f;
        [Range(0.01f, 0.5f)] public float outlineDepthThreshold = 0.08f;
        [Range(0.05f, 1.2f)] public float outlineNormalThreshold = 0.38f;
        public float outlineFadeStartM = 4.0f;
        public float outlineFadeEndM = 18.0f;
        public Color inkColor = new Color(11f / 255f, 13f / 255f, 15f / 255f, 1f);
    }
}
