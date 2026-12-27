using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>Keyed GameObject pools (one per prefab). Inactive instances live under a hidden root.</summary>
    public sealed class PoolService : IPoolService
    {
        sealed class PooledMarker : MonoBehaviour { [System.NonSerialized] public ObjectPool<GameObject> Pool; }

        readonly Transform _root;
        readonly Dictionary<GameObject, ObjectPool<GameObject>> _pools = new Dictionary<GameObject, ObjectPool<GameObject>>();

        public PoolService(Transform root) { _root = root; }

        ObjectPool<GameObject> PoolFor(GameObject prefab)
        {
            if (_pools.TryGetValue(prefab, out var pool)) return pool;
            pool = null;
            pool = new ObjectPool<GameObject>(
                create: () =>
                {
                    var go = Object.Instantiate(prefab, _root);
                    go.name = prefab.name;
                    go.AddComponent<PooledMarker>().Pool = pool;
                    return go;
                },
                onGet: go => go.SetActive(true),
                onRelease: go => { go.SetActive(false); go.transform.SetParent(_root, false); },
                onDestroy: go => Object.Destroy(go));
            _pools[prefab] = pool;
            return pool;
        }

        public void Prewarm(GameObject prefab, int count)
        {
            if (prefab == null || count <= 0) return;
            var pool = PoolFor(prefab);
            var tmp = new List<GameObject>(count);
            for (int i = 0; i < count; i++) tmp.Add(pool.Get());
            for (int i = 0; i < tmp.Count; i++) pool.Release(tmp[i]);
        }

        public GameObject Get(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent = null)
        {
            if (prefab == null) { Debug.LogError("[Pool] Null prefab."); return null; }
            var go = PoolFor(prefab).Get();
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            return go;
        }

        public void Release(GameObject instance)
        {
            if (instance == null) return;
            var marker = instance.GetComponent<PooledMarker>();
            if (marker == null || marker.Pool == null) { Object.Destroy(instance); return; }
            marker.Pool.Release(instance);
        }
    }
}
