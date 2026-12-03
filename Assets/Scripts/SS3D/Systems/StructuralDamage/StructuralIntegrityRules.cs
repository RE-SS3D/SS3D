using SS3D.Systems.Tile;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Provisional integrity thresholds (balance deferred). Stage from remaining HP fraction.
    /// </summary>
    public static class StructuralIntegrityRules
    {
        public const float DefaultWallMaxIntegrity = 100f;
        public const float DefaultDoorMaxIntegrity = 80f;
        public const float DefaultWindowMaxIntegrity = 50f;
        public const float DefaultTableMaxIntegrity = 100f;
        public const float DefaultFloorMaxIntegrity = 60f;
        public const float DefaultPlenumMaxIntegrity = 200f;

        /// <summary>Remaining fraction at or below which the tile becomes Damaged.</summary>
        public const float DamagedFraction = 0.7f;

        /// <summary>Remaining fraction at or below which the tile becomes Cracked/venting.</summary>
        public const float CrackedFraction = 0.35f;

        public static bool IsStructural(PlacedTileObject placed)
        {
            return placed != null && IsStructural(placed.tileObjectSO);
        }

        public static bool IsSteelTable(TileObjectSo so)
        {
            return so != null && so.layer == TileLayer.FurnitureBase
                && so.genericType == TileObjectGenericType.Table
                && so.specificType == TileObjectSpecificType.Steel;
        }

        public static bool IsWoodTable(TileObjectSo so)
        {
            return so != null && so.layer == TileLayer.FurnitureBase
                && so.genericType == TileObjectGenericType.Table
                && so.specificType == TileObjectSpecificType.Wood;
        }

        public static bool IsGlassTable(TileObjectSo so)
        {
            return so != null && so.layer == TileLayer.FurnitureBase
                && so.genericType == TileObjectGenericType.Table
                && so.specificType == TileObjectSpecificType.Glass;
        }

        public static bool IsSupportedTable(TileObjectSo so) => IsSteelTable(so) || IsWoodTable(so) || IsGlassTable(so);

        /// <summary>Opted-in FurnitureBase objects other than supported tables: lockers, machines, chairs, plants.</summary>
        public static bool IsDamageableFurniture(TileObjectSo so)
        {
            return so != null && so.layer == TileLayer.FurnitureBase && so.structuralDamageEnabled
                && !IsSupportedTable(so);
        }

        /// <summary>Damageable furniture with a metal casing; it gets the dent/tear overlay and torn-metal text.</summary>
        public static bool IsMetalFurniture(TileObjectSo so)
        {
            return IsDamageableFurniture(so) && StructuralMaterials.Resolve(so) == StructuralMaterial.Metal;
        }

        public static bool IsStructural(TileObjectSo so)
        {
            return so != null && !so.indestructible && (IsSupportedTable(so) || IsDamageableFurniture(so)
                || (so.layer == TileLayer.Turf
                    && (so.genericType == TileObjectGenericType.Wall || so.genericType == TileObjectGenericType.Door)));
        }

        /// <summary>Direct-hit lookup prefers structural turf, then furniture; floors use the deferred blast-floor path.</summary>
        public static bool TryGetTarget(ITileQueryService query, TileCoord coord, out PlacedTileObject placed)
        {
            placed = null;
            if (query == null)
                return false;

            if (query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out ITileOccupant turf)
                && turf is PlacedTileObject structure && IsStructural(structure))
                placed = structure;
            else if (query.TryGetOccupant(coord, TileLayer.FurnitureBase, Direction.North, out ITileOccupant furniture)
                && furniture is PlacedTileObject table && IsStructural(table))
                placed = table;

            return placed != null;
        }

        public static bool IsBlastFloor(TileObjectSo so) => so != null && !so.indestructible
            && (so.layer == TileLayer.Plenum || (so.layer == TileLayer.Turf && so.genericType == TileObjectGenericType.Floor));

        public static float ResolveMaxIntegrity(TileObjectSo tileObjectSo)
        {
            if (tileObjectSo == null)
                return DefaultWallMaxIntegrity;

            if (tileObjectSo.structuralMaxIntegrity > 0f)
                return tileObjectSo.structuralMaxIntegrity;

            if (tileObjectSo.layer == TileLayer.Plenum)
                return DefaultPlenumMaxIntegrity;
            if (tileObjectSo.layer == TileLayer.Turf && tileObjectSo.genericType == TileObjectGenericType.Floor)
                return DefaultFloorMaxIntegrity;

            if (IsGlassTable(tileObjectSo))
                return DefaultWindowMaxIntegrity;

            if (IsSupportedTable(tileObjectSo))
                return DefaultTableMaxIntegrity;

            if (tileObjectSo.genericType == TileObjectGenericType.Door)
                return DefaultDoorMaxIntegrity;

            if (TileOccupancyEvaluator.IsWindowName(tileObjectSo.NameString))
                return DefaultWindowMaxIntegrity;

            return DefaultWallMaxIntegrity;
        }

        /// <summary>
        /// SS14 damage converts to SS3D structural force at this rate: a steel wall holds 100 here and 250 in SS14
        /// (<c>WallSolid</c>), an airlock 80 here and 200 there. Weapon and resistance numbers taken from SS14 use it.
        /// </summary>
        public const float ForcePerSs14Damage = 0.4f;

        /// <summary>Steel walls and airlocks: SS14 <c>SteelStaticMod</c>, a flat 10 off every hit and 70% of bullets.</summary>
        public static readonly StructuralResistance Steel = new(10f * ForcePerSs14Damage, 0.7f);

        /// <summary>Reinforced walls: SS14 <c>PlasteelStaticMod</c>, a flat 15 off every hit and 70% of bullets.</summary>
        public static readonly StructuralResistance Reinforced = new(15f * ForcePerSs14Damage, 0.7f);

        /// <summary>
        /// How a structure shrugs off weapon hits. Walls (girders included) and doors resist; windows, tables and
        /// furniture take a hit in full.
        /// </summary>
        public static StructuralResistance ResolveResistance(TileObjectSo so)
        {
            if (so == null || so.layer != TileLayer.Turf || TileOccupancyEvaluator.IsWindowName(so.NameString))
                return StructuralResistance.None;

            if (so.genericType == TileObjectGenericType.Door)
                return Steel;

            if (so.genericType == TileObjectGenericType.Wall)
                return so.reinforced ? Reinforced : Steel;

            return StructuralResistance.None;
        }

        /// <summary>
        /// Force that lands after the target's resistance. Only weapon hits are resisted: blasts break walls by design,
        /// and the console applies exactly what it was asked to. A piercing hit is a bullet.
        /// </summary>
        public static float ResolveLandedForce(TileObjectSo so, float force, StructuralDamageSource source, bool piercing)
        {
            if (source != StructuralDamageSource.Melee && source != StructuralDamageSource.Ranged)
                return force;

            return ResolveResistance(so).Apply(force, piercing);
        }

        public static StructuralIntegrityStage StageFromRemaining(float remaining, float maxIntegrity)
        {
            if (maxIntegrity <= 0f || remaining <= 0f)
                return StructuralIntegrityStage.Destroyed;

            float fraction = remaining / maxIntegrity;
            if (fraction <= CrackedFraction)
                return StructuralIntegrityStage.Cracked;

            if (fraction <= DamagedFraction)
                return StructuralIntegrityStage.Damaged;

            return StructuralIntegrityStage.Intact;
        }

        public static bool LeaksAtmosphere(StructuralIntegrityStage stage)
        {
            return stage == StructuralIntegrityStage.Cracked
                || stage == StructuralIntegrityStage.Destroyed;
        }
    }
}
