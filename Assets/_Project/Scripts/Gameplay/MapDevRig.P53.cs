using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RealDrive.Core;
using RealDrive.UI;
using RealDrive.World;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RealDrive.Gameplay
{
    public partial class MapDevRig
    {
        /// <summary>PROMPT_53, RD_CONTROLS=1: the measured view again with the game frozen, without the HUD and with the HUD in each control scheme (drawn into the same camera, so it is counted). Stills: Logs/p53_perf_*.png.</summary>
        IEnumerator Compare53(StringBuilder sb, string label, Camera cam, RenderTexture rt, PropInstancer instancer, ProfilerRecorder dc, ProfilerRecorder sp, ProfilerRecorder tr)
        {
            if (Environment.GetEnvironmentVariable("RD_CONTROLS") != "1") yield break;
            var hud = FindAnyObjectByType<GameplayHud>();
            if (hud == null || hud.rootCanvas == null) { sb.AppendLine("CONTROLS: no gameplay HUD in the scene"); yield break; }
            yield return HudCost(hud, dc, sp, tr);
            var canvas = hud.rootCanvas;
            var mode = canvas.renderMode; float scale = Time.timeScale; Time.timeScale = 0f;
            int Last3(ProfilerRecorder r) { int m = 0; for (int i = Mathf.Max(0, r.Count - 3); i < r.Count; i++) m = Mathf.Max(m, (int)r.GetSample(i).Value); return m; }
            var names = new[] { "no HUD", "ARROWS", "TILT", "WHEEL", "ARROWS MISSION", "TILT MISSION", "WHEEL MISSION" };   // MISSION = with the taxi level parts (banner, passenger card, timer, route arrow)
            bool mission = hud.MissionMode;
            for (int k = 0; k < names.Length; k++)
            {
                canvas.enabled = k > 0;
                cam.targetTexture = rt;
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = cam.nearClipPlane + 0.5f;
                if (k > 0) { hud.SetControlScheme((ControlScheme)((k - 1) % 3)); hud.SetMissionMode(k > 3); }
                if (k > 3) { hud.SetObjective("PICK UP THE PASSENGER"); hud.SetTimer(80f); hud.SetMood(82f, true); hud.SetTarget(true, Vector3.zero, 450f, true, Vector3.zero); }
                for (int i = 0; i < 5; i++) yield return null;
                Canvas.ForceUpdateCanvases(); hud.fit.Apply();
                if (instancer != null) instancer.Draw(cam);
                { var ti = RealDrive.Traffic.TrafficManager.Instance; RealDrive.Vehicles.CarLampBatcher.Current?.Flush(); if (ti != null && ti.Instancer != null) ti.Instancer.Flush(); }
                cam.Render();
                yield return null;
                sb.AppendLine($"CONTROLS {label} | {names[k]}: dc {Last3(dc)} sp {Last3(sp)} tris {Last3(tr)}");
                if (k > 0)
                {
                    var was = RenderTexture.active; RenderTexture.active = rt;
                    var shot = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); shot.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    File.WriteAllBytes($"Logs/p53_perf_{label.Split(' ')[0]}_{names[k].ToLowerInvariant().Replace(' ', '_')}.png", shot.EncodeToPNG());
                    RenderTexture.active = was; Destroy(shot);
                }
                cam.targetTexture = null;
            }
            hud.SetTarget(false, Vector3.zero, 0f, true, Vector3.zero); hud.SetMissionMode(mission);
            canvas.enabled = true; canvas.renderMode = mode; canvas.worldCamera = null; Time.timeScale = scale;
            // does a touch really reach the new controls (the wheel is on its own nested canvas)? The pedal is the control sample.
            foreach (var (scheme, target) in new[] { (ControlScheme.Wheel, (Component)hud.wheelPad), (ControlScheme.Tilt, hud.recalibratePad), (ControlScheme.Wheel, hud.acceleratorPad) })
            {
                hud.SetControlScheme(scheme);
                for (int i = 0; i < 3; i++) yield return null;
                Canvas.ForceUpdateCanvases();
                var rect = (RectTransform)target.transform;
                var data = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)) };
                var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(data, hits);
                var handler = hits.Count > 0 ? ExecuteEvents.GetEventHandler<IPointerDownHandler>(hits[0].gameObject) : null;
                sb.AppendLine($"TOUCH {label} | {target.name}: {(handler == target.gameObject ? "reaches it" : "NOT reached, top hit " + (handler != null ? handler.name : "nothing"))}");
            }
        }
    }
}
