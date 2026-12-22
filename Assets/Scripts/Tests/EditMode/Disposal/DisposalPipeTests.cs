using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Tile.MapImport;
using SS3D.Systems.Tile.MapImport.Dmm;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Disposal
{
    public class DisposalPipeTests
    {
        private List<GameObject> _instantiated;

        [SetUp]
        public void SetUp() => _instantiated = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [Test]
        public void SegmentSendsTheLoadOutOfItsOtherEnd()
        {
            byte bend = Ends(Direction.North, Direction.East);

            Assert.IsTrue(Exit(DisposalPipeKind.Segment, Direction.North, bend, Direction.South, out Direction exit));
            Assert.AreEqual(Direction.East, exit);
        }

        [Test]
        public void JunctionSendsSidesAndBackOutOfItsFront()
        {
            byte ends = DisposalPipeRouting.FixedEnds(DisposalPipeKind.Junction, Direction.East);
            Assert.AreEqual(Ends(Direction.East, Direction.West, Direction.South), ends);

            Assert.IsTrue(Exit(DisposalPipeKind.Junction, Direction.East, ends, Direction.East, out Direction fromBack));
            Assert.IsTrue(Exit(DisposalPipeKind.Junction, Direction.East, ends, Direction.North, out Direction fromSide));
            Assert.AreEqual(Direction.East, fromBack);
            Assert.AreEqual(Direction.East, fromSide);

            // Backwards through the front, either of the other two.
            DisposalPipeRouting.TryExit(DisposalPipeKind.Junction, Direction.East, ends, Direction.West, false, true,
                out Direction first);
            DisposalPipeRouting.TryExit(DisposalPipeKind.Junction, Direction.East, ends, Direction.West, false, false,
                out Direction second);
            CollectionAssert.AreEquivalent(new[] { Direction.South, Direction.West }, new[] { first, second });
        }

        [Test]
        public void RotatorTurnsWhateverComesIn()
        {
            byte ends = DisposalPipeRouting.FixedEnds(DisposalPipeKind.Rotator, Direction.North);
            Assert.AreEqual(Ends(Direction.North, Direction.East, Direction.South, Direction.West), ends);

            Assert.IsTrue(Exit(DisposalPipeKind.Rotator, Direction.North, ends, Direction.North, out Direction right));
            Assert.IsTrue(Exit(DisposalPipeKind.RotatorFlipped, Direction.North, ends, Direction.North, out Direction left));
            Assert.AreEqual(Direction.East, right);
            Assert.AreEqual(Direction.West, left);
        }

        [Test]
        public void SortingJunctionTurnsOnlyWhatItSorts()
        {
            byte ends = DisposalPipeRouting.FixedEnds(DisposalPipeKind.Sorting, Direction.East);

            DisposalPipeRouting.TryExit(DisposalPipeKind.Sorting, Direction.East, ends, Direction.East, true, true,
                out Direction sorted);
            DisposalPipeRouting.TryExit(DisposalPipeKind.Sorting, Direction.East, ends, Direction.East, false, true,
                out Direction passed);

            Assert.AreEqual(Direction.South, sorted);
            Assert.AreEqual(Direction.East, passed);
        }

        [Test]
        public void SegmentsLaidInACornerBend()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            PlacedTileObject western = Lay(context.Map, new Vector2Int(5, 5));
            PlacedTileObject corner = Lay(context.Map, new Vector2Int(6, 5));
            PlacedTileObject northern = Lay(context.Map, new Vector2Int(6, 6));

            Assert.AreEqual(Ends(Direction.West, Direction.North), Connector(corner).Ends);
            Assert.IsTrue(DisposalPipeRouting.Has(Connector(western).Ends, Direction.East));
            Assert.IsTrue(DisposalPipeRouting.Has(Connector(northern).Ends, Direction.South));
        }

        [Test]
        public void SegmentUnderAUnitIsItsTrunk()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            DisposalBin bin = CreateDisposalElement<DisposalBin>(new Vector2Int(5, 5));
            RegisterOnMap(context.Map, bin.GetComponent<PlacedTileObject>(), TileLayer.FurnitureBase, new Vector3(5, 0, 5));
            PlacedTileObject trunk = Lay(context.Map, new Vector2Int(5, 5));
            Lay(context.Map, new Vector2Int(6, 5));

            Assert.IsTrue(Connector(trunk).VerticalConnection);
            Assert.AreEqual(Direction.East, Connector(trunk).FacingDirection);
            Assert.AreEqual(1, Connector(trunk).HorizontalConnectionCount);
        }

        [Test]
        public void SegmentKeepsItsShapeThroughSetup()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Lay(context.Map, new Vector2Int(5, 5));
            PlacedTileObject corner = Lay(context.Map, new Vector2Int(6, 5));
            Lay(context.Map, new Vector2Int(6, 6));
            PlacedTileObject copy = CreateDisposalPipeAt(new Vector2Int(9, 9));

            string json = ((IPersistentSetup)Connector(corner)).CaptureSetup();
            ((IPersistentSetup)Connector(copy)).RestoreSetup(json);

            Assert.AreEqual(Connector(corner).Ends, Connector(copy).Ends);
        }

        [Test]
        public void ImportedPiecesAreOpenAsTheyWereInTg()
        {
            MapImportPlacement bend = Import("/obj/structure/disposalpipe/segment", 5);
            MapImportPlacement junction = Import("/obj/structure/disposalpipe/junction/flip", 8);
            MapImportPlacement sorter = Import("/obj/structure/disposalpipe/sorting/wrap", 2);

            Assert.AreEqual("{\"ends\":" + Ends(Direction.North, Direction.East) + "}", bend.Setup[0].json);
            Assert.AreEqual(MapImportDisposalResolver.JunctionFlipped, junction.SoName);
            Assert.AreEqual(Direction.West, junction.Direction);
            Assert.AreEqual(MapImportDisposalResolver.Sorting, sorter.SoName);
            Assert.AreEqual("{\"sorts\":1}", sorter.Setup[0].json);
            Assert.AreEqual(MapImportDisposalResolver.RotatorFlipped, Import("/obj/structure/disposalpipe/rotator/flip", 2).SoName);
        }

        [Test]
        public void SorterTurnsAsideItsDestinationsOrWrappedParcels()
        {
            DisposalPipeAdjacencyConnector sorter = Connector(CreateDisposalPipeAt(new Vector2Int(1, 1)));
            IPersistentSetup setup = sorter;

            setup.RestoreSetup("{\"sorts\":" + DisposalDestinations.Bit(DisposalDestination.Medbay) + "}");

            Assert.IsTrue(sorter.TakesAside(DisposalDestination.Medbay, true));
            Assert.IsFalse(sorter.TakesAside(DisposalDestination.Security, true));
            Assert.IsFalse(sorter.TakesAside(DisposalDestination.None, false));

            setup.RestoreSetup("{\"sorts\":1}");

            Assert.IsTrue(sorter.TakesAside(DisposalDestination.None, true));
            Assert.IsFalse(sorter.TakesAside(DisposalDestination.Medbay, false));
        }

        [Test]
        public void TaggerKeepsOnlyARealDestination()
        {
            DestinationTagger tagger = Create("Tagger").AddComponent<DestinationTagger>();

            tagger.ServerSetDestination(DisposalDestination.Medbay);
            tagger.ServerSetDestination(DisposalDestination.None);
            tagger.ServerSetDestination((DisposalDestination)DisposalDestinations.Count);

            Assert.AreEqual(DisposalDestination.Medbay, tagger.Destination);
        }

        [Test]
        public void OutletThrowCyclesThroughItsThreeSettings()
        {
            DisposalOutlet outlet = Create("Outlet").AddComponent<DisposalOutlet>();
            List<int> settings = new() { outlet.ThrowTiles };

            for (int i = 0; i < 3; i++)
            {
                outlet.ServerCycleThrow();
                settings.Add(outlet.ThrowTiles);
            }

            CollectionAssert.AreEqual(new[] { 2, 4, 6, 2 }, settings);
        }

        // A map's pipes keep the ends they were saved with: a re-shaped segment, or a unit partway along a run, is a dead
        // bin in the round with nothing logged. A segment under a unit or outlet loads as its trunk, and the editor saves
        // the trunk's one end, so one end is enough there.
        [TestCase("Firststation")]
        [TestCase("classic-ministation")]
        [TestCase("RuntimeStation")]
        public void ShippedStationCarriesEveryPipedUnitToAnOutlet(string station)
        {
            (Dictionary<Vector2Int, SavedPiece> pipes, List<Vector2Int> units, HashSet<Vector2Int> outlets) = ReadPipes(station);

            foreach ((Vector2Int cell, SavedPiece piece) in pipes)
            {
                if (piece.Kind != DisposalPipeKind.Segment)
                    continue;

                int ends = DisposalPipeRouting.Count(piece.Ends);
                if (units.Contains(cell) || outlets.Contains(cell))
                    Assert.That(ends, Is.InRange(1, 2), $"ends of the segment under the unit or outlet at {cell}");
                else
                    Assert.AreEqual(2, ends, $"ends of the segment at {cell}");

                Direction[] pointedFrom = DisposalPipeRouting.Cardinals.Where(way =>
                    pipes.TryGetValue(Next(cell, way), out SavedPiece other)
                    && DisposalPipeRouting.Has(other.Ends, TileHelper.GetOpposite(way))).ToArray();

                // A segment with an end to spare turns it toward a pipe that points at it.
                if (pointedFrom.Count(way => DisposalPipeRouting.Has(piece.Ends, way)) < 2)
                {
                    Assert.IsTrue(pointedFrom.All(way => DisposalPipeRouting.Has(piece.Ends, way)),
                        $"a load would reshape the segment at {cell}");
                }
            }

            foreach (Vector2Int outlet in outlets.Where(pipes.ContainsKey))
                TrunkWay(pipes, outlet);

            foreach (Vector2Int unit in units.Where(pipes.ContainsKey))
            {
                Vector2Int cell = unit;
                Direction heading = TrunkWay(pipes, unit);
                for (int passed = 0;; passed++)
                {
                    Assert.Less(passed, pipes.Count, $"the unit at {unit} sends its load round a loop");
                    Vector2Int next = Next(cell, heading);
                    Assert.IsTrue(
                        pipes.TryGetValue(next, out SavedPiece piece)
                        && DisposalPipeRouting.Has(piece.Ends, TileHelper.GetOpposite(heading)),
                        $"the unit at {unit} spills after {cell}");
                    cell = next;
                    if (outlets.Contains(cell))
                        break;

                    Assert.IsTrue(piece.Kind == DisposalPipeKind.Segment || heading != TileHelper.GetOpposite(piece.Facing),
                        $"the unit at {unit} runs back into the junction at {cell}");
                    Assert.IsTrue(
                        DisposalPipeRouting.TryExit(piece.Kind, piece.Facing, piece.Ends, heading, false, false, out heading),
                        $"the unit at {unit} stops at {cell}");
                }
            }
        }

        [Test]
        public void DisposalBin_AcceptsSize_HonorsMaxSizeClassCeiling()
        {
            DisposalBin bin = CreateDisposalElement<DisposalBin>(new Vector2Int(3, 3));
            SetPrivateField(bin, "_maxSizeClass", SizeClass.Normal);

            Assert.IsTrue(bin.AcceptsSize(SizeClass.Tiny));
            Assert.IsTrue(bin.AcceptsSize(SizeClass.Normal));
            Assert.IsFalse(bin.AcceptsSize(SizeClass.Bulky));
            Assert.IsFalse(bin.AcceptsSize(SizeClass.Huge));
        }

        private static Vector2Int Next(Vector2Int cell, Direction way) =>
            cell + TileHelper.CoordinateDifferenceInFrontFacingDirection(way);

        /// <summary>The one way a unit or outlet's pipe leads off, as its trunk needs.</summary>
        private static Direction TrunkWay(Dictionary<Vector2Int, SavedPiece> pipes, Vector2Int cell)
        {
            Direction[] ways = DisposalPipeRouting.Cardinals.Where(way =>
                DisposalPipeRouting.Has(pipes[cell].Ends, way)
                && pipes.TryGetValue(Next(cell, way), out SavedPiece other)
                && DisposalPipeRouting.Has(other.Ends, TileHelper.GetOpposite(way))).ToArray();

            Assert.AreEqual(1, ways.Length, $"the unit or outlet at {cell} is not at its pipe's end");
            return ways[0];
        }

        private static (Dictionary<Vector2Int, SavedPiece>, List<Vector2Int>, HashSet<Vector2Int>) ReadPipes(string station)
        {
            Dictionary<string, DisposalPipeKind> kinds = new()
            {
                [MapImportDisposalResolver.Pipe] = DisposalPipeKind.Segment,
                [MapImportDisposalResolver.Junction] = DisposalPipeKind.Junction,
                [MapImportDisposalResolver.JunctionFlipped] = DisposalPipeKind.JunctionFlipped,
                [MapImportDisposalResolver.YJunction] = DisposalPipeKind.YJunction,
                [MapImportDisposalResolver.Sorting] = DisposalPipeKind.Sorting,
                [MapImportDisposalResolver.SortingFlipped] = DisposalPipeKind.SortingFlipped,
                [MapImportDisposalResolver.Trunk] = DisposalPipeKind.Trunk,
            };
            string json = File.ReadAllText($"Builds/Game/Data/StationTemplates/{station}.json");
            PersistenceChunk tilemap = JsonUtility.FromJson<PersistenceEnvelope>(json).chunks
                .Single(chunk => chunk.contributorId == "tilemap");

            Dictionary<Vector2Int, SavedPiece> pipes = new();
            List<Vector2Int> units = new();
            HashSet<Vector2Int> outlets = new();
            foreach (SavedTileChunk chunk in JsonUtility.FromJson<SavedTileMap>(tilemap.payloadJson).savedChunkList)
            {
                Vector2Int origin = new((int)chunk.originPosition.x, (int)chunk.originPosition.z);
                foreach (ISavedTileLocation tile in chunk.savedTiles.Where(tile => tile != null))
                {
                    Vector2Int cell = origin + tile.Location;
                    foreach (SavedPlacedTileObject placed in tile.GetPlacedObjects())
                    {
                        if (placed.tileObjectSOName == "DisposalBin")
                            units.Add(cell);
                        else if (placed.tileObjectSOName == "DisposalOutlet")
                            outlets.Add(cell);
                        else if (kinds.TryGetValue(placed.tileObjectSOName, out DisposalPipeKind kind))
                        {
                            byte ends = kind == DisposalPipeKind.Segment
                                ? (byte)JsonUtility.FromJson<SegmentSetup>(
                                    placed.setup.Single(entry => entry.key == "disposal.pipe").json).ends
                                : DisposalPipeRouting.FixedEnds(kind, placed.dir);
                            pipes.Add(cell, new SavedPiece(kind, placed.dir, ends));
                        }
                    }
                }
            }

            return (pipes, units, outlets);
        }

        private GameObject Create(string name)
        {
            GameObject go = new(name);
            _instantiated.Add(go);
            return go;
        }

        private static byte Ends(params Direction[] directions)
        {
            byte ends = 0;
            foreach (Direction direction in directions)
                ends |= DisposalPipeRouting.Bit(direction);

            return ends;
        }

        private static bool Exit(DisposalPipeKind kind, Direction facing, byte ends, Direction heading, out Direction exit) =>
            DisposalPipeRouting.TryExit(kind, facing, ends, heading, false, false, out exit);

        private static MapImportPlacement Import(string path, int byondDir)
        {
            DmmAtom atom = new() { Path = path };
            atom.Vars["dir"] = byondDir.ToString();
            return MapImportDisposalResolver.Resolve(MapImportDisposalResolver.Pipe, atom);
        }

        private static DisposalPipeAdjacencyConnector Connector(PlacedTileObject pipe) =>
            pipe.GetComponent<DisposalPipeAdjacencyConnector>();

        private PlacedTileObject Lay(TileMap map, Vector2Int cell)
        {
            PlacedTileObject pipe = CreateDisposalPipeAt(cell);
            RegisterOnMap(map, pipe, TileLayer.Disposal, new Vector3(cell.x, 0, cell.y));
            RecomputeAdjacency(map, pipe);
            return pipe;
        }

        private PlacedTileObject CreateDisposalPipeAt(Vector2Int worldOrigin)
        {
            GameObject go = new GameObject($"DisposalPipe_{worldOrigin}");
            _instantiated.Add(go);

            PlacedTileObject placed = go.AddComponent<PlacedTileObject>();
            go.AddComponent<DisposalPipeAdjacencyConnector>();

            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.genericType = TileObjectGenericType.Disposal;
            so.specificType = TileObjectSpecificType.None;
            so.layer = TileLayer.Disposal;

            SetPrivateField(placed, "_tileObjectSo", so);
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            SetPrivateField(placed, "_worldOrigin", worldOrigin);
            SetPrivateField(placed, "_origin", worldOrigin);
            SetPrivateField(placed, "_mapId", 0);
            placed.transform.position = new Vector3(worldOrigin.x, 0, worldOrigin.y);
            return placed;
        }

        private T CreateDisposalElement<T>(Vector2Int worldOrigin) where T : Component
        {
            GameObject go = new GameObject($"DisposalElement_{worldOrigin}");
            _instantiated.Add(go);

            PlacedTileObject placed = go.AddComponent<PlacedTileObject>();
            T element = go.AddComponent<T>();

            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.genericType = TileObjectGenericType.None;
            so.specificType = TileObjectSpecificType.None;
            so.layer = TileLayer.FurnitureBase;

            SetPrivateField(placed, "_tileObjectSo", so);
            SetPrivateField(placed, "_worldOrigin", worldOrigin);
            SetPrivateField(placed, "_origin", worldOrigin);
            SetPrivateField(placed, "_mapId", 0);
            placed.transform.position = new Vector3(worldOrigin.x, 0, worldOrigin.y);
            return element;
        }

        private static void RegisterOnMap(TileMap map, PlacedTileObject placed, TileLayer layer, Vector3 worldPosition)
        {
            ITileLocation location = map.GetOrCreateTileLocation(layer, worldPosition);
            location.AddPlacedObject(placed, Direction.North);
            placed.transform.SetParent(map.transform);
        }

        private static void RecomputeAdjacency(TileMap map, params PlacedTileObject[] segments)
        {
            foreach (PlacedTileObject segment in segments)
                map.AdjacencyEngine.QueueCascadeFrom(segment);

            map.AdjacencyEngine.ProcessQueue();
        }

        private readonly struct SavedPiece
        {
            public readonly DisposalPipeKind Kind;
            public readonly Direction Facing;
            public readonly byte Ends;

            public SavedPiece(DisposalPipeKind kind, Direction facing, byte ends)
            {
                Kind = kind;
                Facing = facing;
                Ends = ends;
            }
        }

        [Serializable]
        private sealed class SegmentSetup
        {
            public int ends;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            FieldInfo field = target.GetType().GetField(fieldName, flags);
            Assert.IsNotNull(field, $"Field {fieldName} not found on {target.GetType().Name}");
            field.SetValue(target, value);
        }
    }
}
