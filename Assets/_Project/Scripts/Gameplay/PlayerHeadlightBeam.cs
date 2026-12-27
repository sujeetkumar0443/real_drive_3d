using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>PROMPT_56: the player's headlights on the city. The pipeline lights one mesh with at most 4 lights and a spot light falls off with the square of the distance (a bright spot at the bumper, nothing at 30 m), so the city
    /// shaders draw a shaped beam from the car's position instead. The two real spot lights of the car stay for cars and people, a little stronger. Follows VehicleController.HeadlightsOn (night assist and HUD button).</summary>
    [DefaultExecutionOrder(200)]
    public sealed class PlayerHeadlightBeam : MonoBehaviour
    {
        static readonly int PosId = Shader.PropertyToID("_RDBeamPos"), FwdId = Shader.PropertyToID("_RDBeamFwd"), UpId = Shader.PropertyToID("_RDBeamUp"), ColourId = Shader.PropertyToID("_RDBeamColour"), NightId = Shader.PropertyToID("_RDNight");

        [SerializeField] PlayerCarSpawner spawner;
        [SerializeField] Color colour = new Color(1f, 0.95f, 0.84f);
        [SerializeField] float strength = 1.9f;
        [SerializeField, Tooltip("Metres that are clearly lit.")] float reach = 44f;
        [SerializeField, Tooltip("Intensity of the car's own spot lights (they light cars and people only).")] float spotIntensity = 60f;

        VehicleController _car; Vector3 _lamp;
        public float Reach => reach;
        /// <summary>Strength handed to the shaders in the last frame (0 = headlights off).</summary>
        public float Current { get; private set; }

        void OnDisable() { Shader.SetGlobalVector(PosId, Vector4.zero); Current = 0f; }

        void LateUpdate()
        {
            if (spawner == null) spawner = FindAnyObjectByType<PlayerCarSpawner>();
            var car = spawner != null ? spawner.Car : null;
            if (car != _car) Bind(car);
            Current = car != null && car.HeadlightsOn ? strength * Mathf.Lerp(0.12f, 1f, Shader.GetGlobalFloat(NightId)) : 0f;
            if (Current <= 0f) { Shader.SetGlobalVector(PosId, Vector4.zero); return; }
            var t = car.transform; Vector3 p = t.TransformPoint(_lamp); var c = colour.linear;
            Shader.SetGlobalVector(PosId, new Vector4(p.x, p.y, p.z, Current)); Shader.SetGlobalVector(FwdId, t.forward); Shader.SetGlobalVector(UpId, t.up); Shader.SetGlobalVector(ColourId, new Vector4(c.r, c.g, c.b, reach));
        }

        void Bind(VehicleController car)
        {
            _car = car; _lamp = new Vector3(0f, 0.65f, 2f); if (car == null) return;
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var l in car.GetComponentsInChildren<Light>(true)) if (l.type == LightType.Spot) { sum += car.transform.InverseTransformPoint(l.transform.position); n++; l.intensity = spotIntensity; }
            if (n > 0) _lamp = sum / n;
        }
    }
}
