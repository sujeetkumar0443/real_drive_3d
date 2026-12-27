using System;
using System.IO;
using NUnit.Framework;
using RealDrive.Core;
using UnityEngine;
using UnityEngine.TestTools;

namespace RealDrive.Tests
{
    public class SaveServiceTests
    {
        [Serializable] class Sample { public int number; public string text; public float[] values; }

        string _dir;
        SaveService _save;

        [SetUp] public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "rd_save_test_" + Guid.NewGuid().ToString("N"));
            _save = new SaveService(_dir);
        }

        [TearDown] public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        [Test] public void SaveThenLoad_RoundTrips()
        {
            Assert.IsTrue(_save.Save("sample", new Sample { number = 42, text = "hi", values = new[] { 1f, 2.5f } }));
            Assert.IsTrue(_save.TryLoad("sample", out Sample loaded));
            Assert.AreEqual(42, loaded.number);
            Assert.AreEqual("hi", loaded.text);
            CollectionAssert.AreEqual(new[] { 1f, 2.5f }, loaded.values);
        }

        [Test] public void Load_Missing_ReturnsFalse()
        {
            Assert.IsFalse(_save.TryLoad("nothing", out Sample loaded));
            Assert.IsNull(loaded);
            Assert.IsFalse(_save.Exists("nothing"));
        }

        [Test] public void Load_CorruptFile_ReturnsFalseWithoutThrowing()
        {
            _save.Save("sample", new Sample { number = 1 });
            File.WriteAllText(Path.Combine(_dir, "sample.json"), "{ not json");
            File.Delete(Path.Combine(_dir, "sample.json.bak"));
            LogAssert.ignoreFailingMessages = true;
            try { Assert.IsFalse(_save.TryLoad("sample", out Sample loaded)); Assert.IsNull(loaded); }
            finally { LogAssert.ignoreFailingMessages = false; }
        }

        [Test] public void Load_CorruptFile_FallsBackToBackup()
        {
            _save.Save("sample", new Sample { number = 1 });
            _save.Save("sample", new Sample { number = 2 }); // creates .bak with number = 1
            File.WriteAllText(Path.Combine(_dir, "sample.json"), "garbage");
            LogAssert.ignoreFailingMessages = true;
            try { Assert.IsTrue(_save.TryLoad("sample", out Sample loaded)); Assert.AreEqual(1, loaded.number); }
            finally { LogAssert.ignoreFailingMessages = false; }
        }

        [Test] public void Overwrite_ReplacesValue()
        {
            _save.Save("sample", new Sample { number = 1 });
            _save.Save("sample", new Sample { number = 2 });
            _save.TryLoad("sample", out Sample loaded);
            Assert.AreEqual(2, loaded.number);
        }

        [Test] public void InvalidKey_IsRejected()
        {
            LogAssert.ignoreFailingMessages = true;
            try
            {
                Assert.IsFalse(_save.Save("../evil", new Sample()));
                Assert.IsFalse(_save.Save("", new Sample()));
            }
            finally { LogAssert.ignoreFailingMessages = false; }
        }

        [Test] public void Delete_RemovesSave()
        {
            _save.Save("sample", new Sample { number = 3 });
            Assert.IsTrue(_save.Exists("sample"));
            Assert.IsTrue(_save.Delete("sample"));
            Assert.IsFalse(_save.Exists("sample"));
        }

        [Test] public void Save_UnwritableRoot_ReturnsFalse()
        {
            string file = Path.Combine(Path.GetTempPath(), "rd_blocker_" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(file, "x"); // a file where a directory is needed
            try
            {
                LogAssert.ignoreFailingMessages = true;
                var bad = new SaveService(Path.Combine(file, "sub"));
                Assert.IsFalse(bad.Save("sample", new Sample()));
            }
            finally { LogAssert.ignoreFailingMessages = false; File.Delete(file); }
        }
    }
}
