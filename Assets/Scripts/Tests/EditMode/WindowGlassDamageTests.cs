using System.Collections.Generic;
using EditorTests;
using NUnit.Framework;
using SS3D.Systems.Assembly;
using SS3D.Systems.Construction;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The glass of the experimental dual-grid windows and the glass panel is damaged on its own (owner, 2026-12-05,
    /// "by where the hit lands"): <see cref="StructuralHitResolver"/> picks the piece a hit meets first, a glazed window's
    /// frame keeps its own pool (<see cref="WindowFrameIntegrity"/>), and broken glass leaves the empty frame
    /// (<see cref="WindowFrameRules"/>), which lets air through and can be glazed again.
    /// </summary>
    public sealed class WindowGlassDamageTests
    {
        private static readonly Vector3 Cell = new(40, 0, 40);

        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _objects.Count - 1; i >= 0; i--)
            {
                if (_objects[i] != null)
                    Object.DestroyImmediate(_objects[i]);
            }

            _objects.Clear();
        }

        // ------------------------------------------------------------------ hit location

        [Test]
        public void Resolver_HitAtGlassHeight_LandsOnTheGlass()
        {
            PlacedTileObject window = BuildWindowObject(EmptyFrameSo(false));
            var pieces = new List<StructuralHitTarget>
            {
                new(window, StructuralPiece.Glass),
                new(window, StructuralPiece.Frame),
            };

            Assert.IsTrue(StructuralHitResolver.TryPick(pieces, new Vector3(0f, 1.2f, -0.5f), Vector3.forward, out var target));
            Assert.AreEqual(StructuralPiece.Glass, target.Piece);
        }

        [Test]
        public void Resolver_HitOnTheSill_LandsOnTheFrame()
        {
            PlacedTileObject window = BuildWindowObject(EmptyFrameSo(false));
            var pieces = new List<StructuralHitTarget>
            {
                new(window, StructuralPiece.Glass),
                new(window, StructuralPiece.Frame),
            };

            Assert.IsTrue(StructuralHitResolver.TryPick(pieces, new Vector3(0f, 0.2f, -0.5f), Vector3.forward, out var target));
            Assert.AreEqual(StructuralPiece.Frame, target.Piece);
        }

        [Test]
        public void Resolver_NoDirection_TakesTheGlassFirst()
        {
            PlacedTileObject window = BuildWindowObject(EmptyFrameSo(false));
            var pieces = new List<StructuralHitTarget>
            {
                new(window, StructuralPiece.Glass),
                new(window, StructuralPiece.Frame),
            };

            Assert.IsTrue(StructuralHitResolver.TryPick(pieces, new Vector3(0f, 0.2f, -0.5f), Vector3.zero, out var target));
            Assert.AreEqual(StructuralPiece.Glass, target.Piece);
        }

        [Test]
        public void Resolver_RayMissingEveryMesh_TakesTheGlassFirst()
        {
            PlacedTileObject window = BuildWindowObject(EmptyFrameSo(false));
            var pieces = new List<StructuralHitTarget>
            {
                new(window, StructuralPiece.Glass),
                new(window, StructuralPiece.Frame),
            };

            // Past the side of the 1 m wide pieces.
            Assert.IsTrue(StructuralHitResolver.TryPick(pieces, new Vector3(3f, 0.2f, -0.5f), Vector3.forward, out var target));
            Assert.AreEqual(StructuralPiece.Glass, target.Piece);
        }

        [Test]
        public void Resolver_DamageOverlays_AreNotPieces()
        {
            PlacedTileObject window = BuildWindowObject(EmptyFrameSo(false));
            Quad("Steel wall damage overlay", window.transform, 0f, 2.4f, -0.3f);

            // At glass height only the overlay stands in front of the pane; it is no part of the frame.
            Assert.IsFalse(StructuralHitResolver.TryRaycastPiece(new StructuralHitTarget(window, StructuralPiece.Frame),
                new Ray(new Vector3(0f, 1.2f, -1f), Vector3.forward), out _));
        }

        // ------------------------------------------------------------------ the glazed window's two pools

        [Test]
        public void ConsoleHit_DamagesTheGlass_NotTheFrame()
        {
            Setup setup = PlaceGlazedWindow();

            Assert.IsTrue(setup.Service.TryApplyStructuralDamage(setup.Coord, 10f, StructuralDamageSource.Console));

            PlacedTileObject window = Turf(setup);
            Assert.AreEqual(StructuralIntegrityRules.DefaultWindowMaxIntegrity - 10f, window.IntegrityRemaining, 0.001f);
            Assert.Less(window.GetComponent<WindowFrameIntegrity>().Remaining, 0f, "The frame was never struck");
        }

        [Test]
        public void FrameHit_DamagesTheFrame_LikeSteel_AndLeavesTheGlass()
        {
            Setup setup = PlaceGlazedWindow();
            PlacedTileObject window = Turf(setup);

            Assert.IsTrue(setup.Service.TryApplyStructuralDamage(new StructuralHitTarget(window, StructuralPiece.Frame),
                setup.Coord, 40f, StructuralDamageSource.Console));

            WindowFrameIntegrity frame = window.GetComponent<WindowFrameIntegrity>();
            Assert.AreEqual(StructuralIntegrityRules.DefaultWindowFrameMaxIntegrity - 40f, frame.Remaining, 0.001f);
            Assert.AreEqual(StructuralIntegrityStage.Damaged, frame.Stage);
            Assert.AreEqual(StructuralIntegrityStage.Intact, window.IntegrityStage, "The glass is untouched");
        }

        [Test]
        public void FrameHit_ResistsWeaponsLikeAWall()
        {
            Setup setup = PlaceGlazedWindow();
            PlacedTileObject window = Turf(setup);

            // A crowbar (blunt 3.2) never dents a steel wall; it would crack the glass.
            Assert.IsTrue(setup.Service.TryApplyStructuralDamage(new StructuralHitTarget(window, StructuralPiece.Frame),
                setup.Coord, 3.2f, StructuralDamageSource.Melee, StructuralDamageKind.Blunt));

            Assert.AreEqual(StructuralIntegrityRules.DefaultWindowFrameMaxIntegrity,
                window.GetComponent<WindowFrameIntegrity>().Remaining, 0.001f);
        }

        [Test]
        public void BreakingTheGlass_LeavesTheEmptyFrame_WithTheFramesIntegrity()
        {
            Setup setup = PlaceGlazedWindow();
            PlacedTileObject window = Turf(setup);
            setup.Service.TryApplyStructuralDamage(new StructuralHitTarget(window, StructuralPiece.Frame), setup.Coord, 25f,
                StructuralDamageSource.Console);

            Assert.IsTrue(setup.Service.TryApplyStructuralDamage(setup.Coord, 100f, StructuralDamageSource.Console));

            PlacedTileObject empty = Turf(setup);
            Assert.IsNotNull(empty, "The frame stands where the window was");
            Assert.AreEqual(WindowFrameRules.Frame, empty.NameString);
            Assert.AreEqual(StructuralIntegrityRules.DefaultWindowFrameMaxIntegrity - 25f, empty.IntegrityRemaining, 0.001f);
        }

        [Test]
        public void EmptyFrame_LetsAirThrough_ButStillStandsAsAWindow()
        {
            Setup setup = PlaceGlazedWindow();
            setup.Service.TryApplyStructuralDamage(setup.Coord, 100f, StructuralDamageSource.Console);

            Assert.IsTrue(setup.Context.Query.TryGetOccupancy(setup.Coord, out TileOccupancy occupancy));
            Assert.IsTrue(occupancy.HasWall);
            Assert.IsTrue(occupancy.IsWindow);
            Assert.IsFalse(occupancy.BlocksVision);
            Assert.IsFalse(occupancy.IsAirtight);
            Assert.AreEqual(0, occupancy.BlockedEdges);
        }

        [Test]
        public void BreakingTheFrame_ClearsTheWholeWindow()
        {
            Setup setup = PlaceGlazedWindow();
            PlacedTileObject window = Turf(setup);

            Assert.IsTrue(setup.Service.TryApplyStructuralDamage(new StructuralHitTarget(window, StructuralPiece.Frame),
                setup.Coord, 1000f, StructuralDamageSource.Console));

            Assert.IsNull(Turf(setup));
        }

        [Test]
        public void Blast_StrikesGlassAndFrame()
        {
            Setup setup = PlaceGlazedWindow();

            Assert.IsTrue(setup.Service.TryApplyStructuralDamage(setup.Coord, 40f, StructuralDamageSource.Blast));

            PlacedTileObject empty = Turf(setup);
            Assert.AreEqual(WindowFrameRules.Frame, empty.NameString, "40 breaks the 32 of glass");
            Assert.AreEqual(StructuralIntegrityRules.DefaultWindowFrameMaxIntegrity - 40f, empty.IntegrityRemaining, 0.001f,
                "and dents the frame in the same blast");
        }

        // ------------------------------------------------------------------ the glass panel on its grille

        [Test]
        public void Blast_StrikesTheGlassPanelAndItsGrille()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            TileObjectSo panel = WallSo(GlassPanelRules.GlassPanel);
            TileObjectSo grille = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, GlassPanelRules.Grille);
            grille.genericType = TileObjectGenericType.None;
            grille.structuralDamageEnabled = true;
            grille.impactMaterial = StructuralMaterialOverride.Metal;
            Assert.IsTrue(context.Map.PlaceTileObject(panel, Cell, Direction.North, true, false, false, out _));
            Assert.IsTrue(context.Map.PlaceTileObject(grille, Cell, Direction.North, true, false, false, out _));
            TileCoord coord = context.Query.WorldToTile(Cell);
            var service = new StructuralDamageService(context.Query, context.Construction);

            Assert.IsTrue(service.TryApplyStructuralDamage(coord, 10f, StructuralDamageSource.Blast));

            Assert.IsTrue(context.Query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out ITileOccupant turf));
            Assert.IsTrue(context.Query.TryGetOccupant(coord, TileLayer.FurnitureBase, Direction.North, out ITileOccupant under));
            Assert.AreEqual(StructuralIntegrityRules.DefaultWindowMaxIntegrity - 10f, ((PlacedTileObject)turf).IntegrityRemaining, 0.001f);
            Assert.AreEqual(StructuralIntegrityRules.DefaultFurnitureMaxIntegrity - 10f, ((PlacedTileObject)under).IntegrityRemaining, 0.001f);
        }

        [Test]
        public void ConsoleHit_OnTheGlassPanel_LeavesItsGrille()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            TileObjectSo panel = WallSo(GlassPanelRules.GlassPanel);
            TileObjectSo grille = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, GlassPanelRules.Grille);
            grille.genericType = TileObjectGenericType.None;
            grille.structuralDamageEnabled = true;
            Assert.IsTrue(context.Map.PlaceTileObject(panel, Cell, Direction.North, true, false, false, out _));
            Assert.IsTrue(context.Map.PlaceTileObject(grille, Cell, Direction.North, true, false, false, out _));
            TileCoord coord = context.Query.WorldToTile(Cell);
            var service = new StructuralDamageService(context.Query, context.Construction);

            Assert.IsTrue(service.TryApplyStructuralDamage(coord, 100f, StructuralDamageSource.Console));

            Assert.IsFalse(context.Query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out _), "The glass broke");
            Assert.IsTrue(context.Query.TryGetOccupant(coord, TileLayer.FurnitureBase, Direction.North, out ITileOccupant under));
            Assert.AreEqual(StructuralIntegrityStage.Intact, ((PlacedTileObject)under).IntegrityStage, "The grille is untouched");
        }

        // ------------------------------------------------------------------ rules and construction

        [TestCase(false, StructuralIntegrityRules.DefaultWindowFrameMaxIntegrity)]
        [TestCase(true, StructuralIntegrityRules.DefaultReinforcedWindowFrameMaxIntegrity)]
        public void EmptyFrame_IsSteel_NotGlass(bool reinforced, float max)
        {
            TileObjectSo frame = EmptyFrameSo(reinforced);

            Assert.AreEqual(max, StructuralIntegrityRules.ResolveMaxIntegrity(frame));
            Assert.AreEqual(reinforced ? StructuralIntegrityRules.PlasteelStatic : StructuralIntegrityRules.SteelStatic,
                StructuralIntegrityRules.ResolveResistance(frame));
        }

        [Test]
        public void WindowFrameRules_PairEachWindowWithItsFrame()
        {
            Assert.AreEqual(WindowFrameRules.Frame, WindowFrameRules.FrameOf("DualGridSteelWindow"));
            Assert.AreEqual(WindowFrameRules.FrameReinforced, WindowFrameRules.FrameOf("DualGridSteelWindowReinforced"));
            Assert.AreEqual("DualGridSteelWindow", WindowFrameRules.WindowOf(WindowFrameRules.Frame));
            Assert.IsNull(WindowFrameRules.FrameOf("SteelWindow"), "The classic window still breaks whole");
            Assert.IsNull(WindowFrameRules.FrameOf(GlassPanelRules.GlassPanel), "The glass panel's grille is its own piece");
            Assert.IsNull(WindowFrameRules.FrameOf(GlassPanelRules.ShuttleWindow), "A shuttle window breaks whole");
        }

        [Test]
        public void EmptyFrame_CanBeGlazed_AndDismantled()
        {
            Setup setup = PlaceGlazedWindow();
            setup.Service.TryApplyStructuralDamage(setup.Coord, 100f, StructuralDamageSource.Console);
            PlacedTileObject empty = Turf(setup);
            empty.ServerSetIntegrity(StructuralIntegrityRules.DefaultWindowFrameMaxIntegrity, StructuralIntegrityStage.Intact);

            AssemblyStepRule glaze = ConstructionRecipes.Get(ConstructionStep.GlazeFrame);
            Assert.IsTrue(ConstructionObjectRules.Matches(glaze, empty, setup.Context.Map, (_, _) => false));
            Assert.AreEqual(WindowFrameRules.WindowOf(WindowFrameRules.Frame),
                ConstructionApply.ResultNameOnMap(glaze, experimentalWallsMap: true));
            Assert.AreEqual(ConstructionInput.GlassSheet, ConstructionInputs.InputOf(glaze));
            Assert.IsTrue(ConstructionObjectRules.Matches(ConstructionRecipes.Get(ConstructionStep.DismantleFrame), empty,
                setup.Context.Map, (_, _) => false));
        }

        // ------------------------------------------------------------------ decompression through what is left

        [Test]
        public void WindPassage_StartsAtKnockdownStrength_AndLastsUntilTheWindIsGone()
        {
            Vector3 knockdown = Vector3.left * SS3D.Systems.Atmospherics.AtmosWind.KnockdownSpeed;

            Assert.IsTrue(SS3D.Systems.Atmospherics.WindPassage.Carries(knockdown, alreadyPassing: false));
            Assert.IsFalse(SS3D.Systems.Atmospherics.WindPassage.Carries(knockdown * 0.9f, alreadyPassing: false),
                "A draught doesn't carry a body through a grille");
            Assert.IsTrue(SS3D.Systems.Atmospherics.WindPassage.Carries(knockdown * 0.1f, alreadyPassing: true),
                "An easing gust doesn't drop a body inside the frame");
            Assert.IsFalse(SS3D.Systems.Atmospherics.WindPassage.Carries(Vector3.zero, alreadyPassing: true));
        }

        // ------------------------------------------------------------------ helpers

        private readonly struct Setup
        {
            public Setup(TileMapTestUtilities.MapContext context, TileCoord coord, StructuralDamageService service)
            {
                Context = context;
                Coord = coord;
                Service = service;
            }

            public TileMapTestUtilities.MapContext Context { get; }
            public TileCoord Coord { get; }
            public StructuralDamageService Service { get; }
        }

        private Setup PlaceGlazedWindow()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            TileObjectSo frame = EmptyFrameSo(false);

            GameObject prefab = new("EditModeGlazedWindowPrefab");
            _objects.Add(prefab);
            prefab.AddComponent<PlacedTileObject>();
            prefab.AddComponent<WindowFrameIntegrity>().EditorSet(frame);
            prefab.SetActive(false);
            TileObjectSo window = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "DualGridSteelWindow", prefab,
                "edit-mode-glazed-window");
            window.genericType = TileObjectGenericType.Wall;
            window.specificType = TileObjectSpecificType.Glass;

            Assert.IsTrue(context.Map.PlaceTileObject(window, Cell, Direction.North, true, false, false, out _));
            return new Setup(context, context.Query.WorldToTile(Cell),
                new StructuralDamageService(context.Query, context.Construction));
        }

        private static PlacedTileObject Turf(Setup setup) =>
            setup.Context.Query.TryGetOccupant(setup.Coord, TileLayer.Turf, Direction.North, out ITileOccupant turf)
                ? turf as PlacedTileObject
                : null;

        private static TileObjectSo WallSo(string name)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, name);
            so.genericType = TileObjectGenericType.Wall;
            so.specificType = TileObjectSpecificType.Glass;
            return so;
        }

        private static TileObjectSo EmptyFrameSo(bool reinforced)
        {
            TileObjectSo so = WallSo(reinforced ? WindowFrameRules.FrameReinforced : WindowFrameRules.Frame);
            so.specificType = TileObjectSpecificType.Steel;
            so.airtight = false;
            so.reinforced = reinforced;
            so.impactMaterial = StructuralMaterialOverride.Metal;
            return so;
        }

        /// <summary>
        /// A window at the origin facing south: a frame (a sill up to 0.4 m and a lintel from 2 m) on the root, and a pane
        /// child between them, all upright quads across x in the plane z = 0.
        /// </summary>
        private PlacedTileObject BuildWindowObject(TileObjectSo emptyFrame)
        {
            GameObject root = new("EditModeWindow");
            _objects.Add(root);
            PlacedTileObject placed = root.AddComponent<PlacedTileObject>();
            root.AddComponent<WindowFrameIntegrity>().EditorSet(emptyFrame);

            Mesh frame = new() { name = "Frame" };
            CombineInstance[] parts =
            {
                new() { mesh = QuadMesh(0f, 0.4f, 0f), transform = Matrix4x4.identity },
                new() { mesh = QuadMesh(2f, 2.4f, 0f), transform = Matrix4x4.identity },
            };
            frame.CombineMeshes(parts);
            root.AddComponent<MeshFilter>().sharedMesh = frame;
            root.AddComponent<MeshRenderer>();
            Quad(StructuralHitResolver.PaneChild, root.transform, 0.4f, 2f, 0f);
            return placed;
        }

        private GameObject Quad(string name, Transform parent, float bottom, float top, float z)
        {
            GameObject child = new(name);
            child.transform.SetParent(parent, false);
            child.AddComponent<MeshFilter>().sharedMesh = QuadMesh(bottom, top, z);
            child.AddComponent<MeshRenderer>();
            return child;
        }

        private static Mesh QuadMesh(float bottom, float top, float z)
        {
            Mesh mesh = new()
            {
                vertices = new[]
                {
                    new Vector3(-0.5f, bottom, z), new Vector3(0.5f, bottom, z),
                    new Vector3(0.5f, top, z), new Vector3(-0.5f, top, z),
                },
                triangles = new[] { 0, 2, 1, 0, 3, 2 },
            };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
