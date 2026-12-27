using UnityEngine;

namespace RealDrive.World
{
    /// <summary>Tunable numbers for the map generator (all lengths in metres).</summary>
    [CreateAssetMenu(fileName = "MapSettings", menuName = "Real Drive/Map Settings")]
    public sealed class MapSettings : ScriptableObject
    {
        [Header("Chunks")]
        [Min(50f)] public float chunkSize = 250f;

        [Header("Heights (relative to the grass plane at y = 0)")]
        public float dirtHeight = 0.02f;
        public float roadHeight = 0.04f;
        public float markingLift = 0.015f;
        public float curbHeight = 0.15f;
        public float curbSlope = 0.12f;      // horizontal run of the slanted curb face
        [Min(2f)] public float filletRadius = 6f;
        [Min(2f)] public float ribbonStep = 12f;

        [Header("Buildings")]
        [Min(18f)] public float lotSize = 30f;
        public float buildingSetback = 3.5f;   // clearance from the sidewalk edge
        public float floorHeight = 3.5f;
        [Range(0f, 1f)] public float lotFillCity = 0.92f;
        [Range(0f, 1f)] public float lotFillSuburb = 0.5f;

        [Header("Props")]
        public float lampSpacing = 36f;
        public float treeSpacing = 20f;
        [Min(0)] public int forestTreeCount = 700;
        public float lampHeight = 7.5f;

        [Header("Boundary")]
        public float hillInner = 470f;      // hill ring starts here (square half size)
        public float hillOuter = 640f;
        public float hillHeight = 38f;
        public float warnHalfSize = 455f;   // soft out-of-bounds warning starts here
        public float groundHalfSize = 1800f;

        [Header("Light limits")]
        [Min(0)] public int maxRealStreetLights = 6;
        public float streetLightRange = 22f;
    }
}
