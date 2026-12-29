using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Gameplay;
using RealDrive.Levels;
using RealDrive.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.Tests
{
    public class TurntableRotatorTests
    {
        static TurntableRotator Make() { var r = new TurntableRotator { ScreenWidth = 1000f }; r.Reset(0f); return r; }
        static void Run(TurntableRotator r, float seconds) { for (int i = 0; i < Mathf.RoundToInt(seconds * 60f); i++) r.Tick(1f / 60f); }

        [Test] public void SixtyPercentOfTheWidth_IsAFullTurn_RightIsPositive_NoClamp()
        {
            var r = Make(); r.OnPress(); r.OnDrag(600f); Assert.AreEqual(360f, r.Angle, 1e-3f);
            r.OnDrag(-900f); Assert.AreEqual(-180f, r.Angle, 1e-3f, "left is negative"); Assert.AreEqual(180f, r.DisplayAngle, 1e-3f);
            for (int i = 0; i < 5; i++) r.OnDrag(600f);
            Assert.AreEqual(1620f, r.Angle, 1e-2f, "several full turns"); Assert.AreEqual(180f, r.DisplayAngle, 1e-2f);
        }

        [Test] public void Inertia_KeepsTheReleaseSpeed_DecaysAndStops()
        {
            var r = Make(); r.OnPress();
            for (int i = 0; i < 10; i++) { r.OnDrag(10f); r.Tick(1f / 60f); }
            Assert.Greater(r.Velocity, 200f); r.OnRelease();
            float angle = r.Angle, speed = r.Velocity;
            Run(r, 0.25f);
            Assert.Greater(r.Angle, angle); Assert.AreEqual(speed * Mathf.Exp(-1f), r.Velocity, speed * 0.02f, "about 4 per second, exponential");
            Run(r, 2f); Assert.AreEqual(0f, r.Velocity);
        }

        [Test] public void FingerStoppedBeforeLifting_LeavesNoInertia()
        {
            var r = Make(); r.OnPress(); r.OnDrag(100f); r.Tick(1f / 60f); Run(r, 0.5f); r.OnRelease();
            Assert.Less(Mathf.Abs(r.Velocity), TurntableRotator.StopSpeed);
        }

        [Test] public void AutoRotate_OnlyAfterTheIdleDelay_AndTouchStopsIt()
        {
            var r = Make(); Run(r, 2.4f); Assert.AreEqual(0f, r.Angle); Assert.IsFalse(r.AutoRotating);
            Run(r, 1.1f); Assert.IsTrue(r.AutoRotating); Assert.AreEqual(12f, r.Angle, 0.5f, "about 12 degrees per second");
            r.OnPress(); float a = r.Angle; Run(r, 4f); Assert.AreEqual(a, r.Angle, "held: no turning"); Assert.IsFalse(r.AutoRotating);
            r.OnRelease(); Run(r, 2f); Assert.AreEqual(a, r.Angle); Run(r, 1f); Assert.Greater(r.Angle, a);
        }

        [Test] public void AutoRotate_WaitsForTheInertiaToEnd()
        {
            var r = Make(); r.OnPress(); r.OnDrag(200f); r.Tick(1f / 60f); r.OnRelease();
            for (int i = 0; i < 600; i++) { r.Tick(1f / 60f); if (r.AutoRotating) Assert.AreEqual(0f, r.Velocity); }
            Assert.IsTrue(r.AutoRotating);
        }

        [Test] public void VerticalOnlyDrag_DoesNothing()
        {
            var host = new GameObject("H", typeof(RectTransform)); var v = new GameObject("V").AddComponent<GarageCarViewer>();
            try
            {
                var area = host.AddComponent<CarDragArea>(); area.viewer = v;
                var e = new UnityEngine.EventSystems.PointerEventData(null) { pointerId = 1 };
                area.OnPointerDown(e); e.delta = new Vector2(0f, 500f); area.OnDrag(e);
                Assert.AreEqual(0f, v.Rotator.Angle);
                var second = new UnityEngine.EventSystems.PointerEventData(null) { pointerId = 2, delta = new Vector2(300f, 0f) };
                area.OnPointerDown(second); area.OnDrag(second); area.OnPointerUp(second);
                Assert.AreEqual(0f, v.Rotator.Angle, "a second finger is ignored"); Assert.IsTrue(area.Dragging);
                area.OnPointerUp(e); Assert.IsFalse(area.Dragging);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); UnityEngine.Object.DestroyImmediate(v.gameObject); }
        }
    }

    public class CarServiceTests
    {
        string _dir; CarCatalog _catalog;

        [SetUp] public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "rd_car_" + Guid.NewGuid().ToString("N"));
            _catalog = ScriptableObject.CreateInstance<CarCatalog>();
            Add("taxi", 0, true); Add("two", 5000, false); Add("three", 20000, false);
            _catalog.dailyGiftCarId = "three";
        }

        [TearDown] public void TearDown()
        {
            foreach (var c in _catalog.cars) UnityEngine.Object.DestroyImmediate(c);
            UnityEngine.Object.DestroyImmediate(_catalog);
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        void Add(string id, int price, bool owned) { var c = ScriptableObject.CreateInstance<CarInfo>(); c.id = id; c.price = price; c.ownedByDefault = owned; _catalog.cars.Add(c); }

        CarService Make(int coins = -1)
        {
            var save = new SaveService(_dir);
            if (coins >= 0) save.Save(ProgressStore.SaveKey, new ProgressData { coins = coins });
            return new CarService(_catalog, save, null);
        }

        [Test] public void Defaults_TaxiOwnedAndSelected()
        {
            var s = Make(); Assert.IsTrue(s.IsOwned("taxi")); Assert.IsFalse(s.IsOwned("two")); Assert.AreEqual("taxi", s.Selected); Assert.IsFalse(s.IsOwned("nope"));
        }

        [Test] public void Buy_WithEnoughCoins_SpendsOwnsAndSaves()
        {
            var s = Make(6000); int changes = 0; s.Changed += () => changes++;
            Assert.AreEqual(BuyResult.Bought, s.TryBuy("two")); Assert.AreEqual(1000, s.Coins); Assert.IsTrue(s.IsOwned("two")); Assert.AreEqual(1, changes);
            Assert.AreEqual("taxi", s.Selected, "buying does not select");
            var again = Make(); Assert.IsTrue(again.IsOwned("two")); Assert.AreEqual(1000, again.Coins);
            Assert.AreEqual(BuyResult.AlreadyOwned, again.TryBuy("two")); Assert.AreEqual(1000, again.Coins);
        }

        [Test] public void Buy_WithTooFewCoins_ChangesNothing()
        {
            var s = Make(4999); Assert.AreEqual(BuyResult.NotEnoughCoins, s.TryBuy("two")); Assert.AreEqual(4999, s.Coins); Assert.IsFalse(s.IsOwned("two"));
            Assert.AreEqual(BuyResult.UnknownCar, s.TryBuy("nope"));
        }

        [Test] public void Select_OnlyOwned_AndPersists()
        {
            var s = Make(6000); Assert.IsFalse(s.Select("two")); Assert.AreEqual("taxi", s.Selected);
            s.TryBuy("two"); Assert.IsTrue(s.Select("two")); Assert.AreEqual("two", Make().Selected);
            Assert.AreEqual("two", new ProgressStore(new SaveService(_dir)).SelectedCar, "what the car spawner reads");
        }

        [Test] public void DaySevenReward_GrantsTheGiftCar()
        {
            var save = new SaveService(_dir); var profiles = new ProfileService(save); profiles.Create("A", 0, out _); profiles.Select(1);
            Assert.IsFalse(new CarService(_catalog, save, profiles).IsOwned("three"));
            save.Save(DailyRewardService.KeyPrefix + 1, new DailyData { freeCarUnlocked = true });
            Assert.IsTrue(new CarService(_catalog, save, profiles).IsOwned("three"));
        }
    }

    public class GarageScreenTests
    {
        string _dir; GameObject _host, _viewerGo, _turntable;
        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_gar_" + Guid.NewGuid().ToString("N")); UIShimmer.ResetForTests(); MainMenuFlow.ResetToDefault(); }

        [TearDown] public void TearDown()
        {
            foreach (var g in new[] { _host, _viewerGo, _turntable }) if (g != null) UnityEngine.Object.DestroyImmediate(g);
            UIShimmer.ResetForTests();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        GarageScreen Make(FakeLoader loader, int coins = 12450, float w = 1920f, float h = 1080f)
        {
            var save = new SaveService(_dir); var profiles = new ProfileService(save);
            profiles.Create("ALEX", 2, out _); profiles.Select(1);
            save.Save(ProfileService.ProgressKey(1), new ProgressData { coins = coins });
            _host = new GameObject("H", typeof(RectTransform), typeof(Canvas));
            _host.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)_host.transform; rt.sizeDelta = new Vector2(w, h);
            _viewerGo = new GameObject("Viewer"); _turntable = new GameObject("Turntable");
            var viewer = _viewerGo.AddComponent<GarageCarViewer>(); viewer.turntable = _turntable.transform;
            var catalog = CarCatalog.Load();
            var s = GarageScreen.Build(UITheme.Load(), _host.transform, catalog);
            Canvas.ForceUpdateCanvases();
            s.Bind(new CarService(catalog, save, profiles), profiles, loader, viewer);
            return s;
        }

        static string Locked(GarageScreen s, int skip = 0) => s.Cars.Catalog.cars.Where(c => !s.Cars.IsOwned(c.id)).Skip(skip).First().id;

        [Test] public void Catalog_HasEveryPlayerCar_TaxiFirstAndOwned()
        {
            var c = CarCatalog.Load(); Assert.IsNotNull(c, "run Real Drive > UI > Build Garage Screen");
            var prefabs = Directory.GetFiles("Assets/_Project/Prefabs/PlayerCars", "*.prefab").Select(Path.GetFileNameWithoutExtension).ToList();
            CollectionAssert.AreEquivalent(prefabs, c.cars.Select(x => x.id).ToList());
            Assert.AreEqual("urban", c.cars[0].id); Assert.IsTrue(c.cars[0].ownedByDefault); Assert.AreEqual(1, c.cars.Count(x => x.ownedByDefault));
            foreach (var car in c.cars)
            {
                Assert.IsNotNull(car.previewPrefab, car.id); Assert.IsNotNull(car.thumbnail, car.id);
                Assert.AreEqual(car.id, car.previewPrefab.GetComponent<Vehicles.PlayerCarInfo>().modelId);
                if (!car.ownedByDefault) Assert.Greater(car.price, 0, car.id);
                foreach (var v in new[] { car.speed, car.power, car.handling, car.acceleration }) Assert.That(v, Is.InRange(0f, 1f));
            }
            Assert.IsNotNull(c.Get(c.dailyGiftCarId));
        }

        [Test] public void Buttons_LockedOwnedSelected()
        {
            var s = Make(new FakeLoader(), 1000000);
            Assert.AreEqual("urban", s.PreviewId);
            Assert.IsFalse(s.buyButton.gameObject.activeSelf); Assert.IsTrue(s.selectButton.gameObject.activeSelf); Assert.IsFalse(s.selectButton.Interactable); Assert.AreEqual("SELECTED", s.selectLabel.text);
            string id = Locked(s); s.cards.First(c => c.carId == id).button.Click();
            Assert.AreEqual(id, s.PreviewId); Assert.IsTrue(s.buyButton.gameObject.activeSelf); Assert.IsFalse(s.selectButton.gameObject.activeSelf);
            Assert.AreEqual("urban", s.Cars.Selected, "a tap only previews");
            var card = s.cards.First(c => c.carId == id);
            Assert.AreEqual(CarCardState.Locked, card.State); Assert.IsTrue(card.padlock.gameObject.activeSelf); Assert.AreEqual("LOCKED", card.locked.text);
            int before = s.Cars.Coins; s.buyButton.Click();
            Assert.AreEqual(before - s.Cars.Catalog.Get(id).price, s.Cars.Coins); Assert.AreEqual(s.Cars.Coins.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), s.coinsText.text);
            Assert.AreEqual("CAR UNLOCKED", s.toast.text.text); Assert.AreEqual(CarCardState.Owned, card.State);
            Assert.IsFalse(s.buyButton.gameObject.activeSelf); Assert.IsTrue(s.selectButton.Interactable); Assert.AreEqual("SELECT", s.selectLabel.text);
            s.selectButton.Click();
            Assert.AreEqual(id, s.Cars.Selected); Assert.AreEqual(CarCardState.Selected, card.State); Assert.AreEqual("SELECTED", s.selectLabel.text);
        }

        [Test] public void Buy_WithTooFewCoins_ShowsTheToast()
        {
            var s = Make(new FakeLoader(), 10); s.Preview(Locked(s));
            s.buyButton.Click();
            Assert.AreEqual("NOT ENOUGH COINS", s.toast.text.text); Assert.AreEqual(10, s.Cars.Coins); Assert.IsTrue(s.buyButton.gameObject.activeSelf);
        }

        [Test] public void OnePreviewCar_VisualOnly_AfterSwitching()
        {
            var s = Make(new FakeLoader());
            foreach (var car in s.Cars.Catalog.cars.Take(6).Concat(new[] { s.Cars.Catalog.cars[0] })) s.Preview(car.id);
            Assert.AreEqual(1, s.viewer.turntable.childCount);
            var p = s.viewer.Preview;
            Assert.AreEqual(0, p.GetComponentsInChildren<Rigidbody>(true).Length); Assert.AreEqual(0, p.GetComponentsInChildren<Collider>(true).Length, "no colliders, no WheelColliders");
            Assert.AreEqual(0, p.GetComponentsInChildren<MonoBehaviour>(true).Length, "no scripts"); Assert.AreEqual(0, p.GetComponentsInChildren<AudioSource>(true).Length);
            Assert.AreEqual(0, p.GetComponentsInChildren<Light>(true).Length);
            Assert.Greater(p.GetComponentsInChildren<MeshRenderer>(true).Length, 4, "body and wheel meshes");
            Assert.AreEqual(GarageCarViewer.StartAngle, s.viewer.Rotator.Angle);
        }

        [Test] public void EveryCar_StandsOnTheTurntable_WithAContactShadow()
        {
            var s = Make(new FakeLoader());
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            s.viewer.shadowMaterial = material; var spread = new System.Text.StringBuilder();
            try
            {
                foreach (var car in s.Cars.Catalog.cars)
                {
                    s.viewer.Clear(); s.viewer.Show(car, false);
                    var wheels = GarageCarViewer.WheelBounds(s.viewer.Preview); Assert.AreEqual(4, wheels.Count, car.id);
                    float top = s.viewer.turntable.position.y, lowest = wheels.Min(w => w.min.y), highest = wheels.Max(w => w.min.y);
                    Assert.AreEqual(top, lowest, 0.002f, car.id + " lowest wheel on the turntable");
                    Assert.Less(highest - top, 0.03f, car.id + " all four wheels touch");
                    Assert.IsNotNull(s.viewer.Preview.transform.Find("ContactShadow"), car.id);
                    var model = GarageCarViewer.BoundsOf(s.viewer.Preview.transform.Find("Model").gameObject);
                    Assert.Greater(model.min.y, top - 0.002f, car.id + " body above the floor");
                }
            }
            finally { s.viewer.Clear(); UnityEngine.Object.DestroyImmediate(material); }
        }

        [Test] public void SpecBars_AnimateToTheCarsStats()
        {
            var s = Make(new FakeLoader()); var car = s.Cars.Catalog.cars.Last();
            s.Preview(car.id); s.Tick(0.1f); Assert.Less(s.bars[0].rectTransform.anchorMax.x, car.speed);
            s.Tick(0.2f); Assert.AreEqual(car.speed, s.bars[0].rectTransform.anchorMax.x, 1e-4f); Assert.AreEqual(car.acceleration, s.bars[3].rectTransform.anchorMax.x, 1e-4f);
        }

        [Test] public void TopBar_Texts_ComingSoon_Back()
        {
            var l = new FakeLoader(); var s = Make(l);
            Assert.AreEqual("CAR SELECTION", s.titleText.text); Assert.AreEqual("ALEX", s.nameText.text); Assert.AreEqual("12,450", s.coinsText.text); StringAssert.StartsWith("LEVEL 1 | GEN:", s.levelText.text);
            s.plusButton.Click(); Assert.AreEqual("COMING SOON", s.toast.text.text); Assert.IsTrue(s.toast.IsShowing);
            foreach (var b in s.GetComponentsInChildren<UIButton>(true)) { Assert.AreNotEqual("Upgrade", b.name); Assert.AreNotEqual("Customization", b.name); }
            Assert.IsNull(l.Loaded);
            s.backButton.Click(); Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
            l.Loaded = null; Assert.IsTrue(s.OnBack()); Assert.AreEqual(SceneNames.Loading, l.Loaded);
        }

        [Test] public void Hook_OpensTheGarageScene()
        {
            var l = new FakeLoader(); Assert.IsTrue(MainMenuFlow.OnGarage(l));
            Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.Garage, LoadingFlow.Target);
        }

        [Test] public void NoAd_Shimmer_DragAreaBehind()
        {
            var s = Make(new FakeLoader(), 0); s.Preview(Locked(s)); s.Relayout();
            Assert.AreEqual(0, s.GetComponentsInChildren<AdSlot>(true).Length, "PROMPT_65: no ad in the Garage"); Assert.AreEqual(1, s.GetComponentsInChildren<UIShimmer>(true).Length); Assert.IsNotNull(s.buyButton.shimmer);
            Assert.AreEqual(0, s.dragArea.transform.GetSiblingIndex(), "behind everything");
        }

        [Test] public void Scene_Build_Spawner()
        {
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_Project/Scenes/Garage.unity"));
            Assert.IsTrue(EditorBuildSettings.scenes.Any(x => x.path.EndsWith("/Garage.unity") && x.enabled));
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/GarageScreen.prefab").GetComponent<GarageScreen>());
            Assert.IsTrue(GarageArt.Load().Complete);
            var go = new GameObject("Spawner");
            try
            {
                var sp = go.AddComponent<PlayerCarSpawner>();
                var cars = CarCatalog.Load().cars.Select(x => x.previewPrefab.GetComponent<Vehicles.VehicleController>()).ToArray();
                sp.ConfigureCars(cars, 0);
                Assert.AreEqual(3, sp.IndexOfCar(cars[3].GetComponent<Vehicles.PlayerCarInfo>().modelId));
                Assert.AreEqual(0, sp.IndexOfCar("")); Assert.AreEqual(0, sp.IndexOfCar("nope"));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
    }
}
