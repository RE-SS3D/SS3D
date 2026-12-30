using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using FishNet.Managing.Object;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SS3D.Tests
{
    // Guards: whatever goes down the trash pipes reaches the belts and can be launched, every item and crate there is (design disposal.md "The trash room") · Not cheaper because: each thing's own colliders and bodies meet the pipes, belts, bends, wall gaps and door only in physics
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Disposal)]
    public partial class TrashRoomEveryItemScenarios : ScenarioFixture
    {
        /// <summary>The hall's floor on the test map, tiles, its middle at the origin.</summary>
        private const int HallWidth = 25;
        private const int HallDepth = 19;

        /// <summary>One flush's worth.</summary>
        private const int Load = 60;

        /// <summary>Past the driver by this much is out in space, metres.</summary>
        private const float Out = 5f;

        /// <summary>A server that struggles, frames per second: whatever is only looked at now and then is looked at late.</summary>
        private const int SlowFrames = 4;

        private readonly List<(string Name, Item Item)> _items = new();
        private readonly List<string> _failures = new();
        private (int VSync, int Cap)? _pace;

        protected override string StationFixture => "Builds/Game/Data/StationTemplates/disposaltest.json";

        protected override bool ChecksRoomAir => false;

        private Vector3 _driver;

        private DisposalUnit Unit
        {
            get
            {
                Vector3 intake = _driver + new Vector3(7f, 0f, -7f);
                return Object.FindObjectsByType<DisposalUnit>(FindObjectsSortMode.None)
                    .OrderBy(one => Vector3.Distance(one.transform.position, intake)).First();
            }
        }

        [TearDown]
        public void RestorePace()
        {
            if (_pace is (int vSync, int cap))
            {
                QualitySettings.vSyncCount = vSync;
                UnityEngine.Application.targetFrameRate = cap;
                _pace = null;
            }
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator EveryItem_ReachesTheDriver_AndIsLaunched([Values(true, false)] bool machinesOff)
        {
            yield return Begin(machinesOff);
            yield return FlushEveryItem();
            yield return Settle(() => _items.All(one => one.Item == null || IsOnDriver(one.Item)), 40f);
            if (machinesOff)
            {
                // Switched on, the recycler and the stacking machine turn some of it into sheets.
                Report("gone on the way", _items.Where(one => one.Item == null));
            }

            else
            {
                // The nuclear disk refuses the recycler, which sends it back to some floor of the station.
                _items.RemoveAll(one => one.Item != null && one.Item.TryGetComponent(out StationBound _));
            }

            Report("not on the driver", _items.Where(one => one.Item != null && !IsOnDriver(one.Item)));

            SlowDown();
            Press("Launch");
            yield return Hold(8f);
            Report("not launched", _items.Where(one => one.Item != null && !IsOut(one.Item.transform)));
            Assert.IsEmpty(_failures);
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator EveryCrateAndLocker_AndAPerson_IsLaunched([Values(false, true)] bool slowServer)
        {
            yield return Begin(machinesOff: false);
            if (slowServer)
            {
                SlowDown();
            }

            DisposalUnit unit = Unit;
            DisposalSubSystem disposal = SubSystems.Get<DisposalSubSystem>();
            List<(string Name, FurnitureParcel Piece)> freight = new();
            foreach (NetworkObject prefab in Prefabs<FurnitureParcel>())
            {
                freight.Add((prefab.name, Place(prefab, unit).GetComponent<FurnitureParcel>()));
                yield return null;
                freight[^1].Piece.ServerStow();
            }

            disposal.ServerFlush(unit, Array.Empty<Item>(), Array.Empty<GameObject>(), null, freight.Select(one => one.Piece).ToList());
            Assert.IsTrue(disposal.ServerStow(Body.gameObject, unit));
            disposal.ServerFlush(unit, Array.Empty<Item>(), new[] { Body.gameObject }, null);

            // One crate fills the driver, so with the door left open it fires as each comes. The air rushing out may drag
            // the person on into the doorway.
            Press("Toggle");
            float end = Time.time + 30f + (freight.Count * 3f);
            while (Time.time < end && !(IsOut(Body.transform) && freight.All(one => IsOut(one.Piece.transform))))
            {
                yield return Hold(0.4f);
                if (freight.Any(one => !one.Piece.Stowed && IsAt(one.Piece.transform, _driver)) || IsAt(Body.transform, _driver)
                    || IsAt(Body.transform, _driver + Vector3.left))
                {
                    Press("Test fire");
                }
            }

            string[] left = freight.Where(one => !IsOut(one.Piece.transform))
                .Select(one => $"{one.Name} at {one.Piece.transform.position - _driver}, stowed {one.Piece.Stowed}").ToArray();
            Assert.IsEmpty(left, $"{left.Length} of {freight.Count} crates not launched");
            Assert.IsTrue(IsOut(Body.transform), $"The person is launched, not at {Body.transform.position - _driver}");
        }

        private static IEnumerable<NetworkObject> Prefabs<T>()
        {
            PrefabObjects prefabs = InstanceFinder.NetworkManager.SpawnablePrefabs;
            return Enumerable.Range(0, prefabs.GetObjectCount()).Select(id => prefabs.GetObject(true, id))
                .Where(prefab => prefab != null && prefab.TryGetComponent(out T _));
        }

        /// <summary>Built on a free tile of the hall, for a crate knows its tile: the cursor asks one for it.</summary>
        private static GameObject Place(NetworkObject prefab, DisposalUnit unit)
        {
            TileSubSystem map = SubSystems.Get<TileSubSystem>();
            if (map.GetAsset(prefab.name) is TileObjectSo tile)
            {
                for (int i = 0; i < HallWidth * HallDepth; i++)
                {
                    Vector3 cell = new((i % HallWidth) - (HallWidth / 2), 0f, (i / HallWidth) - (HallDepth / 2));
                    if (FreeTile.IsFree(map.CurrentMap, tile, cell, Direction.North))
                    {
                        return map.Construction.TryPlaceTile(tile, cell, Direction.North, replaceExisting: false).Instance;
                    }
                }
            }

            return Make(prefab, unit).gameObject;
        }

        private static NetworkObject Make(NetworkObject prefab, DisposalUnit unit)
        {
            NetworkObject made = Object.Instantiate(prefab, unit.transform.position, Quaternion.identity);
            InstanceFinder.ServerManager.Spawn(made);
            return made;
        }

        private static void Press(string label)
        {
            LaunchConsole launch = Object.FindFirstObjectByType<LaunchConsole>();
            List<PanelRow> rows = new();
            launch.DescribePanel(rows);
            launch.ServerPanelAction(rows.SelectMany(row => row.Buttons).Single(button => button.Text == label).Action);
        }

        private static IEnumerator Settle(Func<bool> done, float seconds)
        {
            float end = Time.time + seconds;
            while (!done() && Time.time < end)
            {
                yield return Hold(0.5f);
            }
        }

        private bool IsOut(Transform thing) => thing.position.x < _driver.x - Out;

        private static bool IsAt(Transform thing, Vector3 place) =>
            Mathf.Abs(thing.position.x - place.x) < 0.5f && Mathf.Abs(thing.position.z - place.z) < 0.5f;

        private bool IsOnDriver(Item item)
        {
            Vector3 off = item.transform.position - _driver;
            return Mathf.Abs(off.x) < 0.9f && Mathf.Abs(off.z) < 0.9f;
        }

        private void SlowDown()
        {
            _pace = (QualitySettings.vSyncCount, UnityEngine.Application.targetFrameRate);
            QualitySettings.vSyncCount = 0;
            UnityEngine.Application.targetFrameRate = SlowFrames;
        }

        private IEnumerator Begin(bool machinesOff)
        {
            ChangesRoom = true;
            _items.Clear();
            _failures.Clear();
            yield return WaitFor(() => Object.FindFirstObjectByType<StackingMachine>().IsPowered, "there is power", 20f);
            _driver = Object.FindFirstObjectByType<MassDriver>().transform.position;
            Object.FindFirstObjectByType<Recycler>().ServerSwitch(machinesOff);
            Object.FindFirstObjectByType<StackingMachine>().ServerSwitch(machinesOff);
            Object.FindFirstObjectByType<ConveyorLever>().ServerSet(1);
        }

        private IEnumerator FlushEveryItem()
        {
            DisposalUnit unit = Unit;
            List<Item> load = new();
            foreach (NetworkObject prefab in Prefabs<Item>())
            {
                load.Add(Make(prefab, unit).GetComponent<Item>());
                _items.Add((prefab.name, load[^1]));
                if (load.Count == Load)
                {
                    yield return Flush(unit, load);
                }
            }

            yield return Flush(unit, load);
        }

        private static IEnumerator Flush(DisposalUnit unit, List<Item> load)
        {
            // Before a physics step: made inside each other, they would fling themselves apart.
            SubSystems.Get<DisposalSubSystem>().ServerFlush(unit, load.ToList(), Array.Empty<GameObject>(), null);
            load.Clear();
            yield return Hold(0.5f);
        }

        /// <summary>Notes who fell short and goes on, so one run names everything that did.</summary>
        private void Report(string what, IEnumerable<(string Name, Item Item)> items)
        {
            string[] lines = items.Select(one => one.Item == null ? one.Name
                : $"{one.Name} at {one.Item.transform.position - _driver}, {one.Item.Holder.Kind}").ToArray();
            if (lines.Length > 0)
            {
                _failures.Add($"{lines.Length} of {_items.Count} items {what}: {string.Join("; ", lines)}");
                Debug.Log($"[EveryItem] {_failures[^1]}");
            }
        }
    }
}
