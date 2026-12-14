using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Admin;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the admin inspector's Tile kind on a floor tile near the body: a tile target resolves and one off the map
    // doesn't; swapping the floor for another and removing it each undo back to the old floor; a floor offered for the
    // wire layer is refused; pressure scales the cell's air, Vacuum empties it and undoes back; Spawn here spawns the
    // count (Documents/architecture/2026-12_admin-inspector.md Phase 5, TileInspectorKind, InspectTiles, TileInspectorAir)
    // · Not cheaper because: needs a loaded map, the construction service and the atmos simulation in a live round
    [Category(TestCategories.Scenarios)]
    public class AdminInspectorTileScenarios : ScenarioFixture
    {
        private const string Admin = "scenario";

        private static AdminInspectorSubSystem Inspector => SubSystems.Get<AdminInspectorSubSystem>();

        [UnityTest]
        public IEnumerator FloorTile_SwapAndRemove_UndoBackToTheOldFloor()
        {
            yield return null;
            Assert.IsFalse(Inspector.TryResolve(InspectTarget.ForTile(new TileCoord(0, 99999, 99999)), Admin, out _), "A tile off the map is refused");
            TileCoord coord = FloorNear();
            InspectSubject subject = Resolve(coord);
            PlacedTileObject floor = Floor(coord);
            string key = string.Concat(TileInspectorKind.LayerKeyPrefix, "Turf.", floor.Direction.ToString());
            string old = floor.tileObjectSO.NameString;
            InspectRow row = Describe(subject).Sections.Single(section => section.Title == "Layers").Rows.Single(r => r.Key == key);
            Assert.AreEqual(InspectRowType.Layer, row.Type);
            Assert.AreEqual("Floor", row.Label);

            string other = OtherFloor(old);
            Edit(subject, key, InspectValue.Of(other));
            Assert.AreEqual(other, Floor(coord).tileObjectSO.NameString, "Swap puts the picked floor down");
            Undo(subject, key);
            Assert.AreEqual(old, Floor(coord).tileObjectSO.NameString, "and its undo the old one back");

            Edit(subject, key + InspectCatalogs.RemoveSuffix, default);
            Assert.IsNull(Floor(coord), "× takes the floor away");
            Undo(subject, key + InspectCatalogs.RemoveSuffix);
            Assert.AreEqual(old, Floor(coord).tileObjectSO.NameString, "and its undo puts it back");

            Refused(subject, key, InspectValue.Of(WireAsset()), "goes on the Wire layer");
            Refused(subject, key, InspectValue.Of("NoSuchTile"), "No tile object");
        }

        [UnityTest]
        public IEnumerator FloorTile_Air_AndSpawnHere()
        {
            yield return null;
            TileCoord coord = FloorNear();
            InspectSubject subject = Resolve(coord);
            AtmosSimulation simulation = SubSystems.Get<AtmosSubSystem>().Simulation;
            Assume.That(TileInspectorAir.TryRead(coord, out _), "The tile has a cell of air");
            float before = simulation.GetCellPressure(coord);

            Edit(subject, TileInspectorAir.PressureKey, new InspectValue { Float = 50f });
            Assert.AreEqual(50f, simulation.GetCellPressure(coord), 0.5f, "Pressure scales the cell's moles");

            Edit(subject, TileInspectorAir.VacuumKey, default);
            Assert.Less(simulation.GetCellPressure(coord), 0.5f, "Vacuum empties the cell");
            Undo(subject, TileInspectorAir.VacuumKey);
            Assert.AreEqual(50f, simulation.GetCellPressure(coord), 0.5f, "and its undo puts the air back");

            Edit(subject, TileInspectorAir.NormalKey, default);
            Assert.AreEqual(AtmosConstants.StandardPressure, simulation.GetCellPressure(coord), 2f, "Normal air is station air");
            Assert.Greater(before, 0f);

            Edit(subject, TileInspectorKind.SpawnKey, new InspectValue { Text = Items.Crowbar, Int = 2 });
            StringAssert.StartsWith("Spawned 2", Log.For(subject.Target.LogKey)[0].Text, "Spawn here spawns the count");
        }

        private static AdminActionLog Log => Inspector.Engine.Log;

        /// <summary>A plain floor within a few tiles of the body, not the one it stands on.</summary>
        private TileCoord FloorNear()
        {
            TileCoord body = TileCoord.At(Body.transform.position, SubSystems.Get<TileSubSystem>().CurrentMap.MapId);
            for (int radius = 1; radius <= 4; radius++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    for (int y = -radius; y <= radius; y++)
                    {
                        TileCoord coord = new(body.MapId, body.Grid.x + x, body.Grid.y + y);
                        if (Floor(coord) != null && TileInspectorKind.Standing(coord).Count == 2)
                        {
                            return coord;
                        }
                    }
                }
            }

            Assert.Fail("No plain floor near the body");
            return default;
        }

        /// <summary>The floor on the tile's turf layer, or null.</summary>
        private static PlacedTileObject Floor(TileCoord coord)
        {
            SubSystems.Get<TileSubSystem>().QueryService.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out ITileOccupant there);
            return there is PlacedTileObject placed && placed.GenericType == TileObjectGenericType.Floor ? placed : null;
        }

        private static string OtherFloor(string old) => TileAssets()
            .First(tile => tile.layer == TileLayer.Turf && tile.genericType == TileObjectGenericType.Floor && tile.NameString != old).NameString;

        private static string WireAsset() => TileAssets().First(tile => tile.layer == TileLayer.Wire).NameString;

        private static IEnumerable<TileObjectSo> TileAssets() => SubSystems.Get<TileSubSystem>().Loader.Assets.OfType<TileObjectSo>();

        private static InspectSubject Resolve(TileCoord coord)
        {
            Assert.IsTrue(Inspector.TryResolve(InspectTarget.ForTile(coord), Admin, out InspectSubject subject), "The tile resolves");
            return subject;
        }

        private static InspectSnapshot Describe(InspectSubject subject) => Inspector.Engine.Snapshot(subject, InspectTab.Overview);

        private static void Edit(InspectSubject subject, string key, InspectValue value)
        {
            Assert.IsTrue(Inspector.Engine.TryEdit(subject, key, value, out InspectRefusal refusal, out string detail),
                $"{key} goes through ({refusal}: {detail})");
        }

        /// <summary>Undoes the newest line of <paramref name="key"/>, as the Log tab's arrow does.</summary>
        private static void Undo(InspectSubject subject, string key)
        {
            AdminLogEntry entry = Log.For(subject.Target.LogKey).First(line => line.Key == key && line.UndoOf == 0);
            Assert.IsTrue(Inspector.Engine.TryUndo(subject, entry.Id, out InspectRefusal refusal, out string detail),
                $"Undo of {key} goes through ({refusal}: {detail})");
        }

        private static void Refused(InspectSubject subject, string key, InspectValue value, string because)
        {
            Assert.IsFalse(Inspector.Engine.TryEdit(subject, key, value, out _, out string detail), $"{key} is refused");
            StringAssert.Contains(because, detail, "with the reason");
        }
    }
}
