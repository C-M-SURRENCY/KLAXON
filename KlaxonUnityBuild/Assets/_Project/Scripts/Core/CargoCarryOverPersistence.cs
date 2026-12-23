using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Klaxon.Core
{
    [Serializable]
    public sealed class CargoCarryOverData
    {
        public int version = 1;
        public List<int> heldItemKinds = new List<int>();
        public List<int> crateStowedKinds = new List<int>();
        public bool pendingRestore;
    }

    /// <summary>
    /// Persists both the player's 4-slot held gear AND the exact list of items stowed inside the
    /// Ural/ZiL Truck Side Supply Crate when deploying from StagingLobby -> Phase1_GreyboxTest.
    /// </summary>
    public static class CargoCarryOverPersistence
    {
        private const string FileName = "klaxon_cargo.json";
        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static void SaveForDeploy(List<WorldItemKind> held, List<WorldItemKind> stowed)
        {
            var data = new CargoCarryOverData { version = 1, pendingRestore = true };
            if (held != null)
            {
                for (int i = 0; i < held.Count; i++)
                {
                    if (held[i] != WorldItemKind.None) data.heldItemKinds.Add((int)held[i]);
                }
            }

            if (stowed != null)
            {
                for (int i = 0; i < stowed.Count; i++)
                {
                    if (stowed[i] != WorldItemKind.None) data.crateStowedKinds.Add((int)stowed[i]);
                }
            }

            WriteJson(data);
        }

        public static CargoCarryOverData ConsumePending()
        {
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) return null;
                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json)) return null;
                CargoCarryOverData data = JsonUtility.FromJson<CargoCarryOverData>(json);
                if (data == null || !data.pendingRestore) return null;

                // Mark consumed so a fresh Retry/Play Direct stays clean until next Lobby Deploy.
                data.pendingRestore = false;
                WriteJson(data);
                return data;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[KLAXON Cargo] Failed to read {FileName}: {ex.Message}");
                return null;
            }
        }

        private static void WriteJson(CargoCarryOverData data)
        {
            try
            {
                string path = FilePath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string json = JsonUtility.ToJson(data, true);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[KLAXON Cargo] Failed to write {FileName}: {ex.Message}");
            }
        }
    }
}
