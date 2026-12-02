using SS3D.Systems.Construction;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// Panels (or, with <see cref="WallPanelKind.None"/>, strips) some faces of one wall (<see cref="WallPanels"/>). A
    /// panel stroke sends one per wall it touches, all in the gesture's compound, so one undo takes the whole stroke. Finds
    /// its wall by cell each time, so it survives the wall being re-spawned by other undo steps.
    /// </summary>
    public sealed class SetWallPanelsCommand : IMapEditorCommand, IReportsChange
    {
        private readonly Vector3 _position;
        private readonly int _sideMask;
        private readonly WallPanelKind _kind;
        private uint _previous;

        /// <param name="sideMask">A bit per side: 1 north, 2 east, 4 south, 8 west.</param>
        public SetWallPanelsCommand(Vector3 position, int sideMask, WallPanelKind kind)
        {
            _position = position;
            _sideMask = sideMask & 0xF;
            _kind = kind;
        }

        public bool Changed { get; private set; }

        public MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.SetWallPanels,
                Position = _position,
                PanelSides = (byte)_sideMask,
                PanelKind = (byte)_kind,
            };

        /// <summary>The panellable wall at <paramref name="position"/>, or null.</summary>
        public static WallPanels WallAt(Vector3 position) =>
            WallPanels.At(new Vector2Int(Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.z)));

        public void Apply(MapEditorCommandContext ctx)
        {
            Changed = false;
            WallPanels wall = WallAt(_position);
            if (wall == null)
                return;

            _previous = wall.Sides;
            uint next = WallPanels.With(_previous, _sideMask, _kind);
            if (next == _previous)
                return;

            wall.ServerSetSides(next);
            Changed = true;
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (!Changed)
                return;

            WallPanels wall = WallAt(_position);
            if (wall != null)
                wall.ServerSetSides(_previous);
        }
    }
}
