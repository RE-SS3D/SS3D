using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>
    /// Decompression through broken glass (owner, 2026-12-05: "the player should fly out of the window through the wall"):
    /// a dual-grid window whose glass breaks leaves its empty frame, and a glass panel leaves its grille, and in both the
    /// room vents and the wind carries a body out through what is left, as it does through a hull wall that is gone.
    /// </summary>
    public partial class EnvironmentScenarios
    {
        /// <summary>The hull wall west of the main room, beside which the body stands.</summary>
        private static Vector3 WindowCell => new(ScenarioAtmos.MainRoom.xMin - 1, 0f, -1f);

        // Guards: the control for the two below: a body beside a hull wall that goes is carried out into space.
        // Not cheaper because: needs the live wind field, the body's wind push and the tile colliders together.
        [UnityTest]
        public IEnumerator HullBreach_BlowsBodyOutThroughTheHole()
        {
            ChangesRoom = true;
            yield return StandBesideTheHull();

            Assert.IsTrue(Tiles.Construction.TryClearTile(WindowCell, TileLayer.Turf, Direction.North).Success,
                "The hull wall is removed");

            yield return AssertBodyBlownOut("through the hole in the hull");
        }

        // Guards: broken dual-grid glass leaves a frame that vents the room, and the wind carries a body out through the
        // frame rather than pinning it there.
        // Not cheaper because: needs the glass-to-frame swap, the atmos cell reopening and body physics against the frame.
        [UnityTest]
        public IEnumerator BrokenDualGridWindow_BlowsBodyOutThroughTheFrame()
        {
            ChangesRoom = true;
            Place("DualGridSteelWindow", TileLayer.Turf);
            yield return StandBesideTheHull();

            BreakGlass();
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(Coord, TileLayer.Turf, Direction.North, out ITileOccupant turf)
                && ((PlacedTileObject)turf).NameString == WindowFrameRules.Frame, "The glass broke and left its frame");

            yield return AssertBodyBlownOut("through the empty frame");
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(Coord, TileLayer.Turf, Direction.North, out _),
                "The frame still stands");
        }

        // Guards: a broken glass panel leaves its grille, the room vents through it, and the wind carries a body out
        // through the grille.
        // Not cheaper because: needs the glass panel clearing over its grille, atmos and body physics against the grille.
        [UnityTest]
        public IEnumerator BrokenGlassPanel_BlowsBodyOutThroughTheGrille()
        {
            ChangesRoom = true;
            Place(GlassPanelRules.GlassPanel, TileLayer.Turf);
            Place(GlassPanelRules.Grille, TileLayer.FurnitureBase);
            yield return StandBesideTheHull();

            BreakGlass();
            Assert.IsFalse(Tiles.QueryService.TryGetOccupant(Coord, TileLayer.Turf, Direction.North, out _),
                "The glass panel broke");

            yield return AssertBodyBlownOut("through the grille");
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(Coord, TileLayer.FurnitureBase, Direction.North, out _),
                "The grille still stands");
        }

        private static TileCoord Coord => Tiles.QueryService.WorldToTile(WindowCell);

        /// <summary>Puts a tile in the hull, the test room's walls being classic ones (the build check is for the map editor).</summary>
        private static void Place(string asset, TileLayer layer)
        {
            Assert.IsTrue(Tiles.GetAsset(asset) is TileObjectSo tile, $"{asset} is a tile asset");
            Assert.IsTrue(Tiles.Construction.TryPlaceTile((TileObjectSo)Tiles.GetAsset(asset), WindowCell, Direction.North,
                replaceExisting: true, skipBuildCheck: true).Success, $"{asset} is placed in the hull");
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(Coord, layer, Direction.North, out _), $"{asset} stands on {layer}");
        }

        private static void BreakGlass() =>
            Assert.IsTrue(SubSystems.Get<StructuralDamageSubSystem>().TryApplyStructuralDamage(Coord, 1000f,
                StructuralDamageSource.Console), "The glass is struck");

        /// <summary>The body stands a metre and a half inside the hull, level with the window, and the room settles.</summary>
        private IEnumerator StandBesideTheHull()
        {
            Teleport(Body, new Vector3(WindowCell.x + 1.5f, Body.transform.position.y, WindowCell.z));
            yield return Hold(1f);
        }

        private IEnumerator AssertBodyBlownOut(string how)
        {
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            float outside = WindowCell.x - 0.6f;
            float closest = float.PositiveInfinity;
            for (float elapsed = 0f; elapsed < 10f && ragdoll.WindSamplePosition.x >= outside; elapsed += Time.deltaTime)
            {
                closest = Mathf.Min(closest, ragdoll.WindSamplePosition.x);
                yield return null;
            }

            Assert.That(ragdoll.WindSamplePosition.x, Is.LessThan(outside),
                $"The wind carries the body out {how}; it got to x = {closest:F2}, the hull's outer face is at {WindowCell.x - 0.5f:F2}");
        }
    }
}
