using System;
using System.IO;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_65: stills of all screens with the drawn test ads at their real size, and comparisons with the approved pictures. Batch, with graphics: -executeMethod RealDrive.EditorTools.AdsStills65.Batch</summary>
    public static class AdsStills65
    {
#if !RD_RELEASE
        static readonly (string name, int mode, string picture)[] Screens =
        {
            ("country", 9, "ad_1_country"), ("gender", 6, "ad_2_gender"), ("pause", 28, "ad_3_pause"), ("level_complete", 22, "ad_4_level_complete"), ("level_failed", 25, "ad_5_level_failed"),
            ("interstitial", 22, "ad_6_interstitial"), ("mode_selection", 18, "ad_7_select_mode"), ("level_selection", 19, "ad_8_select_level"), ("get_coins", 6000, "ad_9_get_coins")
        };

        public static void Batch()
        {
            var config = ScriptableObject.CreateInstance<AdsConfig>(); AdsService ads = null;
            try
            {
                foreach (var (name, mode, picture) in Screens)
                {
                    ads = new AdsService(config, new MockAdProvider(), null, null); Ads.Service = ads; ads.Begin(); for (int i = 0; i < 6; i++) ads.Tick(0.4f);   // all test ads loaded
                    Shot(name, mode, "", 1920, 1080, 393f); Shot(name, mode, "_2400", 2400, 1080, 393f);
                    if (name == "country" || name == "pause" || name == "level_complete") Shot(name, mode, "_4x3", 1440, 1080, 600f);
                    Shot(name, mode, "_360dp", 1920, 1080, 360f);
                    Compare($"Documentation/Art65/{picture}.jpg", $"Logs/p65_{name}.png", $"Logs/p65_compare_{name}.png"); ads.Dispose(); ads = null;
                }
                Ads.Service = null; UiStills.NoAds = true; UiStills.BeforeShot = canvas => { foreach (var f in canvas.GetComponentsInChildren<DesignFit>()) f.Apply(); Canvas.ForceUpdateCanvases(); };   // an APK while the IDs are empty
                foreach (var (name, mode, _) in Screens) if (name != "interstitial") UiStills.Render(mode, $"Logs/p65_{name}_noads.png", 1920, 1080);
                File.WriteAllText("Logs/p65_stills.txt", "OK");
            }
            catch (Exception e) { Debug.LogError("[Ads] stills failed: " + e); File.WriteAllText("Logs/p65_stills.txt", "FAILED: " + e); EditorApplication.Exit(1); }
            finally { UiStills.BeforeShot = null; UiStills.NoAds = false; ads?.Dispose(); Ads.Service = null; UnityEngine.Object.DestroyImmediate(config); }
        }

        static void Shot(string name, int mode, string suffix, int w, int h, float dp)
        {
            UiStills.BeforeShot = canvas =>
            {
                foreach (var f in canvas.GetComponentsInChildren<DesignFit>()) f.Apply(); Canvas.ForceUpdateCanvases(); foreach (var bg in canvas.GetComponentsInChildren<UIBackground>()) bg.Apply();
                if (name == "interstitial") { var full = TestAdArt.Build(canvas, AdFormat.Interstitial); MockAdProvider.CloseButton(full); return; }
                foreach (var slot in canvas.GetComponentsInChildren<AdSlot>())
                {
                    if (!slot.Compute(dp, out var c, out var s)) { Debug.Log($"[Ads] {name}{suffix}: the ad does not fit at {dp} dp"); continue; }
                    slot.ShowPlate(true); var place = UiFactory.CreateRect("Ad", canvas); place.anchorMin = c - s * 0.5f; place.anchorMax = c + s * 0.5f; place.offsetMin = place.offsetMax = Vector2.zero; TestAdArt.Build(place, slot.Format);
                }
            };
            UiStills.Render(mode, $"Logs/p65_{name}{suffix}.png", w, h);
        }

        /// <summary>Approved picture left, game right, both 960 wide.</summary>
        internal static void Compare(string left, string right, string output)
        {
            var a = new Texture2D(2, 2); a.LoadImage(File.ReadAllBytes(left)); var b = new Texture2D(2, 2); b.LoadImage(File.ReadAllBytes(right)); const int W = 960; int ha = Mathf.RoundToInt(W * a.height / (float)a.width), hb = Mathf.RoundToInt(W * b.height / (float)b.width), h = Mathf.Max(ha, hb);
            var all = new Texture2D(W * 2 + 12, h, TextureFormat.RGB24, false); all.SetPixels(new Color[all.width * h]); all.SetPixels(0, h - ha, W, ha, Small(a, W, ha)); all.SetPixels(W + 12, h - hb, W, hb, Small(b, W, hb)); all.Apply(); File.WriteAllBytes(output, all.EncodeToPNG());
            foreach (var t in new[] { a, b, all }) UnityEngine.Object.DestroyImmediate(t);
        }

        static Color[] Small(Texture2D t, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); Graphics.Blit(t, rt); var was = RenderTexture.active; RenderTexture.active = rt;
            var s = new Texture2D(w, h, TextureFormat.RGB24, false); s.ReadPixels(new Rect(0, 0, w, h), 0, 0); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt); var p = s.GetPixels(); UnityEngine.Object.DestroyImmediate(s); return p;
        }
#endif
    }
}
