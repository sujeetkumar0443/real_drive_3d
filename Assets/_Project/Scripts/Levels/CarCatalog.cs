using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Levels
{
    /// <summary>All cars of the garage, in the order of the card strip. Built by "Real Drive > UI > Build Garage Screen" into Resources/CarCatalog.asset.</summary>
    public sealed class CarCatalog : ScriptableObject
    {
        public const string ResourceName = "CarCatalog";
        public List<CarInfo> cars = new List<CarInfo>();
        [Tooltip("The car the Day 7 daily reward gives for free.")] public string dailyGiftCarId = "";

        public static CarCatalog Load() => Resources.Load<CarCatalog>(ResourceName);

        public CarInfo Get(string id)
        {
            foreach (var c in cars) if (c != null && c.id == id) return c;
            return null;
        }

        /// <summary>The first car that is owned by default (else the first car).</summary>
        public CarInfo DefaultCar
        {
            get
            {
                foreach (var c in cars) if (c != null && c.ownedByDefault) return c;
                return cars.Count > 0 ? cars[0] : null;
            }
        }
    }
}
