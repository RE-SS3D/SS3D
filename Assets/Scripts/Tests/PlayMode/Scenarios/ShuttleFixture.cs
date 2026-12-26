using System.Collections;
using System.Reflection;
using FishNet;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>A shuttle built of tiles beside the test room, and flown.</summary>
    public abstract class ShuttleFixture : ScenarioFixture
    {
        /// <summary>The hull's walls stand this far from its middle; the room within is three tiles square.</summary>
        protected const int Wall = 2;

        protected ShuttleGrid Grid { get; private set; }

        protected TileMap Hull { get; private set; }

        protected static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTearDown]
        public IEnumerator RemoveShuttle()
        {
            if (Grid != null && Grid.IsSpawned)
            {
                Grid.ServerDespawn();
            }

            yield return null;
        }

        protected TileCoord Aboard(int x, int z) => new(Hull.MapId, x, z);

        /// <summary>A walled room of tiles under a grid's root, from the platform prefab without its own boxes.</summary>
        protected void BuildShuttle(Vector3 position, float yaw, string wall = "SteelWall")
        {
            NetworkObject root = Object.Instantiate(ShuttlePrefab(), position, Quaternion.Euler(0f, yaw, 0f));
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
            }

            Grid = root.GetComponent<ShuttleGrid>();
            typeof(ShuttleGrid).GetField("_deck", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Grid, default(Rect));
            InstanceFinder.ServerManager.Spawn(root);
            Assert.IsTrue(Tiles.TryGetMap(Grid.Id, out TileMap hull), "The shuttle has its own map");
            Hull = hull;
            for (int x = -Wall; x <= Wall; x++)
            {
                for (int z = -Wall; z <= Wall; z++)
                {
                    Place("Plenum", x, z);
                }
            }

            for (int x = -Wall; x <= Wall; x++)
            {
                for (int z = -Wall; z <= Wall; z++)
                {
                    Place(Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) == Wall ? wall : "TileGrey", x, z);
                }
            }

            Physics.SyncTransforms();
        }

        protected void Place(string asset, int x, int z) =>
            Assert.IsTrue(Hull.PlaceTileObject((TileObjectSo)Tiles.GetAsset(asset), new Vector3(x, 0f, z), Direction.North, true, false, false, out _),
                $"{asset} places aboard at {x}, {z}");

        private static NetworkObject ShuttlePrefab()
        {
            var prefabs = InstanceFinder.NetworkManager.SpawnablePrefabs;
            for (int i = 0; i < prefabs.GetObjectCount(); i++)
            {
                NetworkObject prefab = prefabs.GetObject(true, i);
                if (prefab != null && prefab.GetComponent<ShuttleGrid>() != null)
                {
                    return prefab;
                }
            }

            Assert.Fail("A shuttle prefab is spawnable");
            return null;
        }

        /// <summary>Flies the grid by <paramref name="move"/> and <paramref name="turn"/> degrees, a pose a tick, and lets it be shown at rest.</summary>
        protected IEnumerator Fly(Vector3 move, float turn, float seconds)
        {
            GridFrame from = Grid.Shown;
            uint start = InstanceFinder.TimeManager.Tick;
            float share = 0f;
            void Step()
            {
                share = Mathf.Clamp01((float)InstanceFinder.TimeManager.TicksToTime(InstanceFinder.TimeManager.Tick - start) / seconds);
                float eased = Mathf.SmoothStep(0f, 1f, share);
                Grid.ServerSetFrame(from.Position + (move * eased), from.Yaw + (turn * eased));
            }

            InstanceFinder.TimeManager.OnTick += Step;
            yield return Hold(seconds + 0.5f);
            InstanceFinder.TimeManager.OnTick -= Step;
            Assert.AreEqual(1f, share, "The flight is over");
            Assert.That(Vector3.Distance(Grid.Shown.Position, from.Position + move), Is.LessThan(0.01f), "The grid is where it was flown to");
        }
    }
}
