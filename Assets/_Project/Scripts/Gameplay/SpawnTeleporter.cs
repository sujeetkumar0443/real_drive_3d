using RealDrive.Core;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>Debug: the N key (DriveCommands.NextSpawn) teleports the car to the next map spawn point, wrapping around.</summary>
    public sealed class SpawnTeleporter : MonoBehaviour
    {
        [SerializeField] PlayerCarSpawner spawner;
        [SerializeField] MapRoot map;
        IInputService _input;
        int _index;
        float _toastUntil;
        string _toast = "";
        GUIStyle _style;

        public int CurrentIndex => _index;

        void Awake()
        {
            if (spawner == null) spawner = FindAnyObjectByType<PlayerCarSpawner>();
            if (map == null) map = FindAnyObjectByType<MapRoot>();
        }

        void Update()
        {
            if (_input == null && !(GameServices.Instance != null && GameServices.Instance.TryGet(out _input))) return;
            if ((_input.Commands & DriveCommands.NextSpawn) != 0) TeleportToNext();
        }

        public void TeleportToNext()
        {
            if (map == null || map.Spawns.Count == 0) return;
            TeleportTo((_index + 1) % map.Spawns.Count);
        }

        public bool TeleportTo(int index)
        {
            if (map == null || spawner == null || spawner.Car == null || index < 0 || index >= map.Spawns.Count) return false;
            _index = index;
            var sp = map.Spawns[index];
            Vector3 pos = sp.transform.position;
            if (Physics.Raycast(pos + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 30f, ~0, QueryTriggerInteraction.Ignore)) pos = hit.point;
            pos += Vector3.up * 0.6f;
            spawner.Car.TeleportTo(pos, sp.transform.rotation);
            var guard = FindAnyObjectByType<MapBoundaryGuard>();
            if (guard != null) guard.NotifyTeleported(pos, sp.transform.rotation);
            _toast = $"Spawn {index + 1}/{map.Spawns.Count}: {sp.Label}  (N = next)";
            _toastUntil = Time.time + 2.5f;
            return true;
        }

        void OnGUI()
        {
            if (Time.time >= _toastUntil) return;
            if (_style == null) _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            _style.fontSize = Mathf.Max(16, Screen.height / 30);
            var rect = new Rect(0, Screen.height * 0.82f, Screen.width, Screen.height * 0.08f);
            _style.normal.textColor = Color.black;
            GUI.Label(new Rect(rect.x + 2, rect.y + 2, rect.width, rect.height), _toast, _style);
            _style.normal.textColor = Color.white;
            GUI.Label(rect, _toast, _style);
        }
    }
}
