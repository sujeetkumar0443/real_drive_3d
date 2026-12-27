using System;

namespace RealDrive.UI
{
    /// <summary>The kinds of place that have a round icon on the map (PROMPT_64). The order is the order of GameplayHudArt.mapPlaces.</summary>
    public enum MapPlaceKind { None = -1, Fuel = 0, Hospital, Hotel, Police, Clock, Fire, Bus, Train, Airport, Shop, School, Sight, Count }

    public static class MapPlaces
    {
        /// <summary>Kind of a place of the destination catalog by its id; None = no icon (works, depots, homes).</summary>
        public static MapPlaceKind KindOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return MapPlaceKind.None; if (id.StartsWith("fuel", StringComparison.Ordinal)) return MapPlaceKind.Fuel; if (id.StartsWith("bus_terminal", StringComparison.Ordinal)) return MapPlaceKind.Bus;
            switch (id)
            {
                case "hospital": return MapPlaceKind.Hospital; case "hotel": return MapPlaceKind.Hotel; case "police": return MapPlaceKind.Police; case "clock_tower": return MapPlaceKind.Clock; case "fire_station": return MapPlaceKind.Fire;
                case "railway": return MapPlaceKind.Train; case "airport": return MapPlaceKind.Airport; case "mall": case "market": case "electronics": return MapPlaceKind.Shop; case "school": return MapPlaceKind.School;
                case "stadium": case "monument": case "zoo": return MapPlaceKind.Sight; default: return MapPlaceKind.None;
            }
        }
    }
}