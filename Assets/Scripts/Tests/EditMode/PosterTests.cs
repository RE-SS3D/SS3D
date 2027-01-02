using System.Collections.Generic;
using System.IO;
using System.Linq;
using EditorTests;
using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Construction.Posters;
using SS3D.Systems.Examine;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Hanging, taking down and ripping posters (construction.md §9c, from /tg/ <c>poster.dm</c>): which face a player
    /// works, which walls take a poster, what the build check refuses, and that every wall poster can come down.
    /// </summary>
    public sealed class PosterTests
    {
        private const string PosterTilesFolder = "Assets/Content/Data/TileMap/Resources/Structures/WallMounts/Posters";
        private static readonly Vector3 Cell = new(20, 0, 20);

        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _objects.Count - 1; i >= 0; i--)
            {
                if (_objects[i] != null)
                {
                    Object.DestroyImmediate(_objects[i]);
                }
            }

            _objects.Clear();
        }

        [TestCase(0, 1, Direction.North)]
        [TestCase(1, 0, Direction.East)]
        [TestCase(0, -1, Direction.South)]
        [TestCase(-1, 0, Direction.West)]
        public void StandingStraightInFront_WorksTheFaceTowardYou(int dx, int dy, Direction expected)
        {
            Vector2Int wall = new(5, 5);
            Assert.IsTrue(PosterHangRules.TryFaceFor(wall, wall + new Vector2Int(dx, dy), out Direction face));
            Assert.AreEqual(expected, face);
            Assert.AreEqual(wall + new Vector2Int(dx, dy), PosterHangRules.FrontCell(wall, face), "The front cell is where you stood");
        }

        [TestCase(1, 1)]
        [TestCase(-1, 1)]
        [TestCase(0, 0)]
        [TestCase(0, 2)]
        public void DiagonalOrNotBeside_IsNotInLine(int dx, int dy)
        {
            Vector2Int wall = new(5, 5);
            Assert.IsFalse(PosterHangRules.TryFaceFor(wall, wall + new Vector2Int(dx, dy), out _),
                "/tg/: stand in line with the wall");
        }

        [TestCase("SteelWall", true)]
        [TestCase("SteelWallReinforced", true)]
        [TestCase("DualGridSteelWall", true)]
        [TestCase("SteelGirder", false)]
        [TestCase("SteelGirderPlated", false)]
        [TestCase("SteelWindow", false)]
        [TestCase("DualGridGlassPanelWindow", false)]
        [TestCase("DualGridSteelWindowFrame", false)]
        public void OnlyFinishedWallsTakeAPoster(string wallName, bool takes)
        {
            Assert.AreEqual(takes, PosterHangRules.IsFinishedWall(TileObjectGenericType.Wall, wallName));
        }

        [Test]
        public void ADoorOrFloorIsNoWall()
        {
            Assert.IsFalse(PosterHangRules.IsFinishedWall(TileObjectGenericType.Door, "Airlock"));
            Assert.IsFalse(PosterHangRules.IsFinishedWall(TileObjectGenericType.Floor, "TileGrey"));
        }

        [Test]
        public void TheRolledItemIsNamedForItsKind()
        {
            Assert.AreEqual("Rolled poster - Lusty Xenomorph", PosterHangRules.ItemTitle("Rolled poster", "Lusty Xenomorph"));
            Assert.AreEqual("Rolled poster", PosterHangRules.ItemTitle("Rolled poster", null), "An unknown kind keeps the plain name");
        }

        [Test]
        public void EveryRefusalSaysWhy()
        {
            foreach (PosterRefusal refusal in System.Enum.GetValues(typeof(PosterRefusal)).Cast<PosterRefusal>()
                         .Where(refusal => refusal != PosterRefusal.None))
            {
                string key = PosterHangRules.MessageKey(refusal);
                Assert.IsNotNull(ActionMessageKeys.EnglishFor(key), $"{refusal} has no action line");
            }

            Assert.IsNull(PosterHangRules.MessageKey(PosterRefusal.None));
        }

        [Test]
        public void APosterOnAWindow_IsRefused()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            TileMapTestUtilities.PlaceWindow(context, Cell);

            CollectionAssert.Contains(context.Map.EvaluateBuild(Poster("PosterAI"), Cell, Direction.East, false),
                BuildFailReason.NoLowMountOnWindow);
        }

        [Test]
        public void ATakenFace_OrATakenFaceBeside_IsNoRoom()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            TileMapTestUtilities.PlaceAirtightWall(context, Cell);
            TileObjectSo first = Poster("PosterAI");
            Assert.IsEmpty(context.Map.EvaluateBuild(first, Cell, Direction.East, false), "A bare face takes a poster");
            Assert.IsTrue(context.Map.PlaceTileObject(first, Cell, Direction.East, false, false, false, out _));

            Assert.IsNotEmpty(context.Map.EvaluateBuild(Poster("PosterArf"), Cell, Direction.East, false), "Same face");
            CollectionAssert.Contains(context.Map.EvaluateBuild(Poster("PosterArf"), Cell, Direction.North, false),
                BuildFailReason.LargeWallMountOverlap, "A poster also needs the faces beside it free");
            Assert.IsEmpty(context.Map.EvaluateBuild(Poster("PosterArf"), Cell, Direction.West, false), "The far face is free");
        }

        [Test]
        public void EveryPosterKind_IsALargeLowMount_AndTheDefaultExists()
        {
            List<TileObjectSo> posters = PosterTiles();
            Assert.IsNotEmpty(posters);
            foreach (TileObjectSo poster in posters)
            {
                Assert.AreEqual(TileLayer.WallMountLow, poster.layer, poster.name);
                Assert.IsTrue(poster.isLarge, poster.name);
            }

            Assert.IsTrue(posters.Any(poster => poster.NameString == PosterHangRules.DefaultKind),
                $"The default kind {PosterHangRules.DefaultKind} is a wall poster");
        }

        [Test]
        public void EveryWallPoster_CanBeClickedAndTakenDown()
        {
            List<string> missing = new();
            foreach (TileObjectSo poster in PosterTiles().Where(tile => !IsRemnant(tile.NameString)))
            {
                GameObject prefab = PrefabOf(poster.NameString);
                if (prefab == null || prefab.GetComponent<WallPoster>() == null || prefab.GetComponent<WallPosterExamineHint>() == null
                    || prefab.GetComponent<Selectable>() == null
                    || prefab.GetComponentInChildren<Collider>(true) == null)
                {
                    missing.Add(poster.NameString);
                }
            }

            Assert.IsEmpty(missing, "Wall posters without WallPoster, its examine hint, a Selectable or a collider: " + string.Join(", ", missing)
                + ". Run SS3D → Construction → Run Content Prefab Recipes (PosterPrefabRecipe).");
        }

        [TestCase(RippedPoster.VerticalTileName, "PosterVertical")]
        [TestCase(RippedPoster.HorizontalTileName, "PosterHorizontal")]
        public void EachRippedPoster_IsAWallMountShapedLikeItsPoster(string remnant, string poster)
        {
            TileObjectSo ripped = PosterTiles().SingleOrDefault(tile => tile.NameString == remnant);
            Assert.IsNotNull(ripped, "Run SS3D → Construction → Run Content Prefab Recipes (PosterPrefabRecipe).");
            Assert.AreEqual(TileLayer.WallMountLow, ripped.layer);
            Assert.IsTrue(ripped.isLarge, "Its strips keep the poster's slot, faces beside it included");

            GameObject prefab = PrefabOf(remnant);
            Assert.IsNotNull(prefab);
            Assert.IsNotNull(prefab.GetComponent<RippedPoster>(), "Wirecutters clear it");
            Assert.IsNull(prefab.GetComponent<WallPoster>(), "It can't be ripped again or rolled up");
            Assert.IsFalse(RolledPoster.IsPosterKind(ripped), "Nobody hangs a ripped poster");
            Assert.IsNotNull(prefab.GetComponent<Selectable>());
            Assert.IsNotNull(prefab.GetComponentInChildren<Collider>(true));
            Assert.AreEqual(remnant, prefab.GetComponentInChildren<MeshFilter>().sharedMesh.name, "It draws the torn mesh");
            Assert.AreEqual(PrefabOf(poster).GetComponentInChildren<MeshRenderer>().sharedMaterial,
                prefab.GetComponentInChildren<MeshRenderer>().sharedMaterial,
                "Until a torn kind is set, it shows the print of the poster it is shaped like");
        }

        [TestCase(RippedPoster.VerticalTileName)]
        [TestCase(RippedPoster.HorizontalTileName)]
        public void EachRippedPoster_LeavesScrapsAMopTakesUp(string remnant)
        {
            SerializedObject ripped = new(PrefabOf(remnant).GetComponent<RippedPoster>());
            PosterScraps scraps = ripped.FindProperty("_scraps").objectReferenceValue as PosterScraps;
            Assert.IsNotNull(scraps, "Run SS3D → Construction → Run Content Prefab Recipes (PosterPrefabRecipe).");
            Assert.IsNotNull(scraps.GetComponent<FloorLitter>(), "A mop takes them up");
            Assert.IsNotNull(scraps.GetComponent<MeshFilter>().sharedMesh, "They draw the scraps mesh");
        }

        [Test]
        public void EveryWallPoster_NamesTheRemnantOfItsShape()
        {
            List<string> wrong = new();
            foreach (TileObjectSo poster in PosterTiles().Where(tile => !IsRemnant(tile.NameString)))
            {
                GameObject prefab = PrefabOf(poster.NameString);
                WallPoster wall = prefab != null ? prefab.GetComponent<WallPoster>() : null;
                Mesh mesh = prefab != null ? prefab.GetComponentInChildren<MeshFilter>().sharedMesh : null;
                if (wall == null || mesh == null)
                {
                    continue;
                }

                string expected = mesh.name == "PosterHorizontal" ? RippedPoster.HorizontalTileName : RippedPoster.VerticalTileName;
                if (wall.RippedTile != expected)
                {
                    wrong.Add($"{poster.NameString} ({mesh.name}) leaves {wall.RippedTile}");
                }
            }

            Assert.IsEmpty(wrong, "A rip leaves the remnant shaped like the poster: " + string.Join(", ", wrong));
        }

        [Test]
        public void ThePosterItem_IsARolledPoster()
        {
            GameObject item = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Items/Functional/Generic/Poster.prefab");
            Assert.IsNotNull(item);
            Assert.IsNotNull(item.GetComponent<RolledPoster>(), "Run SS3D → Construction → Run Content Prefab Recipes (PosterPrefabRecipe).");
            Assert.IsNotNull(item.GetComponent<RolledPosterExamineName>(), "The rolled poster is named for its kind (PosterPrefabRecipe)");
        }

        [Test]
        public void ARolledPostersKind_SurvivesASave()
        {
            RolledPoster poster = Instance<RolledPoster>("Assets/Content/WorldObjects/Items/Functional/Generic/Poster.prefab");
            IPersistentSetup setup = poster;
            Assert.IsNull(setup.CaptureSetup(), "An unset poster is the default kind and saves nothing");

            poster.ServerSetKind("PosterAI");
            string json = setup.CaptureSetup();
            setup.RestoreSetup(null);
            Assert.AreEqual(PosterHangRules.DefaultKind, poster.Kind, "No setup is the default kind");
            setup.RestoreSetup(json);
            Assert.AreEqual("PosterAI", poster.Kind, "The saved kind comes back");

            poster.ServerSetKind(PosterHangRules.DefaultKind);
            Assert.IsNull(setup.CaptureSetup(), "Set back to the default, it saves nothing again");
        }

        [Test]
        public void ARippedPostersTornKind_SurvivesASave()
        {
            RippedPoster remnant = Instance<RippedPoster>("Assets/Content/WorldObjects/Structures/WallMounts/Posters/Vertical/PosterVerticalRipped.prefab");
            IPersistentSetup setup = remnant;
            Assert.IsNull(setup.CaptureSetup(), "Torn from the default kind, it saves nothing");

            remnant.ServerSetTorn("PosterAI");
            string json = setup.CaptureSetup();
            setup.RestoreSetup(null);
            Assert.AreEqual(PosterHangRules.DefaultKind, remnant.Torn, "No setup is the default kind");
            setup.RestoreSetup(json);
            Assert.AreEqual("PosterAI", remnant.Torn, "The saved print comes back");
        }

        private T Instance<T>(string prefabPath)
            where T : Component
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.IsNotNull(prefab, prefabPath);
            GameObject instance = Object.Instantiate(prefab);
            _objects.Add(instance);
            T component = instance.GetComponent<T>();
            Assert.IsNotNull(component, $"{typeof(T).Name} on {prefabPath}");
            return component;
        }

        private static bool IsRemnant(string tileName) =>
            tileName is RippedPoster.VerticalTileName or RippedPoster.HorizontalTileName;

        private static TileObjectSo Poster(string name)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.WallMountLow, name);
            so.genericType = TileObjectGenericType.None;
            so.isLarge = true;
            return so;
        }

        private static List<TileObjectSo> PosterTiles() =>
            AssetDatabase.FindAssets("t:TileObjectSo", new string[] { PosterTilesFolder })
                .Select(guid => AssetDatabase.LoadAssetAtPath<TileObjectSo>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(tile => tile != null && tile.PrefabAsset != null)
                .ToList();

        private static GameObject PrefabOf(string name)
        {
            foreach (string guid in AssetDatabase.FindAssets(name + " t:Prefab"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (Path.GetFileNameWithoutExtension(path) == name && prefab.GetComponent<PlacedTileObject>() != null)
                {
                    return prefab;
                }
            }

            return null;
        }
    }
}
