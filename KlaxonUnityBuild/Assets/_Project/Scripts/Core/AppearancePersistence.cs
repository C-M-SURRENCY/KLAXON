using System;
using System.IO;
using UnityEngine;

namespace Klaxon.Core
{
    /// <summary>
    /// Atomic JSON sidecar persistence for CharacterAppearanceState next to klaxon_settings.json.
    /// Falls back safely to defaults on missing or corrupt JSON.
    /// </summary>
    public static class AppearancePersistence
    {
        private const string FileName = "klaxon_appearance.json";

        [Serializable]
        private struct Wrapper
        {
            public int version;
            public CharacterAppearanceState state;
        }

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static CharacterAppearanceState Load()
        {
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) return CharacterAppearanceState.Default;
                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json)) return CharacterAppearanceState.Default;
                Wrapper w = JsonUtility.FromJson<Wrapper>(json);
                return w.state;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[KLAXON Appearance] Failed to load {FileName}, using defaults: {ex.Message}");
                return CharacterAppearanceState.Default;
            }
        }

        public static void Save(CharacterAppearanceState state)
        {
            try
            {
                string path = FilePath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                var wrapper = new Wrapper { version = 1, state = state };
                string json = JsonUtility.ToJson(wrapper, prettyPrint: true);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[KLAXON Appearance] Failed to save {FileName}: {ex.Message}");
            }
        }
    }
}
