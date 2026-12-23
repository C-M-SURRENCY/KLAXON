using System;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Data
{
    [Serializable]
    public struct AppearanceMeshOption
    {
        public string displayName;
        public GameObject meshPrefabSlot; // Optional human-authored prefab drop-in slot (Valve Jan 2026 policy compliant)
    }

    [Serializable]
    public struct AppearanceColorOption
    {
        public string displayName;
        public Color color;
    }

    /// <summary>
    /// Typed customization catalog for Soviet bunker crew gear.
    /// Exposes human-art swap slots (meshPrefabSlot) for every helmet and patch style
    /// without touching code. Default asset: Assets/_Project/Data/DefaultCharacterCatalog.asset.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultCharacterCatalog", menuName = "Klaxon/Character Customization Catalog")]
    public sealed class CharacterCustomizationCatalogSO : ScriptableObject
    {
        [Header("Helmet Styles (4)")]
        public AppearanceMeshOption[] helmetStyles =
        {
            new AppearanceMeshOption { displayName = "Standard Tin Dish" },
            new AppearanceMeshOption { displayName = "Ribbed Miner Dome" },
            new AppearanceMeshOption { displayName = "Radio Comms Cap" },
            new AppearanceMeshOption { displayName = "Welded Utility Helm" }
        };

        [Header("Helmet Tape / Accent Colors (6)")]
        public AppearanceColorOption[] helmetColors =
        {
            new AppearanceColorOption { displayName = "Olive Drab", color = new Color(0.32f, 0.37f, 0.25f, 1f) },
            new AppearanceColorOption { displayName = "Weathered Amber", color = new Color(0.78f, 0.56f, 0.16f, 1f) },
            new AppearanceColorOption { displayName = "Hazard Red", color = new Color(0.68f, 0.20f, 0.16f, 1f) },
            new AppearanceColorOption { displayName = "Faded Cyan", color = new Color(0.28f, 0.54f, 0.56f, 1f) },
            new AppearanceColorOption { displayName = "Bone White", color = new Color(0.76f, 0.74f, 0.68f, 1f) },
            new AppearanceColorOption { displayName = "Charcoal", color = new Color(0.18f, 0.19f, 0.20f, 1f) }
        };

        [Header("Visor / Goggle Tints (4)")]
        public AppearanceColorOption[] visorTints =
        {
            new AppearanceColorOption { displayName = "Clear Scratched", color = new Color(0.66f, 0.74f, 0.72f, 1f) },
            new AppearanceColorOption { displayName = "Amber Industrial", color = new Color(0.92f, 0.58f, 0.14f, 1f) },
            new AppearanceColorOption { displayName = "Smoked Green", color = new Color(0.24f, 0.42f, 0.30f, 1f) },
            new AppearanceColorOption { displayName = "Dark Tinted", color = new Color(0.08f, 0.09f, 0.10f, 1f) }
        };

        [Header("Suit / Coat Colors (5)")]
        public AppearanceColorOption[] suitColors =
        {
            new AppearanceColorOption { displayName = "Soviet Olive", color = new Color(0.25f, 0.30f, 0.22f, 1f) },
            new AppearanceColorOption { displayName = "Slate Grey", color = new Color(0.28f, 0.31f, 0.33f, 1f) },
            new AppearanceColorOption { displayName = "Mustard Ochre", color = new Color(0.54f, 0.43f, 0.19f, 1f) },
            new AppearanceColorOption { displayName = "Faded Rust", color = new Color(0.42f, 0.23f, 0.18f, 1f) },
            new AppearanceColorOption { displayName = "Coal Black", color = new Color(0.14f, 0.15f, 0.16f, 1f) }
        };

        [Header("Patch / Shoulder Stripe Styles (4)")]
        public AppearanceMeshOption[] patchStyles =
        {
            new AppearanceMeshOption { displayName = "Plain" },
            new AppearanceMeshOption { displayName = "Unit Chevron" },
            new AppearanceMeshOption { displayName = "Hazard Bar" },
            new AppearanceMeshOption { displayName = "Bio-Circle" }
        };

        public int HelmetStyleCount => helmetStyles != null ? helmetStyles.Length : 1;
        public int HelmetColorCount => helmetColors != null ? helmetColors.Length : 1;
        public int VisorTintCount => visorTints != null ? visorTints.Length : 1;
        public int SuitColorCount => suitColors != null ? suitColors.Length : 1;
        public int PatchStyleCount => patchStyles != null ? patchStyles.Length : 1;

        public CharacterAppearanceState Sanitize(CharacterAppearanceState state)
        {
            return state.Clamp(HelmetStyleCount, HelmetColorCount, VisorTintCount, SuitColorCount, PatchStyleCount);
        }

        public string GetHelmetStyleName(int idx) => (helmetStyles != null && helmetStyles.Length > 0) ? helmetStyles[idx % helmetStyles.Length].displayName : "Standard";
        public Color GetHelmetColor(int idx) => (helmetColors != null && helmetColors.Length > 0) ? helmetColors[idx % helmetColors.Length].color : Color.gray;
        public string GetHelmetColorName(int idx) => (helmetColors != null && helmetColors.Length > 0) ? helmetColors[idx % helmetColors.Length].displayName : "Olive";
        public Color GetVisorColor(int idx) => (visorTints != null && visorTints.Length > 0) ? visorTints[idx % visorTints.Length].color : Color.gray;
        public string GetVisorColorName(int idx) => (visorTints != null && visorTints.Length > 0) ? visorTints[idx % visorTints.Length].displayName : "Clear";
        public Color GetSuitColor(int idx) => (suitColors != null && suitColors.Length > 0) ? suitColors[idx % suitColors.Length].color : Color.gray;
        public string GetSuitColorName(int idx) => (suitColors != null && suitColors.Length > 0) ? suitColors[idx % suitColors.Length].displayName : "Olive";
        public string GetPatchStyleName(int idx) => (patchStyles != null && patchStyles.Length > 0) ? patchStyles[idx % patchStyles.Length].displayName : "Plain";
    }
}
