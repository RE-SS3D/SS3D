using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Which loose items float on the floor's liquid (<see cref="FloorLiquidFloating"/>): a light one lying on a deep tile, and
    /// not one on a shallow or dry tile, held still, or up on a shelf over the water.
    /// </summary>
    public sealed class FloorLiquidFloatingTests
    {
        private const byte Water = 1;
        private const float Deep = 5f;

        private static readonly FloorLiquidTraits[] Kinds =
        {
            new(),
            new(0.5f, 1.3f, FloorLiquidDrying.Stays, 120f, FloorLiquidSlip.Water),
        };

        private readonly List<Item> _items = new();
        private FloorLiquidTiles _tiles;
        private FloorLiquidFloating _floating;

        [SetUp]
        public void SetUp()
        {
            var terrain = new FakeFloorTerrain();
            terrain.Floor(0, 0, 3, 0);
            _tiles = new FloorLiquidTiles(terrain, new FakeFloorLiquidGrid(terrain), Kinds, 1.2f, 0.12f);
            _tiles.Pour(new TileCoord(0, 0, 0), Vector2.zero, 0f, new FloorLiquidMix(Water, Deep));
            _floating = new GameObject("floating").AddComponent<FloorLiquidFloating>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Item item in _items)
            {
                SceneRegistry<Item>.Unregister(item);
                Object.DestroyImmediate(item.gameObject);
            }

            _items.Clear();
            Object.DestroyImmediate(_floating.gameObject);
            _tiles.Dispose();
        }

        [Test]
        public void ALightItem_OnADeepTile_Floats_AndStopsWhenTheLiquidIsGone()
        {
            AddItem(Vector3.zero);

            _floating.Find(_tiles, null);
            Assert.That(_floating.Count, Is.EqualTo(1));

            _tiles.Clear();
            _floating.Find(_tiles, null);
            Assert.That(_floating.Count, Is.Zero, "gravity sets it down");
        }

        [Test]
        public void OneOnADryTile_HeldStill_OrUpOnAShelf_DoesNot()
        {
            AddItem(new Vector3(2f, 0f, 0f));
            AddItem(new Vector3(0f, 1.5f, 0f));
            AddItem(Vector3.zero).isKinematic = true;

            _floating.Find(_tiles, null);

            Assert.That(_floating.Count, Is.Zero);
        }

        [Test]
        public void OneOnAShallowTile_DoesNot()
        {
            _tiles.Pour(new TileCoord(0, 3, 0), Vector2.zero, 0f, new FloorLiquidMix(Water, 0.3f));
            AddItem(new Vector3(3f, 0f, 0f));

            _floating.Find(_tiles, null);

            Assert.That(_floating.Count, Is.Zero);
        }

        private Rigidbody AddItem(Vector3 position)
        {
            var made = new GameObject("item") { layer = LayerMask.NameToLayer("Items") };
            made.transform.position = position;
            made.AddComponent<BoxCollider>().size = Vector3.one * 0.1f;
            Item item = made.AddComponent<Item>();
            SceneRegistry<Item>.Register(item);
            _items.Add(item);
            Physics.SyncTransforms();
            return made.GetComponent<Rigidbody>();
        }
    }
}
