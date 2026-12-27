using System;
using System.IO;
using NUnit.Framework;
using RealDrive.Core;

namespace RealDrive.Tests
{
    public class SettingsServiceTests
    {
        string _dir;

        [SetUp] public void SetUp() => _dir = Path.Combine(Path.GetTempPath(), "rd_settings_test_" + Guid.NewGuid().ToString("N"));
        [TearDown] public void TearDown() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

        [Test] public void Defaults_WhenNothingSaved()
        {
            var s = new GameSettingsService(new SaveService(_dir), false);
            Assert.AreEqual(QualityPreset.Medium, s.Quality);
            Assert.AreEqual(1f, s.MasterVolume);
            Assert.AreEqual(60, s.TargetFrameRate);
        }

        [Test] public void Settings_PersistAcrossInstances()
        {
            var save = new SaveService(_dir);
            var a = new GameSettingsService(save, false);
            a.SetQuality(QualityPreset.High);
            a.SetMasterVolume(0.25f);
            a.SetMusicVolume(0.5f);
            a.SetSfxVolume(0.75f);

            var b = new GameSettingsService(new SaveService(_dir), false); // simulates a restart
            Assert.AreEqual(QualityPreset.High, b.Quality);
            Assert.AreEqual(0.25f, b.MasterVolume, 1e-5f);
            Assert.AreEqual(0.5f, b.MusicVolume, 1e-5f);
            Assert.AreEqual(0.75f, b.SfxVolume, 1e-5f);
        }

        [Test] public void Volumes_AreClamped()
        {
            var s = new GameSettingsService(new SaveService(_dir), false);
            s.SetMasterVolume(5f);
            Assert.AreEqual(1f, s.MasterVolume);
            s.SetSfxVolume(-2f);
            Assert.AreEqual(0f, s.SfxVolume);
        }

        [Test] public void Changed_IsRaised()
        {
            var s = new GameSettingsService(new SaveService(_dir), false);
            int n = 0;
            s.Changed += () => n++;
            s.SetQuality(QualityPreset.Low);
            Assert.AreEqual(1, n);
        }
    }
}
