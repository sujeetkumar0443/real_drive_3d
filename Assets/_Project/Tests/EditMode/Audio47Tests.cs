using System;
using System.IO;
using NUnit.Framework;
using RealDrive.Audio;
using RealDrive.Core;
using RealDrive.UI;
using UnityEngine;

namespace RealDrive.Tests
{
    public class Audio47Tests
    {
        string _dir; GameObject _go; float _volume;

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_audio_" + Guid.NewGuid().ToString("N")); _volume = AudioListener.volume; }

        [TearDown] public void TearDown()
        {
            if (_go != null) UnityEngine.Object.DestroyImmediate(_go);
            AudioListener.volume = _volume; AudioListener.pause = false;
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        AudioManager Make(out GameSettingsService settings)
        {
            settings = new GameSettingsService(new SaveService(_dir), false);
            _go = new GameObject("Audio");
            var m = _go.AddComponent<AudioManager>(); m.Initialize(settings);
            return m;
        }

        AudioSource[] Sources() => _go.GetComponentsInChildren<AudioSource>();

        [Test] public void RevLayers_SumToOne_AndAtMostTwoAreHeard()
        {
            for (float rpm = 0f; rpm <= 8000f; rpm += 7f)
            {
                float sum = 0f, power = 0f; int active = 0;
                for (int i = 0; i < EngineRevMap.Layers; i++)
                {
                    float w = EngineRevMap.Weight(i, rpm), g = EngineRevMap.Gain(i, rpm), p = EngineRevMap.Pitch(i, rpm);
                    sum += w; power += g * g; if (w > 0f) active++;
                    Assert.That(p, Is.InRange(0.8f, 1.25f));
                }
                Assert.AreEqual(1f, sum, 1e-4f, "rpm " + rpm);
                Assert.AreEqual(1f, power, 1e-4f, "rpm " + rpm);
                Assert.LessOrEqual(active, 2, "rpm " + rpm);
            }
        }

        [Test] public void RevLayers_AreAtFullAndTruePitch_AtTheirOwnRpm()
        {
            float[] rpm = { 850f, 1800f, 3200f, 5200f };
            for (int i = 0; i < 4; i++) { Assert.AreEqual(1f, EngineRevMap.Gain(i, rpm[i]), 1e-4f); Assert.AreEqual(1f, EngineRevMap.Pitch(i, rpm[i]), 1e-4f); }
            Assert.Greater(EngineRevMap.Load(2, 1f), EngineRevMap.Load(2, 0f));
            Assert.AreEqual(0.75f, EngineRevMap.Load(0, 0f), 1e-4f);
        }

        [Test] public void Library_HasAClipForEverySound()
        {
            var lib = Resources.Load<SfxLibrary>(SfxLibrary.ResourceName);
            Assert.IsNotNull(lib, "run Real Drive > Audio > Set Up Sounds");
            foreach (SfxId id in Enum.GetValues(typeof(SfxId)))
            {
                Assert.IsNotNull(lib.Get(id), id.ToString());
                bool placeholder = id == SfxId.RoadWind || id == SfxId.GearShift || id == SfxId.Handbrake;
                Assert.AreEqual(placeholder, lib.Get(id).name.StartsWith("PLACEHOLDER"), id.ToString());
            }
        }

        [Test] public void SoundToggle_MutesEveryVoice_AtOnce()
        {
            var m = Make(out var settings);
            foreach (SfxId id in Enum.GetValues(typeof(SfxId))) m.PlaySfx(id);
            int loop = m.PlayLoop(SfxId.EngineIdle, 1f);
            Assert.That(Array.Exists(Sources(), s => s.volume > 0f));
            settings.SetSoundOn(false);
            foreach (var s in Sources()) Assert.AreEqual(0f, s.volume, s.name);
            m.PlaySfx(SfxId.Crash); m.SetLoop(loop, 1f, 1f); m.PlayLoop(SfxId.Skid, 1f);
            foreach (var s in Sources()) Assert.AreEqual(0f, s.volume, s.name);
            settings.SetSoundOn(true);
            Assert.That(Array.Exists(Sources(), s => s.volume > 0f));
        }

        [Test] public void VoicePool_NeverGrowsPastTwelve()
        {
            var m = Make(out _);
            for (int i = 0; i < 100; i++) { m.PlaySfx((SfxId)(i % 20)); m.PlayLoop(SfxId.Skid, 1f); m.PlayLoop(SfxId.EngineIdle, 1f, 1f, 1f); m.Tick(0.02f); }
            Assert.AreEqual(AudioManager.MaxVoices, Sources().Length);
        }

        [Test] public void FullPool_GivesUpTrafficBeforeTheEngine()
        {
            var m = Make(out _);
            var engine = new int[4]; for (int i = 0; i < 4; i++) engine[i] = m.PlayLoop((SfxId)i, 0.5f);
            var traffic = new int[8]; for (int i = 0; i < 8; i++) traffic[i] = m.PlayLoop(SfxId.EngineIdle, 0.3f, 1f, 1f);
            m.PlaySfx(SfxId.Crash);
            foreach (int h in engine) Assert.IsTrue(m.SetLoop(h, 0.5f, 1f));
            Assert.IsFalse(m.SetLoop(traffic[0], 0.3f, 1f), "the oldest traffic voice was taken");
        }

        [Test] public void Pause_FreezesGameplayVoices_AndTheEngineComesBackUp()
        {
            var m = Make(out _);
            int h = m.PlayLoop(SfxId.EngineIdle, 1f);
            float full = Array.Find(Sources(), s => s.clip != null).volume;
            m.SetPaused(true); Assert.IsTrue(AudioListener.pause); Assert.AreEqual(AudioManager.DuckedEngine, m.EngineDuck, 1e-4f);
            m.SetPaused(false); for (int i = 0; i < 100; i++) m.Tick(0.05f);
            Assert.IsTrue(m.SetLoop(h, 1f, 1f)); Assert.AreEqual(full, Array.Find(Sources(), s => s.clip != null).volume, 1e-4f);
            m.SetEngineDuck(true); for (int i = 0; i < 100; i++) m.Tick(0.05f);
            Assert.Less(Array.Find(Sources(), s => s.clip != null).volume, full);
        }

        [Test] public void DriveSession_StartsOnce_AndStopsItsLoops()
        {
            var m = Make(out _);
            m.BeginDrive(); m.BeginDrive();
            Assert.AreEqual(1, Array.FindAll(Sources(), s => s.clip != null && s.clip.name == "engine_start").Length);
            int h = m.PlayLoop(SfxId.Skid, 1f);
            m.EndDrive(); Assert.IsFalse(m.DriveActive); Assert.IsFalse(m.SetLoop(h, 1f, 1f));
        }

        [Test] public void EmptyMusicSlot_DoesNothing()
        {
            Make(out _);
            var music = _go.GetComponent<MusicPlayer>();
            music.Play(null); music.Tick(1f);
            Assert.AreEqual(AudioManager.MaxVoices, Sources().Length);
        }

        [Test] public void Skid_And_Impact_Rules()
        {
            Assert.IsTrue(CarSfxRules.Skidding(10f, 1f, 0f, 0f, 4));
            Assert.IsFalse(CarSfxRules.Skidding(5f, 1f, 0f, 0f, 4));
            Assert.IsTrue(CarSfxRules.Skidding(5f, 0f, 0f, 0.8f, 4));
            Assert.IsFalse(CarSfxRules.Skidding(20f, 1f, 0f, 1f, 0));
            Assert.Greater(CarSfxRules.ImpactVolume(8f), CarSfxRules.ImpactVolume(2f));
        }

        [Test] public void ButtonSound_ForButtonsAndTapPads_ErrorWhenDisabled()
        {
            _go = new GameObject("ui", typeof(RectTransform));
            var button = _go.AddComponent<UnityEngine.UI.Button>();
            var child = new GameObject("label"); child.transform.SetParent(_go.transform);
            Assert.IsTrue(UiClickSound.Clicks(child));
            button.interactable = false; Assert.IsTrue(UiClickSound.TryRole(child, out var sound)); Assert.AreEqual(SfxId.UiError, sound, "PROMPT_53: a disabled button makes the error sound");
            UnityEngine.Object.DestroyImmediate(button);
            var pad = _go.AddComponent<HudPad>(); Assert.IsFalse(UiClickSound.Clicks(child)); pad.tap = true; Assert.IsTrue(UiClickSound.Clicks(child));
        }
    }
}
