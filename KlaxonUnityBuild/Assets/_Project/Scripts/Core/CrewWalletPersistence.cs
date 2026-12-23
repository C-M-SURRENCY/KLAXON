using System;
using System.IO;
using UnityEngine;

namespace Klaxon.Core
{
    /// <summary>
    /// Persistent shared crew rubles wallet (klaxon_wallet.json next to klaxon_settings.json).
    /// Default starting balance = 250₽ so new saves can immediately test Quartermaster purchases.
    /// Designed so FishNet server authority can wrap Spend/Credit cleanly later.
    /// </summary>
    public static class CrewWalletPersistence
    {
        public const int DefaultStartingRubles = 250;
        private const string FileName = "klaxon_wallet.json";

        [Serializable]
        private struct Wrapper
        {
            public int version;
            public int rubles;
        }

        private static bool _loaded;
        private static int _rubles = DefaultStartingRubles;

        public static event Action<int> OnBalanceChanged;
        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static int Balance
        {
            get
            {
                if (!_loaded) Load();
                return _rubles;
            }
        }

        public static int Load()
        {
            _loaded = true;
            try
            {
                string path = FilePath;
                if (!File.Exists(path))
                {
                    _rubles = DefaultStartingRubles;
                    SaveInternal(_rubles);
                    return _rubles;
                }

                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json))
                {
                    _rubles = DefaultStartingRubles;
                    return _rubles;
                }

                Wrapper w = JsonUtility.FromJson<Wrapper>(json);
                _rubles = Mathf.Max(0, w.rubles);
                return _rubles;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[KLAXON Wallet] Failed to load {FileName}, using default {DefaultStartingRubles}: {ex.Message}");
                _rubles = DefaultStartingRubles;
                return _rubles;
            }
        }

        public static bool TrySpend(int amount)
        {
            if (!_loaded) Load();
            if (amount < 0 || _rubles < amount) return false;
            _rubles -= amount;
            SaveInternal(_rubles);
            OnBalanceChanged?.Invoke(_rubles);
            return true;
        }

        public static void Credit(int amount)
        {
            if (!_loaded) Load();
            if (amount <= 0) return;
            _rubles += amount;
            SaveInternal(_rubles);
            OnBalanceChanged?.Invoke(_rubles);
        }

        public static void SetBalance(int amount)
        {
            _loaded = true;
            _rubles = Mathf.Max(0, amount);
            SaveInternal(_rubles);
            OnBalanceChanged?.Invoke(_rubles);
        }

        private static void SaveInternal(int amount)
        {
            try
            {
                string path = FilePath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                string json = JsonUtility.ToJson(new Wrapper { version = 1, rubles = amount }, true);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[KLAXON Wallet] Failed to save {FileName}: {ex.Message}");
            }
        }
    }
}
