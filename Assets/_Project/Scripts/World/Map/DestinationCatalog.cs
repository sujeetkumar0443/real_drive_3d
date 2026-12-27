using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    public enum DestinationKind { Landmark = 0, Pickup = 1 }

    /// <summary>One named place of the map: a landmark you can be taken to, or a named pickup stop. Positions are on the kerb-side lane of a road.</summary>
    [Serializable]
    public struct DestinationEntry
    {
        public string id;
        public string displayName;
        [Tooltip("Stable number of the place on the map (landmarks 1-6, pickups 101 and up).")] public int mapId;
        public DestinationKind kind;
        public District district;
        public LandmarkId landmark;
        [Tooltip("Centre of the drop-off / pickup zone (on the lane beside the building / kerb).")] public Vector3 drop;
        [Tooltip("Heading (yaw degrees) of the traffic in that lane.")] public float heading;
        public Vector3 buildingCenter;
        public int roadSegment;
    }

    /// <summary>
    /// Every named destination and pickup stop of the generated map (PROMPT_34). Written by the map generator next to the map (Resources/DestinationCatalog.asset) so the level
    /// builder, the minimap pins, the mission HUD and the tests all read the same positions. Plain data.
    /// </summary>
    [CreateAssetMenu(fileName = "DestinationCatalog", menuName = "Real Drive/Destination Catalog")]
    public sealed class DestinationCatalog : ScriptableObject
    {
        public const string ResourceName = "DestinationCatalog";
        public const float DropRingRadius = 6f;       // the painted ring on the ground is 12 m wide

        public DestinationEntry[] entries = new DestinationEntry[0];

        public static DestinationCatalog Load() => Resources.Load<DestinationCatalog>(RealDrive.Core.SceneNames.WorldAsset(ResourceName));

        public bool TryFind(string id, out DestinationEntry e)
        {
            foreach (var x in entries) if (x.id == id) { e = x; return true; }
            e = default; return false;
        }

        public IEnumerable<DestinationEntry> Landmarks { get { foreach (var x in entries) if (x.kind == DestinationKind.Landmark) yield return x; } }
        public IEnumerable<DestinationEntry> Pickups { get { foreach (var x in entries) if (x.kind == DestinationKind.Pickup) yield return x; } }

        public static DestinationEntry[] FromLayout(MapLayout layout)
        {
            var list = new List<DestinationEntry>();
            foreach (var d in layout.destinations) list.Add(Make(d, DestinationKind.Landmark));
            foreach (var d in layout.pickups) list.Add(Make(d, DestinationKind.Pickup));
            return list.ToArray();
        }

        static DestinationEntry Make(DestinationPlacement d, DestinationKind kind) => new DestinationEntry
        {
            id = d.id, displayName = d.displayName, mapId = d.mapId, kind = kind, district = d.district, landmark = d.landmark,
            drop = d.drop, heading = d.heading, buildingCenter = new Vector3(d.buildingCenter.x, 0f, d.buildingCenter.y), roadSegment = d.segment,
        };

        /// <summary>Stable hash of the entries (determinism test).</summary>
        public int ContentHash()
        {
            unchecked
            {
                int h = 41;
                foreach (var e in entries) { h = h * 31 + e.id.GetHashCode(); h = h * 31 + Mathf.RoundToInt(e.drop.x * 100f); h = h * 31 + Mathf.RoundToInt(e.drop.z * 100f); h = h * 31 + e.mapId; }
                return h;
            }
        }
    }
}
