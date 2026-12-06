using SS3D.Systems.Tile;

namespace SS3D.Systems.StructuralDamage
{
    public interface IStructuralDamageService
    {
        /// <summary>
        /// Server-authoritative structural damage. Returns false if the tile has no supported structure or steel table.
        /// Destroyed clears the target from its own layer via construction. Melee and ranged force first loses the
        /// target's <see cref="StructuralResistance"/> to <paramref name="kind"/>. A hit fully
        /// resisted still returns true: it struck the structure.
        /// </summary>
        /// <remarks>
        /// A cell can hold more than one piece (<see cref="StructuralHitResolver"/>). With no point to go by, a weapon or
        /// console hit lands on the first: a window's glass before its frame, Turf before FurnitureBase. A blast lands on
        /// every piece.
        /// </remarks>
        bool TryApplyStructuralDamage(TileCoord coord, float force, StructuralDamageSource source,
            StructuralDamageKind kind = StructuralDamageKind.Blunt);

        /// <summary>
        /// Damage to one piece of <paramref name="coord"/>, the one a hit landed on (<see cref="StructuralHitResolver.TryResolve"/>).
        /// A glazed window's glass breaking leaves its empty frame (<see cref="WindowFrameIntegrity"/>); its frame
        /// breaking clears the tile.
        /// </summary>
        bool TryApplyStructuralDamage(StructuralHitTarget target, TileCoord coord, float force, StructuralDamageSource source,
            StructuralDamageKind kind = StructuralDamageKind.Blunt);

        bool TryGetIntegrity(TileCoord coord, out StructuralIntegrityStage stage, out float remaining, out float max);
    }
}
