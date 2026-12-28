using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.CameraSystem;
using RealDrive.Core;
using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Gameplay
{
    public sealed partial class MapDevRig
    {
        sealed class Script80 : IInputService
        {
            public float Steer, Throttle, Brake;
            public DriveCommands Pending;
            public DriveInput Drive => new DriveInput(Steer, Throttle, Brake, false);
            public bool PausePressed => false;
            public DriveCommands Commands => Pending;
            public void SetTouchOverride(DriveInput input) { }
            public void ClearTouchOverride() { }
            public void InjectCommands(DriveCommands commands) => Pending |= commands;
            public void InjectPause() { }
        }

        /// <summary>PROMPT_80, mode "drive80": brake, reverse, both indicators, hazards and the steering wheel on three cars.</summary>
        IEnumerator Drive80(PlayerCarSpawner spawner, Camera cam, ChaseCamera chase)
        {
            var log = new StringBuilder();
            var start = spawner.Car.transform.position; float heading = spawner.Car.transform.eulerAngles.y;
            if (chase != null) chase.enabled = false;
            foreach (var id in new[] { "urban", "stinger", "interceptor" })
            {
                var car = spawner.SpawnAt(id, start, heading);
                var input = new Script80();
                car.GetComponent<VehicleInputHandler>().SetSource(input);
                var v = car.GetComponent<VehicleLights>();
                yield return new WaitForSeconds(2f);
                float Level(LightGroup g) { var c = g.renderers[0].sharedMaterials[0].GetColor("_EmissionColor"); return Mathf.Max(c.r, Mathf.Max(c.g, c.b)); }
                string Lamps() => $"brake {Level(v.BrakeLights):0.00} reverse {Level(v.ReverseLights):0.00} left {Level(v.LeftIndicators):0.00} right {Level(v.RightIndicators):0.00} gear {car.Telemetry.Gear}";
                void Shot(string name, float end)
                {
                    var t = car.transform;
                    cam.transform.position = t.position + t.forward * (end * 6f) + t.right * 1.6f + Vector3.up * 1.7f;
                    cam.transform.LookAt(t.position + Vector3.up * 0.6f); cam.fieldOfView = 36f;
                    SaveShot(cam, $"Logs/p80_drive_{id}_{name}.png");
                }
                IEnumerator Press(DriveCommands c) { input.Pending = c; yield return null; input.Pending = DriveCommands.None; yield return null; }

                log.AppendLine($"{id}: parked   {Lamps()}");
                input.Throttle = 0.5f; yield return new WaitForSeconds(2.5f);
                log.AppendLine($"{id}: drive    {Lamps()}");
                input.Throttle = 0f; input.Brake = 1f; yield return new WaitForSeconds(0.4f);
                log.AppendLine($"{id}: brake    {Lamps()}");
                yield return null; Shot("brake", -1f);
                float until = Time.time + 8f;
                while (car.Telemetry.Gear != -1 && Time.time < until) { input.Brake = Time.time % 1f < 0.8f ? 1f : 0f; yield return null; }
                input.Brake = 0.5f; yield return new WaitForSeconds(0.8f);
                log.AppendLine($"{id}: reverse  {Lamps()}");
                yield return null; Shot("reverse", -1f);
                input.Brake = 0f; input.Throttle = 0.4f; yield return new WaitForSeconds(1.5f);
                input.Throttle = 0f; input.Brake = 1f; yield return new WaitForSeconds(0.7f); input.Brake = 0f; yield return new WaitForSeconds(0.5f);

                foreach (var (name, command) in new[] { ("left", DriveCommands.LeftIndicator), ("right", DriveCommands.RightIndicator), ("hazards", DriveCommands.Hazards) })
                {
                    yield return Press(command);
                    float left = 0f, right = 0f; int leftOn = 0, rightOn = 0, frames = 0; bool shot = false;
                    for (float end = Time.time + 1.4f; Time.time < end; frames++)
                    {
                        float l = Level(v.LeftIndicators), r = Level(v.RightIndicators);
                        left = Mathf.Max(left, l); right = Mathf.Max(right, r); if (l > 0.5f) leftOn++; if (r > 0.5f) rightOn++;
                        yield return null;
                        if (!shot && Mathf.Max(l, r) > 0.5f) { shot = true; Shot(name + "_rear", -1f); Shot(name + "_front", 1f); }
                        yield return null;
                    }
                    log.AppendLine($"{id}: {name,-8} left max {left:0.00} lit {leftOn}/{frames}, right max {right:0.00} lit {rightOn}/{frames}");
                    yield return Press(command);
                }

                var spin = car.GetComponent<SteeringWheelSpin>();
                foreach (var steer in new[] { 1f, -1f })
                {
                    input.Steer = steer; yield return new WaitForSeconds(1.2f);
                    if (spin == null || spin.Wheel == null) { log.AppendLine($"{id}: steer {steer}: no separate steering wheel in this model"); break; }
                    // where the top of the rim went, in the car's own left/right: positive = right = clockwise for the driver
                    var top = car.transform.InverseTransformDirection(spin.Wheel.parent.TransformDirection(spin.Wheel.localRotation * Vector3.up));
                    log.AppendLine($"{id}: steer {steer,2}: front wheels {car.Telemetry.SteerAngle:0.0} deg, rim top moved {(top.x > 0f ? "right" : "left")} ({top.x:0.00}), column axis {spin.Axis}");
                }
                input.Steer = 0f;
            }
            File.WriteAllText("Logs/p80_drive.txt", log.ToString());
        }
    }
}
