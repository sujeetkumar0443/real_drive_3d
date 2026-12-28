using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.Tests
{
    /// <summary>What keeps the gameplay HUD at two SetPass calls (it was 11 in Free Roam and 19 in a mission): shared atlas pages, no stencil mask, and every picture drawn before every text. Checked on the saved prefab, the one the game uses.</summary>
    public class HudDrawCostTests
    {
        GameObject _go; GameplayHud _hud;

        [SetUp] public void SetUp()
        {
            _go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/GameplayHud.prefab"));
            _hud = _go.GetComponent<GameplayHud>();
        }
        [TearDown] public void TearDown() { Object.DestroyImmediate(_go); }

        /// <summary>Graphics in draw order without the toast (a pop-up message that is normally hidden).</summary>
        List<Graphic> Drawn(bool includeHidden) => _go.GetComponentsInChildren<Graphic>(includeHidden).Where(g => g.enabled && !g.transform.IsChildOf(_hud.toast.transform)).ToList();

        [Test] public void EveryTextIsDrawnAfterEveryPicture_AcrossCanvases()
        {
            foreach (bool mission in new[] { false, true })
                foreach (ControlScheme scheme in new[] { ControlScheme.Buttons, ControlScheme.Tilt, ControlScheme.Wheel })
                {
                    _hud.SetMissionMode(mission); _hud.SetTarget(true, Vector3.zero, 100f, true, Vector3.zero); _hud.SetControlScheme(scheme);
                    var canvases = _go.GetComponentsInChildren<Canvas>(false).ToList();
                    int lastPicture = -1, firstText = int.MaxValue;
                    foreach (var g in Drawn(false))
                    {
                        int order = canvases.IndexOf(g.GetComponentInParent<Canvas>());   // nested canvases draw in hierarchy order
                        if (g is TMP_Text) firstText = Mathf.Min(firstText, order); else lastPicture = Mathf.Max(lastPicture, order);
                    }
                    Assert.Less(lastPicture, firstText, $"{scheme}, mission {mission}: a picture on or after a text canvas costs extra SetPass calls");
                }
        }

        [Test] public void NoMask_AndOneMaterialForPictures_OneForTexts()
        {
            Assert.IsEmpty(_go.GetComponentsInChildren<Mask>(true), "a stencil mask costs three SetPass calls");
            var all = Drawn(true);
            Assert.AreEqual(1, all.Where(g => !(g is TMP_Text)).Select(g => g.material).Distinct().Count(), "picture materials");
            Assert.AreEqual(1, all.OfType<TMP_Text>().Select(t => t.fontSharedMaterial != null ? t.fontSharedMaterial : t.font.material).Distinct().Count(), "text materials");
        }

        [Test] public void PicturesComeFromTheAtlasPages()
        {
            var own = Drawn(true).OfType<Image>().Where(i => i.sprite != null && !i.sprite.texture.name.StartsWith("hud_atlas_")).Select(i => i.name).ToArray();
            CollectionAssert.AreEquivalent(new[] { "Picture" }, own, "only the steering wheel keeps its own texture");
            foreach (var q in Drawn(true).OfType<HudQuads>()) Assert.AreEqual("hud_atlas_2", q.mainTexture.name, q.name);
            foreach (var i in _hud.minimap.GetComponentsInChildren<Image>(true).Append(_hud.gearBox)) Assert.AreEqual("hud_atlas_2", i.sprite.texture.name, i.name + ": map box and speedometer are one draw call");
            Assert.AreEqual("hud_atlas_0", _hud.speedShade.sprite.texture.name, "PROMPT_78: the dome lies under the indicator buttons, on their page");
            Assert.IsTrue(Drawn(true).OfType<Image>().Any(i => i.sprite != null && i.sprite.texture.name == "hud_atlas_0"));
        }

        [Test] public void AtlasCopies_HaveTheSizeBorderAndPivotOfTheirSources()
        {
            var art = GameplayHudArt.Load(); var lib = IconLibrary.Load(); Assert.IsNotEmpty(art.atlas);
            foreach (var s in new[] { art.pad, art.padBig, art.padShadow, art.pillDark, art.mapFrame, art.mapPlate, art.turnRight, art.mapCar, art.compassNeedle, art.speedDigits, art.speedBlock, art.speedShade, art.HornSprite, art.roundButton, lib.Sprite(IconId.MoodAngry), art.mapPinPickup, lib.Sprite(IconId.SteerLeft) })
            {
                var p = art.Packed(s); Assert.AreNotSame(s, p, s.name);
                Assert.AreEqual(s.rect.size, p.rect.size, s.name); Assert.AreEqual(s.border, p.border, s.name);
                Assert.AreEqual(s.pivot.x, p.pivot.x, 0.01f, s.name); Assert.AreEqual(s.pivot.y, p.pivot.y, 0.01f, s.name);
            }
        }

        [Test] public void TextsFollowTheirPictures_Visibility_AndNoPadHasAText()
        {
            _hud.SetMissionMode(true); _hud.SetTarget(true, Vector3.zero, 100f, true, Vector3.zero);
            foreach (var t in new[] { _hud.timerText, _hud.missionText, _hud.moodPercent, _hud.distanceText }) Assert.IsTrue(t.gameObject.activeInHierarchy, t.name);
            _hud.SetMissionMode(false);
            foreach (var t in new[] { _hud.timerText, _hud.missionText, _hud.moodPercent, _hud.distanceText }) Assert.IsFalse(t.gameObject.activeInHierarchy, t.name);
            Assert.IsTrue(_hud.coinsText.gameObject.activeInHierarchy); Assert.IsTrue(_hud.gearText.gameObject.activeInHierarchy); Assert.IsTrue(_hud.unitText.gameObject.activeInHierarchy);

            // PROMPT_57: the hand brake has only its icon, so no pad has a text that would have to follow it
            foreach (var pad in _go.GetComponentsInChildren<HudPad>(true)) Assert.IsEmpty(pad.GetComponentsInChildren<TMP_Text>(true), pad.name);
            Assert.IsFalse(_go.GetComponentsInChildren<TMP_Text>(true).Any(t => t.text.ToUpperInvariant().Contains("HAND BRAKE")));
        }
    }
}
