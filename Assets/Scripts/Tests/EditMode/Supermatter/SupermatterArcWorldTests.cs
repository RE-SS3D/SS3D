using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Supermatter;
using SS3D.Systems.Tile.Connections;
using UnityEngine;

namespace EditorTests.Supermatter
{
    /// <summary>
    /// The live arc world's target search (<see cref="SupermatterArcWorld.Gather"/>). A step's arcs jump many times
    /// through the same room, and sorting each collider with component lookups cost 35–50 ms a step in a built engine
    /// room (2026-12-14 profile), so a target is sorted once per step, a non-target is remembered for a while, and
    /// helper layers are never queried.
    /// </summary>
    public sealed class SupermatterArcWorldTests
    {
        private const int Clutter = 24;

        private readonly List<GameObject> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject created in _created)
            {
                if (created != null)
                    Object.DestroyImmediate(created);
            }

            _created.Clear();
        }

        [Test]
        public void Gather_SortsEachColliderOncePerStep()
        {
            for (int i = 0; i < Clutter; i++)
                Box($"Clutter {i}", new Vector3(i % 5 - 2, 0.5f, i / 5 - 2), 0);

            Item item = MakeItem(new Vector3(1f, 0.5f, 1f));
            Physics.SyncTransforms();

            var world = new SupermatterArcWorld();
            var into = new List<SupermatterArcTarget>();
            world.Begin(null, 0, null);
            Gather(world, into);
            Assert.That(into.Exists(target => ReferenceEquals(target.Handle, item)), "the item is a target");
            int firstSorts = world.Sorts;
            Assert.GreaterOrEqual(firstSorts, Clutter + 1, "every collider in the box is sorted once");

            into.Clear();
            Gather(world, into);
            Gather(world, into);
            Assert.AreEqual(firstSorts, world.Sorts, "later jumps of the same step reuse the sort");
            Assert.That(into.Exists(target => ReferenceEquals(target.Handle, item)), "the item stays a target");

            world.Begin(null, 0, null);
            Gather(world, new List<SupermatterArcTarget>());
            Assert.AreEqual(1, world.Sorts, "a new step sorts only the targets again: an item may have been picked up");

            for (int i = 0; i < SupermatterArcWorld.ForgetIgnoredSteps; i++)
                world.Begin(null, 0, null);
            Gather(world, new List<SupermatterArcTarget>());
            Assert.AreEqual(firstSorts, world.Sorts, "the remembered non-targets are sorted afresh now and then");
        }

        [Test]
        public void Gather_NeverQueriesCeilingOrOccluderColliders()
        {
            int ceiling = LayerMask.NameToLayer(StationBounds.CeilingLayerName);
            int occluder = LayerMask.NameToLayer(VisionOccluder.LayerName);
            Assume.That(ceiling, Is.GreaterThanOrEqualTo(0));
            Assume.That(occluder, Is.GreaterThanOrEqualTo(0));

            Item item = MakeItem(new Vector3(1f, 0.5f, 0f));
            Box("Ceiling", new Vector3(0f, 0.5f, 1f), ceiling).transform.SetParent(item.transform, true);
            Box("Occluder", new Vector3(-1f, 0.5f, 0f), occluder);
            Physics.SyncTransforms();

            var world = new SupermatterArcWorld();
            world.Begin(null, 0, null);
            var into = new List<SupermatterArcTarget>();
            Gather(world, into);

            Assert.AreEqual(1, world.Sorts, "only the item's own collider is sorted");
            Assert.AreEqual(1, into.Count);
            Assert.AreSame(item, into[0].Handle);
        }

        private static void Gather(SupermatterArcWorld world, List<SupermatterArcTarget> into)
        {
            var source = new SupermatterArcTarget(SupermatterArcTargetKind.Machine, null, Vector2Int.zero, Vector3.up);
            world.Gather(source, 3, into);
        }

        private Item MakeItem(Vector3 position)
        {
            GameObject go = Box("Item", position, 0);
            Item item = go.AddComponent<Item>();
            item.Init("TestItem", 1f, new List<SS3D.Systems.Trait>());
            return item;
        }

        private GameObject Box(string name, Vector3 position, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.position = position;
            go.AddComponent<BoxCollider>().size = Vector3.one * 0.5f;
            _created.Add(go);
            return go;
        }
    }
}
