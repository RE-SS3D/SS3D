using SS3D.Systems.Tile;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Integrity thresholds, weapon resistance and stage from remaining HP fraction. Weapon-facing numbers come from
    /// SS14 (<see cref="ForcePerSs14Damage"/>); stage fractions are provisional.
    /// </summary>
    public static class StructuralIntegrityRules
    {
        // Weapon-facing values are SS14's thresholds times ForcePerSs14Damage (0.4).
        /// <summary>SS14 <c>WallSolid</c>, 250.</summary>
        public const float DefaultWallMaxIntegrity = 100f;
        /// <summary>SS14 airlock, 200.</summary>
        public const float DefaultDoorMaxIntegrity = 80f;
        /// <summary>SS14 <c>Window</c>, 80.</summary>
        public const float DefaultWindowMaxIntegrity = 32f;
        /// <summary>SS14 <c>ReinforcedWindow</c>, 120.</summary>
        public const float DefaultReinforcedWindowMaxIntegrity = 48f;
        /// <summary>
        /// A dual-grid window's frame, glazed or empty (<see cref="WindowFrameRules"/>): steel, as strong as the wall it
        /// stands in for. Provisional (owner, 2026-12-05).
        /// </summary>
        public const float DefaultWindowFrameMaxIntegrity = DefaultWallMaxIntegrity;
        /// <summary>A reinforced dual-grid window's frame: the reinforced wall's 160.</summary>
        public const float DefaultReinforcedWindowFrameMaxIntegrity = 160f;
        /// <summary>SS14 <c>Table</c> and <c>TableWood</c> (<c>DamageFurnitureNormal</c>), 40.</summary>
        public const float DefaultTableMaxIntegrity = 16f;
        /// <summary>SS14 <c>TableGlass</c> (<c>DamageFurnitureWeak</c>), 5: a punch breaks it.</summary>
        public const float DefaultGlassTableMaxIntegrity = 2f;
        /// <summary>Lockers, machines, chairs and plants: SS14's <c>DamageFurnitureNormal</c>, 40.</summary>
        public const float DefaultFurnitureMaxIntegrity = 16f;
        public const float DefaultFloorMaxIntegrity = 60f;
        public const float DefaultPlenumMaxIntegrity = 200f;
        /// <summary>Twice the furniture's, as /tg/'s disposal pipe (200) is to its table (100).</summary>
        public const float DefaultDisposalPipeMaxIntegrity = 32f;
        /// <summary>Gas pipes, pumps, valves and cables go with the disposal pipe beside them. Provisional.</summary>
        public const float DefaultPipeMaxIntegrity = DefaultDisposalPipeMaxIntegrity;
        /// <summary>A light, alarm, switch or mirror: the APC's casing. Provisional.</summary>
        public const float DefaultWallMountMaxIntegrity = 20f;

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

        /// <summary>Opted-in furniture other than supported tables: lockers, machines (on a table too), chairs, plants.</summary>
        public static bool IsDamageableFurniture(TileObjectSo so)
        {
            return so != null && FurnitureStacking.IsFurnitureLayer(so.layer) && so.structuralDamageEnabled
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
                || so.layer == TileLayer.Firelock
                || so.layer == TileLayer.GlassPane
                || so.layer == TileLayer.Disposal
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
            else if (query.TryGetOccupant(coord, TileLayer.FurnitureTop, Direction.North, out ITileOccupant top)
                && top is PlacedTileObject machine && IsStructural(machine))
                placed = machine;

            return placed != null;
        }

        public static bool IsBlastFloor(TileObjectSo so) => so != null && !so.indestructible
            && (so.layer == TileLayer.Plenum || (so.layer == TileLayer.Turf && so.genericType == TileObjectGenericType.Floor));

        /// <summary>
        /// Pipes, cables and wall mounts: only a blast breaks these. Weapons find a mount by its <see cref="BreakableDevice"/>
        /// and can't aim at the rest, so they are not <see cref="IsStructural(TileObjectSo)"/>.
        /// </summary>
        public static bool IsBlastFitting(TileObjectSo so) =>
            so != null && !so.indestructible && (IsPipeOrCable(so.layer) || IsWallMount(so.layer));

        public static bool IsWallMount(TileLayer layer) => layer is TileLayer.WallMountHigh or TileLayer.WallMountLow;

        /// <summary>What the turf over it covers; a <see cref="TileLayer.PipeSurface"/> piece stands on the floor instead.</summary>
        public static bool IsUnderfloor(TileLayer layer) => layer != TileLayer.PipeSurface && IsPipeOrCable(layer);

        private static bool IsPipeOrCable(TileLayer layer) => layer is TileLayer.Wire or TileLayer.PipeSurface
            or TileLayer.PipeMiddle or TileLayer.PipeLeft or TileLayer.PipeRight or TileLayer.PipeManifold;

        public static float ResolveMaxIntegrity(TileObjectSo tileObjectSo)
        {
            if (tileObjectSo == null)
                return DefaultWallMaxIntegrity;

            if (tileObjectSo.structuralMaxIntegrity > 0f)
                return tileObjectSo.structuralMaxIntegrity;

            if (tileObjectSo.layer == TileLayer.Plenum)
                return DefaultPlenumMaxIntegrity;
            if (tileObjectSo.layer == TileLayer.Disposal)
                return DefaultDisposalPipeMaxIntegrity;
            if (tileObjectSo.layer == TileLayer.GlassPane)
                return tileObjectSo.reinforced ? DefaultReinforcedWindowMaxIntegrity : DefaultWindowMaxIntegrity;
            if (IsPipeOrCable(tileObjectSo.layer))
                return DefaultPipeMaxIntegrity;
            if (IsWallMount(tileObjectSo.layer))
                return DefaultWallMountMaxIntegrity;
            if (tileObjectSo.layer == TileLayer.Turf && tileObjectSo.genericType == TileObjectGenericType.Floor)
                return DefaultFloorMaxIntegrity;

            if (IsGlassTable(tileObjectSo))
                return DefaultGlassTableMaxIntegrity;

            if (IsSupportedTable(tileObjectSo))
                return DefaultTableMaxIntegrity;

            if (IsDamageableFurniture(tileObjectSo))
                return DefaultFurnitureMaxIntegrity;

            if (tileObjectSo.genericType == TileObjectGenericType.Door)
                return DefaultDoorMaxIntegrity;

            // An empty frame keeps "Window" in its name for sight and mounts, but it is the steel the glass sat in.
            if (WindowFrameRules.IsEmptyFrame(tileObjectSo.NameString))
                return ResolveFrameMaxIntegrity(tileObjectSo.reinforced);

            if (TileOccupancyEvaluator.IsWindowName(tileObjectSo.NameString))
                return tileObjectSo.reinforced ? DefaultReinforcedWindowMaxIntegrity : DefaultWindowMaxIntegrity;

            return DefaultWallMaxIntegrity;
        }

        /// <summary>A dual-grid window frame's full integrity, glazed (<see cref="WindowFrameIntegrity"/>) or empty.</summary>
        public static float ResolveFrameMaxIntegrity(bool reinforced) =>
            reinforced ? DefaultReinforcedWindowFrameMaxIntegrity : DefaultWindowFrameMaxIntegrity;

        /// <summary>A dual-grid window frame resists like the wall it stands in for.</summary>
        public static StructuralResistance ResolveFrameResistance(bool reinforced) => reinforced ? PlasteelStatic : SteelStatic;

        /// <summary>
        /// SS14 damage converts to SS3D structural force at this rate: a steel wall holds 100 here and 250 in SS14
        /// (<c>WallSolid</c>), an airlock 80 here and 200 there. Weapon, resistance and health numbers taken from
        /// SS14 use it.
        /// </summary>
        public const float ForcePerSs14Damage = 0.4f;

        /// <summary>Walls, girders and airlocks: SS14 <c>SteelStaticMod</c>.</summary>
        public static readonly StructuralResistance SteelStatic = new(Ss14(10f), Ss14(10f), Ss14(10f, 0.7f), Ss14(10f));

        /// <summary>Reinforced walls: SS14 <c>PlasteelStaticMod</c>.</summary>
        public static readonly StructuralResistance PlasteelStatic = new(Ss14(15f), Ss14(15f), Ss14(15f, 0.7f), Ss14(15f));

        /// <summary>Steel tables, metal furniture and wall machines: SS14 <c>SteelMod</c>.</summary>
        public static readonly StructuralResistance Steel = new(Ss14(5f), Ss14(5f), Ss14(5f, 0.7f), Ss14(5f));

        /// <summary>Wood tables and furniture: SS14 <c>WoodMod</c>. Blades bite and fire catches.</summary>
        public static readonly StructuralResistance Wood = new(Ss14(4f), Ss14(0f, 1.5f), Ss14(4f), Ss14(0f, 1.5f));

        /// <summary>Windows and glass tables: SS14 <c>GlassMod</c>. Blunt shatters it.</summary>
        public static readonly StructuralResistance Glass = new(Ss14(0f, 1.5f), Ss14(0f), Ss14(0f), Ss14(20f, 0.7f));

        /// <summary>Reinforced windows: SS14 <c>GlassReinforcedMod</c>.</summary>
        public static readonly StructuralResistance GlassReinforced = new(Ss14(5f, 1.3f), Ss14(5f), Ss14(10f, 0.8f), Ss14(20f));

        /// <summary>
        /// How a structure shrugs off weapon hits, by what it is and what it's made of.
        /// </summary>
        public static StructuralResistance ResolveResistance(TileObjectSo so)
        {
            if (so == null)
                return StructuralResistance.None;

            if (so.layer == TileLayer.Firelock)
                return SteelStatic;

            if (so.layer == TileLayer.Disposal)
                return Steel;

            if (so.layer == TileLayer.GlassPane)
                return so.reinforced ? GlassReinforced : Glass;

            if (so.layer == TileLayer.Turf)
            {
                if (WindowFrameRules.IsEmptyFrame(so.NameString))
                    return ResolveFrameResistance(so.reinforced);

                if (TileOccupancyEvaluator.IsWindowName(so.NameString))
                    return so.reinforced ? GlassReinforced : Glass;

                if (so.genericType == TileObjectGenericType.Door)
                    return SteelStatic;

                if (so.genericType == TileObjectGenericType.Wall)
                    return so.reinforced ? PlasteelStatic : SteelStatic;

                return StructuralResistance.None;
            }

            if (IsSupportedTable(so) || IsDamageableFurniture(so))
            {
                switch (StructuralMaterials.Resolve(so))
                {
                    case StructuralMaterial.Wood:
                        return Wood;
                    case StructuralMaterial.Glass:
                        return Glass;
                    default:
                        return Steel;
                }
            }

            return StructuralResistance.None;
        }

        /// <summary>
        /// Force that lands after the target's resistance. Only weapon hits are resisted: blasts break walls by design,
        /// and the console applies exactly what it was asked to.
        /// </summary>
        public static float ResolveLandedForce(TileObjectSo so, float force, StructuralDamageSource source, StructuralDamageKind kind)
        {
            return ResolveLandedForce(ResolveResistance(so), force, source, kind);
        }

        public static float ResolveLandedForce(StructuralResistance resistance, float force, StructuralDamageSource source,
            StructuralDamageKind kind)
        {
            if (source != StructuralDamageSource.Melee && source != StructuralDamageSource.Ranged)
                return force;

            return resistance.Apply(force, kind);
        }

        private static StructuralDamageModifier Ss14(float flatReduction, float coefficient = 1f)
        {
            return new StructuralDamageModifier(flatReduction * ForcePerSs14Damage, coefficient);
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
