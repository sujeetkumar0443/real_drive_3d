using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using UnityEngine;
using UnityEngine.TestTools;

namespace RealDrive.Tests
{
    /// <summary>Saves survive a power loss at every step of a write, old saves still load, and the worker never holds up the game. A real power loss cannot be tested here: the write is stopped at each step and the unfinished file is damaged by hand.</summary>
    public class SavePowerLossTests
    {
        [Serializable] class Sample { public int number; public string text; }
        sealed class PowerLoss : Exception { public PowerLoss() : base("power loss") { } }

        string _dir; readonly List<SaveService> _open = new List<SaveService>();
        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_power_" + Guid.NewGuid().ToString("N")); LogAssert.ignoreFailingMessages = true; }
        [TearDown] public void TearDown() { foreach (var s in _open) { s.Probe = null; s.Dispose(); } _open.Clear(); LogAssert.ignoreFailingMessages = false; if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

        SaveService Disk(bool background = false) { var s = new SaveService(_dir, background); _open.Add(s); return s; }
        string Json => Path.Combine(_dir, "sample.json"); string Bak => Json + ".bak"; string Tmp => Json + ".tmp";
        static Sample N(int n) => new Sample { number = n, text = "a \"quoted\" } { ] text \\" };
        /// <summary>What the next start of the game reads.</summary>
        int Restart() { Assert.IsTrue(Disk().TryLoad("sample", out Sample s), "nothing could be loaded"); return s.number; }
        static int InFile(string file) => JsonUtility.FromJson<Sample>(File.ReadAllText(file)).number;

        static void Damage(string file, string how)
        {
            var b = File.ReadAllBytes(file);
            if (how == "nul") File.WriteAllBytes(file, new byte[b.Length]);
            else if (how == "empty") File.WriteAllBytes(file, new byte[0]);
            else if (how == "half") File.WriteAllBytes(file, b.Take(b.Length / 2).ToArray());
            else if (how == "nul tail") File.WriteAllBytes(file, b.Take(b.Length - 4).Concat(new byte[4]).ToArray());
        }

        void SaveAndLosePowerAt(SaveStep step, int number) { var s = Disk(); s.Probe = at => { if (at == step) throw new PowerLoss(); }; s.Save("sample", N(number)); }

        // ================================================================== power loss
        [TestCase("nul")] [TestCase("empty")] [TestCase("half")] [TestCase("nul tail")]
        public void BeforeTheDataIsOnTheDisk_TheOldSaveStays(string how)
        {
            Disk().Save("sample", N(1)); Disk().Save("sample", N(2)); SaveAndLosePowerAt(SaveStep.TempWritten, 3); Damage(Tmp, how);
            Assert.AreEqual(2, Restart()); Assert.AreEqual(1, InFile(Bak), "the backup was not touched");
            Assert.IsTrue(Disk().Save("sample", N(4))); Assert.AreEqual(4, Restart()); Assert.AreEqual(2, InFile(Bak)); Assert.IsFalse(File.Exists(Tmp));
        }

        [TestCase(SaveStep.TempOnDisk)] [TestCase(SaveStep.OldBackupRemoved)] [TestCase(SaveStep.BackupMade)] [TestCase(SaveStep.Done)]
        public void AfterTheDataIsOnTheDisk_TheNewSaveIsLoaded_AndBecomesTheBackupOfTheNext(SaveStep step)
        {
            Disk().Save("sample", N(1)); Disk().Save("sample", N(2)); SaveAndLosePowerAt(step, 3);
            Assert.IsTrue(Disk().Exists("sample")); Assert.AreEqual(3, Restart());
            Assert.IsTrue(Disk().Save("sample", N(4))); Assert.AreEqual(4, Restart()); Assert.AreEqual(3, InFile(Bak), "the last good save"); Assert.IsFalse(File.Exists(Tmp));
        }

        [TestCase(SaveStep.OldBackupRemoved)] [TestCase(SaveStep.BackupMade)]
        public void AtEveryMoment_OneOlderSaveIsComplete_EvenIfTheNewOneIsLost(SaveStep step)
        {
            Disk().Save("sample", N(1)); Disk().Save("sample", N(2)); SaveAndLosePowerAt(step, 3); Damage(Tmp, "nul"); Assert.AreEqual(2, Restart());
        }

        [Test] public void TheVeryFirstSave_LostPower_LoadsNothing_OrTheWholeSave()
        {
            SaveAndLosePowerAt(SaveStep.TempWritten, 1); Damage(Tmp, "half"); Assert.IsFalse(Disk().Exists("sample")); Assert.IsFalse(Disk().TryLoad("sample", out Sample _));
            SaveAndLosePowerAt(SaveStep.TempOnDisk, 2); Assert.AreEqual(2, Restart());
        }

        // ================================================================== backup
        [TestCase("nul")] [TestCase("empty")] [TestCase("half")] [TestCase("nul tail")]
        public void ADamagedSave_LoadsTheBackup_AndNeverReplacesIt(string how)
        {
            Disk().Save("sample", N(1)); Disk().Save("sample", N(2)); Damage(Json, how); Assert.AreEqual(1, Restart());
            SaveAndLosePowerAt(SaveStep.TempWritten, 3); Damage(Tmp, "nul"); Assert.AreEqual(1, Restart(), "still the good backup");
            Assert.IsTrue(Disk().Save("sample", N(3))); Assert.AreEqual(3, Restart()); Assert.AreEqual(1, InFile(Bak), "the damaged file did not become the backup");
        }

        [Test] public void Both_Damaged_LoadsNothing_WithoutThrowing_AndSavingWorksAgain()
        {
            Disk().Save("sample", N(1)); Disk().Save("sample", N(2)); Damage(Json, "nul"); Damage(Bak, "nul"); Assert.IsFalse(Disk().TryLoad("sample", out Sample s)); Assert.IsNull(s); Assert.IsTrue(Disk().Save("sample", N(3))); Assert.AreEqual(3, Restart());
        }

        [Test] public void IsComplete_KnowsWholeAndBrokenTexts()
        {
            foreach (var good in new[] { "{}", " {\"a\":[1,{\"b\":\"}\\\"\"}]}\r\n", JsonUtility.ToJson(N(1), true) }) Assert.IsTrue(SaveService.IsComplete(good), good);
            foreach (var bad in new[] { null, "", "\0\0\0", "garbage", "{ \"a\": 1", "{\"a\":{}", "{} x", "{}\0", "{\"a\":\"x" }) Assert.IsFalse(SaveService.IsComplete(bad), bad);
        }

        // ================================================================== old saves
        [Test] public void SavesOfTheOldVersion_Load_AndKeepTheirValues()
        {
            Directory.CreateDirectory(_dir); void Old(string name, string text) => File.WriteAllText(Path.Combine(_dir, name), text);   // exactly how the old version wrote
            Old("settings.json", "{\n    \"version\": 1,\n    \"quality\": 1,\n    \"masterVolume\": 1.0,\n    \"musicVolume\": 0.800000011920929,\n    \"musicOn\": false,\n    \"steeringSensitivity\": 1.0\n}");
            Old("progress.json", JsonUtility.ToJson(new ProgressData { coins = 12450, highestUnlocked = 7 }, true)); Old("progress.json.bak", JsonUtility.ToJson(new ProgressData { coins = 12000 }, true));
            Old("country.json", "\0\0\0\0\0\0"); Old("country.json.bak", "{\n    \"code\": \"DE\"\n}");
            var settings = new GameSettingsService(Disk(), false); Assert.IsFalse(settings.MusicOn); Assert.AreEqual(0.8f, settings.MusicVolume, 0.0001f);
            var store = new ProgressStore(Disk()); Assert.AreEqual(12450, store.Coins); Assert.AreEqual(7, store.HighestUnlocked); Assert.AreEqual("DE", new CountryService(Disk()).CountryCode, "a file an earlier power cut damaged");
            store.AddCoins(50); Assert.AreEqual(12500, new ProgressStore(Disk()).Coins); File.Delete(Path.Combine(_dir, "progress.json")); Assert.AreEqual(12450, new ProgressStore(Disk()).Coins, "the old save is the backup now");
        }

        [Test] public void TheFormatDidNotChange_NoExtraFilesStay()
        {
            Disk().Save("sample", N(5)); Assert.AreEqual(JsonUtility.ToJson(N(5), true), File.ReadAllText(Json)); Assert.AreEqual((byte)'{', File.ReadAllBytes(Json)[0], "no byte order mark"); CollectionAssert.AreEqual(new[] { Json }, Directory.GetFiles(_dir));
        }

        // ================================================================== the worker
        [Test] public void Background_ASlowDisk_NeverHoldsUpTheGame_AndLoadingSeesTheNewestSave()
        {
            var s = Disk(true); s.Save("warm", N(0)); s.Flush(); s.Probe = at => { if (at == SaveStep.TempWritten) Thread.Sleep(300); }; int game = Thread.CurrentThread.ManagedThreadId, writer = 0; var old = s.Probe; s.Probe = at => { writer = Thread.CurrentThread.ManagedThreadId; old(at); };
            var w = Stopwatch.StartNew(); Assert.IsTrue(s.Save("sample", N(1))); Assert.IsTrue(s.Save("other", N(2))); Assert.IsTrue(s.Save("sample", N(3)));
            Assert.IsTrue(s.Exists("sample")); Assert.IsTrue(s.TryLoad("sample", out Sample now)); Assert.AreEqual(3, now.number); Assert.IsTrue(s.TryLoad("warm", out Sample warm)); Assert.AreEqual(0, warm.number); Assert.Less(w.ElapsedMilliseconds, 150, "three saves on a disk that needs 300 ms for each");
            Assert.IsTrue(s.Flush()); Assert.AreNotEqual(0, writer); Assert.AreNotEqual(game, writer); Assert.AreEqual(3, InFile(Json)); Assert.AreEqual(1, InFile(Bak)); Assert.AreEqual(2, InFile(Path.Combine(_dir, "other.json")));
        }

        [Test] public void Background_ADraggedSlider_WritesOnlyTheNewestValue()
        {
            var s = Disk(true); int writes = 0; s.Probe = at => { if (at == SaveStep.TempWritten) { Interlocked.Increment(ref writes); Thread.Sleep(50); } }; for (int i = 0; i < 200; i++) s.Save("sample", N(i)); Assert.IsTrue(s.Flush()); Assert.AreEqual(199, InFile(Json)); Assert.LessOrEqual(writes, 10);
        }

        [Test] public void Background_PauseAndQuit_WaitForTheDisk_AndLaterSavesAreWrittenAtOnce()
        {
            var s = Disk(true); s.Probe = at => { if (at == SaveStep.TempWritten) Thread.Sleep(100); }; var go = new GameObject("Guard"); try
            {
                var guard = go.AddComponent<SaveGuard>(); guard.Bind(s); void Call(string name, params object[] a) => typeof(SaveGuard).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(guard, a);
                s.Save("sample", N(1)); Call("OnApplicationPause", true); Assert.AreEqual(1, InFile(Json)); s.Save("sample", N(2)); Assert.AreEqual(2, InFile(Json), "paused: written at once");
                Call("OnApplicationPause", false); var w = Stopwatch.StartNew(); s.Save("sample", N(3)); Assert.Less(w.ElapsedMilliseconds, 80, "back in the game: the worker again"); Call("OnApplicationQuit"); Assert.AreEqual(3, InFile(Json));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test] public void Background_DeleteWhileASaveWaits_StaysDeleted()
        {
            var s = Disk(true); s.Probe = at => { if (at == SaveStep.TempWritten) Thread.Sleep(50); }; s.Save("sample", N(1)); s.Save("other", N(1)); s.Save("sample", N(2)); Assert.IsTrue(s.Delete("sample")); s.Flush(); Assert.IsFalse(s.Exists("sample")); Assert.IsFalse(File.Exists(Json) || File.Exists(Bak) || File.Exists(Tmp)); Assert.IsTrue(Disk().Exists("other"));
        }

        [Test] public void Background_ManySaves_KeepTheOrder_AndADiskErrorStopsNothing()
        {
            var s = Disk(true); int fail = 0; s.Probe = at => { if (at == SaveStep.TempWritten && Interlocked.Increment(ref fail) == 5) throw new IOException("disk"); };
            for (int i = 1; i <= 300; i++) { s.Save("k" + i % 3, N(i)); if (i % 7 == 0) { Assert.IsTrue(s.TryLoad("k" + i % 3, out Sample x)); Assert.AreEqual(i, x.number); } }
            Assert.IsTrue(s.Flush()); for (int k = 0; k < 3; k++) { Assert.IsTrue(Disk().TryLoad("k" + k, out Sample x)); Assert.AreEqual(k == 0 ? 300 : 297 + k, x.number); }
        }

        [Test] public void Direct_ReportsADiskError()
        {
            var s = Disk(); s.Probe = at => { if (at == SaveStep.TempWritten) throw new IOException("disk full"); }; Assert.IsFalse(s.Save("sample", N(1))); s.Probe = null; Assert.IsTrue(s.Save("sample", N(2)));
        }
    }
}
