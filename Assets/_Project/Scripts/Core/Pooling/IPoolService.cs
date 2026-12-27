using UnityEngine;

namespace RealDrive.Core
{
    public interface IPoolService
    {
        void Prewarm(GameObject prefab, int count);
        GameObject Get(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent = null);
        /// <summary>Returns a pooled instance. Objects not created by the pool are destroyed.</summary>
        void Release(GameObject instance);
    }
}
