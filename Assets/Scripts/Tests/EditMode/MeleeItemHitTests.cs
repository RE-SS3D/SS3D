using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Which loose item a swing strikes (<see cref="MeleeItemHit.TryFind"/>).</summary>
    public class MeleeItemHitTests
    {
        // Far from anything else an EditMode scene may hold.
        private static readonly Vector3 Here = new(0f, 7000f, 0f);

        private readonly List<GameObject> _made = new();

        [TearDown]
        public void TearDown()
        {
            _made.ForEach(Object.DestroyImmediate);
            _made.Clear();
        }

        [Test]
        public void TryFind_DoesNotReachThroughAWindow()
        {
            Box(new Vector3(0f, 0f, 2f), new Vector3(2f, 2f, 0.05f));
            AddItem(new Vector3(0f, 0f, 2.06f), Vector3.one * 0.06f);

            Assert.IsFalse(Finds(Vector3.forward, out _));
        }

        [Test]
        public void TryFind_TakesAnItemOnThisSideOfAWindow()
        {
            Box(new Vector3(0f, 0f, 2f), new Vector3(2f, 2f, 0.05f));
            Item item = AddItem(new Vector3(0f, 0f, 1.94f), Vector3.one * 0.06f);

            Assert.IsTrue(Finds(Vector3.forward, out Item found));
            Assert.AreSame(item, found);
        }

        [Test]
        public void TryFind_TakesAPenOnTheFloorTheAimJustMisses()
        {
            // The floor's top is at -1; the aim meets it at z = 1, 4 cm beside the pen.
            Box(new Vector3(0f, -1.05f, 1f), new Vector3(4f, 0.1f, 4f));
            Item pen = AddItem(new Vector3(0.045f, -0.995f, 1f), new Vector3(0.01f, 0.01f, 0.14f));

            Assert.IsTrue(Finds(new Vector3(0f, -1f, 1f), out Item found));
            Assert.AreSame(pen, found);
        }

        [Test]
        public void TryFind_ReachesOverWhatTheSwingerRides()
        {
            // The cart's box is between the eye and an item on the floor ahead of it.
            GameObject cart = Box(new Vector3(0f, -0.5f, 0.5f), new Vector3(0.6f, 0.6f, 0.6f));
            Box(new Vector3(0f, -1.05f, 1f), new Vector3(4f, 0.1f, 4f));
            Item item = AddItem(new Vector3(0f, -0.95f, 1f), Vector3.one * 0.1f);
            Vector3 way = new(0f, -0.95f, 1f);

            Assert.IsFalse(Finds(way, out _), "Anyone else's cart is in the way");
            Assert.IsTrue(Finds(way, out Item found, cart.transform), "The swinger's own is not");
            Assert.AreSame(item, found);
        }

        private bool Finds(Vector3 way, out Item found, Transform ridden = null)
        {
            GameObject swinger = new("Swinger");
            _made.Add(swinger);
            Physics.SyncTransforms();
            return MeleeItemHit.TryFind(new Ray(Here, way.normalized), 8f, swinger.transform, out found, out _, ridden);
        }

        private Item AddItem(Vector3 place, Vector3 size) => Box(place, size).AddComponent<Item>();

        private GameObject Box(Vector3 place, Vector3 size)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.localScale = size;
            box.transform.position = Here + place;
            _made.Add(box);
            return box;
        }
    }
}
