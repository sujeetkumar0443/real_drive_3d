using System.Collections;
using RealDrive.Levels;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>PROMPT_44 developer check in play mode (flag Logs/rd_map_play.flag = stills44): starts level 13 and level 20 and saves the start view with the HUD.</summary>
    public sealed partial class MapDevRig
    {
        IEnumerator Stills44(PlayerCarSpawner spawner, Camera cam)
        {
            var manager = FindAnyObjectByType<LevelManager>();
            var catalog = LevelCatalog.Load();
            if (manager == null || catalog == null) { Log("FAILED: no LevelManager"); yield break; }
            var startAsset = QualitySettings.renderPipeline;
#if UNITY_EDITOR
            var mobile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            if (mobile != null) QualitySettings.renderPipeline = mobile;
#endif
            foreach (int n in new[] { 13, 20 })
            {
                manager.StartLevel(catalog.Find(LevelInfoCatalog.IdFor(n)));
                yield return new WaitForSeconds(6f);   // countdown, then traffic and the passenger are there
                // batch mode has no screen: the overlay canvases are drawn by the game camera for this one picture
                var moved = new System.Collections.Generic.List<Canvas>();
                foreach (var c in FindObjectsByType<Canvas>())
                    if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 0.5f; moved.Add(c); }
                yield return null; yield return null;
                SaveShot(cam, $"Logs/level44_{n}.png");
                foreach (var c in moved) c.renderMode = RenderMode.ScreenSpaceOverlay;
                Log($"level {n}: '{manager.CurrentLevel.title}', active {manager.Active}, job {(manager.Job != null ? manager.Job.Phase.ToString() : "none")}, car {spawner.Car.transform.position:0}");
            }
            System.IO.File.WriteAllText("Logs/level44_stills.txt", _log.ToString());
            QualitySettings.renderPipeline = startAsset;
        }
    }
}
