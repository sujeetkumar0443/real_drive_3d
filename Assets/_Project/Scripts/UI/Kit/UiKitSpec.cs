using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>Names, sizes and 9-slice borders of every generated kit sprite (shared by the editor builder and the tests). Sizes are final pixels (drawn at 2x of the 1920x1080 layout size). Border = (left, bottom, right, top).</summary>
    public static class UiKitSpec
    {
        public const string Folder = "Assets/_Project/Art/UI/Kit";

        public struct Entry { public string name; public int w, h; public Vector4 border; public Entry(string n, int w, int h, Vector4 b) { name = n; this.w = w; this.h = h; border = b; } }

        public static readonly string[] Variants = { "green", "orange", "yellow", "blue", "red" };
        public static readonly string[] States = { "normal", "pressed", "disabled" };
        public static readonly string[] IconNames = { "coin", "star", "lock", "back", "settings", "garage", "play", "pause", "home", "retry", "next", "gift", "store", "shop", "sound", "car", "plus", "trash", "person", "close", "check" };

        public static readonly string[] PortraitNames = { "portrait_jacket_m", "portrait_skin_m", "portrait_hair_m", "portrait_jacket_f", "portrait_skin_f", "portrait_hair_f" };

        public static List<Entry> All()
        {
            var l = new List<Entry>();
            foreach (var v in Variants) foreach (var s in States) l.Add(new Entry($"btn_{v}_{s}", 256, 112, new Vector4(56, 50, 56, 50)));
            foreach (var s in States) l.Add(new Entry($"btn_square_red_{s}", 112, 112, new Vector4(30, 30, 30, 30)));
            l.Add(new Entry("rounded_rect", 128, 128, new Vector4(40, 40, 40, 40)));
            l.Add(new Entry("panel", 256, 256, new Vector4(64, 64, 64, 64)));
            l.Add(new Entry("card_frame", 256, 320, new Vector4(64, 64, 64, 64)));
            l.Add(new Entry("card_frame_selected", 256, 320, new Vector4(64, 64, 64, 64)));
            l.Add(new Entry("tag", 192, 64, new Vector4(36, 20, 36, 20)));
            l.Add(new Entry("slider_track", 128, 32, new Vector4(16, 8, 16, 8)));
            l.Add(new Entry("slider_fill", 128, 32, new Vector4(16, 8, 16, 8)));
            l.Add(new Entry("slider_handle", 64, 64, Vector4.zero));
            l.Add(new Entry("selector_off", 96, 64, new Vector4(24, 20, 24, 20)));
            l.Add(new Entry("selector_on", 96, 64, new Vector4(24, 20, 24, 20)));
            l.Add(new Entry("progress_track", 128, 24, new Vector4(12, 8, 12, 8)));
            l.Add(new Entry("progress_fill", 128, 24, new Vector4(12, 8, 12, 8)));
            l.Add(new Entry("topbar_band", 64, 128, new Vector4(0, 14, 0, 0)));
            l.Add(new Entry("coin_pill", 192, 64, new Vector4(28, 24, 28, 24)));
            l.Add(new Entry("plus_button", 64, 64, Vector4.zero));
            l.Add(new Entry("avatar_frame", 96, 96, Vector4.zero));
            l.Add(new Entry("glow", 128, 128, Vector4.zero));
            l.Add(new Entry("light_streak", 256, 64, Vector4.zero));
            l.Add(new Entry("circle", 128, 128, Vector4.zero));
            foreach (var n in PortraitNames) l.Add(new Entry(n, 256, 256, Vector4.zero));
            l.Add(new Entry("shimmer_streak", 128, 112, Vector4.zero));
            l.Add(new Entry("bg_gradient", 64, 256, Vector4.zero));
            foreach (var n in IconNames) l.Add(new Entry("icon_" + n, 64, 64, Vector4.zero));
            return l;
        }
    }
}
