using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// What a locker's heap promises, over the real item prefabs: nothing leaves the locker, nothing shares a place, and
    /// nothing hangs in the air.
    /// </summary>
    public sealed class LockerPileTests
    {
        private const float EdgeSlack = 0.0125f;
        private const float OverlapSlack = 0.03f;

        private readonly List<GameObject> _made = new();
        private readonly Dictionary<string, GameObject> _prefabs = new();
        private LockerPile _pile;

        [OneTimeSetUp]
        public void FindItems()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content/WorldObjects/Items" }))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (prefab != null && prefab.TryGetComponent(out Item _))
                {
                    _prefabs[prefab.name] = prefab;
                }
            }
        }

        [TearDown]
        public void TearDown()
        {
            _pile?.Dispose();
            _pile = null;
            _made.ForEach(Object.DestroyImmediate);
            _made.Clear();
            LockerPileSpace.CloseAll();
        }

        [Test]
        public void EveryItem_Alone_FallsToTheFloor_AndStaysInside()
        {
            Assert.That(_prefabs.Count, Is.GreaterThan(50), "The item prefabs are found");
            List<string> wrong = new();
            foreach (string name in _prefabs.Keys.OrderBy(name => name))
            {
                Item item = Make(name);
                _pile = new LockerPile(LockerContents.Inside, 3);
                _pile.Add(item);
                _pile.Settle();
                Bounds solid = BoundsOf(Solids(item));
                if (solid.min.y > LockerContents.Inside.min.y + EdgeSlack)
                {
                    wrong.Add($"{name} hangs {solid.min.y - LockerContents.Inside.min.y:F3} m over the floor");
                }

                if (Overshoot(solid) > EdgeSlack)
                {
                    wrong.Add($"{name} sticks {Overshoot(solid):F3} m out");
                }

                TearDown();
            }

            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }

        [TestCase(1, 4)]
        [TestCase(2, 9)]
        // The heaps are drawn from every item prefab, so a new item reshuffles them.
        [TestCase(5, 16)]
        [TestCase(4, 16)]
        public void Heap_StaysInside_AndNoTwoItemsShareAPlace(int seed, int count)
        {
            System.Random random = new(seed);
            string[] names = _prefabs.Keys.OrderBy(name => name).ToArray();
            List<Item> items = new();
            _pile = new LockerPile(LockerContents.Inside, seed);
            for (int i = 0; i < count; i++)
            {
                items.Add(Make(names[random.Next(names.Length)]));
                _pile.Add(items[i]);
            }

            _pile.Settle();
            Assert.IsFalse(_pile.IsAwake, "The heap comes to rest");
            Assert.AreEqual(count, _pile.Count);

            List<Collider[]> solids = items.Select(Solids).ToList();
            for (int i = 0; i < count; i++)
            {
                Assert.That(Overshoot(BoundsOf(solids[i])), Is.LessThan(EdgeSlack), $"{items[i].name} stays inside");
                for (int j = 0; j < i; j++)
                {
                    Assert.That(Overlap(solids[i], solids[j]), Is.LessThan(OverlapSlack), $"{items[i].name} and {items[j].name} are apart");
                }
            }
        }

        [Test]
        public void SettlingALittleAtATime_EndsInTheSameHeap()
        {
            string[] names = { "Medkit", "ToolboxBlue", "Crowbar", "BikeHorn", "Medkit", "Crowbar" };
            List<Item> items = names.Select(Make).ToList();
            _pile = new LockerPile(LockerContents.Inside, 7);
            items.ForEach(_pile.Add);
            _pile.Settle();
            List<Pose> atOnce = items.Select(PlaceOf).ToList();
            _pile.Dispose();

            // A physics scene used before doesn't repeat itself exactly; a new one does.
            LockerPileSpace.CloseAll();
            _pile = new LockerPile(LockerContents.Inside, 7);
            items.ForEach(_pile.Add);
            Assert.IsFalse(_pile.Settle(Stopwatch.StartNew(), 0d), "Out of time, it isn't done");
            int parts = 1;
            while (!_pile.Settle(Stopwatch.StartNew(), 0.2d))
            {
                parts++;
            }

            Assert.That(parts, Is.GreaterThan(1), "It took several parts");
            for (int i = 0; i < items.Count; i++)
            {
                Assert.That(Vector3.Distance(PlaceOf(items[i]).position, atOnce[i].position), Is.LessThan(0.001f), $"{names[i]} lies the same");
            }
        }

        [Test]
        public void TakingTheLowestItemOut_LetsTheRestComeDown()
        {
            Item lowest = Make("Medkit");
            Item above = Make("ToolboxBlue");
            _pile = new LockerPile(LockerContents.Inside, 1);
            _pile.Add(lowest);
            _pile.Settle();
            _pile.Add(above);
            _pile.Settle();
            float before = BoundsOf(Solids(above)).min.y;
            Assert.That(before, Is.GreaterThan(LockerContents.Inside.min.y + 0.05f), "It lies on the other");

            _pile.Remove(lowest);
            Assert.IsTrue(_pile.IsAwake, "The heap moves again");
            _pile.Settle();
            Assert.That(BoundsOf(Solids(above)).min.y, Is.LessThan(LockerContents.Inside.min.y + EdgeSlack), "It came down to the floor");
            Assert.IsFalse(_pile.TryGetPlace(lowest, out _, out _));
        }

        [Test]
        public void ANewItem_ComesFromTheTop_AndJoltsTheRest()
        {
            Item first = Make("Medkit");
            _pile = new LockerPile(LockerContents.Inside, 1);
            _pile.Add(first);
            _pile.Settle();
            _pile.TryGetPlace(first, out Pose lay, out _);

            Item second = Make("Crowbar");
            float landed = 0f;
            _pile.Landed += speed => landed = speed;
            _pile.Add(second);
            Assert.That(LockerContents.Inside.max.y - BoundsOf(Solids(second)).max.y, Is.LessThan(0.1f), "It starts at the top");
            float moved = 0f;
            while (_pile.Advance(1f / 60f))
            {
                _pile.TryGetPlace(first, out Pose now, out _);
                moved = Mathf.Max(moved, Vector3.Distance(now.position, lay.position));
            }

            Assert.That(landed, Is.GreaterThan(0f), "It lands");
            Assert.That(moved, Is.GreaterThan(0.002f), "What lay there hops");
        }

        private Pose PlaceOf(Item item)
        {
            Assert.IsTrue(_pile.TryGetPlace(item, out Pose place, out _));
            return place;
        }

        private Item Make(string name)
        {
            GameObject made = Object.Instantiate(_prefabs[name]);
            _made.Add(made);
            if (made.TryGetComponent(out ClothingItemPresentation garment))
            {
                garment.ApplyWorldForm();
            }

            return made.GetComponent<Item>();
        }

        /// <summary>The item's stand-in, put where the heap has it.</summary>
        private Collider[] Solids(Item item)
        {
            Assert.IsTrue(_pile.TryGetPlace(item, out Pose place, out float scale));
            GameObject stand = new("Stand");
            _made.Add(stand);
            LockerPileShape.Build(item, stand.transform, null);
            stand.transform.SetPositionAndRotation(place.position, place.rotation);
            stand.transform.localScale = Vector3.one * scale;
            Physics.SyncTransforms();
            return stand.GetComponentsInChildren<Collider>();
        }

        private static Bounds BoundsOf(Collider[] solids)
        {
            Bounds bounds = solids[0].bounds;
            foreach (Collider solid in solids)
            {
                bounds.Encapsulate(solid.bounds);
            }

            return bounds;
        }

        private static float Overshoot(Bounds bounds)
        {
            Vector3 low = LockerContents.Inside.min - bounds.min;
            Vector3 high = bounds.max - LockerContents.Inside.max;
            return Mathf.Max(low.x, low.y, low.z, high.x, high.y, high.z);
        }

        private static float Overlap(Collider[] one, Collider[] other)
        {
            float deepest = 0f;
            foreach (Collider a in one)
            {
                foreach (Collider b in other)
                {
                    if (Physics.ComputePenetration(a, a.transform.position, a.transform.rotation, b, b.transform.position,
                        b.transform.rotation, out _, out float depth))
                    {
                        deepest = Mathf.Max(deepest, depth);
                    }
                }
            }

            return deepest;
        }
    }
}
