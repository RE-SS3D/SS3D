using NUnit.Framework;
using SS3D.Systems.Area;
using SS3D.Systems.Electricity;
using SS3D.Systems.Electricity.SystemsView;
using SS3D.Systems.Persistence;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Rooms that need no power (a shuttle's): their machines and lights run with no APC, and maps keep the setting.</summary>
    public sealed class NoPowerRoomTests
    {
        [Test]
        public void ItsMachinesRun_AndSwitchOffWhenTheRoomNeedsPowerAgain()
        {
            UnmeteredRooms rooms = new();
            Consumer machine = new();
            rooms.BeginRebuild();
            rooms.Add(machine);
            rooms.EndRebuild();
            rooms.Tick(1f);
            rooms.Tick(1f);
            Assert.AreEqual(PowerStatus.Powered, machine.PowerStatus);
            Assert.AreEqual(1, machine.Writes, "set once: writing it every tick would flicker the synced state");
            Assert.AreEqual(2, machine.Funded, "a machine on grid power is given its share each tick");

            rooms.BeginRebuild();
            rooms.EndRebuild();
            Assert.AreEqual(PowerStatus.Inactive, machine.PowerStatus);
            rooms.Tick(1f);
            Assert.AreEqual(PowerStatus.Inactive, machine.PowerStatus);
        }

        [TestCase(true, true, AreaLightingState.Normal)]
        [TestCase(true, false, AreaLightingState.Dark)]
        [TestCase(false, true, AreaLightingState.Dark)]
        public void WithNoApc_ItsLightsFollowTheWallSwitch(bool needsNoPower, bool switchOn, AreaLightingState expected) =>
            Assert.AreEqual(expected, AreaLightingStateDeriver.WithoutApc(new AreaRecord { NeedsNoPower = needsNoPower, LightingSwitchOn = switchOn }));

        [Test]
        public void AMapKeepsIt_AndAnOlderMapLoadsWithItOff()
        {
            List<GameObject> objects = new();
            try
            {
                TileMapTestUtilities.EnsureTestAssetsRegistered();
                TileMapTestUtilities.MapContext map = TileMapTestUtilities.CreateContext(objects);
                AreaRegistry registry = new();
                AreaPaintingService painting = new(map.Map, map.Query, registry, new List<IAreaApcOrigin>()) { HasAuthoredAreas = true };
                registry.Register(new AreaRecord { Id = new AreaId(1), DisplayName = "Shuttle", NeedsNoPower = true, AiAccess = AreaAiAccess.Hidden });
                // A painted room with no tile of its own is dropped on load.
                TileMapTestUtilities.PlacePlenum(map, Vector3.zero);
                map.Map.TrySetAreaId(new TileCoord(map.Map.MapId, 0, 0), 1);
                SavedAreaRecord[] saved = painting.CaptureRecords();
                registry.Clear();
                painting.RestoreRecords(saved, true);
                Assert.IsTrue(registry.TryGet(new AreaId(1), out AreaRecord room));
                Assert.IsTrue(room.NeedsNoPower);
                Assert.AreEqual(AreaAiAccess.Hidden, room.AiAccess);
            }
            finally
            {
                foreach (GameObject made in objects)
                {
                    if (made != null)
                        Object.DestroyImmediate(made);
                }
            }

            Assert.IsFalse(JsonUtility.FromJson<SavedAreaRecord>("{\"id\":1,\"displayName\":\"Bridge\"}").needsNoPower);
        }

        private sealed class Consumer : IPowerConsumer, IGridOnlyConsumer
        {
            private PowerStatus _status = PowerStatus.Inactive;

            public int Writes { get; private set; }
            public int Funded { get; private set; }
            public float PowerNeeded => 1f;
            public PowerChannel Channel => PowerChannel.Equipment;
            public PlacedTileObject TileObject => null;

            public PowerStatus PowerStatus
            {
                get => _status;
                set
                {
                    _status = value;
                    Writes++;
                }
            }

            public void ServerOnFunded(float kilowatts, float tickSeconds) => Funded++;
        }
    }
}
