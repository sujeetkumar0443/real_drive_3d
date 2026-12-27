using System;
using System.Collections.Generic;

namespace RealDrive.Core
{
    /// <summary>Generic reusable object pool. Pure C# (no Unity types), so it is unit-testable.</summary>
    public sealed class ObjectPool<T> where T : class
    {
        readonly Func<T> _create;
        readonly Action<T> _onGet, _onRelease, _onDestroy;
        readonly Stack<T> _inactive = new Stack<T>();
        readonly HashSet<T> _inactiveSet = new HashSet<T>();
        readonly int _maxSize;

        public int CountInactive => _inactive.Count;
        public int CountCreated { get; private set; }
        public int CountActive => CountCreated - _inactive.Count;

        public ObjectPool(Func<T> create, Action<T> onGet = null, Action<T> onRelease = null,
                          Action<T> onDestroy = null, int prewarm = 0, int maxSize = 256)
        {
            _create = create ?? throw new ArgumentNullException(nameof(create));
            if (maxSize < 1) throw new ArgumentOutOfRangeException(nameof(maxSize));
            _onGet = onGet; _onRelease = onRelease; _onDestroy = onDestroy; _maxSize = maxSize;
            for (int i = 0; i < prewarm && i < maxSize; i++)
            {
                var item = Create();
                _onRelease?.Invoke(item);
                Push(item);
            }
        }

        T Create() { CountCreated++; return _create(); }
        void Push(T item) { _inactive.Push(item); _inactiveSet.Add(item); }

        public T Get()
        {
            T item;
            if (_inactive.Count > 0) { item = _inactive.Pop(); _inactiveSet.Remove(item); }
            else item = Create();
            _onGet?.Invoke(item);
            return item;
        }

        /// <summary>Returns an item. Returns false if it was already released (double release is ignored).</summary>
        public bool Release(T item)
        {
            if (item == null) return false;
            if (_inactiveSet.Contains(item)) return false;
            if (_inactive.Count >= _maxSize)
            {
                CountCreated--;
                _onDestroy?.Invoke(item);
                return true;
            }
            _onRelease?.Invoke(item);
            Push(item);
            return true;
        }

        public void Clear()
        {
            while (_inactive.Count > 0)
            {
                var item = _inactive.Pop();
                CountCreated--;
                _onDestroy?.Invoke(item);
            }
            _inactiveSet.Clear();
        }
    }
}
