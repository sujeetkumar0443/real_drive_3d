using System.IO;
using System.Text;
using RealDrive.Core;
using RealDrive.UI;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_62 Part C: stills of the real Country, New Driver and Gender screens with SKIP, as a new player sees them, and of EDIT on the profile screen (Logs/p62_c_*.png at 16:9, 20:9, 4:3), with the measured distances of SKIP (Logs/p62_c.txt).
    /// The approved demo picture Documentation/Art62/skip_demo.png was made by an earlier version (Logs/p62_backup) and is not written any more. Run by UiKitBuilder.BatchOptional62.
    /// </summary>
    public static class SkipDemo62
    {
        static readonly StringBuilder Report = new StringBuilder();
        static UIButton _skip; static RectTransform _root;

        public static void Run()
        {
            Report.Clear(); var names = new[] { "country", "name", "gender", "country_chosen", "profile", "edit", "edit_country", "edit_gender" };
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide"), (1440, 1080, "_4x3") })
                for (int i = 0; i < names.Length; i++) { Report.AppendLine(names[i] + " " + w + "x" + h); UiStills.Render(6200 + i, $"Logs/p62_c_{names[i]}{suffix}.png", w, h); }
            File.WriteAllText("Logs/p62_c.txt", Report.ToString());
        }

        public static void Build(UITheme t, Transform parent, int mode)
        {
            var save = new MemorySave(); var profiles = new ProfileService(save); var country = new CountryService(save); _skip = null; ProfileFlow.ResetToDefault();
            if (mode == 6202 || mode >= 6204)
            {
                country.Set("DE"); profiles.Country = country; profiles.Create("ALEX", 0, out _); profiles.Select(1);
                if (mode >= 6204) { profiles.SetLook(1, Gender.Female, 2); profiles.Create("COOLWOLF482", 2, out _); profiles.SetCountry(1, "US"); }
            }
            if (mode >= 6206) ProfileFlow.EditId = 1;
            if (mode == 6200 || mode == 6203 || mode == 6206)
            {
                var s = CountryScreen.Build(t, parent); s.Bind(country, profiles, null); if (mode == 6203) s.Select("AU"); _root = (RectTransform)s.transform; _skip = s.skipButton; Canvas.ForceUpdateCanvases(); s.fit.Apply();
            }
            else if (mode == 6202 || mode == 6207)
            {
                var s = GenderScreen.Build(t, parent); GenderFlow.OpenedFromCreate = mode == 6202; s.Bind(profiles, null); GenderFlow.OpenedFromCreate = false; _root = (RectTransform)s.transform; if (mode == 6202) _skip = s.skipButton;
            }
            else
            {
                var s = ProfileScreen.Build(t, parent); ProfileFlow.OpenedFromMenu = mode != 6201; s.Bind(profiles, save, null); _root = (RectTransform)s.transform;
                if (mode == 6201) { s.OpenCreate(); _skip = s.createDialog.skip; } else if (mode == 6205) s.OpenEdit(1);
            }
            ProfileFlow.ResetToDefault();
        }

        /// <summary>Distances in reference pixels between SKIP and every visible ad space and near button, measured on the laid-out screen.</summary>
        public static void Measure()
        {
            if (_skip == null) return;
            Canvas.ForceUpdateCanvases(); var a = Box((RectTransform)_skip.transform);
            Report.AppendLine($"  SKIP {a}  inside the screen: {_root.rect.Contains(a.min) && _root.rect.Contains(a.max)}");
            foreach (var ad in _root.GetComponentsInChildren<AdSlot>()) Report.AppendLine($"  {Gap(a, Box(ad.Rect)):0} px to ad {ad.type}");
            foreach (var b in _root.GetComponentsInChildren<UIButton>()) if (b != _skip && Gap(a, Box((RectTransform)b.transform)) < 150f) Report.AppendLine($"  {Gap(a, Box((RectTransform)b.transform)):0} px to button {b.name}");
        }

        static Rect Box(RectTransform r) { var c = new Vector3[4]; r.GetWorldCorners(c); Vector2 lo = _root.InverseTransformPoint(c[0]), hi = _root.InverseTransformPoint(c[2]); return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y); }
        static float Gap(Rect a, Rect b) { float x = Mathf.Max(a.xMin - b.xMax, b.xMin - a.xMax), y = Mathf.Max(a.yMin - b.yMax, b.yMin - a.yMax); return x > 0f && y > 0f ? Mathf.Sqrt(x * x + y * y) : Mathf.Max(x, y); }
    }
}