using SS3D.Systems.Tile;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>Which part of a structure a hit lands on.</summary>
    public enum StructuralPiece : byte
    {
        /// <summary>The whole object, on its own integrity: a wall, a door, a table, the glass panel, the grille.</summary>
        Whole = 0,

        /// <summary>A glazed dual-grid window's glass: the window's own integrity (<see cref="PlacedTileObject.IntegrityStage"/>).</summary>
        Glass = 1,

        /// <summary>A glazed dual-grid window's frame: its own pool (<see cref="WindowFrameIntegrity"/>).</summary>
        Frame = 2,
    }

    /// <summary>One piece a structural hit can land on: an object, and which part of it.</summary>
    public readonly struct StructuralHitTarget
    {
        public StructuralHitTarget(PlacedTileObject placed, StructuralPiece piece)
        {
            Placed = placed;
            Piece = piece;
        }

        public PlacedTileObject Placed { get; }

        public StructuralPiece Piece { get; }

        public bool IsValid => Placed != null;

        public override string ToString() => $"{(Placed != null ? Placed.name : "none")} ({Piece})";
    }
}
