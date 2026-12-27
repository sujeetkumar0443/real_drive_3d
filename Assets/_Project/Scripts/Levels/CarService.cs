using System;
using RealDrive.Core;

namespace RealDrive.Levels
{
    public enum BuyResult { Bought, NotEnoughCoins, AlreadyOwned, UnknownCar }

    /// <summary>
    /// Owned and selected car of one driver profile, stored with that profile's coins (<see cref="ProgressData"/>), so a purchase takes the coins and grants the car in ONE save.
    /// The Day 7 daily reward grants <see cref="CarCatalog.dailyGiftCarId"/>.
    /// </summary>
    public sealed class CarService
    {
        readonly CarCatalog _catalog;
        readonly ProgressStore _store;
        readonly bool _gift;

        /// <summary>Raised after a purchase or a new selection.</summary>
        public event Action Changed;

        public CarService(CarCatalog catalog, ISaveService save, ProfileService profiles)
        {
            _catalog = catalog;
            _store = new ProgressStore(save, profiles != null ? profiles.CurrentProgressKey : ProgressStore.SaveKey);
            var daily = DailyRewardService.ForCurrent(profiles, save);
            _gift = daily != null && daily.FreeCarUnlocked;
        }

        public CarCatalog Catalog => _catalog;
        public int Coins => _store.Coins;
        public int Level => 1 + _store.CompletedLevels();

        public bool IsOwned(string id)
        {
            var c = _catalog.Get(id);
            if (c == null) return false;
            return c.ownedByDefault || _store.OwnsCar(id) || (_gift && id == _catalog.dailyGiftCarId);
        }

        /// <summary>The selected car id; the default car when nothing valid is saved.</summary>
        public string Selected
        {
            get
            {
                if (IsOwned(_store.SelectedCar)) return _store.SelectedCar;
                var d = _catalog.DefaultCar;
                return d != null ? d.id : "";
            }
        }

        /// <summary>Only an owned car can be selected.</summary>
        public bool Select(string id)
        {
            if (!IsOwned(id)) return false;
            _store.SetSelectedCar(id);
            Changed?.Invoke();
            return true;
        }

        public BuyResult TryBuy(string id)
        {
            var c = _catalog.Get(id);
            if (c == null) return BuyResult.UnknownCar;
            if (IsOwned(id)) return BuyResult.AlreadyOwned;
            if (!_store.TryBuyCar(id, c.price)) return BuyResult.NotEnoughCoins;
            Changed?.Invoke();
            return BuyResult.Bought;
        }
    }
}
