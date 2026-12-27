using System;
using RealDrive.Audio;
using RealDrive.CameraSystem;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// Spawns the player car at a spawn point (dropped onto the ground below it) and attaches the chase camera.
    /// Holds the list of built player cars; the default car is "urban". In development builds the C key (DriveCommands.CycleCar)
    /// switches to the next car and respawns it at the same spot.
    /// </summary>
    public sealed class PlayerCarSpawner : MonoBehaviour
    {
        [SerializeField, Tooltip("Fallback when the car list is empty.")] VehicleController carPrefab;
        [SerializeField] VehicleController[] carPrefabs = new VehicleController[0];
        [SerializeField] int defaultIndex;
        [SerializeField] Transform spawnPoint;
        [SerializeField] ChaseCamera chaseCamera;
        [SerializeField, Tooltip("Height of the car root above the ground at spawn (metres).")] float dropHeight = 0.25f;

        IInputService _input;
        int _index;

        public VehicleController Car { get; private set; }
        public int CarIndex => _index;
        public int CarCount => carPrefabs != null ? carPrefabs.Length : 0;
        public event Action<VehicleController> CarChanged;
        /// <summary>A level may fix the car; the dev C key is ignored while locked.</summary>
        public bool CycleLocked { get; set; }
        public string CurrentCarId { get { var i = Car != null ? Car.GetComponent<PlayerCarInfo>() : null; return i != null ? i.modelId : ""; } }

        /// <summary>The car chosen in the Garage by the current driver ("" = none, the default car is used).</summary>
        public string SelectedCarId
        {
            get
            {
                var gs = GameServices.Instance;
                if (gs == null || !gs.TryGet(out ISaveService save)) return "";
                gs.TryGet(out ProfileService profiles);
                return new ProgressStore(save, profiles != null ? profiles.CurrentProgressKey : ProgressStore.SaveKey).SelectedCar;
            }
        }

        /// <summary>List index of a car id; the default car when the id is empty or unknown.</summary>
        public int IndexOfCar(string carId)
        {
            if (!string.IsNullOrEmpty(carId))
                for (int i = 0; i < CarCount; i++) { var inf = carPrefabs[i] != null ? carPrefabs[i].GetComponent<PlayerCarInfo>() : null; if (inf != null && inf.modelId == carId) return i; }
            return Mathf.Clamp(defaultIndex, 0, Mathf.Max(0, CarCount - 1));
        }

        /// <summary>Replaces the player car with the car of this model id (null/empty = the default car) at an exact pose (level start / retry).</summary>
        public VehicleController SpawnAt(string carId, Vector3 position, float headingDeg)
        {
            int idx = IndexOfCar(carId);
            _index = idx;
            if (Car != null)
            {
                foreach (var c in Car.GetComponentsInChildren<Collider>()) c.enabled = false;
                Car.gameObject.SetActive(false);
                Destroy(Car.gameObject);
            }
            var prefab = CarCount > 0 ? carPrefabs[idx] : carPrefab;
            Spawn(prefab, position, Quaternion.Euler(0f, headingDeg, 0f), true);
            return Car;
        }

        public void Configure(VehicleController prefab, Transform spawn, ChaseCamera cam)
        {
            carPrefab = prefab; spawnPoint = spawn; chaseCamera = cam;
        }

        public void ConfigureCars(VehicleController[] prefabs, int defaultCarIndex)
        {
            carPrefabs = prefabs; defaultIndex = defaultCarIndex;
        }

        void Start()
        {
            if (GameServices.Instance != null) GameServices.Instance.TryGet(out _input);
            _index = IndexOfCar(SelectedCarId);
            var prefab = CarCount > 0 ? carPrefabs[_index] : carPrefab;
            if (prefab == null || spawnPoint == null)
            {
                Debug.LogError("[PlayerCarSpawner] Car prefab or spawn point missing.", this);
                return;
            }
            Spawn(prefab, spawnPoint.position, Quaternion.Euler(0f, spawnPoint.eulerAngles.y, 0f), false);
        }

        void Update()
        {
            if (!Debug.isDebugBuild || CycleLocked || _input == null || Car == null || CarCount < 2) return;   // dev only
            if ((_input.Commands & DriveCommands.CycleCar) != 0) CycleCar();
        }

        /// <summary>Dev: next car in the list, same position and heading, headlight state kept.</summary>
        public void CycleCar()
        {
            if (Car == null || CarCount < 2) return;
            _index = (_index + 1) % CarCount;
            var old = Car;
            Vector3 pos = old.transform.position;
            Quaternion rot = Quaternion.Euler(0f, old.transform.eulerAngles.y, 0f);
            bool lights = old.HeadlightsOn;
            foreach (var c in old.GetComponentsInChildren<Collider>()) c.enabled = false;   // so the drop ray cannot hit the old car
            old.gameObject.SetActive(false);
            Destroy(old.gameObject);
            Spawn(carPrefabs[_index], pos, rot, true);
            Car.SetHeadlights(lights);
            Debug.Log($"[PlayerCarSpawner] Car {_index + 1}/{CarCount}: {Car.Definition.displayName}");
        }

        void Spawn(VehicleController prefab, Vector3 pos, Quaternion rot, bool keepHeight)
        {
            if (Physics.Raycast(pos + Vector3.up * (keepHeight ? 1.5f : 5f), Vector3.down, out RaycastHit hit, 50f, ~0, QueryTriggerInteraction.Ignore))
                pos = hit.point + Vector3.up * dropHeight;

            Car = Instantiate(prefab, pos, rot);
            Car.name = "PlayerCar";
            if (Car.GetComponent<VehicleHorn>() == null) Car.gameObject.AddComponent<VehicleHorn>();   // HUD horn pad / key G
            if (Car.GetComponent<CarEngineAudio>() == null) Car.gameObject.AddComponent<CarEngineAudio>();
            if (Car.GetComponent<CarSfxAudio>() == null) Car.gameObject.AddComponent<CarSfxAudio>();
            if (Car.GetComponent<TrafficEngineAudio>() == null) Car.gameObject.AddComponent<TrafficEngineAudio>();
            if (chaseCamera != null)
            {
                var info = Car.GetComponent<PlayerCarInfo>();
                if (info != null) chaseCamera.SetFraming(info.length, info.height);
                chaseCamera.SetTarget(Car.transform);
            }
            else Debug.LogWarning("[PlayerCarSpawner] No chase camera assigned.", this);
            CarChanged?.Invoke(Car);
        }
    }
}
