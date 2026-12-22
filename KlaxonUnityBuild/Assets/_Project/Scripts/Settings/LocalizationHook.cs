using System;

namespace Klaxon.Settings
{
    /// <summary>
    /// Clean localization hook for human-authored string tables (Valve Jan 2026 compliant —
    /// zero machine-translated copy baked in). Ready for Unity Localization String Tables.
    /// </summary>
    public static class LocalizationHook
    {
        public static KlaxonLanguage ActiveLanguage { get; private set; } = KlaxonLanguage.EN;
        public static event Action<KlaxonLanguage> OnLanguageChanged;

        public static string GetLanguageCode(KlaxonLanguage lang) => lang switch
        {
            KlaxonLanguage.EN => "en",
            KlaxonLanguage.ZH => "zh",
            KlaxonLanguage.RU => "ru",
            KlaxonLanguage.ES => "es",
            KlaxonLanguage.PT_BR => "pt-BR",
            KlaxonLanguage.JA => "ja",
            _ => "en"
        };

        public static string GetDisplayName(KlaxonLanguage lang) => lang switch
        {
            KlaxonLanguage.EN => "English (EN)",
            KlaxonLanguage.ZH => "中文 (ZH)",
            KlaxonLanguage.RU => "Русский (RU)",
            KlaxonLanguage.ES => "Español (ES)",
            KlaxonLanguage.PT_BR => "Português (PT-BR)",
            KlaxonLanguage.JA => "日本語 (JA)",
            _ => "English (EN)"
        };

        public static void SetLanguage(KlaxonLanguage language)
        {
            if (ActiveLanguage == language)
            {
                return;
            }

            ActiveLanguage = language;
            OnLanguageChanged?.Invoke(language);
        }

        /// <summary>
        /// Placeholder lookup returning the fallback key/text until human string tables are imported.
        /// </summary>
        public static string Resolve(string key, string englishFallback)
        {
            return englishFallback;
        }
    }
}
