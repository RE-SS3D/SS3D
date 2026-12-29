using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>
    /// A heap dumped all over the running belts at once, every item among crates and people, is launched to the last thing, with
    /// launches going off while it still moves. A pile's jams, bounces and leftovers come only from physics.
    /// </summary>
    public partial class TrashRoomEveryItemScenarios
    {
        private const int Crates = 7;
        private const int People = 4;

        /// <summary>From a tile's middle, so that what is dropped comes down over the belt.</summary>
        private const float Within = 0.38f;

        /// <summary>Past the driver by this much is out in space, metres; and this far the other way is in the hall, down the stacker's chute.</summary>
        private const float PileOut = 1.7f;
        private const float InHall = 6.5f;

        private const float LongestSeconds = 240f;

        /// <summary>The belt from the stacker to its chute, from the driver. What lies there goes to the hall, not to space.</summary>
        private static readonly Vector3 StackBelt = new(3f, 0f, -3f);

        private readonly List<(string Name, Transform Thing)> _left = new();
        private readonly Dictionary<Transform, Ragdoll> _people = new();

        [UnityTest]
        [Timeout(400000)]
        public IEnumerator AHeapAllOverTheBelts_IsLaunchedToTheLastThing([Values(6)] int seed, [Values(true, false)] bool machinesOff)
        {
            _left.Clear();
            _people.Clear();
            System.Random random = new(seed);
            yield return Begin(machinesOff);

            List<Vector3> tiles = Object.FindObjectsByType<ConveyorBelt>(FindObjectsSortMode.None).Select(belt => belt.transform.position)
                .Where(place => Vector3.Distance(place, _driver + StackBelt) > 0.5f)
                .Append(_driver).OrderBy(place => place.x).ThenBy(place => place.z).ToList();
            DropCratesAndPeople(tiles, random);
            yield return DropEveryItem(tiles, random);
            int all = _left.Count;
            Note(seed, $"{all} things dropped on {tiles.Count} tiles");

            // Launches go off at any moment, over whatever is in the doorways just then.
            float end = Time.time + LongestSeconds;
            float next = 0f;
            float realEnd = Time.realtimeSinceStartup + 300f;
            while (_left.Count > 0 && Time.time < end && Time.realtimeSinceStartup < realEnd)
            {
                if (Time.time >= next)
                {
                    next = Time.time + 11f + ((float)random.NextDouble() * 6f);
                    Press("Launch");
                }

                yield return null;
                _left.RemoveAll(one => one.Thing == null || one.Thing.position.x < _driver.x - PileOut
                    || one.Thing.position.x > _driver.x + InHall || IsStandingOffTheBelts(one.Thing));
            }

            Note(seed, $"{_left.Count} left after {LongestSeconds - (end - Time.time):F0} s");
            string[] lines = _left.Select(one => $"{one.Name} at {one.Thing.position - _driver}"
                + (one.Thing.TryGetComponent(out Rigidbody body) ? $" middle {body.worldCenterOfMass - _driver} still {body.isKinematic}" : string.Empty)).ToArray();
            Assert.IsEmpty(lines, $"{lines.Length} of {all} were not launched: {string.Join("; ", lines)}");
        }

        /// <summary>
        /// The heap may push somebody on their feet off a belt, or up onto the stacker's chute and the glass round it. They are
        /// not lost: they walk.
        /// </summary>
        private bool IsStandingOffTheBelts(Transform thing)
        {
            if (!_people.TryGetValue(thing, out Ragdoll person) || !person.TakesUprightPushes)
            {
                return false;
            }

            Vector3 feet = person.transform.position - _driver;
            return feet.y < 0.1f || (feet.y > 1f && Mathf.Abs(feet.x - 2f) < 0.6f && Mathf.Abs(feet.z + 3f) < 0.6f);
        }

        private static void Note(int seed, string text) => Debug.Log($"[Pile] seed {seed}: {text}");

        private static float Off(System.Random random) => ((float)random.NextDouble() - 0.5f) * 2f * Within;

        /// <summary>One to a tile, crooked and off the middle, half of the people lying down.</summary>
        private void DropCratesAndPeople(List<Vector3> tiles, System.Random random)
        {
            Queue<Vector3> free = new(tiles.OrderBy(_ => random.Next()));
            TileSubSystem map = SubSystems.Get<TileSubSystem>();
            TileObjectSo[] freight = Prefabs<FurnitureParcel>().Select(prefab => map.GetAsset(prefab.name) as TileObjectSo)
                .Where(tile => tile != null).OrderBy(_ => random.Next()).Take(Crates).ToArray();
            Assert.AreEqual(Crates, freight.Length);
            foreach (TileObjectSo tile in freight)
            {
                // Built on a free tile of the hall, for a placed crate knows its tile, and moved from there.
                Assert.IsTrue(FreeTile.TryFindNear(map.CurrentMap, tile, Vector3.zero, Direction.North, out Vector3 cell));
                GameObject made = map.Construction.TryPlaceTile(tile, cell, Direction.North, replaceExisting: false).Instance;
                made.transform.SetPositionAndRotation(free.Dequeue() + new Vector3(Off(random) * 0.5f, 0f, Off(random) * 0.5f),
                    Quaternion.Euler(0f, random.Next(360), 0f));
                _left.Add((tile.name, made.transform));
            }

            for (int i = 0; i < People; i++)
            {
                Vector3 place = free.Dequeue() + new Vector3(Off(random) * 0.5f, ConveyorBelt.Top, Off(random) * 0.5f);
                Entity person = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(place, Quaternion.identity);
                Ragdoll ragdoll = person.GetComponentInChildren<Ragdoll>();
                if (i % 2 == 0)
                {
                    ragdoll.ServerApplyBlast(Vector3.down * 0.1f, knockdown: true);
                }

                Transform hips = person.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips);
                _people[hips] = ragdoll;
                _left.Add(($"person {i}", hips));
            }
        }

        /// <summary>Every item there is, each at any place, height and angle where its whole size is free.</summary>
        private IEnumerator DropEveryItem(List<Vector3> tiles, System.Random random)
        {
            Queue<NetworkObject> waiting = new(Prefabs<Item>().OrderBy(_ => random.Next()));
            while (waiting.Count > 0)
            {
                for (int i = 0; i < 10 && waiting.Count > 0; i++)
                {
                    NetworkObject prefab = waiting.Dequeue();
                    Vector3 aside = _driver + (Vector3.up * 50f);
                    NetworkObject made = Object.Instantiate(prefab, aside, Quaternion.Euler(random.Next(360), random.Next(360), random.Next(360)));
                    Physics.SyncTransforms();
                    Bounds size = new(aside, Vector3.one * 0.05f);
                    foreach (Collider collider in made.GetComponentsInChildren<Collider>().Where(one => one.enabled && !one.isTrigger))
                    {
                        size.Encapsulate(collider.bounds);
                    }

                    if (!TryFindRoom(tiles, random, size.center - aside, size.extents, out Vector3 place))
                    {
                        // The heap is still in the way: later.
                        Object.DestroyImmediate(made.gameObject);
                        waiting.Enqueue(prefab);
                        continue;
                    }

                    made.transform.position = place;
                    InstanceFinder.ServerManager.Spawn(made);
                    Item item = made.GetComponent<Item>();
                    Physics.SyncTransforms();
                    Rigidbody body = item.GetComponent<Rigidbody>();
                    if (body != null)
                    {
                        // By its middle: a loose pipe's is a metre from its pivot, once it knows which piece it is.
                        item.transform.position += place + (size.center - aside) - body.worldCenterOfMass;
                    }

                    item.ServerLaunch(Vector3.down * 0.5f, Vector3.zero);
                    _left.Add((prefab.name, item.transform));
                    Physics.SyncTransforms();
                }

                yield return new WaitForFixedUpdate();
            }
        }

        private static bool TryFindRoom(List<Vector3> tiles, System.Random random, Vector3 middle, Vector3 extents, out Vector3 place)
        {
            place = default;
            for (int tries = 0; tries < 20; tries++)
            {
                // All of it under the wall tops: over them it would roll down the outside.
                float height = Mathf.Min(0.5f + ((float)random.NextDouble() * 1.7f), StationBounds.LowWallTop - 0.1f - extents.y);
                place = tiles[random.Next(tiles.Count)] - middle + new Vector3(Off(random), height, Off(random));
                if (!Physics.CheckBox(place + middle, extents, Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
