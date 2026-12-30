using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Shuttles;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>Building, blasts and set-down machines on a turned shuttle, and a blast through the hatch it is docked by.</summary>
    public sealed class GridDamageTests
    {
        private const int ShuttleId = 4;

        /// <summary>The station's corridor runs east to its dock; the shuttle's runs north from its hatch.</summary>
        private static readonly TileEdge Dock = new(new TileCoord(TileMapRegistry.StationId, 3, 0), Direction.East);
        private static readonly TileEdge Hatch = new(new TileCoord(ShuttleId, 0, 0), Direction.South);
        private static readonly TileCoord AboardWall = new(ShuttleId, 0, 2);
        private static readonly TileCoord Outside = new(TileMapRegistry.StationId, 4, 0);

        private readonly List<GameObject> _objects = new();
        private TileMapRegistry _maps;
        private TileMap _shuttle;
        private TileMapTestUtilities.MapContext _station;
        private TileMapTestUtilities.MapContext _aboard;
        private StructuralDamageService _structural;

        [SetUp]
        public void SetUp()
        {
            Transform root = new GameObject("ShuttleRoot").transform;
            root.SetPositionAndRotation(new Vector3(100f, 0f, 40f), Quaternion.Euler(0f, 37f, 0f));
            _objects.Add(root.gameObject);
            _maps = new TileMapRegistry();
            TileMap station = TileMap.Create("station");
            _shuttle = TileMap.Create("shuttle", ShuttleId, new MapFrame(root));
            _objects.Add(station.gameObject);
            _objects.Add(_shuttle.gameObject);
            _maps.Add(station);
            _maps.Add(_shuttle);
            var query = new TileQueryService(station, _maps);
            _station = new TileMapTestUtilities.MapContext(station, query, new ConstructionService(station, query, _maps));
            _aboard = new TileMapTestUtilities.MapContext(_shuttle, query, (ConstructionService)_station.Construction.On(ShuttleId));
            _structural = new StructuralDamageService(query, _station.Construction);

            for (int i = 0; i <= 3; i++)
            {
                TileMapTestUtilities.PlacePlenum(_station, new Vector3(i, 0f, 0f));
                TileMapTestUtilities.PlacePlenum(_aboard, new Vector3(0f, 0f, i));
            }

            TileMapTestUtilities.PlacePlenum(_station, Outside.Centre);
            TileMapTestUtilities.PlaceAirtightWall(_station, Outside.Centre);
            TileMapTestUtilities.PlaceAirtightWall(_aboard, AboardWall.Centre);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject obj in _objects)
                Object.DestroyImmediate(obj);
            _objects.Clear();
        }

        [Test]
        public void BuiltAboard_ItStandsOnTheShuttlesOwnTile()
        {
            Assert.AreEqual(ShuttleId, _aboard.Map.MapId);
            Assert.IsTrue(_shuttle.TryGetTileLocation(TileLayer.Turf, AboardWall.Centre, out ITileLocation location));
            Assert.IsTrue(location.TryGetPlacedObject(out PlacedTileObject wall));

            Assert.AreEqual(AboardWall, new TileCoord(wall.MapId, wall.WorldOrigin));
            Assert.Less(Vector3.Distance(_shuttle.Frame.ToWorld(AboardWall.Centre), wall.transform.position), 0.01f);
            Assert.IsFalse(_station.Map.TryGetTileLocation(TileLayer.Turf, AboardWall.Centre, out location) && !location.IsFullyEmpty(),
                "it was built on the station too");
        }

        [Test]
        public void ABlast_StaysOnTheMapItWentOffOn_UntilTheyAreDocked()
        {
            Blast().Resolve(Dock.Tile, yield: 100f, falloff: 10f);

            Assert.IsTrue(IsWhole(AboardWall));
            Assert.IsFalse(IsWhole(Outside), "nothing was docked there to shut the space off");
        }

        [Test]
        public void ABlast_GoesThroughTheHatch_AndNotIntoTheSpaceBehindIt()
        {
            _maps.Seams.Join(new TileSeam(Hatch, Dock));

            Blast().Resolve(Dock.Tile, yield: 100f, falloff: 10f);

            Assert.IsFalse(IsWhole(AboardWall), "it stopped at the hatch");
            Assert.IsTrue(IsWhole(Outside), "it went on past the hatch");
        }

        [Test]
        public void ABlastThroughTheHatch_StrikesThePaneThatFacesIt()
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.GlassPane, GlassPaneRules.AssetName);
            so.genericType = TileObjectGenericType.None;
            PlaceResult pane = _aboard.Construction.TryPlaceTile(so, Hatch.Tile.Centre, Hatch.Outward, replaceExisting: false);
            Assert.IsTrue(pane.Success);
            _maps.Seams.Join(new TileSeam(Hatch, Dock));

            Blast().Resolve(Dock.Tile, yield: 100f, falloff: 10f);

            Assert.IsTrue(_station.Query.TryGetOccupancy(Hatch.Tile, out TileOccupancy hatch));
            Assert.AreEqual(0, hatch.PaneEdges, "the glass in the hatch goes");
            Assert.IsFalse(IsWhole(AboardWall), "and the blast goes on past it");
        }

        [Test]
        public void ABlastAboard_GoesOutIntoTheStation()
        {
            TileMapTestUtilities.PlaceAirtightWall(_station, new Vector3(1f, 0f, 0f));
            _maps.Seams.Join(new TileSeam(Hatch, Dock));

            Blast().Resolve(new TileCoord(ShuttleId, 0, 1), yield: 100f, falloff: 10f);

            Assert.IsFalse(IsWhole(new TileCoord(TileMapRegistry.StationId, 1, 0)));
        }

        /// <summary>A charge on the outside of a hull can hang past the last tile its map keeps.</summary>
        [Test]
        public void ABlastPastTheMapsLastTile_ReachesTheOnesBesideIt()
        {
            TileMapTestUtilities.PlaceAirtightWall(_station, Vector3.zero);
            TileMapTestUtilities.PlaceAirtightWall(_aboard, Vector3.zero);

            Blast().Resolve(new TileCoord(TileMapRegistry.StationId, -1, 0), yield: 100f, falloff: 10f);
            Blast().Resolve(new TileCoord(ShuttleId, -1, 0), yield: 100f, falloff: 10f);

            Assert.IsFalse(IsWhole(new TileCoord(TileMapRegistry.StationId, 0, 0)));
            Assert.IsFalse(IsWhole(new TileCoord(ShuttleId, 0, 0)));
        }

        [Test]
        public void AShapedCharge_KeepsToItsOwnMap()
        {
            _maps.Seams.Join(new TileSeam(Hatch, Dock));

            Blast().ResolveCone(Dock.Tile, 100f, 10f, Vector2.right);

            Assert.IsTrue(IsWhole(AboardWall));
        }

        [Test]
        public void AMachineLiftedOnTheStation_IsSetDownAboard_SquareToTheShuttle()
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "TestMachine");
            GameObject built = _station.Construction.TryPlaceTile(so, Vector3.zero, Direction.North, replaceExisting: false).Instance;
            PlacedTileObject machine = built.GetComponent<PlacedTileObject>();
            Assert.IsTrue(TileRelocation.TryLift(_station.Map, machine));

            Assert.IsTrue(TileRelocation.TrySetDown(_shuttle, machine, new Vector2Int(0, 3), Direction.East));

            Assert.AreEqual(new TileCoord(ShuttleId, 0, 3), new TileCoord(machine.MapId, machine.WorldOrigin));
            Assert.AreEqual(Direction.East, machine.Direction);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(0f, 37f + 90f, 0f), machine.transform.rotation), 0.1f);
            Vector3 stands = _shuttle.Frame.ToMap(machine.transform.position);
            Assert.AreEqual(0f, stands.x, 0.01f);
            Assert.AreEqual(3f, stands.z, 0.01f);
            Assert.IsTrue(_shuttle.TryGetTileLocation(TileLayer.FurnitureBase, new Vector3(0f, 0f, 3f), out ITileLocation location));
            Assert.IsFalse(location.IsFullyEmpty());
        }

        [Test]
        public void TheHull_IsAlsoNearBesideIt_ButNotFarOff()
        {
            Vector3 beside = _shuttle.Frame.ToWorld(new Vector3(-1f, 0f, 1f));
            Assert.IsFalse(_maps.TryGetUnder(beside, out _));
            Assert.IsTrue(_maps.TryGetHull(beside, out TileMap hull));
            Assert.AreSame(_shuttle, hull);
            Assert.IsFalse(_maps.TryGetHull(_shuttle.Frame.ToWorld(new Vector3(-3f, 0f, 1f)), out _));
            Assert.IsFalse(_maps.TryGetHull(Dock.Tile.Centre, out _));
        }

        [Test]
        public void APlaceOnMovingGround_GoesWithIt()
        {
            var body = new GameObject("Body");
            _objects.Add(body);
            body.AddComponent<Stander>().Ground = _shuttle.Frame.Root;
            Vector3 deck = _shuttle.Frame.ToWorld(new Vector3(0f, 1f, 2f));
            var aboard = new GroundedPoint(body, deck);
            var still = new GroundedPoint((Transform)null, deck);

            _shuttle.Frame.Root.SetPositionAndRotation(new Vector3(-8f, 0f, 3f), Quaternion.Euler(0f, 200f, 0f));

            Assert.Less(Vector3.Distance(_shuttle.Frame.ToWorld(new Vector3(0f, 1f, 2f)), aboard.World), 0.01f);
            Assert.AreEqual(deck, still.World);
            Assert.IsFalse(still.Moves);
        }

        [Test]
        public void APlaceOnABody_GoesWithWhatPushesTheBody_AndTurnsWithItsGround()
        {
            var body = new GameObject("Body");
            _objects.Add(body);
            Vector3 deck = _shuttle.Frame.ToWorld(new Vector3(0f, 1f, 2f));
            body.AddComponent<Stander>().Ground = _shuttle.Frame.Root;
            var before = new GroundedPoint(body, deck);
            // Only put on it by the first push, and it had pushes before the second place was taken.
            Pushed pushed = body.AddComponent<Pushed>();
            pushed.By = Vector3.right;
            var after = new GroundedPoint(body, deck);
            pushed.By = Vector3.right * 1.5f;
            _shuttle.Frame.Root.SetPositionAndRotation(new Vector3(-8f, 0f, 3f), Quaternion.Euler(0f, 200f, 0f));

            Assert.Less(Vector3.Distance(_shuttle.Frame.ToWorld(new Vector3(1.5f, 1f, 2f)), before.World), 0.01f);
            Assert.Less(Vector3.Distance(_shuttle.Frame.ToWorld(new Vector3(0.5f, 1f, 2f)), after.World), 0.01f);
        }

        [Test]
        public void AClickOnMovingGround_LandsOnItsSpotAndFacesTheSameWay_UntilTheGroundIsGone()
        {
            var click = new InteractionEvent(null, null, _shuttle.Frame.ToWorld(new Vector3(0f, 1f, 2f)), _shuttle.Frame.Root.forward);
            var hit = new GroundedHit(click, _shuttle.Frame.Root);
            var still = new InteractionEvent(null, null, Vector3.one, Vector3.up);

            _shuttle.Frame.Root.SetPositionAndRotation(new Vector3(-8f, 0f, 3f), Quaternion.Euler(0f, 200f, 0f));

            Assert.IsTrue(hit.TryFollow(click));
            Assert.Less(Vector3.Distance(_shuttle.Frame.ToWorld(new Vector3(0f, 1f, 2f)), click.Point), 0.01f);
            Assert.Less(Vector3.Distance(_shuttle.Frame.Root.forward, click.Normal), 0.01f);
            Assert.IsTrue(new GroundedHit(still, null).TryFollow(still));
            Assert.AreEqual(Vector3.one, still.Point);

            var gone = new GameObject("Gone");
            hit = new GroundedHit(click, gone.transform);
            Object.DestroyImmediate(gone);
            Assert.IsFalse(hit.TryFollow(click));
        }

        [Test]
        public void APointOffEveryGrid_IsAPlaceInTheWorld_AndOneOnAGridThisPeerLacks_IsRefused()
        {
            var place = new Vector3(3f, 1f, -2f);
            Assert.AreEqual(ShuttleGrid.NoGrid, GridPoint.At(place).Grid);
            Assert.AreEqual(place, GridPoint.At(place).World);
            Assert.IsFalse(RpcInput.IsFinite(new GridPoint { Grid = 999, Position = place }));
        }

        private BlastResolutionService Blast() => new(_station.Query, _structural, seams: _maps.Seams);

        private bool IsWhole(TileCoord tile) =>
            _structural.TryGetIntegrity(tile, out _, out float remaining, out float max) && remaining >= max;

        private sealed class Stander : MonoBehaviour, IStandsOnGround
        {
            public Transform Ground { get; set; }
        }

        private sealed class Pushed : MonoBehaviour, IPushedAbout
        {
            public Vector3 By { get; set; }

            Vector3 IPushedAbout.Pushed => By;
        }
    }
}
