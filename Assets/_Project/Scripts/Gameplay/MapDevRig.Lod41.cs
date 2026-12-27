using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RealDrive.CameraSystem;
using RealDrive.Core;
using RealDrive.Traffic;
using RealDrive.UI;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// PROMPT_41 measurement and stills (developer rig, play mode): the normal chase camera at the level start, a downtown street, a residential street and a highway.
    /// Lists every car in view with distance, drawn tier and size on a 1280x720 screen, saves the stills and an approach filmstrip.
    /// RD_LOD41_PREFIX names the outputs ("before_" for the old settings).
    /// </summary>
    public sealed partial class MapDevRig
    {
        const int W41 = 1280, H41 = 720;
        static readonly string[] TierName41 = { "LOD0", "LOD1", "far", "not drawn" };

        /// <summary>Width and height in pixels of a car box (car root matrix) seen by `cam` on a 1280x720 screen; false when it is not on the screen.</summary>
        static bool Project41(Camera cam, Matrix4x4 root, TrafficCarModel m, out float wpx, out float hpx)
        {
            float x0 = 1e9f, x1 = -1e9f, y0 = 1e9f, y1 = -1e9f; wpx = hpx = 0f;
            for (int i = 0; i < 8; i++)
            {
                var p = new Vector3((i & 1) == 0 ? -m.width * 0.5f : m.width * 0.5f, (i & 2) == 0 ? 0f : m.height, (i & 4) == 0 ? -m.length * 0.5f : m.length * 0.5f);
                var v = cam.WorldToViewportPoint(root.MultiplyPoint3x4(p));
                if (v.z < 0.5f) return false;
                x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
            }
            if (x1 < 0f || x0 > 1f || y1 < 0f || y0 > 1f) return false;
            wpx = (x1 - x0) * W41; hpx = (y1 - y0) * H41; return true;
        }

        IEnumerator Lod41(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, ChaseCamera chase, MapLodController lod, PropInstancer instancer, StreetLightingController lighting, TrafficManager tm, MapRoot map)
        {
            string prefix = Environment.GetEnvironmentVariable("RD_LOD41_PREFIX") ?? "";
            var sb = new StringBuilder();
            var field = FindAnyObjectByType<ParkedCarField>();
            var car = spawner.Car; var rb = car.GetComponent<Rigidbody>();
            var minimap = FindAnyObjectByType<HudMinimap>(); if (minimap != null) minimap.enabled = false;
            var startAsset = QualitySettings.renderPipeline;
#if UNITY_EDITOR
            var mobile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            if (mobile != null) QualitySettings.renderPipeline = mobile;
#endif
            var rt = new RenderTexture(W41, H41, 24, RenderTextureFormat.ARGB32);
            cam.aspect = (float)W41 / H41;
            if (tod != null) tod.SetHours(12f); if (lighting != null) lighting.Tick(1f, true);
            Vector3 startPos = car.transform.position; Quaternion startRot = car.transform.rotation;
            if (rb != null) rb.isKinematic = true;

            Texture2D Shoot()
            {
                if (lod != null) lod.Apply();
                if (instancer != null) instancer.Draw(cam);
                if (field != null && field.enabled) field.Queue(cam);
                if (tm.Instancer != null) tm.Instancer.Flush();
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(W41, H41, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W41, H41), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                return tex;
            }

            var places = new List<(string name, Vector3 pos, Quaternion rot, CameraMode mode, string still)>
            {
                ("start_chase_far", startPos, startRot, CameraMode.ChaseFar, null),
                ("start_chase_close", startPos, startRot, CameraMode.ChaseClose, null),
                ("start_hood", startPos, startRot, CameraMode.Hood, null),
                ("downtown_street", new Vector3(3f, 0.6f, -150f), Quaternion.identity, CameraMode.ChaseFar, "drive_1"),
                ("residential_street", new Vector3(-124f, 0.6f, 410f), Quaternion.identity, CameraMode.ChaseFar, "drive_2"),
            };
            var net = map.Network;
            for (int i = 0; i < net.segments.Count; i++)
                if (net.segments[i].kind == RoadKind.Highway)
                {
                    var line = net.Centerline(i, 3f); float L = line.Length;
                    Vector2 a = line.PointAt(L * 0.3f), b = line.PointAt(L * 0.3f + 20f), d = (b - a).normalized, right = new Vector2(d.y, -d.x);
                    a += right * 3f;
                    places.Add(("highway", new Vector3(a.x, 0.6f, a.y), Quaternion.LookRotation(new Vector3(d.x, 0f, d.y)), CameraMode.ChaseFar, "drive_3"));
                    break;
                }

            foreach (var pl in places)
            {
                Vector3 p = pl.pos;
                if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out var hit, 60f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.attachedRigidbody == null) p.y = hit.point.y + 0.6f;
                car.TeleportTo(p, pl.rot);
                if (chase != null) { chase.enabled = true; chase.SetMode(pl.mode, false); }
                tm.ClearAll();
                yield return null; yield return null;
                if (chase != null) chase.Snap();
                if (lod != null) lod.Apply();
                yield return new WaitForSeconds(11f);
                if (chase != null) chase.Snap();
                yield return null; yield return null;

                var tex = Shoot();
                if (pl.still != null) File.WriteAllBytes($"Logs/carlod41_{prefix}{pl.still}.png", tex.EncodeToPNG());
                File.WriteAllBytes($"Logs/carlod41_{prefix}view_{pl.name}.png", tex.EncodeToPNG());
                Destroy(tex);

                sb.AppendLine($"\n## {pl.name} (camera fov {cam.fieldOfView:0}, {(field != null ? field.LastVisible : 0)} parked cars drawn)");
                sb.AppendLine("| car | kind | distance m | tier drawn | tier by distance | height px | width px |");
                sb.AppendLine("|---|---|---|---|---|---|---|");
                var rows = new List<(float d, string line)>();
                Vector3 cp = cam.transform.position;
                for (int i = 0; i < tm.ActiveCount; i++)
                {
                    var c = tm.ActiveAt(i); if (c.model == null) continue;
                    var o = c.transform.position - cp;
                    float d = Mathf.Sqrt(o.x * o.x + o.z * o.z + o.y * o.y * 0.25f);
                    if (!Project41(cam, c.transform.localToWorldMatrix, c.model, out float w, out float h) || d > 150f) continue;
                    rows.Add((d, $"| {c.model.modelId} | moving | {d:0} | {TierName41[Mathf.Clamp(c.Lod, 0, 3)]} | {TierName41[MovingTier41(cam, d, -1, c.model)]} | {h:0} | {w:0} |"));
                }
                if (field != null)
                {
                    var planes = GeometryUtility.CalculateFrustumPlanes(cam);
                    var parked = new List<(float d, ParkedCar pc)>();
                    foreach (var pc in field.Cars)
                    {
                        var wp = new Vector3(pc.pos.x, p.y - 0.6f + 0.7f, pc.pos.y);
                        float d = new Vector2(wp.x - cp.x, wp.z - cp.z).magnitude;
                        if (d > ParkedCarField.DrawDistance) continue;
                        if (!GeometryUtility.TestPlanesAABB(planes, new Bounds(wp, new Vector3(4f, 2f, 4f)))) continue;
                        parked.Add((d, pc));
                    }
                    parked.Sort((a, b) => a.d.CompareTo(b.d));
                    for (int k = 0; k < parked.Count; k++)
                    {
                        var (d, pc) = parked[k];
                        var m = tm.PoolCar(field.Fleet[Mathf.Clamp(pc.model, 0, field.Fleet.Length - 1)]).model;
                        var root = Matrix4x4.TRS(new Vector3(pc.pos.x, p.y - 0.56f, pc.pos.y), Quaternion.Euler(0f, pc.yaw, 0f), Vector3.one);
                        if (!Project41(cam, root, m, out float w, out float h)) continue;
                        string tier = k >= ParkedCarField.MaxVisible ? "not drawn" : ParkedTier41(cam, d, m);
                        rows.Add((d, $"| {m.modelId} | parked | {d:0} | {tier} | {ParkedTier41(cam, d, m)} | {h:0} | {w:0} |"));
                    }
                }
                rows.Sort((a, b) => a.d.CompareTo(b.d));
                foreach (var r in rows) sb.AppendLine(r.line);
                var counts = tm.LodCounts();
                sb.AppendLine($"moving cars active {tm.ActiveCount}, tiers LOD0/LOD1/far/not drawn = {counts[0]}/{counts[1]}/{counts[2]}/{counts[3]}");
            }

            yield return Approach41(spawner, cam, chase, tm, field, Shoot, prefix);

            File.WriteAllText($"Logs/carlod41_{prefix}cars.md", sb.ToString());
            QualitySettings.renderPipeline = startAsset;
            cam.ResetAspect(); rt.Release(); Destroy(rt);
            if (chase != null) chase.enabled = true;
            Log("lod41 written");
        }

        /// <summary>Filmstrip: one parked car and one moving car of the same model from 120 m to 5 m, drawn by the game's own tier rules (hysteresis included).</summary>
        IEnumerator Approach41(PlayerCarSpawner spawner, Camera cam, ChaseCamera chase, TrafficManager tm, ParkedCarField field, Func<Texture2D> shoot, string prefix)
        {
            float density = tm.Density;
            tm.SetDensity(0f); tm.ClearAll();
            var crowd = RealDrive.Crowd.CrowdManager.Instance; if (crowd != null) { crowd.SetDensity(0f); crowd.ClearAll(); }
            yield return null; yield return null;
            tm.enabled = false;
            if (field != null) field.enabled = false;
            if (chase != null) chase.enabled = false;
            // a straight stretch of the downtown street, the camera at the chase height looking down the road
            var carT = spawner.Car; carT.TeleportTo(new Vector3(3f, 0.6f, -330f), Quaternion.identity);
            var c = tm.PoolCar(5);
            var distances = new List<float> { 120, 110, 100, 90, 80, 70, 60, 50, 40, 30, 20, 10, 5 };
            const int cw = 300, ch = 190;
            var strip = new Texture2D(cw * 7, ch * 4, TextureFormat.RGB24, false);
            strip.SetPixels32(new Color32[strip.width * strip.height]);
            var log = new StringBuilder();
            for (int row = 0; row < 2; row++)        // 0 = moving rule (top), 1 = parked rule
            {
                int tier = -1;
                c.SetActive(row == 0);
                for (int i = 0; i < distances.Count; i++)
                {
                    float d = distances[i];
                    Vector3 eye = new Vector3(3f, 2.7f, -200f), at = new Vector3(3f, 0.04f, -200f + d);
                    cam.fieldOfView = 60f; cam.transform.position = eye;
                    var carPos = new Vector3(3f, 0.04f, -200f + d);
                    cam.transform.rotation = Quaternion.LookRotation(new Vector3(0f, -1.7f, 11.5f));
                    var rot = Quaternion.Euler(0f, 35f, 0f);
                    float dist = new Vector2(d, (eye.y - 0.04f) * 0.5f).magnitude;
                    if (row == 0)
                    {
                        c.transform.SetPositionAndRotation(carPos, rot); c.body.position = carPos; c.body.rotation = rot;
                        c.SetPaint(TrafficPaint.Palette[4]);
                        tier = MovingTier41(cam, dist, tier, c.model);
                        c.SetLod(tier); c.SetShadows(TrafficLodRules.CastsShadow(dist));
                        if (tier == 0) c.SetLights(false, 0);
                    }
                    else
                    {
                        tier = ParkedTierIndex41(cam, d, c.model);
                    }
                    yield return null; yield return null;
                    if (row == 1)
                    {
                        var m1 = c.transform.worldToLocalMatrix * c.model.lod1.transform.localToWorldMatrix;
                        var root = Matrix4x4.TRS(carPos, rot, Vector3.one);
                        tm.Instancer.Add(c.PoolIndex, tier - 1, root * (tier == 1 ? m1 : c.Lod2Local), 4);
                    }
                    var tex = shoot();
                    var vp = cam.WorldToViewportPoint(carPos + Vector3.up * 0.7f);
                    int px = Mathf.Clamp(Mathf.RoundToInt(vp.x * W41) - cw / 2, 0, W41 - cw), py = Mathf.Clamp(Mathf.RoundToInt(vp.y * H41) - ch / 2, 0, H41 - ch);
                    int col = i % 7, r = row * 2 + i / 7;
                    strip.SetPixels(col * cw, strip.height - (r + 1) * ch, cw, ch, tex.GetPixels(px, py, cw, ch));
                    Destroy(tex);
                    log.AppendLine($"{(row == 0 ? "moving" : "parked")} {d:0} m: {TierName41[tier]}");
                }
                c.SetActive(false);
            }
            strip.Apply();
            File.WriteAllBytes($"Logs/carlod41_{prefix}approach.png", strip.EncodeToPNG());
            File.WriteAllText($"Logs/carlod41_{prefix}approach.txt", log.ToString());
            Destroy(strip);
            tm.enabled = true; tm.SetDensity(density); if (field != null) field.enabled = true;
        }

        // ---- the tier rules in use (the only lines that differ between the old and the new settings) ----
        static int MovingTier41(Camera cam, float d, int current, TrafficCarModel m) => TrafficLodRules.TierFor(d, TrafficLodRules.Lod1Reach(m.height, cam.fieldOfView), current);
        static int ParkedTierIndex41(Camera cam, float d, TrafficCarModel m) => 1 + ParkedCarField.TierFor(d, TrafficLodRules.Lod1Reach(m.height, cam.fieldOfView));
        static string ParkedTier41(Camera cam, float d, TrafficCarModel m) => TierName41[ParkedTierIndex41(cam, d, m)];
    }
}
