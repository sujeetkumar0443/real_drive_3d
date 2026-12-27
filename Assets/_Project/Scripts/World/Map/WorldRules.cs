using UnityEngine;

namespace RealDrive.World
{
    /// <summary>What a hand-made world says about a ground point. The generated map answers the same questions with its own maths (DistrictMap, MapTerrain).</summary>
    public interface IWorldRules
    {
        District DistrictAt(Vector2 p);
        /// <summary>Ground point (x, z) closer than `margin` metres to open water.</summary>
        bool NearWater(Vector2 p, float margin);
        /// <summary>A car at this position is in the sea and has to be returned.</summary>
        bool DeepWater(Vector3 p);
    }

    /// <summary>PROMPT_55: the rules of the loaded world. Null (always, in World_Test) = the generated map.</summary>
    public static class WorldRules
    {
        public static IWorldRules Active;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { Active = null; }
    }
}
