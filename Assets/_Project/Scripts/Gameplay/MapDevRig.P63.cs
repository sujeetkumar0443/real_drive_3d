using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Traffic;
using RealDrive.UI;
using RealDrive.World;
using Unity.Profiling;
using UnityEngine;

namespace RealDrive.Gameplay
{
    public partial class MapDevRig
    {
        static float F63(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        static T Private63<T>(object o, string field) where T : class => o.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(o) as T;

        /// <summary>A place `metres` before a point, back along the lanes that lead to it (straightest way in at a junction).</summary>
        static void Before63(LaneGraphData g, Vector3 target, float metres, out Vector3 p, out Vector3 dir)
        {
            LevelRoadCheck.Locate(g, target, 30f, out int id, out _); var l = g.lanes[id]; var q = new Vector2(target.x, target.z); float at = 0f, bd = float.MaxValue; for (float s = 0f; s <= l.Length; s += 0.25f) { float d = (l.PointAt(s) - q).sqrMagnitude; if (d < bd) { bd = d; at = s; } }
            float left = metres; for (int guard = 0; guard < 40 && left > at; guard++) { Lane back = null; float best = -2f; foreach (var o in g.lanes) if (o.next.Contains(l.id)) { float turn = Vector2.Dot(o.DirectionAt(0f), l.DirectionAt(0f)); if (turn > best) { best = turn; back = o; } } if (back == null) { left = at; break; } left -= at; l = back; at = l.Length; }
            at -= left; var v = l.PointAt(at); var h = l.DirectionAt(at); p = new Vector3(v.x, l.HeightAt(at), v.y); dir = new Vector3(h.x, 0f, h.y);
        }

        /// <summary>PROMPT_63, part "zones63": the box at every pick-up and drop-off of the 20 levels, once per place: size, slope, what stands in it (anything with a collider that is not the road, a moving car or a person), and a small picture for the contact sheet Logs/p63_zones.png.</summary>
        IEnumerator Zones63(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, TrafficManager tm, Action<string> put)
        {
            var manager = FindAnyObjectByType<LevelManager>(); var chase = FindAnyObjectByType<RealDrive.CameraSystem.ChaseCamera>(); manager.StartLevel(LevelCatalog.Load().Find(LevelInfoCatalog.IdFor(1))); yield return new WaitForSeconds(4.5f); tod.SetHours(12f); manager.enabled = false; if (chase != null) chase.enabled = false;
            var marker = Private63<MissionWorldMarker>(manager, "_worldMarker"); var net = FindAnyObjectByType<MapRoot>().Network; var seen = new System.Collections.Generic.Dictionary<string, string>(); var all = new System.Collections.Generic.List<(string who, Vector3 at, bool pick, float heading, string sign)>();
            for (int n = 1; n <= 20; n++) { var d = LevelCatalog.Load().Find(LevelInfoCatalog.IdFor(n)); for (int t = 0; t < d.trips.Length; t++) { var q = d.trips[t]; all.Add(($"{n}.{t + 1} pick-up {q.pickupId}", q.pickup, true, q.pickupHeading, "")); all.Add(($"{n}.{t + 1} drop-off {q.destinationName}", q.drop, false, 0f, q.destinationName)); } }
            const int W = 384, H = 216, Cols = 7; var places = all.GroupBy(q => $"{q.at.x:0.0},{q.at.z:0.0},{q.pick}").ToArray(); var sheet = new Texture2D(W * Cols, H * ((places.Length + Cols - 1) / Cols), TextureFormat.RGB24, false); var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32); int index = 0, blocked = 0;
            foreach (var group in places)
            {
                var q = group.First(); TaxiBox.Lane(tm.DrivingGraph, q.at, out float heading, out int seg); if (q.pick) heading = q.heading; var dir = Quaternion.Euler(0f, heading, 0f); spawner.Car.TeleportTo(q.at + dir * new Vector3(0f, 0.5f, -45f), dir); tm.ClearAll(); yield return new WaitForSeconds(0.6f); marker.Hide();
                marker.Show(new TaxiTarget { position = q.at, heading = heading, width = TaxiBox.WidthFor(net, seg), pickup = q.pick, sign = q.sign, footpath = RealDrive.Passengers.PassengerGeometry.SidewalkPoint(q.at, heading, RealDrive.Passengers.PassengerGeometry.KerbOffset(net, seg)) });
                marker.SetState(q.at, true, 0f); cam.transform.SetPositionAndRotation(marker.Centre + dir * new Vector3(0f, 6.5f, -11f), dir * Quaternion.Euler(28f, 0f, 0f)); yield return new WaitForSeconds(0.8f);
                var c = marker.Centre; var hits = Physics.OverlapBox(c + Vector3.up * 1.35f, new Vector3(marker.Size.x * 0.5f, 1.0f, marker.Size.y * 0.5f), dir, ~0, QueryTriggerInteraction.Ignore).Where(o => o.attachedRigidbody == null && !o.transform.IsChildOf(spawner.Car.transform)).Select(o => $"{o.transform.root.name}/{o.name} at {o.ClosestPointOnBounds(c + Vector3.up):0.0}").Distinct().ToArray(); if (hits.Length > 0) blocked++;
                float rise = Mathf.Max(Mathf.Max(marker.GroundLeft.x, marker.GroundLeft.y, marker.GroundLeft.z), Mathf.Max(marker.GroundRight.x, marker.GroundRight.y, marker.GroundRight.z)), fall = Mathf.Min(Mathf.Min(marker.GroundLeft.x, marker.GroundLeft.y, marker.GroundLeft.z), Mathf.Min(marker.GroundRight.x, marker.GroundRight.y, marker.GroundRight.z));
                put($"ZONE {index} | {string.Join(", ", group.Select(g => g.who))} | centre {c:0.00} heading {heading:0} width {marker.Size.x:0.00} road {(seg >= 0 ? net.WidthOf(seg) : 0f):0.0} | ground {fall:0.00} to {rise:0.00} | {(hits.Length == 0 ? "free" : "IN THE BOX: " + string.Join("; ", hits))}");
                cam.targetTexture = rt; cam.ResetAspect(); yield return null; yield return null; cam.Render(); var was = RenderTexture.active; RenderTexture.active = rt; sheet.ReadPixels(new Rect(0, 0, W, H), index % Cols * W, sheet.height - H * (index / Cols + 1)); RenderTexture.active = was; cam.targetTexture = null; index++;
            }
            sheet.Apply(); File.WriteAllBytes("Logs/p63_zones.png", sheet.EncodeToPNG()); put($"ZONES: {places.Length} places, something in the box at {blocked}"); Destroy(sheet); rt.Release(); Destroy(rt); if (chase != null) chase.enabled = true; manager.enabled = true;
        }

        /// <summary>
        /// PROMPT_63, part "p63" of mode city55: stills and render cost of the taxi target. Stages file RD_P63_STAGES, one line each: name | level | pick, drop or deck | metres before | hours | drive, hold or paused.
        /// hold = the car stands on the target until the boarding (or the drop-off stop) is about two thirds done; paused = boarding, then the car is 11 m further on; deck = the pickup is moved to the slope of the flyover (in memory only).
        /// Cost: draw calls, SetPass, triangles with the HUD in the three control schemes, and once more without the marker and the passenger's name. Stills Logs/{RD_P63_PREFIX}{name}_{hour}[_wide].png.
        /// </summary>
        IEnumerator Stages63(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, StreetLightingController lighting, TrafficManager tm, Action<string> put)
        {
            var hud = FindAnyObjectByType<GameplayHud>(FindObjectsInactive.Include); var canvas = hud.rootCanvas; var manager = FindAnyObjectByType<LevelManager>(); string prefix = Environment.GetEnvironmentVariable("RD_P63_PREFIX"); if (string.IsNullOrEmpty(prefix)) prefix = "p63_";
            foreach (var name in new[] { "_loader", "_progress" }) typeof(LevelManager).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(manager, null);
            var dc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 8); var sp = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", 8); var tr = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 8); int Max(ProfilerRecorder r) { int m = 0; for (int i = Mathf.Max(0, r.Count - 3); i < r.Count; i++) m = Mathf.Max(m, (int)r.GetSample(i).Value); return m; }
            var small = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); put("STAGE | hour | scheme | draw calls | SetPass | triangles | without marker and name: draw calls | SetPass | triangles"); int worstD = 0, worstS = 0, worstT = 0;
            foreach (var line in File.ReadAllLines(Environment.GetEnvironmentVariable("RD_P63_STAGES")))
            {
                var f = line.Split('|').Select(q => q.Trim()).ToArray(); if (f.Length < 6 || line.StartsWith("#")) continue;
                foreach (var hour in f[4].Split(','))
                {
                    var def = LevelCatalog.Load().Find(LevelInfoCatalog.IdFor(int.Parse(f[1])));
                    if (f[2] == "deck") { def = Instantiate(def); var g = tm.DrivingGraph; Lane deck = null; float at = 0f, most = 0f; foreach (var l in g.lanes) if (!l.isConnector) for (float s = 30f; s <= l.Length - 12f; s += 2f) if (l.HeightAt(s) > 3f && Mathf.Abs(l.SlopeAt(s)) > most) { most = Mathf.Abs(l.SlopeAt(s)); deck = l; at = s; } var q = deck.PointAt(at); var d = deck.DirectionAt(at); def.trips[0].pickup = new Vector3(q.x, deck.HeightAt(at), q.y); def.trips[0].pickupHeading = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg; def.trips[0].pickupId = ""; put($"  deck: {def.trips[0].pickup:0.0}, slope {deck.SlopeAt(at) * 100f:0.0} %"); }
                    manager.StartLevel(def); tod.SetHours(F63(hour)); yield return new WaitForSeconds(4.2f); var trip = manager.Job.Trip; bool drop = f[2] == "drop"; string state = f[5]; var car = spawner.Car; Vector3 p, dir;
                    void PutCar(Vector3 to, float metres) { Before63(tm.DrivingGraph, to, metres, out p, out dir); car.TeleportTo(p + Vector3.up * 0.35f, Quaternion.LookRotation(dir)); }
                    if (drop) { PutCar(trip.pickup, 0f); float until = Time.time + 25f; while (manager.Job.Phase != JobPhase.Riding && Time.time < until) yield return null; if (manager.Job.Phase != JobPhase.Riding) { put($"{f[0]}: FAILED, phase {manager.Job.Phase}"); continue; } }
                    var target = drop ? trip.drop : trip.pickup; PutCar(target, F63(f[3])); tm.ClearAll();
                    if (state == "drive") { float until = Time.time + 2.5f; while (Time.time < until) yield return null; }
                    else { float until = Time.time + 12f; while (Time.time < until && (drop ? manager.Job.StopHeld < 0.62f && manager.Job.Phase == JobPhase.Riding : manager.Job.BoardProgress < 0.62f && manager.Job.Phase != JobPhase.Riding)) yield return null; if (state == "paused") { car.TeleportTo(car.transform.position + car.transform.forward * 11f + Vector3.up * 0.3f, car.transform.rotation); until = Time.time + 1f; while (Time.time < until) yield return null; } }
                    float scale = Time.timeScale; Time.timeScale = 0f; if (lighting != null) lighting.Tick(1f, true); var mode = canvas.renderMode; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = cam.nearClipPlane + 0.5f; string when = hour.Replace('.', '_');
                    var hide = new System.Collections.Generic.List<Renderer>(); foreach (var m in FindObjectsByType<MissionWorldMarker>(FindObjectsSortMode.None)) hide.AddRange(m.GetComponentsInChildren<Renderer>()); foreach (var a in FindObjectsByType<RealDrive.Passengers.PassengerActor>(FindObjectsSortMode.None)) hide.AddRange(a.GetComponentsInChildren<MeshRenderer>());
                    bool quick = Environment.GetEnvironmentVariable("RD_P63_QUICK") == "1"; foreach (var scheme in quick ? new[] { ControlScheme.Wheel } : new[] { ControlScheme.Buttons, ControlScheme.Tilt, ControlScheme.Wheel })
                    {
                        hud.SetControlScheme(scheme); cam.targetTexture = small; cam.ResetAspect(); for (int i = 0; i < 4; i++) yield return null; Canvas.ForceUpdateCanvases(); hud.fit.Apply(); cam.enabled = false; var got = new int[6];
                        for (int k = 0; k < 2; k++)
                        {
                            foreach (var r in hide) if (r != null) r.forceRenderingOff = k == 1; yield return null; yield return null; RealDrive.Vehicles.CarLampBatcher.Current?.Flush(); if (tm.Instancer != null) tm.Instancer.Flush(); cam.Render(); yield return null; got[k * 3] = Max(dc); got[k * 3 + 1] = Max(sp); got[k * 3 + 2] = Max(tr);
                        }
                        foreach (var r in hide) if (r != null) r.forceRenderingOff = false; cam.enabled = true; put($"{f[0]} | {hour} | {scheme} | {got[0]} | {got[1]} | {got[2]} | {got[3]} | {got[4]} | {got[5]}"); worstD = Mathf.Max(worstD, got[0]); worstS = Mathf.Max(worstS, got[1]); worstT = Mathf.Max(worstT, got[2]);
                    }
                    foreach (int wide in quick ? new[] { 1920 } : new[] { 1920, 2400, 1440 })
                    {
                        if (wide == 1440 && state == "drive" && f[3] != "20") continue; var big = new RenderTexture(wide, 1080, 24, RenderTextureFormat.ARGB32); cam.targetTexture = big; cam.ResetAspect(); for (int i = 0; i < 4; i++) yield return null; Canvas.ForceUpdateCanvases(); hud.fit.Apply(); for (int i = 0; i < 2; i++) yield return null; cam.Render();
                        var was = RenderTexture.active; RenderTexture.active = big; var shot = new Texture2D(wide, 1080, TextureFormat.RGB24, false); shot.ReadPixels(new Rect(0, 0, wide, 1080), 0, 0); RenderTexture.active = was; File.WriteAllBytes($"Logs/{prefix}{f[0]}_{when}{(wide == 2400 ? "_wide" : wide == 1440 ? "_4x3" : "")}.png", shot.EncodeToPNG()); Destroy(shot); cam.targetTexture = null; big.Release(); Destroy(big);
                    }
                    put($"  {f[0]} {hour}: phase {manager.Job.Phase}, progress {manager.Job.BoardProgress:0.00}, paused {manager.Job.BoardingPaused}, stop held {manager.Job.StopHeld:0.00}, traffic {tm.ActiveCount}, car {car.transform.position:0.0}, target {target:0.0}");
                    canvas.renderMode = mode; canvas.worldCamera = null; Time.timeScale = scale; cam.targetTexture = null; cam.ResetAspect();
                }
            }
            put($"HIGHEST: draw calls {worstD} (250), SetPass {worstS} (40), triangles {worstT} (220000)"); dc.Dispose(); sp.Dispose(); tr.Dispose(); small.Release(); Destroy(small);
        }
    }
}