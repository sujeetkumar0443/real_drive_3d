using System;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>Batch entry for PROMPT_34: generate the map (+ DestinationCatalog), rebuild the lane graph, traffic and crowd, rebuild the 12 levels. -executeMethod RealDrive.EditorTools.Map34Pipeline.RunAll</summary>
    public static class Map34Pipeline
    {
        public static void RunAll()
        {
            try
            {
                MapGeneratorTool.Run(7);
                TrafficSetup.Run();
                CrowdSetup.Run();                    // PROMPT_38: sidewalk paths and the "Crowd" object
                LevelBuilder.Build();
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("[RealDrive] Map34Pipeline failed: " + e); EditorApplication.Exit(1); }
        }
    }
}
