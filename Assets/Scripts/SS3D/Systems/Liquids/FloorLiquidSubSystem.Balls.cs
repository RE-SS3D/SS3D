using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Liquids;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The balls of liquid the map editor floats over the floor (map-editor-creative-hooks.md, Liquids). They fall when the
    /// editor's pause lifts, or when someone closes the editor in a round that isn't paused, and are poured as they land. The
    /// map keeps them after that; those of a map that loads with nobody editing spill as soon as the station runs.
    /// </summary>
    public sealed partial class FloorLiquidSubSystem : IMapEditorLiquids
    {
        // Steps a ball falls for before it is poured: about as long as it is seen to fall.
        private const int FallSteps = 2;

        private readonly FloatingLiquids _balls = new();
        private readonly List<FloatingLiquids.Ball> _falling = new();
        private readonly List<FloatingLiquidSnapshot> _ballChanges = new();

        private int _stepsToLand;
        private bool _hasLoadedBalls;
        private MapEditorSubSystem _editor;
        private FloorLiquidKinds _offeredFrom;
        private MapEditorLiquid[] _offered = Array.Empty<MapEditorLiquid>();

        public IReadOnlyList<MapEditorLiquid> Kinds
        {
            get
            {
                FloorLiquidKinds kinds = FloorLiquidKinds.Current;
                if (kinds != null && _offeredFrom != kinds)
                {
                    _offeredFrom = kinds;
                    _offered = Offer(kinds);
                }

                return _offered;
            }
        }

        /// <summary>Whether the map editor's pause holds the floor liquid. Letting it go drops the balls.</summary>
        public bool SimulationPaused
        {
            get => Channel.Paused;
            set
            {
                bool isResumed = Channel.Paused && !value;
                Channel.Paused = value;
                if (isResumed)
                {
                    DropBalls();
                }
            }
        }

        /// <summary>Server: one step, paused or not. Balls fall and are poured within it.</summary>
        public void StepOnce()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            DropBalls();
            _stepsToLand = 1;
            Channel.Step();
        }

        public bool TryGetBall(Vector3 point, out string liquidId, out float litres)
        {
            bool isThere = FloatingLiquidView.TryGetAt(FloorLiquidView.TileUnder(point), out FloorLiquidMix mix);
            litres = mix.Total;
            ReagentDefinition most = isThere ? FloorLiquidKinds.Current?.Reagent(mix.Main) : null;
            liquidId = most != null ? most.Id : null;
            return most != null;
        }

        public float ServerAddToBall(Vector3 point, string liquidId, float litres)
        {
            if (!IsServerInitialized || !TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem)
                || !FloorLiquidKinds.Current.TryGetKind(liquidId, out byte kind))
            {
                return 0f;
            }

            TileCoord tile = tileSystem.QueryService.WorldToTile(point);
            if (!tiles.HasFloor(tile))
            {
                return 0f;
            }

            Vector3 middle = new(tile.Grid.x, point.y, tile.Grid.y);
            return _balls.Add(tile.Grid, FloorLiquidGround.TryFloorUnder(middle, out float floor) ? floor : point.y, kind, litres);
        }

        public void ServerTakeFromBall(Vector3 point, string liquidId, float litres)
        {
            if (TryGetBallTile(point, out Vector2Int tile) && FloorLiquidKinds.Current?.TryGetKind(liquidId, out byte kind) == true)
            {
                _balls.Take(tile, kind, litres);
            }
        }

        public bool ServerRemoveBall(Vector3 point, out MapEditorLiquidBall ball)
        {
            ball = default;
            if (!TryGetBallTile(point, out Vector2Int tile) || !_balls.Remove(tile, out FloatingLiquids.Ball removed))
            {
                return false;
            }

            ball = ToMap(removed);
            return true;
        }

        public void ServerPutBall(in MapEditorLiquidBall ball) => PutBall(ball, null);

        public IReadOnlyList<MapEditorLiquidBall> ServerBalls() => _balls.All.Select(ToMap).ToArray();

        public IReadOnlyList<string> ServerLoadBalls(IReadOnlyList<MapEditorLiquidBall> balls)
        {
            List<string> unknown = new();
            if (!IsServerInitialized)
            {
                return unknown;
            }

            _balls.RemoveAll();
            foreach (MapEditorLiquidBall ball in balls)
            {
                PutBall(ball, unknown);
            }

            _hasLoadedBalls = !SubSystems.TryGet(out MapEditorSubSystem editor) || editor.SetupTracker?.AnyEditing != true;
            return unknown;
        }

        public void ServerMapCleared()
        {
            if (IsServerInitialized)
            {
                ServerClear();
                _balls.RemoveAll();
                _hasLoadedBalls = false;
            }
        }

        // The server stops: nothing floats into its next session.
        private void ForgetBalls()
        {
            _balls.RemoveAll();
            _balls.TakeChanges(_ballChanges);
            _falling.Clear();
            _hasLoadedBalls = false;
        }

        public void ServerEditorClosed()
        {
            if (!Channel.Paused)
            {
                DropBalls();
            }
        }

        // Those made to lie on a floor come first (water, blood, oil), then the chemist's, each by name.
        private static MapEditorLiquid[] Offer(FloorLiquidKinds kinds)
        {
            return kinds.Ids
                .Select(id => kinds.TryGetKind(id, out byte kind) ? kinds.Reagent(kind) : null)
                .Where(reagent => reagent != null)
                .OrderBy(reagent => reagent.Floor.HasColours ? 0 : 1)
                .ThenBy(reagent => reagent.DisplayName, StringComparer.OrdinalIgnoreCase)
                .Select(reagent =>
                {
                    Color color = reagent.Floor.Deep(reagent.Color);
                    color.a = 1f;
                    return new MapEditorLiquid(reagent.Id, reagent.DisplayName, color);
                })
                .ToArray();
        }

        private static MapEditorLiquidBall ToMap(FloatingLiquids.Ball ball)
        {
            List<MapEditorLiquidPortion> portions = new();
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                byte kind = (byte)ball.Mix.Kinds[slot];
                if (FloorLiquidKinds.Current?.Reagent(kind) is { } reagent)
                {
                    portions.Add(new MapEditorLiquidPortion
                    {
                        LiquidId = reagent.Id, Litres = ball.Mix.Litres[slot], Spilled = ball.Spilled.LitresOf(kind),
                    });
                }
            }

            return new MapEditorLiquidBall { Position = ball.Under, Liquids = portions.ToArray() };
        }

        // A map file can hold anything: litres that aren't an amount and liquids this build lacks are left out.
        private void PutBall(in MapEditorLiquidBall ball, List<string> unknown)
        {
            if (!IsServerInitialized || ball.Liquids == null || FloorLiquidKinds.Current is not { } kinds)
            {
                return;
            }

            FloatingLiquids.Ball put = new() { Tile = FloorLiquidView.TileUnder(ball.Position), FloorY = ball.Position.y };
            foreach (MapEditorLiquidPortion portion in ball.Liquids)
            {
                if (!kinds.TryGetKind(portion.LiquidId, out byte kind))
                {
                    unknown?.Add(portion.LiquidId);
                }
                else if (portion.Litres > 0f)
                {
                    put.Mix.Add(kind, Mathf.Min(portion.Litres, MapEditorLiquids.MostLitres - put.Mix.Total));
                    put.Spilled.Add(kind, portion.Spilled);
                }
            }

            _balls.Put(put);
        }

        // A drag of balls is many changes in a frame, and one message.
        private void LateUpdate()
        {
            SendBallChanges();
            SendMarks();
            if (IsClientInitialized)
            {
                bool isEditing = (_editor != null || SubSystems.TryGet(out _editor)) && _editor.IsActive;
                FloatingLiquidView.ShowSpilled(isEditing && _editor.CurrentSubcategory == MapEditorSubcategory.Liquids);
            }
        }

        private void SendBallChanges()
        {
            // Loaded ones are sent once they have spilled: nobody is to see them float.
            if (IsServerInitialized && !_hasLoadedBalls && _balls.TakeChanges(_ballChanges))
            {
                ObserversSyncBalls(_ballChanges.ToArray());
            }
        }

        private void DropBalls()
        {
            if (!IsServerInitialized || _hasLoadedBalls)
            {
                return;
            }

            SendBallChanges();
            if (_balls.Drop(_falling))
            {
                _stepsToLand = FallSteps;
                ObserversDropBalls();
            }
        }

        // The first step after a map loaded: its floors stand, and the station starts with its spills.
        private void SpillLoadedBalls()
        {
            if (_hasLoadedBalls)
            {
                _hasLoadedBalls = false;
                _balls.Drop(_falling, isSeen: false);
                _stepsToLand = 0;
            }
        }

        private void LandBalls()
        {
            if (_falling.Count == 0 || --_stepsToLand > 0)
            {
                return;
            }

            foreach (FloatingLiquids.Ball ball in _falling)
            {
                ServerPour(ball.Under, ball.Mix);
            }

            _falling.Clear();
        }

        private bool TryGetBallTile(Vector3 point, out Vector2Int tile)
        {
            tile = FloorLiquidView.TileUnder(point);
            return IsServerInitialized && _balls.LitresAt(tile) > 0f;
        }

        [ObserversRpc]
        private void ObserversSyncBalls(FloatingLiquidSnapshot[] balls) => FloatingLiquidView.Sync(balls);

        [ObserversRpc]
        private void ObserversDropBalls() => FloatingLiquidView.Drop();

        [TargetRpc]
        private void TargetSyncBalls(NetworkConnection connection, FloatingLiquidSnapshot[] balls)
        {
            FloatingLiquidView.Clear();
            FloatingLiquidView.Sync(balls);
        }
    }
}
