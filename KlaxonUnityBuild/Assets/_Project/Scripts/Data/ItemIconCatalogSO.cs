using System;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Data
{
    /// <summary>
    /// Runtime lookup catalog mapping every WorldItemKind to its saved 128x128 Soviet stencil Sprite icon
    /// and ItemDefinitionSO asset. Stored at Assets/_Project/Resources/KlaxonItemIcons.asset for zero-overhead
    /// runtime access in HUD hotbar, Quartermaster store, and End-of-Sector debrief screens.
    /// </summary>
    [CreateAssetMenu(fileName = "KlaxonItemIcons", menuName = "Klaxon/Item Icon Catalog")]
    public sealed class ItemIconCatalogSO : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public WorldItemKind kind;
            public Sprite icon;
            public ItemDefinitionSO definition;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        private static ItemIconCatalogSO _cached;

        public static ItemIconCatalogSO Instance
        {
            get
            {
                if (_cached == null) _cached = Resources.Load<ItemIconCatalogSO>("KlaxonItemIcons");
                return _cached;
            }
        }

        public static void ClearCache() => _cached = null;

        public void SetEntries(Entry[] next) => entries = next ?? Array.Empty<Entry>();

        public Sprite GetIcon(WorldItemKind kind)
        {
            if (entries == null) return null;
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].kind == kind) return entries[i].icon;
            }
            return null;
        }

        public ItemDefinitionSO GetDefinition(WorldItemKind kind)
        {
            if (entries == null) return null;
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].kind == kind) return entries[i].definition;
            }
            return null;
        }
    }
}
