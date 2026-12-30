using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Furniture;
using SS3D.Systems.Selection;
using UnityEngine;

namespace SS3D.Tests.EditMode.Furniture
{
    /// <summary>A tile knows the airlocks in reach of it; the doors elsewhere cost nobody anything.</summary>
    public class AirLockDoorMapTests
    {
        private readonly List<GameObject> _made = new();
        private AirLockDoorMap _map;

        [SetUp]
        public void SetUp() => _map = new AirLockDoorMap();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject made in _made)
                Object.DestroyImmediate(made);

            _made.Clear();
        }

        [Test]
        public void OnlyTheDoorsInReachOfATile_AreFoundFromIt()
        {
            for (int i = 0; i < 200; i++)
                Door(new Vector3(20f + (i % 10), 0f, i / 10));

            AirLockOpener near = Door(new Vector3(1f, 0f, 0f));
            AirLockOpener beyond = Door(new Vector3(5f, 0f, 0f));
            _map.Refresh();

            CollectionAssert.AreEqual(new[] { near }, At(Vector3.zero));
            CollectionAssert.AreEqual(new[] { beyond }, At(new Vector3(6f, 0f, 0f)));
            Assert.IsEmpty(At(new Vector3(3f, 0f, 8f)));
        }

        [Test]
        public void WhereverADoorIsInReach_ItIsFound()
        {
            AirLockOpener door = Door(new Vector3(3f, 0f, -2f));
            _map.Refresh();
            Assert.IsTrue(door.TryGetProximity(out Bounds volume, out float reach));

            for (float x = -1f; x <= 7f; x += 0.13f)
            {
                for (float z = -6f; z <= 2f; z += 0.13f)
                {
                    foreach (float extra in new[] { 0f, 0.6f })
                    {
                        var someone = new AirLockApproach(null, new Vector3(x, 0.5f, z), Vector3.zero, extra);
                        if (someone.MayReach(volume, reach))
                            CollectionAssert.Contains(At(someone.Here, extra), door, $"from {x}, {z} with {extra} more");
                    }
                }
            }
        }

        [Test]
        public void ADoorTakenDown_IsGoneFromItsTiles_AndTheOneBesideItStays()
        {
            AirLockOpener left = Door(Vector3.zero);
            AirLockOpener right = Door(Vector3.right);
            _map.Refresh();
            CollectionAssert.AreEquivalent(new[] { left, right }, At(Vector3.zero));

            _map.Remove(left);
            _map.Refresh();
            CollectionAssert.AreEqual(new[] { right }, At(Vector3.zero));

            _map.Remove(right);
            _map.Refresh();
            Assert.IsEmpty(At(Vector3.zero));
            Assert.AreEqual(0, _map.Count);
        }

        [Test]
        public void ADoorTakenDownBeforeItWasPlaced_NeverShowsUp()
        {
            AirLockOpener door = Door(Vector3.zero);
            _map.Remove(door);
            _map.Refresh();
            Assert.IsEmpty(At(Vector3.zero));
        }

        private List<AirLockOpener> At(Vector3 world, float extra = 0f)
        {
            var found = new List<AirLockOpener>();
            _map.Collect(world, extra, found);
            return found.Distinct().ToList();
        }

        private AirLockOpener Door(Vector3 position)
        {
            var go = new GameObject("AirLockOpener_Test");
            _made.Add(go);
            go.transform.position = position;
            go.AddComponent<Selectable>();
            AirLockOpener door = go.AddComponent<AirLockOpener>();
            BoxCollider volume = go.AddComponent<BoxCollider>();
            volume.isTrigger = true;
            PrivateFields.Set(door, "_proximityVolume", volume);
            _map.Add(door);
            return door;
        }
    }
}
