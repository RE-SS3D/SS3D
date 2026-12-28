using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.Liquids;
using SS3D.Systems.Persistence;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.MapEditor.Liquids;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The map editor's Liquids tab: balls of liquid that float until the round runs, and stay on the map (map-editor-creative-hooks.md, Liquids).</summary>
    public sealed class MapEditorLiquidTests
    {
        private static readonly Vector3 Here = new(3f, 0f, -2f);

        private FakeLiquids _liquids;
        private MapEditorCommandService _service;
        private IMapEditorLiquids _before;

        [SetUp]
        public void SetUp()
        {
            _before = MapEditorLiquids.Current;
            _liquids = new FakeLiquids();
            MapEditorLiquids.Current = _liquids;
            _service = new MapEditorCommandService();
            _service.Bind(null, null, null);
        }

        [TearDown]
        public void TearDown() => MapEditorLiquids.Current = _before;

        [Test]
        public void PlacingOnABall_AddsToIt_AndUndoTakesBackWhatItAdded()
        {
            Assert.IsTrue(Place("water", 5f));
            Assert.IsTrue(Place("blood", 10f));
            Assert.AreEqual(15f, _liquids.LitresAt(Here), 0.001f);

            _service.Undo();
            Assert.AreEqual(5f, _liquids.LitresAt(Here), 0.001f);
            _service.Undo();
            Assert.AreEqual(0, _liquids.Balls.Count);

            _service.Redo();
            Assert.AreEqual(5f, _liquids.LitresAt(Here), 0.001f);
        }

        [Test]
        public void AFullBall_TakesNoMore_AndThatIsNoUndoStep()
        {
            Place("water", 600f);
            Place("water", 600f);
            Assert.AreEqual(MapEditorLiquids.MostLitres, _liquids.LitresAt(Here), 0.001f);

            Assert.IsFalse(Place("water", 5f));
            Assert.AreEqual(2, _service.UndoDepth);

            _service.Undo();
            Assert.AreEqual(600f, _liquids.LitresAt(Here), 0.001f, "undo takes out the 400 litres that fit, not 600");
        }

        [Test]
        public void Erasing_UndoesToTheSameMix()
        {
            Place("water", 5f);
            Place("blood", 10f);
            Assert.IsTrue(Run(new MapEditorCommandDto { Kind = MapEditorCommandKind.ClearLiquid, Position = Here }));
            Assert.AreEqual(0, _liquids.Balls.Count);

            _service.Undo();
            _liquids.Balls.Remove(FakeLiquids.TileOf(Here), out FloatingLiquids.Ball ball);
            Assert.AreEqual(5f, ball.Mix.LitresOf(FakeLiquids.Water), 0.001f);
            Assert.AreEqual(10f, ball.Mix.LitresOf(FakeLiquids.Blood), 0.001f);
        }

        // Spilled in the round, poured out or left by a ball that fell: Delete on the Liquids tab takes it off the floor too.
        [Test]
        public void Erasing_WipesTheFloor_AndUndoPoursItBack()
        {
            _liquids.Floor[FakeLiquids.TileOf(Here)] = 3f;
            Assert.IsTrue(MapEditorLiquidCatalog.HasLiquidAt(Here));

            Assert.IsTrue(Run(new MapEditorCommandDto { Kind = MapEditorCommandKind.ClearLiquid, Position = Here }));
            Assert.IsFalse(_liquids.Floor.ContainsKey(FakeLiquids.TileOf(Here)));
            Assert.IsFalse(MapEditorLiquidCatalog.HasLiquidAt(Here));

            _service.Undo();
            Assert.AreEqual(3f, _liquids.Floor[FakeLiquids.TileOf(Here)], 0.001f);
        }

        [Test]
        public void ErasingABall_WipesTheFloorUnderIt_AndUndoBringsBackBoth()
        {
            Place("water", 5f);
            _liquids.Floor[FakeLiquids.TileOf(Here)] = 2f;

            Run(new MapEditorCommandDto { Kind = MapEditorCommandKind.ClearLiquid, Position = Here });
            Assert.AreEqual(0, _liquids.Balls.Count);
            Assert.IsFalse(_liquids.Floor.ContainsKey(FakeLiquids.TileOf(Here)));

            _service.Undo();
            Assert.AreEqual(5f, _liquids.LitresAt(Here), 0.001f);
            Assert.AreEqual(2f, _liquids.Floor[FakeLiquids.TileOf(Here)], 0.001f);
        }

        [Test]
        public void ErasingAnAmount_TakesThatManyLitresOutOfTheBall_AndUndoPutsThemBack()
        {
            Place("water", 40f);
            Place("blood", 10f);

            Assert.IsTrue(Clear(10f));
            FloatingLiquids.Ball ball = _liquids.Balls.All.Single();
            Assert.AreEqual(32f, ball.Mix.LitresOf(FakeLiquids.Water), 0.001f, "it keeps its shares");
            Assert.AreEqual(8f, ball.Mix.LitresOf(FakeLiquids.Blood), 0.001f);

            _service.Undo();
            Assert.AreEqual(50f, _liquids.LitresAt(Here), 0.001f);
        }

        [Test]
        public void ErasingMoreThanTheBallHolds_TakesTheRestOffTheFloor()
        {
            Place("water", 5f);
            _liquids.Floor[FakeLiquids.TileOf(Here)] = 20f;

            Clear(10f);
            Assert.AreEqual(0, _liquids.Balls.Count);
            Assert.AreEqual(15f, _liquids.Floor[FakeLiquids.TileOf(Here)], 0.001f);

            _service.Undo();
            Assert.AreEqual(5f, _liquids.LitresAt(Here), 0.001f);
            Assert.AreEqual(20f, _liquids.Floor[FakeLiquids.TileOf(Here)], 0.001f);
        }

        // What a fallen ball spilled is what lies on its floor: an amount comes off both, and the ball doesn't spill again.
        [Test]
        public void ErasingAnAmountFromABallThatFell_TakesItOffItsFloorToo()
        {
            Place("water", 50f);
            _liquids.SimulationPaused = false;
            _liquids.Floor[FakeLiquids.TileOf(Here)] = 50f;

            Clear(10f);
            Assert.AreEqual(40f, _liquids.LitresAt(Here), 0.001f);
            Assert.IsTrue(_liquids.Balls.All.Single().IsSpilled);
            Assert.AreEqual(40f, _liquids.Floor[FakeLiquids.TileOf(Here)], 0.001f);
        }

        [Test]
        public void TheWheel_StepsTheAmountBySize_AndShiftByTenSteps()
        {
            Assert.AreEqual(19f, MapEditorLiquids.Scrolled(20f, -1, false));
            Assert.AreEqual(25f, MapEditorLiquids.Scrolled(20f, 1, false));
            Assert.AreEqual(95f, MapEditorLiquids.Scrolled(100f, -1, false));
            Assert.AreEqual(11f, MapEditorLiquids.Scrolled(1f, 1, true));
            Assert.AreEqual(3f, MapEditorLiquids.Scrolled(1f, 2, false));
            Assert.AreEqual(MapEditorLiquids.LeastLitres, MapEditorLiquids.Scrolled(1f, -3, false));
            Assert.AreEqual(MapEditorLiquids.MostLitres, MapEditorLiquids.Scrolled(MapEditorLiquids.MostLitres, 4, true));
        }

        [Test]
        public void ErasingWhereNothingFloats_IsNoUndoStep()
        {
            Assert.IsFalse(Run(new MapEditorCommandDto { Kind = MapEditorCommandKind.ClearLiquid, Position = Here }));
            Assert.AreEqual(0, _service.UndoDepth);
        }

        [Test]
        public void ABallThatFell_StaysOnTheMap_AndUndoingItsPlaceTakesItOff()
        {
            _service.MarkSaved();
            Place("water", 5f);
            Assert.IsTrue(_service.HasUnsavedChanges);

            _liquids.SimulationPaused = false;
            Assert.AreEqual(5f, _liquids.LitresAt(Here), 0.001f);

            _service.Undo();
            Assert.AreEqual(0, _liquids.Balls.Count);
            Assert.IsFalse(_service.HasUnsavedChanges);
        }

        [Test]
        public void ErasingABallThatFell_UndoesToOneThatHasFallen()
        {
            Place("water", 5f);
            _liquids.SimulationPaused = false;
            Run(new MapEditorCommandDto { Kind = MapEditorCommandKind.ClearLiquid, Position = Here });

            _service.Undo();
            Assert.AreEqual(5f, _liquids.LitresAt(Here), 0.001f);
            Assert.IsTrue(_liquids.Balls.All.Single().IsSpilled, "it would spill a second time");
        }

        [Test]
        public void WhatIsAddedToABallThatFell_IsAllThatFallsNext()
        {
            List<FloatingLiquids.Ball> falling = new();
            Place("water", 5f);
            _liquids.Balls.Drop(falling);
            Place("water", 2f);
            Place("blood", 3f);

            falling.Clear();
            Assert.IsTrue(_liquids.Balls.Drop(falling));
            Assert.AreEqual(2f, falling.Single().Mix.LitresOf(FakeLiquids.Water), 0.001f);
            Assert.AreEqual(3f, falling.Single().Mix.LitresOf(FakeLiquids.Blood), 0.001f);
            Assert.AreEqual(10f, _liquids.LitresAt(Here), 0.001f);

            falling.Clear();
            Assert.IsFalse(_liquids.Balls.Drop(falling));
            Assert.IsEmpty(falling);
        }

        [Test]
        public void ABallMovedWithItsTile_SpillsAgainWhereItLands_AndNotWhenPutBack()
        {
            Place("water", 5f);
            _liquids.SimulationPaused = false;
            List<MapEditorLiquidBall> balls = CellMarkers.LiquidsIn(new HashSet<Vector2Int> { FakeLiquids.TileOf(Here).Grid });
            Assert.AreEqual(1, balls.Count);
            CellMarkers.RemoveLiquids(balls);
            Assert.AreEqual(0, _liquids.Balls.Count);

            CellMarkers.PlaceLiquids(balls, GridTurn.By(Vector2Int.right));
            FloatingLiquids.Ball moved = _liquids.Balls.All.Single();
            Assert.AreEqual(Here + Vector3.right, moved.Under);
            Assert.IsFalse(moved.IsSpilled);

            _liquids.Balls.RemoveAll();
            CellMarkers.PlaceLiquids(balls, default);
            Assert.IsTrue(_liquids.Balls.All.Single().IsSpilled);
        }

        [Test]
        public void AStationFile_KeepsEveryBall_AndNotThatItFell()
        {
            Place("water", 5f);
            Place("blood", 10f);
            _liquids.SimulationPaused = false;

            LiquidPersistenceContributor contributor = new();
            string json = JsonUtility.ToJson(contributor.Capture());
            _liquids.Balls.RemoveAll();
            contributor.Restore(contributor.DeserializePayload(json), new PersistenceContext());

            FloatingLiquids.Ball ball = _liquids.Balls.All.Single();
            Assert.AreEqual(Here, ball.Under);
            Assert.AreEqual(5f, ball.Floating.LitresOf(FakeLiquids.Water), 0.001f);
            Assert.AreEqual(10f, ball.Floating.LitresOf(FakeLiquids.Blood), 0.001f);
        }

        [Test]
        public void AStationFileFromBeforeLiquids_HasNone()
        {
            LiquidPersistenceContributor contributor = new();
            Assert.DoesNotThrow(() => contributor.Restore(contributor.DeserializePayload("{}"), new PersistenceContext()));
            Assert.AreEqual(0, _liquids.Balls.Count);
        }

        [TestCase("liquid:water", 0f)]
        [TestCase("liquid:water", -5f)]
        [TestCase("liquid:water", 1001f)]
        [TestCase("liquid:water", float.NaN)]
        [TestCase("liquid:", 5f)]
        [TestCase("water", 5f)]
        [TestCase(null, 5f)]
        public void APlaceNoEditorSends_MakesNoCommand(string assetName, float litres)
        {
            List<IMapEditorCommand> commands = new();
            Assert.IsFalse(MapEditorCommandFactory.TryCreatePlaceCommands(
                MapEditorLiquidCatalog.Place(assetName, Here, litres), _service.Context, commands));
            Assert.IsEmpty(commands);
        }

        [Test]
        public void ALiquidNobodyKnows_PlacesNothing()
        {
            Assert.IsFalse(Place("nonsense", 5f));
            Assert.AreEqual(0, _service.UndoDepth);
        }

        [Test]
        public void TheTab_ListsTheStationsLiquids_InTheirOrder()
        {
            MapEditorCatalog catalog = new();
            catalog.Build(Array.Empty<GenericObjectSo>(), null);

            string[] labels = catalog.Query(MapEditorMode.Substances, MapEditorSubcategory.Liquids, null)
                .Select(MapEditorCatalog.DisplayLabel).ToArray();
            CollectionAssert.AreEqual(new[] { "Water", "Blood" }, labels);
            Assert.IsTrue(MapEditorCatalog.IsVirtualKey(MapEditorLiquidCatalog.Encode("water")));
        }

        [Test]
        public void ABiggerBall_IsDrawnBigger_AndFitsItsTile()
        {
            Assert.Less(MapEditorLiquids.BallRadius(1f), MapEditorLiquids.BallRadius(5f));
            Assert.Less(MapEditorLiquids.BallRadius(5f), MapEditorLiquids.BallRadius(MapEditorLiquids.MostLitres));
            Assert.Less(MapEditorLiquids.BallRadius(50f), MapEditorLiquids.BallRadius(200f));
            Assert.LessOrEqual(MapEditorLiquids.BallRadius(MapEditorLiquids.MostLitres), 0.5f);
        }

        [Test]
        public void TheAmountSlider_RoundsToAStepThatSuitsTheSize()
        {
            Assert.AreEqual(7f, MapEditorLiquids.Round(7.4f));
            Assert.AreEqual(45f, MapEditorLiquids.Round(43f));
            Assert.AreEqual(230f, MapEditorLiquids.Round(233f));
            Assert.AreEqual(750f, MapEditorLiquids.Round(740f));
            Assert.AreEqual(MapEditorLiquids.MostLitres, MapEditorLiquids.Round(5000f));
            Assert.AreEqual(MapEditorLiquids.LeastLitres, MapEditorLiquids.Round(0.2f));
        }

        [Test]
        public void Clients_AreSentABallThatChanged_AndOneThatWent()
        {
            FloatingLiquids balls = new();
            List<FloatingLiquidSnapshot> sent = new();
            balls.Add(new TileCoord(0, Vector2Int.one), 0.1f, FakeLiquids.Water, 5f);
            Assert.IsTrue(balls.TakeChanges(sent));
            Assert.AreEqual(5f, sent.Single().Ball.Litres, 0.001f);
            Assert.AreEqual(0.1f, sent.Single().Ball.FloorY, 0.001f);
            Assert.IsFalse(sent.Single().IsSpilled);
            Assert.IsFalse(balls.TakeChanges(sent));

            balls.RemoveAll();
            Assert.IsTrue(balls.TakeChanges(sent));
            Assert.AreEqual(new TileCoord(0, Vector2Int.one), sent.Single().Ball.Tile);
            Assert.AreEqual(0f, sent.Single().Ball.Litres);
        }

        [Test]
        public void AFall_IsSentOnce_AsAFallOrAsAChange()
        {
            FloatingLiquids balls = new();
            balls.Add(new TileCoord(0, Vector2Int.zero), 0f, FakeLiquids.Water, 5f);
            balls.Add(new TileCoord(0, Vector2Int.one), 0f, FakeLiquids.Blood, 5f);

            List<FloatingLiquidSnapshot> sent = new();
            balls.TakeChanges(sent);

            List<FloatingLiquids.Ball> falling = new();
            Assert.IsTrue(balls.Drop(falling));
            Assert.AreEqual(2, falling.Count);
            Assert.IsFalse(balls.TakeChanges(sent), "clients are told of the fall itself");

            // A map that loads: nobody sees its balls fall, but the editor still shows where they are.
            balls.Add(new TileCoord(0, Vector2Int.zero), 0f, FakeLiquids.Water, 5f);
            Assert.IsTrue(balls.Drop(falling, isSeen: false));
            Assert.IsTrue(balls.TakeChanges(sent));
            Assert.IsTrue(sent.Single().IsSpilled);
        }

        [Test]
        public void ABall_TakesNoFifthKind()
        {
            FloatingLiquids balls = new();
            for (byte kind = 1; kind <= FloorLiquidMix.Slots; kind++)
                Assert.AreEqual(1f, balls.Add(new TileCoord(0, Vector2Int.zero), 0f, kind, 1f), 0.001f);

            Assert.AreEqual(0f, balls.Add(new TileCoord(0, Vector2Int.zero), 0f, FloorLiquidMix.Slots + 1, 1f));
            Assert.AreEqual(1f, balls.Add(new TileCoord(0, Vector2Int.zero), 0f, 1, 1f), 0.001f);
        }

        private bool Clear(float litres) =>
            Run(new MapEditorCommandDto { Kind = MapEditorCommandKind.ClearLiquid, Position = Here, Litres = litres });

        private bool Place(string liquidId, float litres) =>
            Run(MapEditorLiquidCatalog.Place(MapEditorLiquidCatalog.Encode(liquidId), Here, litres));

        private bool Run(MapEditorCommandDto dto)
        {
            List<IMapEditorCommand> commands = new();
            return MapEditorCommandFactory.TryCreatePlaceCommands(dto, _service.Context, commands) && _service.ExecuteCompound(commands);
        }

        /// <summary>The real balls, over floor everywhere, with two liquids.</summary>
        private sealed class FakeLiquids : IMapEditorLiquids
        {
            public const byte Water = 1;
            public const byte Blood = 2;

            private static readonly string[] Ids = { "water", "blood" };

            private bool _paused = true;

            public FloatingLiquids Balls { get; } = new();

            /// <summary>Litres of water lying on each tile's floor.</summary>
            public Dictionary<TileCoord, float> Floor { get; } = new();

            public IReadOnlyList<MapEditorLiquid> Kinds { get; } = new MapEditorLiquid[]
            {
                new("water", "Water", Color.blue),
                new("blood", "Blood", Color.red),
            };

            public bool SimulationPaused
            {
                get => _paused;
                set
                {
                    _paused = value;
                    if (!value)
                        Balls.Drop(new List<FloatingLiquids.Ball>());
                }
            }

            public static TileCoord TileOf(Vector3 point) => TileCoord.At(point, TileMapRegistry.StationId);

            public float LitresAt(Vector3 point) => Balls.LitresAt(TileOf(point));

            public void StepOnce()
            {
            }

            public bool TryGetBall(Vector3 point, out string liquidId, out float litres)
            {
                liquidId = Ids[0];
                litres = LitresAt(point);
                return litres > 0f;
            }

            public float ServerAddToBall(Vector3 point, string liquidId, float litres) =>
                Balls.Add(TileOf(point), 0f, KindOf(liquidId), litres);

            public void ServerTakeFromBall(Vector3 point, string liquidId, float litres) =>
                Balls.Take(TileOf(point), KindOf(liquidId), litres);

            public bool ServerRemoveBall(Vector3 point, out MapEditorLiquidBall ball)
            {
                bool isThere = Balls.Remove(TileOf(point), out FloatingLiquids.Ball removed);
                ball = isThere ? ToMap(removed) : default;
                return isThere;
            }

            public void ServerPutBall(in MapEditorLiquidBall ball)
            {
                FloatingLiquids.Ball put = new() { Tile = TileOf(ball.Position), FloorY = ball.Position.y };
                foreach (MapEditorLiquidPortion portion in ball.Liquids)
                {
                    put.Mix.TryAdd(KindOf(portion.LiquidId), portion.Litres);
                    put.Spilled.TryAdd(KindOf(portion.LiquidId), portion.Spilled);
                }

                Balls.Put(put);
            }

            public bool HasFloorLiquidAt(Vector3 point) => Floor.ContainsKey(TileOf(point));

            public string DescribeTile(Vector3 point) => string.Empty;

            public bool ServerWipeFloor(Vector3 point, out MapEditorLiquidBall pool)
            {
                bool isWet = Floor.Remove(TileOf(point), out float litres);
                pool = new MapEditorLiquidBall
                {
                    Position = point,
                    Liquids = isWet ? new[] { new MapEditorLiquidPortion { LiquidId = "water", Litres = litres } } : Array.Empty<MapEditorLiquidPortion>(),
                };
                return isWet;
            }

            public bool ServerTakeFromFloor(Vector3 point, float litres, out MapEditorLiquidBall taken)
            {
                TileCoord tile = TileOf(point);
                if (!Floor.TryGetValue(tile, out float lying) || litres >= lying)
                    return ServerWipeFloor(point, out taken);

                Floor[tile] = lying - litres;
                taken = new MapEditorLiquidBall
                {
                    Position = point, Liquids = new[] { new MapEditorLiquidPortion { LiquidId = "water", Litres = litres } },
                };
                return true;
            }

            public void ServerRestoreFloor(in MapEditorLiquidBall pool)
            {
                TileCoord tile = TileOf(pool.Position);
                foreach (MapEditorLiquidPortion portion in pool.Liquids)
                    Floor[tile] = (Floor.TryGetValue(tile, out float lying) ? lying : 0f) + portion.Litres;
            }

            public IReadOnlyList<MapEditorLiquidBall> ServerBalls() => Balls.All.Select(ToMap).ToArray();

            public IReadOnlyList<string> ServerLoadBalls(IReadOnlyList<MapEditorLiquidBall> balls)
            {
                Balls.RemoveAll();
                foreach (MapEditorLiquidBall ball in balls)
                    ServerPutBall(ball);

                return Array.Empty<string>();
            }

            public void ServerMapCleared() => Balls.RemoveAll();

            public void ServerEditorClosed()
            {
            }

            private static MapEditorLiquidBall ToMap(FloatingLiquids.Ball ball) => new()
            {
                Position = ball.Under,
                Liquids = Ids.Where(id => ball.Mix.LitresOf(KindOf(id)) > 0f).Select(id => new MapEditorLiquidPortion
                {
                    LiquidId = id, Litres = ball.Mix.LitresOf(KindOf(id)), Spilled = ball.Spilled.LitresOf(KindOf(id)),
                }).ToArray(),
            };

            private static byte KindOf(string liquidId) => (byte)(Array.IndexOf(Ids, liquidId) + 1);
        }
    }
}
