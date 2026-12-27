using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>The moments of one write, in order. See <see cref="SaveService.Probe"/>.</summary>
    public enum SaveStep { TempWritten, TempOnDisk, OldBackupRemoved, BackupMade, Done }

    /// <summary>
    /// JSON save files in persistentDataPath/Saves, safe against a power loss at any moment:
    /// 1. the new text goes to key.json.tmp and is forced onto the disk, 2. the old key.json becomes key.json.bak (only if it is intact, so a damaged file never replaces a good backup), 3. the temp file becomes key.json.
    /// At every moment at least one complete file exists. Loading takes the newest complete one: a finished .tmp that was not renamed any more, then .json, then .bak. The format is unchanged, so old saves load.
    ///
    /// With background = true (the game) <see cref="Save{T}"/> only makes the text; one worker writes the files in the order of the calls, because forcing data onto the disk can take longer than a frame.
    /// Loading, Exists and Delete know what is still waiting. <see cref="SaveGuard"/> waits for the disk when the app is paused or closed. Without background (tests, tools) Save returns when the file is on the disk.
    /// </summary>
    public sealed class SaveService : ISaveService, IDisposable
    {
        sealed class Job { public string key, json; public bool ok; }

        const int FlushTimeoutMs = 3000;   // Android stops an app that hangs for 5 s
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        readonly string _root;
        readonly object _gate = new object(), _io = new object();
        readonly LinkedList<Job> _waiting = new LinkedList<Job>();
        Job _current; bool _working;
        volatile bool _direct;

        /// <summary>Tests only: called at every step of a write, on the thread that writes. An exception stops the write there, like a power loss; a sleep is a slow disk.</summary>
        public Action<SaveStep> Probe;

        public SaveService(string rootDirectory = null, bool background = false)
        {
            _root = string.IsNullOrEmpty(rootDirectory)
                ? Path.Combine(Application.persistentDataPath, "Saves")
                : rootDirectory;
            _direct = !background;
        }

        string PathFor(string key) => Path.Combine(_root, key + ".json");
        static string TempOf(string path) => path + ".tmp";
        static string BackupOf(string path) => path + ".bak";

        static bool ValidKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            foreach (char c in key)
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-')) return false;
            return true;
        }

        // ------------------------------------------------------------------ saving
        public bool Save<T>(string key, T data) where T : class
        {
            if (!ValidKey(key)) { Debug.LogWarning($"[Save] Invalid key '{key}'."); return false; }
            if (data == null) { Debug.LogWarning($"[Save] Null data for '{key}'."); return false; }
            Job job;
            try { job = new Job { key = key, json = JsonUtility.ToJson(data, true) }; }
            catch (Exception e) { Debug.LogWarning($"[Save] Failed to save '{key}': {e.Message}"); return false; }

            lock (_gate)
            {
                // The same key twice in a row (a slider that is dragged): only the newest text has to be written.
                if (_waiting.Count > 0 && _waiting.Last.Value.key == key) _waiting.RemoveLast();
                _waiting.AddLast(job);
                if (!_working && !_direct) { _working = true; ThreadPool.QueueUserWorkItem(_ => Work()); }
            }
            if (!_direct) return true;
            return Flush() && job.ok;
        }

        /// <summary>Writes what is waiting, oldest first. Only one thread is in here at a time (_working).</summary>
        void Work()
        {
            while (true)
            {
                Job job;
                lock (_gate)
                {
                    _current = null;
                    if (_waiting.Count == 0) { _working = false; Monitor.PulseAll(_gate); return; }
                    job = _current = _waiting.First.Value; _waiting.RemoveFirst();
                }
                job.ok = Write(job.key, job.json);
            }
        }

        /// <summary>Waits until everything saved so far is on the disk. False: the disk did not answer in time (the worker goes on).</summary>
        public bool Flush()
        {
            bool mine = false;
            lock (_gate)
            {
                if (!_working && _waiting.Count > 0) mine = _working = true;
                else
                {
                    int end = Environment.TickCount + FlushTimeoutMs;
                    while (_working)
                    {
                        int left = end - Environment.TickCount;
                        if (left <= 0) { Debug.LogWarning("[Save] The disk is very slow; still writing."); return false; }
                        Monitor.Wait(_gate, left);
                    }
                }
            }
            if (mine) Work();
            return true;
        }

        /// <summary>True: from now on every Save returns only when the file is on the disk (app paused or closing). False: back to the worker.</summary>
        public void SetDirect(bool direct) { _direct = direct; if (direct) Flush(); }

        public void Dispose() => SetDirect(true);

        bool Write(string key, string json)
        {
            try
            {
                lock (_io)
                {
                    Directory.CreateDirectory(_root);
                    string path = PathFor(key), tmp = TempOf(path);
                    if (IsIntact(tmp)) Replace(path, tmp, false);   // left by a power loss just before the rename: it is the last good save, so it must become the backup
                    var bytes = Utf8.GetBytes(json);
                    using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        f.Write(bytes, 0, bytes.Length);
                        f.Flush(); Probe?.Invoke(SaveStep.TempWritten);
                        f.Flush(true);   // onto the disk, not only into the memory of the system
                    }
                    Probe?.Invoke(SaveStep.TempOnDisk);
                    Replace(path, tmp, true);
                    Probe?.Invoke(SaveStep.Done);
                }
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Save] Failed to save '{key}': {e.Message}");
                return false;
            }
        }

        /// <summary>Only renames: the finished temp file becomes the save, the old save becomes the backup if it is good.</summary>
        void Replace(string path, string tmp, bool probe)
        {
            if (File.Exists(path))
            {
                if (IsIntact(path))
                {
                    string bak = BackupOf(path);
                    if (File.Exists(bak)) File.Delete(bak);
                    if (probe) Probe?.Invoke(SaveStep.OldBackupRemoved);
                    File.Move(path, bak);
                    if (probe) Probe?.Invoke(SaveStep.BackupMade);
                }
                else File.Delete(path);
            }
            File.Move(tmp, path);
        }

        // ------------------------------------------------------------------ loading
        public bool TryLoad<T>(string key, out T data) where T : class
        {
            data = null;
            if (!ValidKey(key)) { Debug.LogWarning($"[Save] Invalid key '{key}'."); return false; }
            string waiting = Waiting(key);
            if (waiting != null) return TryParse(waiting, key, out data);
            // No waiting for the disk here: the worker can only be busy with other keys now.
            string path = PathFor(key), tmp = TempOf(path);
            if (IsIntact(tmp) && TryRead(tmp, out data)) return true;
            if (TryRead(path, out data)) return true;
            if (File.Exists(path)) Debug.LogWarning($"[Save] '{key}' is unreadable, trying backup.");
            return TryRead(BackupOf(path), out data);
        }

        /// <summary>The newest text of this key that is not on the disk yet, or null.</summary>
        string Waiting(string key)
        {
            lock (_gate)
            {
                for (var n = _waiting.Last; n != null; n = n.Previous) if (n.Value.key == key) return n.Value.json;
                return _current != null && _current.key == key ? _current.json : null;
            }
        }

        static bool TryRead<T>(string file, out T data) where T : class
        {
            data = null;
            try
            {
                if (!File.Exists(file)) return false;
                string text = ReadText(file);
                if (!IsComplete(text)) { Debug.LogWarning($"[Save] '{Path.GetFileName(file)}' is damaged."); return false; }
                return TryParse(text, Path.GetFileName(file), out data);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Save] Could not read '{Path.GetFileName(file)}': {e.Message}");
                return false;
            }
        }

        static bool TryParse<T>(string text, string name, out T data) where T : class
        {
            data = null;
            try { data = JsonUtility.FromJson<T>(text); return data != null; }
            catch (Exception e) { Debug.LogWarning($"[Save] Could not read '{name}': {e.Message}"); data = null; return false; }
        }

        static string ReadText(string file)
        {
            using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(f, Utf8)) return r.ReadToEnd();
        }

        static bool IsIntact(string file)
        {
            try { return File.Exists(file) && IsComplete(ReadText(file)); }
            catch (Exception) { return false; }
        }

        /// <summary>One whole JSON object from the first to the last bracket. False for what a power loss leaves: an empty file, NUL bytes, or a file that ends too early.</summary>
        public static bool IsComplete(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            int depth = 0; bool quoted = false, closed = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\0') return false;
                if (quoted) { if (c == '\\') i++; else if (c == '"') quoted = false; continue; }
                if (char.IsWhiteSpace(c)) continue;
                if (closed) return false;
                if (depth == 0 && c != '{') return false;
                if (c == '"') quoted = true;
                else if (c == '{' || c == '[') depth++;
                else if ((c == '}' || c == ']') && --depth == 0) closed = true;
            }
            return closed;
        }

        // ------------------------------------------------------------------ other
        public bool Exists(string key)
        {
            if (!ValidKey(key)) return false;
            if (Waiting(key) != null) return true;
            string path = PathFor(key); return File.Exists(path) || File.Exists(BackupOf(path)) || IsIntact(TempOf(path));
        }

        public bool Delete(string key)
        {
            if (!ValidKey(key)) return false;
            try
            {
                lock (_gate) for (var n = _waiting.First; n != null;) { var next = n.Next; if (n.Value.key == key) _waiting.Remove(n); n = next; }
                Flush();
                lock (_io)
                {
                    string path = PathFor(key);
                    foreach (var file in new[] { TempOf(path), BackupOf(path), path }) if (File.Exists(file)) File.Delete(file);
                }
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
