using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>Generic Delete on the live test room (Documents/architecture/2026-12_admin-inspector.md, Phase 1).</summary>
    [Category(TestCategories.Scenarios)]
    public class AdminInspectorDeleteScenarios : ScenarioFixture
    {
        /// <summary>The wall between the main room (x −2..2) and the side room (x 4..6).</summary>
        private const int DividingWallX = 3;

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        // Guards: the Generic kind's Delete takes a wall off the tile map (GenericInspectorKind.Delete → TryClearTile), so the cell frees and stops blocking air, and atmos fills it, rather than despawning the object under the map, which leaves the cell sealed for atmos · Not cheaper because: needs the live tile map, its network objects and atmos on a host
        [UnityTest]
        public IEnumerator Delete_OnAWall_ClearsItsCell()
        {
            ChangesRoom = true;
            Vector3 cell = FindDividingWall(out PlacedTileObject wall);
            TileCoord coord = Tiles.QueryService.WorldToTile(cell, Tiles.CurrentMap.MapId);
            Assert.IsTrue(Tiles.QueryService.TryGetOccupancy(coord, out TileOccupancy before) && before.BlockedEdges != 0, "The wall blocks air");
            AtmosSimulation atmos = SubSystems.Get<AtmosSubSystem>().Simulation;
            Assert.Less(atmos.GetCellPressure(coord), 1f, "The wall's cell holds no air");

            AdminInspectorSubSystem inspector = SubSystems.Get<AdminInspectorSubSystem>();
            Assert.IsTrue(inspector.TryResolve(InspectTarget.ForObject(wall.NetworkObject.ObjectId), "admin", out InspectSubject subject));
            Assert.IsInstanceOf<GenericInspectorKind>(InspectorKinds.For(subject), "A wall is Generic until the Tile kind lands");
            Assert.IsTrue(inspector.Engine.TryEdit(subject, GenericInspectorKind.DeleteKey, default, out _, out string detail), detail);
            yield return Hold(0.3f);

            Assert.IsTrue(wall == null, "The wall is despawned");
            Assert.IsFalse(Tiles.QueryService.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out _), "The map no longer holds it");
            Assert.IsTrue(Tiles.QueryService.TryGetOccupancy(coord, out TileOccupancy after) && after.BlockedEdges == 0, "Air passes the cell");

            // Atmos only hears through the tile map's clear: a bare despawn leaves its cell sealed and empty.
            yield return WaitFor(() => atmos.GetCellPressure(coord) > 50f, "the rooms' air fills the cell", 5f);
        }

        /// <summary>A plain steel wall cell on the dividing line, not a door or window.</summary>
        private static Vector3 FindDividingWall(out PlacedTileObject wall)
        {
            for (int z = -3; z <= 1; z++)
            {
                var candidate = new Vector3(DividingWallX, 0f, z);
                TileCoord coord = Tiles.QueryService.WorldToTile(candidate, Tiles.CurrentMap.MapId);
                if (Tiles.QueryService.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out ITileOccupant occupant)
                    && occupant is PlacedTileObject placed && placed.NameString == SS3D.Systems.Construction.ConstructionNames.Wall)
                {
                    wall = placed;
                    return candidate;
                }
            }

            Assert.Fail("The test room has a plain steel wall between its rooms");
            wall = null;
            return default;
        }
    }
}
