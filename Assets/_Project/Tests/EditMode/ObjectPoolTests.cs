using NUnit.Framework;
using RealDrive.Core;
using UnityEngine;

namespace RealDrive.Tests
{
    public class ObjectPoolTests
    {
        class Item { public bool Active; public bool Destroyed; }

        ObjectPool<Item> Make(int prewarm = 0, int max = 256) => new ObjectPool<Item>(
            () => new Item(), i => i.Active = true, i => i.Active = false, i => i.Destroyed = true, prewarm, max);

        [Test] public void Get_CreatesThenReuses()
        {
            var pool = Make();
            var a = pool.Get();
            Assert.IsTrue(a.Active);
            Assert.AreEqual(1, pool.CountCreated);
            pool.Release(a);
            Assert.IsFalse(a.Active);
            var b = pool.Get();
            Assert.AreSame(a, b);
            Assert.AreEqual(1, pool.CountCreated);
        }

        [Test] public void Prewarm_CreatesInactiveItems()
        {
            var pool = Make(prewarm: 5);
            Assert.AreEqual(5, pool.CountInactive);
            Assert.AreEqual(5, pool.CountCreated);
            Assert.AreEqual(0, pool.CountActive);
            pool.Get();
            Assert.AreEqual(4, pool.CountInactive);
            Assert.AreEqual(1, pool.CountActive);
        }

        [Test] public void DoubleRelease_IsIgnored()
        {
            var pool = Make();
            var a = pool.Get();
            Assert.IsTrue(pool.Release(a));
            Assert.IsFalse(pool.Release(a));
            Assert.AreEqual(1, pool.CountInactive);
            var x = pool.Get();
            var y = pool.Get();
            Assert.AreNotSame(x, y);
        }

        [Test] public void Release_OverMaxSize_DestroysItem()
        {
            var pool = Make(max: 1);
            var a = pool.Get();
            var b = pool.Get();
            pool.Release(a);
            pool.Release(b);
            Assert.AreEqual(1, pool.CountInactive);
            Assert.IsTrue(b.Destroyed);
            Assert.IsFalse(a.Destroyed);
        }

        [Test] public void Clear_DestroysInactive()
        {
            var pool = Make(prewarm: 3);
            pool.Clear();
            Assert.AreEqual(0, pool.CountInactive);
            Assert.AreEqual(0, pool.CountCreated);
        }

        [Test] public void Release_Null_ReturnsFalse() => Assert.IsFalse(Make().Release(null));

        [Test] public void PoolService_ReusesGameObjects()
        {
            var root = new GameObject("poolroot");
            var prefab = new GameObject("prefab");
            try
            {
                var svc = new PoolService(root.transform);
                var a = svc.Get(prefab, new Vector3(1, 2, 3), Quaternion.identity);
                Assert.IsTrue(a.activeSelf);
                Assert.AreEqual(new Vector3(1, 2, 3), a.transform.position);
                svc.Release(a);
                Assert.IsFalse(a.activeSelf);
                var b = svc.Get(prefab, Vector3.zero, Quaternion.identity);
                Assert.AreSame(a, b);
                Assert.IsTrue(b.activeSelf);
            }
            finally { Object.DestroyImmediate(prefab); Object.DestroyImmediate(root); }
        }
    }
}
