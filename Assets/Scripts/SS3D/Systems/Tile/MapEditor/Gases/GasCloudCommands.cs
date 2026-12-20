using System;
using SS3D.Systems.Tile.MapEditor.Commands;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Gases
{
    /// <summary>
    /// Adds moles of a gas to the cloud over a tile. Undo takes as much back out, from the map; what was let go stays in the air
    /// for the round.
    /// </summary>
    public sealed class PlaceGasCloudCommand : IMapEditorCommand, IReportsChange
    {
        private readonly Vector3 _position;
        private readonly string _gasId;
        private readonly float _moles;
        private float _added;

        public PlaceGasCloudCommand(Vector3 position, string gasId, float moles)
        {
            _position = position;
            _gasId = gasId;
            _moles = moles;
        }

        public bool Changed => _added > 0f;

        /// <summary>Whether a client's moles are an amount a cloud can be given (NaN isn't).</summary>
        public static bool IsAmount(float moles) => moles is >= MapEditorSubstances.LeastAmount and <= MapEditorSubstances.MostAmount;

        public MapEditorCommandDto ToDto() => MapEditorGasCatalog.Place(MapEditorGasCatalog.Encode(_gasId), _position, _moles);

        public void Apply(MapEditorCommandContext ctx) =>
            _added = MapEditorGases.Current?.ServerAddToCloud(_position, _gasId, _moles) ?? 0f;

        public void Revert(MapEditorCommandContext ctx)
        {
            if (Changed)
                MapEditorGases.Current?.ServerTakeFromCloud(_position, _gasId, _added);
        }
    }

    /// <summary>
    /// Takes moles of gas away from the cloud over a tile, in the shares they're mixed; an amount bigger than the cloud takes
    /// all of it. Gas already let into the air stays there for the round: the cloud is what the map keeps. Undo puts back
    /// what it took.
    /// </summary>
    public sealed class ClearGasCloudCommand : IMapEditorCommand, IReportsChange
    {
        private readonly Vector3 _position;
        private readonly float _moles;
        private MapEditorGasCloud _removed;
        private bool _hadCloud;

        public ClearGasCloudCommand(Vector3 position, float moles)
        {
            _position = position;
            _moles = MapEditorSubstances.Removing(moles);
        }

        public bool Changed => _hadCloud;

        public MapEditorCommandDto ToDto() => new() { Kind = MapEditorCommandKind.ClearGasCloud, Position = _position, Moles = _moles };

        public void Apply(MapEditorCommandContext ctx)
        {
            IMapEditorGases gases = MapEditorGases.Current;
            _hadCloud = gases != null && gases.ServerRemoveCloud(_position, out _removed);
            if (!_hadCloud)
                return;

            float total = 0f;
            foreach (MapEditorGasPortion portion in _removed.Gases ?? Array.Empty<MapEditorGasPortion>())
                total += portion.Moles;

            float keep = total - Mathf.Min(_moles, total);
            if (keep > 0f)
                gases.ServerPutCloud(Scaled(_removed, keep / total));
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (_hadCloud)
                MapEditorGases.Current?.ServerPutCloud(_removed);
        }

        // What floats and what was let go both shrink by the share, so a cloud that was let go isn't let go again.
        private static MapEditorGasCloud Scaled(in MapEditorGasCloud cloud, float share)
        {
            MapEditorGasPortion[] portions = (MapEditorGasPortion[])cloud.Gases.Clone();
            for (int i = 0; i < portions.Length; i++)
            {
                portions[i].Moles *= share;
                portions[i].Released *= share;
            }

            return new MapEditorGasCloud { Position = cloud.Position, Gases = portions };
        }
    }
}
