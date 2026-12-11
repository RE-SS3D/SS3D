using SS3D.Systems.Tile.MapEditor.Commands;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Liquids
{
    /// <summary>
    /// Adds litres of a liquid to the ball over a tile. Undo takes as much back out, from the map; what has spilled stays on
    /// the floor for the round.
    /// </summary>
    public sealed class PlaceLiquidCommand : IMapEditorCommand, IReportsChange
    {
        private readonly Vector3 _position;
        private readonly string _liquidId;
        private readonly float _litres;
        private float _added;

        public PlaceLiquidCommand(Vector3 position, string liquidId, float litres)
        {
            _position = position;
            _liquidId = liquidId;
            _litres = litres;
        }

        public bool Changed => _added > 0f;

        /// <summary>Whether a client's litres are an amount a ball can be given (NaN isn't).</summary>
        public static bool IsAmount(float litres) => litres is >= MapEditorLiquids.LeastLitres and <= MapEditorLiquids.MostLitres;

        public MapEditorCommandDto ToDto() => MapEditorLiquidCatalog.Place(MapEditorLiquidCatalog.Encode(_liquidId), _position, _litres);

        public void Apply(MapEditorCommandContext ctx) =>
            _added = MapEditorLiquids.Current?.ServerAddToBall(_position, _liquidId, _litres) ?? 0f;

        public void Revert(MapEditorCommandContext ctx)
        {
            if (Changed)
                MapEditorLiquids.Current?.ServerTakeFromBall(_position, _liquidId, _added);
        }
    }

    /// <summary>Takes the ball over a tile away; undo puts what was in it back.</summary>
    public sealed class ClearLiquidCommand : IMapEditorCommand, IReportsChange
    {
        private readonly Vector3 _position;
        private MapEditorLiquidBall _removed;
        private MapEditorLiquidBall _wiped;
        private bool _hadBall;
        private bool _hadFloor;

        public ClearLiquidCommand(Vector3 position) => _position = position;

        public bool Changed => _hadBall || _hadFloor;

        public MapEditorCommandDto ToDto() => new() { Kind = MapEditorCommandKind.ClearLiquid, Position = _position };

        // The ball over the tile, and whatever liquid lies on its floor, spilled from the ball or not.
        public void Apply(MapEditorCommandContext ctx)
        {
            IMapEditorLiquids liquids = MapEditorLiquids.Current;
            _hadBall = liquids != null && liquids.ServerRemoveBall(_position, out _removed);
            _hadFloor = liquids != null && liquids.ServerWipeFloor(_position, out _wiped);
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (_hadBall)
                MapEditorLiquids.Current?.ServerPutBall(_removed);
            if (_hadFloor)
                MapEditorLiquids.Current?.ServerRestoreFloor(_wiped);
        }
    }
}
