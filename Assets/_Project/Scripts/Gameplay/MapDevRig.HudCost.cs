using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RealDrive.Core;
using RealDrive.UI;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.Gameplay
{
    public partial class MapDevRig
    {
        /// <summary>
        /// PROMPT_53 follow-up, RD_HUDCOST=1: what the HUD itself costs. The HUD is drawn alone (its own camera, nothing else), so the numbers do not depend on traffic. For each scheme, with and without the mission parts:
        /// the total three times (shows the noise), then every graphic switched on one after the other in draw order with the draw calls / SetPass each one adds. Written to Logs/hud_cost.txt (or RD_HUDCOST_OUT); stills of the live HUD beside it.
        /// </summary>
        IEnumerator HudCost(GameplayHud hud, ProfilerRecorder dc, ProfilerRecorder sp, ProfilerRecorder tr)
        {
            if (Environment.GetEnvironmentVariable("RD_HUDCOST") != "1") yield break;
            string path = Environment.GetEnvironmentVariable("RD_HUDCOST_OUT"); if (string.IsNullOrEmpty(path)) path = "Logs/hud_cost.txt";
            if (File.Exists(path) && _hudCostDone) yield break;
            _hudCostDone = true;
            var sb = new StringBuilder("HUD drawn alone, editor play mode; dc = draw calls, sp = SetPass calls; 'empty' = the camera without the HUD\n");
            const int UiLayer = 5;
            var layers = new List<(GameObject, int)>();
            foreach (var t in hud.GetComponentsInChildren<Transform>(true)) { layers.Add((t.gameObject, t.gameObject.layer)); t.gameObject.layer = UiLayer; }
            var canvas = hud.rootCanvas; var mode = canvas.renderMode; float time = Time.timeScale; Time.timeScale = 0f; bool mission = hud.MissionMode;
            var go = new GameObject("HudCostCam"); var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.cullingMask = 1 << UiLayer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.35f, 0.4f, 0.45f, 1f);
            go.transform.position = new Vector3(0f, -5000f, 0f);
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var wide = new RenderTexture(2400, 1080, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 1f;
            int d = 0, s = 0, tri = 0;
            int Max3(ProfilerRecorder r) { int m = 0; for (int i = Mathf.Max(0, r.Count - 2); i < r.Count; i++) m = Mathf.Max(m, (int)r.GetSample(i).Value); return m; }
            IEnumerator Shot() { yield return null; Canvas.ForceUpdateCanvases(); cam.Render(); yield return null; d = Max3(dc); s = Max3(sp); tri = Max3(tr); }
            canvas.enabled = false; yield return null; yield return Shot(); yield return Shot(); int d0 = d, s0 = s; sb.AppendLine($"empty: dc {d0} sp {s0}"); canvas.enabled = true;
            foreach (bool m in new[] { false, true })
                foreach (ControlScheme scheme in new[] { ControlScheme.Buttons, ControlScheme.Tilt, ControlScheme.Wheel })
                {
                    hud.SetMissionMode(m); hud.SetControlScheme(scheme);
                    if (m) { hud.SetObjective("PICK UP THE PASSENGER"); hud.SetTimer(80f); hud.SetMood(82f, true); hud.SetTarget(true, Vector3.zero, 450f, true, Vector3.zero); }
                    for (int i = 0; i < 4; i++) yield return null;
                    hud.fit.Apply();
                    sb.AppendLine($"=== {(m ? "MISSION" : "FREE ROAM")} {(scheme == ControlScheme.Buttons ? "ARROWS" : scheme.ToString().ToUpperInvariant())}");
                    for (int i = 0; i < 3; i++) { yield return Shot(); sb.AppendLine($"total {i + 1}: dc {d - d0} sp {s - s0} tris {tri}"); }
                    string still = $"{Path.ChangeExtension(path, null)}_{(m ? "mission" : "free")}_{(scheme == ControlScheme.Buttons ? "arrows" : scheme.ToString().ToLowerInvariant())}";
                    void Save(RenderTexture from, string file) { var was = RenderTexture.active; RenderTexture.active = from; var shot = new Texture2D(from.width, from.height, TextureFormat.RGB24, false); shot.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0); RenderTexture.active = was; File.WriteAllBytes(file, shot.EncodeToPNG()); Destroy(shot); }
                    for (int turned = 0; turned < (scheme == ControlScheme.Wheel ? 2 : 1); turned++)
                    {
                        if (turned == 1) { hud.wheelPad.PointerDown(1, new Vector2(0f, 110f)); hud.wheelPad.PointerMove(1, new Vector2(95.26f, 55f)); hud.wheelPad.Step(1f); }
                        foreach (var (target, suffix) in new[] { (rt, ""), (wide, "_wide") })
                        {
                            cam.targetTexture = target; yield return null; yield return null; hud.fit.Apply(); yield return Shot(); Save(target, still + (turned == 1 ? "_turned" : "") + suffix + ".png");
                        }
                        if (turned == 1) { hud.wheelPad.PointerUp(1); hud.wheelPad.Step(1f); hud.wheelPad.Step(1f); }
                    }
                    cam.targetTexture = rt; yield return null; yield return null; hud.fit.Apply();
                    if (Environment.GetEnvironmentVariable("RD_HUDCOST_DETAIL") != "1") continue;
                    var on = new List<Graphic>(); foreach (var g in hud.GetComponentsInChildren<Graphic>(false)) if (g.enabled && g.canvas != null && g.canvas.enabled) on.Add(g);
                    foreach (var g in on) g.canvasRenderer.cull = true;
                    int pd = 0, ps = 0;
                    foreach (var g in on)
                    {
                        g.canvasRenderer.cull = false; yield return Shot();
                        var mat = g.canvasRenderer.materialCount > 0 ? g.canvasRenderer.GetMaterial(0) : null;
                        sb.AppendLine($"  dc {d - d0 - pd,3:+0;-0;0} sp {s - s0 - ps,3:+0;-0;0} | {(g.transform.parent != null ? g.transform.parent.name + "/" : "") + g.name,-34} | {(mat != null ? mat.name + " #" + mat.GetHashCode() : "none"),-44} | {(g.mainTexture != null ? g.mainTexture.name : "none")}");
                        pd = d - d0; ps = s - s0;
                    }
                }
            hud.SetTarget(false, Vector3.zero, 0f, true, Vector3.zero); hud.SetMissionMode(mission);
            foreach (var (g, l) in layers) g.layer = l;
            canvas.renderMode = mode; canvas.worldCamera = null; Time.timeScale = time; Destroy(go); rt.Release(); Destroy(rt); wide.Release(); Destroy(wide);
            File.WriteAllText(path, sb.ToString());
        }
        bool _hudCostDone;
    }
}
