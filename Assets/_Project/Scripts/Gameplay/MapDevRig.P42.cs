using System.Collections;
using System.Text;
using RealDrive.Core;
using RealDrive.UI;
using RealDrive.World;
using RealDrive.Vehicles;
using RealDrive.Passengers;
using RealDrive.Levels;
using RealDrive.CameraSystem;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>PROMPT_42 developer checks in play mode (flag Logs/rd_map_play.flag = drive42).</summary>
    public sealed partial class MapDevRig
    {
        /// <summary>Stills of the traffic lights and street lamps into Logs/signal42_*.png and Logs/lamp42_*.png.</summary>
        IEnumerator Stills42(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, ChaseCamera chase, MapLodController lod, PropInstancer instancer, StreetLightingController lighting, RealDrive.Traffic.TrafficManager tm)
        {
            var startAsset = QualitySettings.renderPipeline;
#if UNITY_EDITOR
            var mobile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            if (mobile != null) QualitySettings.renderPipeline = mobile;
#endif
            var car = spawner.Car; var rb = car.GetComponent<Rigidbody>(); if (rb != null) rb.isKinematic = true;
            if (chase != null) chase.enabled = false;
            var minimap = FindAnyObjectByType<HudMinimap>(); if (minimap != null) minimap.enabled = false;
            var junction = SignalJunctionCentre();
            // the approach of that junction whose cars drive towards +Z (the mast faces -Z)
            Transform mast = null; float best = float.MaxValue;
            foreach (Transform j in GameObject.Find("SignalHeads").transform)
            foreach (Transform t in j)
            {
                if (!t.name.StartsWith("Approach_")) continue;
                float d = (t.position - junction).sqrMagnitude;
                if (t.forward.z < -0.9f && d < best) { best = d; mast = t; }
            }

            IEnumerator Shot(string name, float hour, Vector3 pos, Vector3 look, float fov, RealDrive.Traffic.SignalColour? force, float wait)
            {
                if (tod != null) tod.SetHours(hour);
                if (lighting != null) lighting.Tick(1f, true);
                cam.enabled = false; cam.transform.position = pos; cam.transform.LookAt(look); cam.fieldOfView = fov;
                car.TeleportTo(new Vector3(pos.x, 0.6f, pos.z), Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f));
                if (wait > 1f && tm != null) tm.ClearAll();
                yield return new WaitForSeconds(wait);
                if (lighting != null) lighting.Tick(1f, true);
                if (force.HasValue && tm != null) tm.ForceSignals(force.Value);
                if (lod != null) ApplyMapLod(lod, cam);
                yield return null;
                if (instancer != null) instancer.Draw(cam);
                if (tm != null && tm.Instancer != null) tm.Instancer.Flush();
                SaveShot(cam, $"Logs/{name}.png");
            }

            if (mast != null)
            {
                Vector3 P(float x, float y, float z) => mast.TransformPoint(new Vector3(x, y, z));
                foreach (var (suffix, colour) in new[] { ("red", RealDrive.Traffic.SignalColour.Red), ("yellow", RealDrive.Traffic.SignalColour.Yellow), ("green", RealDrive.Traffic.SignalColour.Green) })
                    yield return Shot("signal42_closeup_" + suffix, 12f, P(1.6f, 3.6f, 9.5f), P(2.2f, 3.5f, 0f), 52f, colour, 0.5f);
                yield return Shot("signal42_head_detail", 12f, P(2.7f, 4.7f, 3.4f), P(3.6f, 5.65f, 0f), 40f, RealDrive.Traffic.SignalColour.Red, 0.5f);
                yield return Shot("signal42_night_green", 23f, P(1.6f, 3.6f, 9.5f), P(2.2f, 3.5f, 0f), 52f, RealDrive.Traffic.SignalColour.Green, 1.5f);
            }
            var v = JunctionView();
            yield return Shot("signal42_junction_day", 12f, v.pos, v.target, v.fov, null, 8f);
            yield return Shot("signal42_junction_night", 23f, v.pos, v.target, v.fov, null, 8f);

            // street lamps: a residential street, and one lamp close up
            yield return Shot("lamp42_day", 12f, new Vector3(-121f, 4.5f, 405f), new Vector3(-124f, 3.5f, 450f), 62f, null, 4f);
            // the straight stretch with the most lamps in a row within 130 m, seen from the road centre
            var all = new System.Collections.Generic.List<Matrix4x4>();
            foreach (var e in instancer.Entries) if (e.name == "Lamps") foreach (var b in e.batches) all.AddRange(b.matrices);
            Vector3 from = Vector3.zero, along = Vector3.forward; int most = -1;
            foreach (var m in all)
            {
                Vector3 o = m.MultiplyPoint3x4(new Vector3(0f, 0f, 6.5f)), dir = m.MultiplyVector(Vector3.right).normalized;
                foreach (var d in new[] { dir, -dir })
                {
                    int count = 0;
                    foreach (var other in all) { Vector3 r = (Vector3)other.GetColumn(3) - o; float a = Vector3.Dot(r, d); if (a > 0f && a < 130f && Mathf.Abs(Vector3.Dot(r, Vector3.Cross(Vector3.up, d))) < 9f) count++; }
                    if (count > most) { most = count; from = o; along = d; }
                }
            }
            yield return Shot("lamp42_night_street", 23f, from - along * 12f + Vector3.up * 6f, from + along * 40f + Vector3.up * 1.5f, 62f, null, 4f);
            Matrix4x4 lamp = Matrix4x4.identity; best = float.MaxValue;
            foreach (var e in instancer.Entries)
                if (e.name == "Lamps")
                    foreach (var b in e.batches)
                        foreach (var m in b.matrices) { Vector3 p = m.GetColumn(3); float d = (p - new Vector3(-124f, 0f, 430f)).sqrMagnitude; if (d < best) { best = d; lamp = m; } }
            yield return Shot("lamp42_closeup_night", 23f, lamp.MultiplyPoint3x4(new Vector3(4.5f, 4.2f, 5.5f)), lamp.MultiplyPoint3x4(new Vector3(0f, 5.4f, 1.2f)), 55f, null, 1.5f);
            yield return Shot("lamp42_closeup_day", 12f, lamp.MultiplyPoint3x4(new Vector3(3f, 6f, 4.5f)), lamp.MultiplyPoint3x4(new Vector3(0f, 7f, 1.2f)), 45f, null, 1f);
            QualitySettings.renderPipeline = startAsset;
        }

        /// <summary>About 10 s of full throttle on the highway; logs the needle angle against the real car speed at 5 times into Logs/speedo42_drive.txt.</summary>
        IEnumerator Drive42(PlayerCarSpawner spawner, RealDrive.Traffic.TrafficManager tm)
        {
            var sb = new StringBuilder("PROMPT_42 short drive: digits and arc against the car speed and engine\n");
            var hud = FindAnyObjectByType<GameplayHud>(FindObjectsInactive.Include);
            if (hud == null || !GameServices.Instance.TryGet(out IInputService input)) { System.IO.File.WriteAllText("Logs/speedo42_drive.txt", "FAILED: no HUD or input"); yield break; }
            if (tm != null) { tm.SetDensity(0f); tm.ClearAll(); }
            var car = spawner.Car;
            car.TeleportTo(new Vector3(-245f, 0.8f, -396f), Quaternion.Euler(0f, 90f, 0f));
            yield return new WaitForSeconds(1.5f);
            for (int i = 0; i <= 5; i++)
            {
                if (i > 0)
                {
                    float until = Time.time + 2f;
                    while (Time.time < until) { input.SetTouchOverride(new DriveInput(0f, 1f, 0f, false)); yield return null; }
                }
                yield return null;
                float mph = HudMath.SpeedMph(car.Telemetry.SpeedKmh / 3.6f);
                sb.AppendLine($"t={i * 2,2} s  car {mph,6:0.0} mph  readout {hud.ShownSpeed,3} MPH  arc {hud.speedArc.Arc,5:0.00}  engine {car.Telemetry.RpmArc,5:0.00}  gear {car.Telemetry.Gear}");
            }
            input.ClearTouchOverride();
            System.IO.File.WriteAllText("Logs/speedo42_drive.txt", sb.ToString());
            Log("drive42 written");
        }
    }
}
