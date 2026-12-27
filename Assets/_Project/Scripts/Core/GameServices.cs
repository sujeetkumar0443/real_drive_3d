using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>
    /// The single service root. Created once by the Bootstrap scene, survives scene loads.
    /// A second instance destroys itself, so there can never be duplicate managers.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public sealed class GameServices : MonoBehaviour
    {
        public static GameServices Instance { get; private set; }

        readonly Dictionary<Type, object> _services = new Dictionary<Type, object>();
        readonly List<ITickable> _tickables = new List<ITickable>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[GameServices] Duplicate instance destroyed.");
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            foreach (var s in _services.Values)
                if (s is IDisposable d) d.Dispose();
            _services.Clear();
            _tickables.Clear();
            Instance = null;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < _tickables.Count; i++) _tickables[i].Tick(dt);
        }

        /// <summary>Registers a service under type T (normally its interface).</summary>
        public void Register<T>(T service) where T : class
        {
            if (service == null) throw new ArgumentNullException(nameof(service));
            if (_services.ContainsKey(typeof(T)))
                throw new InvalidOperationException($"Service {typeof(T).Name} is already registered.");
            _services[typeof(T)] = service;
            if (service is ITickable t) _tickables.Add(t);
        }

        /// <summary>Removes a service if it is the registered instance (scene-scoped services call this on destroy).</summary>
        public void Unregister<T>(T service) where T : class
        {
            if (service != null && _services.TryGetValue(typeof(T), out var o) && ReferenceEquals(o, service))
            {
                _services.Remove(typeof(T));
                if (service is ITickable t) _tickables.Remove(t);
            }
        }

        public bool TryGet<T>(out T service) where T : class
        {
            if (_services.TryGetValue(typeof(T), out var o)) { service = (T)o; return true; }
            service = null;
            return false;
        }

        public T Get<T>() where T : class
        {
            if (TryGet<T>(out var s)) return s;
            throw new InvalidOperationException($"Service {typeof(T).Name} is not registered.");
        }
    }
}
