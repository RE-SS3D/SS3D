using System;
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

    /// <summary>
    /// Takes litres of liquid away from a tile, in the shares they're mixed: out of the ball over it what still floats first,
    /// and the rest off its floor. A ball that fell gives up litres along with its floor, since what it spilled is what lies
    /// there. Taking all a floor holds wipes it dry, prints, drips and film too. Undo puts back what it took.
    /// </summary>
    public sealed class ClearLiquidCommand : IMapEditorCommand, IReportsChange
    {
        private readonly Vector3 _position;
        private readonly float _litres;
        private MapEditorLiquidBall _removed;
        private MapEditorLiquidBall _wiped;
        private bool _hadBall;
        private bool _hadFloor;

        public ClearLiquidCommand(Vector3 position, float litres)
        {
            _position = position;
            _litres = MapEditorLiquids.Removing(litres);
        }

        public bool Changed => _hadBall || _hadFloor;

        public MapEditorCommandDto ToDto() => new() { Kind = MapEditorCommandKind.ClearLiquid, Position = _position, Litres = _litres };

        public void Apply(MapEditorCommandContext ctx)
        {
            IMapEditorLiquids liquids = MapEditorLiquids.Current;
            float offTheFloor = _litres;
            _hadBall = liquids != null && liquids.ServerRemoveBall(_position, out _removed);
            if (_hadBall)
            {
                Sum(_removed, out float total, out float spilled);
                float keep = total - Mathf.Min(_litres, total);
                if (keep > 0f)
                    liquids.ServerPutBall(Scaled(_removed, keep / total));

                offTheFloor -= Mathf.Min(_litres, total - spilled);
            }

            _hadFloor = liquids != null && offTheFloor > 0f && liquids.ServerTakeFromFloor(_position, offTheFloor, out _wiped);
        }

        private static void Sum(in MapEditorLiquidBall ball, out float total, out float spilled)
        {
            total = 0f;
            spilled = 0f;
            foreach (MapEditorLiquidPortion portion in ball.Liquids ?? Array.Empty<MapEditorLiquidPortion>())
            {
                total += portion.Litres;
                spilled += portion.Spilled;
            }
        }

        // What floats and what has spilled both shrink by the share, so a fallen ball doesn't spill again.
        private static MapEditorLiquidBall Scaled(in MapEditorLiquidBall ball, float share)
        {
            MapEditorLiquidPortion[] portions = (MapEditorLiquidPortion[])ball.Liquids.Clone();
            for (int i = 0; i < portions.Length; i++)
            {
                portions[i].Litres *= share;
                portions[i].Spilled *= share;
            }

            return new MapEditorLiquidBall { Position = ball.Position, Liquids = portions };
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
