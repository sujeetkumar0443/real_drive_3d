using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>
    /// Sizes of real ads. An ad has a fixed size in dp (1 dp = 1/160 inch) and cannot be scaled, so on a phone that is 360 dp high the 300x250 square covers 900 x 750 units of the 1920x1080 layout, on 411 dp 788 x 657.
    /// Everything is a part (0..1) of the whole screen, so it is right with a camera cut-out and on every screen shape.
    /// </summary>
    public static class AdMath
    {
        /// <summary>The smallest phone the layout keeps room for.</summary>
        public const float SmallestDpHeight = 360f;

        /// <summary>Tests, stills and the Editor: screen height in dp. 0 on the phone = the real density.</summary>
        public static float DpHeightOverride;

        static float _density; static int _w, _h;

        public static Vector2 SizeDp(AdFormat f) => f == AdFormat.Banner ? new Vector2(320f, 50f) : new Vector2(300f, 250f);

        /// <summary>Height of the screen in dp.</summary>
        public static float DpHeight
        {
            get
            {
                if (DpHeightOverride > 0f) return DpHeightOverride;
#if UNITY_ANDROID && !UNITY_EDITOR
                if (_density <= 0f || _w != Screen.width || _h != Screen.height) { _w = Screen.width; _h = Screen.height; _density = ReadDensity(); }
                return Screen.height / _density;
#else
                return SmallestDpHeight;
#endif
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        /// <summary>Unity pixels per dp. Unity may render with fewer pixels than the screen has, so the density of the phone is scaled by the real size of the window.</summary>
        static float ReadDensity()
        {
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var res = activity.Call<AndroidJavaObject>("getResources"))
                using (var m = res.Call<AndroidJavaObject>("getDisplayMetrics"))
                using (var window = activity.Call<AndroidJavaObject>("getWindow"))
                using (var decor = window.Call<AndroidJavaObject>("getDecorView"))
                {
                    float density = m.Get<float>("density"); int real = decor.Call<int>("getHeight");
                    return density * (real > 0 ? Screen.height / (float)real : 1f);
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[Ads] Screen density: " + e.Message); return Mathf.Max(0.5f, Screen.dpi / 160f); }
        }
#endif

        /// <summary>Size of the ad as a part of the screen. `aspect` = width / height of the screen.</summary>
        public static Vector2 ScreenPart(AdFormat f, float dpHeight, float aspect)
        {
            var dp = SizeDp(f);
            return new Vector2(dp.x / (dpHeight * aspect), dp.y / dpHeight);
        }

        /// <summary>The ad fits into the plate (both as a part of the screen). `tolerance` covers rounding.</summary>
        public static bool Fits(Vector2 ad, Vector2 plate, float tolerance = 0.003f) => ad.x <= plate.x + tolerance && ad.y <= plate.y + tolerance;
    }
}
