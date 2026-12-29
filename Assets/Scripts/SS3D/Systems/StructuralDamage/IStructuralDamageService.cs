using SS3D.Systems.Tile;
using UnityEngine;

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
        /// breaking clears the tile. A machine still standing shows the hit (<see cref="HitWobble"/>, <see cref="MachineGlass"/>).
        /// </summary>
        /// <param name="along">The way the hit was travelling (world); zero when it came from all round, as a blast does.</param>
        bool TryApplyStructuralDamage(StructuralHitTarget target, TileCoord coord, float force, StructuralDamageSource source,
            StructuralDamageKind kind = StructuralDamageKind.Blunt, Vector3 along = default);

        /// <summary>
        /// Opens a blast: until <see cref="EndBlast"/> the hits may share what one blast reads many times (dragged
        /// furniture) and hold back the tile-state notices atmos takes, one per tile at the end.
        /// </summary>
        void BeginBlast();

        /// <summary>Closes <see cref="BeginBlast"/>: sends each held tile-state notice once.</summary>
        void EndBlast();

        bool TryGetIntegrity(TileCoord coord, out StructuralIntegrityStage stage, out float remaining, out float max);
    }
}
