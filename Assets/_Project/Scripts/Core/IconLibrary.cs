using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>The named menu icons (AI-generated transparent PNGs supplied by the project owner, Assets/_Project/Art/Icons).</summary>
    public enum IconId
    {
        CarGarage, CoinBag, Cart, VideoCoins, Coin, Gear, Shield, Star, Gamepad,
        // Gameplay HUD (Art/Icons/Gameplay); Horn may be empty until icon_horn.png exists
        Accelerator, Brake, Handbrake, CameraSwitch, Headlights, IndicatorLeft, IndicatorRight, SteerLeft, SteerRight, Pause, RouteArrow,
        PinPickup, PinDropoff, MoodHappy, MoodNeutral, MoodAngry, Stopwatch, Horn
    }

    public static class IconIds
    {
        /// <summary>First gameplay HUD id; every id from here on lives in <see cref="IconLibrary.gameplay"/>.</summary>
        public const IconId FirstGameplay = IconId.Accelerator;
        public static bool IsGameplay(IconId id) => id >= FirstGameplay;
        public static int GameplayCount => (int)IconId.Horn - (int)FirstGameplay + 1;
        /// <summary>The PNG name (without extension) of a gameplay icon, or null for the older menu icons.</summary>
        public static string GameplayFile(IconId id)
        {
            switch (id)
            {
                case IconId.Accelerator: return "icon_accelerator"; case IconId.Brake: return "icon_brake"; case IconId.Handbrake: return "icon_handbrake";
                case IconId.CameraSwitch: return "icon_camera_switch"; case IconId.Headlights: return "icon_headlights"; case IconId.IndicatorLeft: return "icon_indicator_left";
                case IconId.IndicatorRight: return "icon_indicator_right"; case IconId.SteerLeft: return "icon_steer_left"; case IconId.SteerRight: return "icon_steer_right";
                case IconId.Pause: return "icon_pause";
                case IconId.RouteArrow: return "icon_route_arrow"; case IconId.PinPickup: return "icon_pin_pickup"; case IconId.PinDropoff: return "icon_pin_dropoff";
                case IconId.MoodHappy: return "icon_mood_happy"; case IconId.MoodNeutral: return "icon_mood_neutral"; case IconId.MoodAngry: return "icon_mood_angry";
                case IconId.Stopwatch: return "icon_stopwatch"; case IconId.Horn: return "icon_horn";
                default: return null;
            }
        }
    }

    /// <summary>
    /// One named Sprite slot per menu icon. Built by "Real Drive > UI > Build Menu Art" into Resources/IconLibrary.asset (the builder lives in the Editor assembly, this class has no editor code).
    /// Screens read their icons from here: <see cref="Get"/>.
    /// </summary>
    public sealed class IconLibrary : ScriptableObject
    {
        public const string ResourceName = "IconLibrary";

        public Sprite carGarage, coinBag, cart, videoCoins, coin, gear, shield, star, gamepad;
        [Tooltip("Gameplay HUD icons, index = IconId - IconIds.FirstGameplay.")] public Sprite[] gameplay = new Sprite[0];

        static IconLibrary _cached;
        public static IconLibrary Load() { if (_cached == null) _cached = Resources.Load<IconLibrary>(ResourceName); return _cached; }
        public static Sprite Get(IconId id) { var l = Load(); return l != null ? l.Sprite(id) : null; }

        public Sprite Sprite(IconId id)
        {
            switch (id)
            {
                case IconId.CarGarage: return carGarage;
                case IconId.CoinBag: return coinBag;
                case IconId.Cart: return cart;
                case IconId.VideoCoins: return videoCoins;
                case IconId.Coin: return coin;
                case IconId.Gear: return gear;
                case IconId.Shield: return shield;
                case IconId.Star: return star;
                case IconId.Gamepad: return gamepad;
                default:
                    if (!IconIds.IsGameplay(id)) return null;
                    int k = id - IconIds.FirstGameplay; return gameplay != null && k < gameplay.Length ? gameplay[k] : null;
            }
        }

        public void Set(IconId id, Sprite s)
        {
            switch (id)
            {
                case IconId.CarGarage: carGarage = s; break;
                case IconId.CoinBag: coinBag = s; break;
                case IconId.Cart: cart = s; break;
                case IconId.VideoCoins: videoCoins = s; break;
                case IconId.Coin: coin = s; break;
                case IconId.Gear: gear = s; break;
                case IconId.Shield: shield = s; break;
                case IconId.Star: star = s; break;
                case IconId.Gamepad: gamepad = s; break;
                default:
                    if (!IconIds.IsGameplay(id)) break;
                    int k = id - IconIds.FirstGameplay;
                    if (gameplay == null || gameplay.Length < IconIds.GameplayCount) System.Array.Resize(ref gameplay, IconIds.GameplayCount);
                    gameplay[k] = s; break;
            }
        }
    }
}
