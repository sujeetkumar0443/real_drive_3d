using System;
using System.IO;
using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>
    /// JSON save files in persistentDataPath/Saves. Writes go to a temp file first, the previous file is kept
    /// as .bak, and loading falls back to the .bak if the main file is corrupt.
    /// </summary>
    public sealed class SaveService : ISaveService
    {
        readonly string _root;

        public SaveService(string rootDirectory = null)
        {
            _root = string.IsNullOrEmpty(rootDirectory)
                ? Path.Combine(Application.persistentDataPath, "Saves")
                : rootDirectory;
        }

        string PathFor(string key) => Path.Combine(_root, key + ".json");

        static bool ValidKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            foreach (char c in key)
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-')) return false;
            return true;
        }

        public bool Save<T>(string key, T data) where T : class
        {
            if (!ValidKey(key)) { Debug.LogWarning($"[Save] Invalid key '{key}'."); return false; }
            if (data == null) { Debug.LogWarning($"[Save] Null data for '{key}'."); return false; }
            try
            {
                Directory.CreateDirectory(_root);
                string path = PathFor(key);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
                if (File.Exists(path)) File.Copy(path, path + ".bak", true);
                File.Copy(tmp, path, true);
                File.Delete(tmp);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Save] Failed to save '{key}': {e.Message}");
                return false;
            }
        }

        public bool TryLoad<T>(string key, out T data) where T : class
        {
            data = null;
            if (!ValidKey(key)) { Debug.LogWarning($"[Save] Invalid key '{key}'."); return false; }
            string path = PathFor(key);
            if (TryRead(path, out data)) return true;
            if (File.Exists(path)) Debug.LogWarning($"[Save] '{key}' is unreadable, trying backup.");
            return TryRead(path + ".bak", out data);
        }

        static bool TryRead<T>(string file, out T data) where T : class
        {
            data = null;
            try
            {
                if (!File.Exists(file)) return false;
                data = JsonUtility.FromJson<T>(File.ReadAllText(file));
                return data != null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Save] Could not read '{Path.GetFileName(file)}': {e.Message}");
                data = null;
                return false;
            }
        }

        public bool Exists(string key) => ValidKey(key) && (File.Exists(PathFor(key)) || File.Exists(PathFor(key) + ".bak"));

        public bool Delete(string key)
        {
            if (!ValidKey(key)) return false;
            try
            {
                string p = PathFor(key);
                if (File.Exists(p)) File.Delete(p);
                if (File.Exists(p + ".bak")) File.Delete(p + ".bak");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Save] Failed to delete '{key}': {e.Message}");
                return false;
            }
        }
    }
}
