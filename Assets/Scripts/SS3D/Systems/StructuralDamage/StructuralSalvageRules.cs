using System;
using System.Collections.Generic;
using SS3D.Systems.Assembly;
using SS3D.Systems.Tile;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>One salvage item stack dropped when a structural tile or furniture object is destroyed.</summary>
    public readonly struct StructuralSalvageDrop
    {
        public readonly string AssetName;
        public readonly int Count;

        public StructuralSalvageDrop(string assetName, int count)
        {
            AssetName = assetName;
            Count = count;
        }
    }

    /// <summary>
    /// Pure rule table for items dropped when structural tiles, windows, floors, frames, machines, or furniture
    /// are destroyed by damage rather than cleanly dismantled.
    /// Derives from <see cref="AssemblyRecipes.Steps"/>, <see cref="AssemblyRecipes.Boards"/>, and
    /// <see cref="AssemblyToolCheck.ResolveFloorTileItemForTurf"/> with degraded yields (half rounded down, min 1)
    /// and material damage substitutions (e.g. glass sheets shatter into <see cref="AssemblyNames.GlassShard"/>).
    /// Plants, plastic chairs, hull plating (<see cref="TileLayer.Plenum"/>), and non-pryable floors yield nothing.
    /// </summary>
    public static class StructuralSalvageRules
    {
        private const string MachineFrameAssetName = "MachineFrame";
        private const string ShuttleWall = "DualGridShuttleWall";
        private const int DefaultMachineFrameSteelSheets = 5;

        /// <summary>
        /// Blast force at or above this multiple of a wall's max integrity obliterates its girder too
        /// (matching /tg/station <c>EXPLODE_DEVASTATE</c>). Below it, steel walls strip down to a <see cref="AssemblyNames.Girder"/>.
        /// </summary>
        public const float DevastatingBlastMultiplier = 1.5f;

        private readonly struct SalvageEntry
        {
            public readonly TileLayer Layer;
            public readonly StructuralSalvageDrop[] Drops;

            public SalvageEntry(TileLayer layer, StructuralSalvageDrop[] drops)
            {
                Layer = layer;
                Drops = drops;
            }
        }

        private static readonly Dictionary<string, SalvageEntry> EntriesByAsset = BuildTable();

        /// <summary>
        /// Appends the salvage drops for a destroyed <paramref name="tileObjectSo"/> into <paramref name="results"/>,
        /// applying explosion parity and entity-budget rules for <paramref name="source"/> and <paramref name="force"/>:
        /// non-blast destruction yields full degraded salvage; devastating blasts (<paramref name="force"/> &gt;=
        /// <see cref="DevastatingBlastMultiplier"/> * max integrity) vaporize salvage at the epicenter; blasts strip
        /// floor tiles to plating without carpeting rooms in loose tiles; moderate blasts on other structures stay
        /// bounded to a single primary salvage item.
        /// </summary>
        public static bool TryGetDrops(TileObjectSo tileObjectSo, StructuralDamageSource source, float force,
            List<StructuralSalvageDrop> results)
        {
            if (tileObjectSo == null || results == null)
            {
                return false;
            }

            if (source != StructuralDamageSource.Blast)
            {
                return TryGetDrops(tileObjectSo, results);
            }

            if (tileObjectSo.layer == TileLayer.Turf && tileObjectSo.genericType == TileObjectGenericType.Floor)
            {
                return false;
            }

            if (IsDevastatingBlast(tileObjectSo, source, force))
            {
                return false;
            }

            int start = results.Count;
            if (!TryGetDrops(tileObjectSo, results))
            {
                return false;
            }

            BoundBlastDrops(results, start);
            return results.Count > start;
        }

        /// <summary>
        /// Appends the salvage drops for a destroyed <paramref name="tileObjectSo"/> into <paramref name="results"/>.
        /// Returns true if at least one drop was added.
        /// </summary>
        public static bool TryGetDrops(TileObjectSo tileObjectSo, List<StructuralSalvageDrop> results)
        {
            if (tileObjectSo == null || results == null)
            {
                return false;
            }

            string assetName = ResolveAssetName(tileObjectSo);
            if (string.IsNullOrEmpty(assetName))
            {
                return false;
            }

            if (tileObjectSo.layer == TileLayer.Turf && tileObjectSo.genericType == TileObjectGenericType.Floor)
            {
                return TryGetFloorDropsByAssetName(assetName, results);
            }

            if (tileObjectSo.layer == TileLayer.Turf && tileObjectSo.genericType == TileObjectGenericType.Door)
            {
                return AppendDoorDrops(assetName, results);
            }

            if (tileObjectSo.layer == TileLayer.Firelock)
            {
                return AppendFirelockDrops(assetName, results);
            }

            string canonical = SalvagedAs(assetName);
            if (EntriesByAsset.TryGetValue(canonical, out SalvageEntry entry)
                // A finished machine's entry doesn't say whether it stands on a table (FurnitureTop).
                && (entry.Layer == tileObjectSo.layer
                    || (FurnitureStacking.IsFurnitureLayer(entry.Layer) && FurnitureStacking.IsFurnitureLayer(tileObjectSo.layer)))
                && entry.Drops.Length > 0)
            {
                AppendDrops(entry.Drops, results);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Appends the salvage drops for a destroyed asset name (without layer filtering) into <paramref name="results"/>.
        /// Returns true if at least one drop was added.
        /// </summary>
        public static bool TryGetDropsByAssetName(string assetName, List<StructuralSalvageDrop> results)
        {
            if (string.IsNullOrEmpty(assetName) || results == null)
            {
                return false;
            }

            string canonical = SalvagedAs(assetName);
            if (EntriesByAsset.TryGetValue(canonical, out SalvageEntry entry) && entry.Drops.Length > 0)
            {
                AppendDrops(entry.Drops, results);
                return true;
            }

            return TryGetFloorDropsByAssetName(assetName, results);
        }

        /// <summary>
        /// Appends glass-break salvage drops for <paramref name="tileObjectSo"/> using <paramref name="source"/> and
        /// <paramref name="force"/>. Devastating blasts vaporize glass salvage; moderate blasts stay bounded to 1 shard.
        /// </summary>
        public static bool TryGetGlassBreakDrops(TileObjectSo tileObjectSo, StructuralDamageSource source, float force,
            List<StructuralSalvageDrop> results)
        {
            if (tileObjectSo == null || results == null)
            {
                return false;
            }

            if (source != StructuralDamageSource.Blast)
            {
                return TryGetGlassBreakDrops(tileObjectSo, results);
            }

            if (IsDevastatingBlast(tileObjectSo, source, force))
            {
                return false;
            }

            int start = results.Count;
            if (!TryGetGlassBreakDrops(tileObjectSo, results))
            {
                return false;
            }

            BoundBlastDrops(results, start);
            return results.Count > start;
        }

        /// <summary>
        /// Appends the salvage drops when a glazed window's glass breaks while its frame survives (<c>BreakGlassNow</c>).
        /// Standard glass shatters into 1 <see cref="AssemblyNames.GlassShard"/>; reinforced glass also drops 1
        /// <see cref="AssemblyNames.SteelRod"/>.
        /// </summary>
        public static bool TryGetGlassBreakDrops(TileObjectSo tileObjectSo, List<StructuralSalvageDrop> results)
        {
            if (tileObjectSo == null || tileObjectSo.layer != TileLayer.Turf || results == null)
            {
                return false;
            }

            string assetName = ResolveAssetName(tileObjectSo);
            if (string.IsNullOrEmpty(assetName)
                || WindowFrameRules.IsEmptyFrame(assetName)
                || !TileOccupancyEvaluator.IsWindowName(assetName))
            {
                return false;
            }

            bool reinforced = tileObjectSo.reinforced || assetName.Contains("Reinforced");
            return TryGetGlassBreakDrops(reinforced, results);
        }

        /// <summary>Appends glass-break salvage drops for a glazed window pane.</summary>
        public static bool TryGetGlassBreakDrops(bool reinforced, List<StructuralSalvageDrop> results)
        {
            if (results == null)
            {
                return false;
            }

            results.Add(new StructuralSalvageDrop(AssemblyNames.GlassShard, 1));
            if (reinforced)
            {
                results.Add(new StructuralSalvageDrop(AssemblyNames.SteelRod, 1));
            }

            return true;
        }

        /// <summary>
        /// Appends the loose floor tile item dropped when a pryable floor tile is knocked loose over surviving
        /// hull plating (<see cref="TileLayer.Plenum"/>). Blasts strip floors to bare plating without dropping loose
        /// floor tiles (matching /tg/station and avoiding entity spam); non-blast floor destruction drops the tile.
        /// </summary>
        public static bool TryGetFloorDrops(TileObjectSo tileObjectSo, StructuralDamageSource source, float force,
            List<StructuralSalvageDrop> results)
        {
            if (source == StructuralDamageSource.Blast)
            {
                return false;
            }

            return TryGetFloorDrops(tileObjectSo, results);
        }

        /// <summary>
        /// Appends the loose floor tile item dropped when a pryable floor tile is knocked loose over surviving
        /// hull plating (<see cref="TileLayer.Plenum"/>). Non-pryable floors (dirt, grass, reinforced, plating) yield nothing.
        /// </summary>
        public static bool TryGetFloorDrops(TileObjectSo tileObjectSo, List<StructuralSalvageDrop> results)
        {
            if (tileObjectSo == null
                || tileObjectSo.layer != TileLayer.Turf
                || tileObjectSo.genericType != TileObjectGenericType.Floor
                || results == null)
            {
                return false;
            }

            return TryGetFloorDropsByAssetName(ResolveAssetName(tileObjectSo), results);
        }

        /// <summary>Appends the loose floor tile item for a pryable floor turf name.</summary>
        public static bool TryGetFloorDropsByAssetName(string turfName, List<StructuralSalvageDrop> results)
        {
            if (string.IsNullOrEmpty(turfName) || results == null)
            {
                return false;
            }

            string item = AssemblyToolCheck.ResolveFloorTileItemForTurf(turfName);
            if (string.IsNullOrEmpty(item))
            {
                return false;
            }

            results.Add(new StructuralSalvageDrop(item, 1));
            return true;
        }

        /// <summary>True when <paramref name="tileObjectSo"/> is a steel wall or plated girder that has a girder core.</summary>
        public static bool IsWallWithGirderCore(TileObjectSo tileObjectSo)
        {
            if (tileObjectSo == null || tileObjectSo.layer != TileLayer.Turf)
            {
                return false;
            }

            return IsWallWithGirderCore(ResolveAssetName(tileObjectSo));
        }

        /// <summary>
        /// The name <paramref name="assetName"/> is looked up under: a dual-grid wall's classic one
        /// (<see cref="ExperimentalWallRules.ClassicFor"/>). The shuttle walls have no classic one and break up like the
        /// reinforced walls they are built as.
        /// </summary>
        private static string SalvagedAs(string assetName) =>
            assetName switch
            {
                ShuttleWall => "SteelWallReinforced",
                GlassPanelRules.ShuttleWindow => "SteelWindowReinforced",
                _ => ExperimentalWallRules.ClassicFor(assetName),
            };

        /// <summary>True when <paramref name="assetName"/> is a steel wall (classic or dual-grid) or plated girder.</summary>
        public static bool IsWallWithGirderCore(string assetName)
        {
            if (string.IsNullOrEmpty(assetName))
            {
                return false;
            }

            string canonical = SalvagedAs(assetName);
            return string.Equals(canonical, AssemblyNames.Wall, StringComparison.Ordinal)
                || string.Equals(canonical, "SteelWallReinforced", StringComparison.Ordinal)
                || string.Equals(canonical, AssemblyNames.GirderPlated, StringComparison.Ordinal);
        }

        /// <summary>
        /// True when <paramref name="source"/> is a blast whose <paramref name="force"/> is at or above
        /// <see cref="DevastatingBlastMultiplier"/> times <paramref name="tileObjectSo"/>'s max integrity
        /// (matching /tg/station <c>EXPLODE_DEVASTATE</c>). Devastating blasts obliterate wall girders and vaporize salvage.
        /// </summary>
        public static bool IsDevastatingBlast(TileObjectSo tileObjectSo, StructuralDamageSource source, float force)
        {
            if (tileObjectSo == null || source != StructuralDamageSource.Blast)
            {
                return false;
            }

            float max = ResolveMaxIntegritySafe(tileObjectSo);
            return max > 0f && force >= max * DevastatingBlastMultiplier;
        }

        /// <summary>
        /// Whether destroying <paramref name="tileObjectSo"/> should strip it down to a <see cref="AssemblyNames.Girder"/>
        /// (/tg/station wall destruction) instead of clearing the tile outright. Devastating blasts
        /// (<paramref name="force"/> &gt;= <see cref="DevastatingBlastMultiplier"/> * max integrity) obliterate the girder too.
        /// </summary>
        public static bool ShouldDowngradeWallToGirder(TileObjectSo tileObjectSo, StructuralDamageSource source, float force)
        {
            if (!IsWallWithGirderCore(tileObjectSo))
            {
                return false;
            }

            return !IsDevastatingBlast(tileObjectSo, source, force);
        }

        /// <summary>
        /// Appends the plating salvage dropped when a steel wall or plated girder strips down to a standing
        /// <see cref="AssemblyNames.Girder"/>, suppressing salvage on devastating blasts.
        /// </summary>
        public static bool TryGetWallDowngradeDrops(TileObjectSo tileObjectSo, StructuralDamageSource source, float force,
            List<StructuralSalvageDrop> results)
        {
            if (IsDevastatingBlast(tileObjectSo, source, force))
            {
                return false;
            }

            return TryGetWallDowngradeDrops(tileObjectSo, results);
        }

        /// <summary>
        /// Appends the plating salvage dropped when a steel wall or plated girder strips down to a standing
        /// <see cref="AssemblyNames.Girder"/>. The remaining steel stays in the girder itself.
        /// </summary>
        public static bool TryGetWallDowngradeDrops(TileObjectSo tileObjectSo, List<StructuralSalvageDrop> results)
        {
            if (tileObjectSo == null || tileObjectSo.layer != TileLayer.Turf || results == null)
            {
                return false;
            }

            return TryGetWallDowngradeDropsByAssetName(ResolveAssetName(tileObjectSo), results);
        }

        /// <summary>Appends the plating salvage dropped when a steel wall asset name strips down to a girder.</summary>
        public static bool TryGetWallDowngradeDropsByAssetName(string assetName, List<StructuralSalvageDrop> results)
        {
            if (string.IsNullOrEmpty(assetName) || results == null)
            {
                return false;
            }

            string canonical = SalvagedAs(assetName);
            if (string.Equals(canonical, AssemblyNames.Wall, StringComparison.Ordinal)
                || string.Equals(canonical, AssemblyNames.GirderPlated, StringComparison.Ordinal))
            {
                results.Add(new StructuralSalvageDrop(AssemblyNames.SteelSheet, 1));
                return true;
            }

            if (string.Equals(canonical, "SteelWallReinforced", StringComparison.Ordinal))
            {
                results.Add(new StructuralSalvageDrop(AssemblyNames.SteelReinforcedSheet, 1));
                return true;
            }

            return false;
        }

        /// <summary>Degraded salvage count from a clean deconstruction return count: half rounded down, minimum 1.</summary>
        public static int DegradedCount(int cleanReturnCount)
        {
            if (cleanReturnCount <= 0)
            {
                return 0;
            }

            return cleanReturnCount == 1 ? 1 : Math.Max(1, cleanReturnCount / 2);
        }

        /// <summary>Maps a clean deconstruction material to its damaged equivalent when destroyed violently.</summary>
        public static string DegradeMaterial(string assetName)
        {
            if (string.Equals(assetName, AssemblyNames.GlassSheet, StringComparison.Ordinal)
                || string.Equals(assetName, AssemblyNames.GlassReinforcedSheet, StringComparison.Ordinal))
            {
                return AssemblyNames.GlassShard;
            }

            return assetName;
        }

        private static string ResolveAssetName(TileObjectSo tileObjectSo)
        {
            return tileObjectSo.PrefabAsset != null ? tileObjectSo.NameString : tileObjectSo.name;
        }

        private static void BoundBlastDrops(List<StructuralSalvageDrop> results, int start)
        {
            if (results.Count <= start)
            {
                return;
            }

            StructuralSalvageDrop primary = results[start];
            results[start] = new StructuralSalvageDrop(primary.AssetName, 1);
            if (results.Count > start + 1)
            {
                results.RemoveRange(start + 1, results.Count - (start + 1));
            }
        }

        private static float ResolveMaxIntegritySafe(TileObjectSo tileObjectSo)
        {
            if (tileObjectSo == null)
            {
                return StructuralIntegrityRules.DefaultWallMaxIntegrity;
            }

            if (tileObjectSo.PrefabAsset != null)
            {
                return StructuralIntegrityRules.ResolveMaxIntegrity(tileObjectSo);
            }

            if (tileObjectSo.structuralMaxIntegrity > 0f)
            {
                return tileObjectSo.structuralMaxIntegrity;
            }

            if (tileObjectSo.layer == TileLayer.Plenum)
            {
                return StructuralIntegrityRules.DefaultPlenumMaxIntegrity;
            }

            if (tileObjectSo.layer == TileLayer.Turf && tileObjectSo.genericType == TileObjectGenericType.Floor)
            {
                return StructuralIntegrityRules.DefaultFloorMaxIntegrity;
            }

            if (StructuralIntegrityRules.IsGlassTable(tileObjectSo))
            {
                return StructuralIntegrityRules.DefaultGlassTableMaxIntegrity;
            }

            if (StructuralIntegrityRules.IsSupportedTable(tileObjectSo))
            {
                return StructuralIntegrityRules.DefaultTableMaxIntegrity;
            }

            if (FurnitureStacking.IsFurnitureLayer(tileObjectSo.layer))
            {
                return StructuralIntegrityRules.DefaultFurnitureMaxIntegrity;
            }

            if (tileObjectSo.genericType == TileObjectGenericType.Door)
            {
                return StructuralIntegrityRules.DefaultDoorMaxIntegrity;
            }

            string assetName = ResolveAssetName(tileObjectSo);
            if (!string.IsNullOrEmpty(assetName))
            {
                if (WindowFrameRules.IsEmptyFrame(assetName))
                {
                    return StructuralIntegrityRules.ResolveFrameMaxIntegrity(tileObjectSo.reinforced);
                }

                if (TileOccupancyEvaluator.IsWindowName(assetName))
                {
                    return tileObjectSo.reinforced
                        ? StructuralIntegrityRules.DefaultReinforcedWindowMaxIntegrity
                        : StructuralIntegrityRules.DefaultWindowMaxIntegrity;
                }
            }

            return tileObjectSo.reinforced
                ? StructuralIntegrityRules.DefaultReinforcedWindowFrameMaxIntegrity
                : StructuralIntegrityRules.DefaultWallMaxIntegrity;
        }

        private static bool AppendDoorDrops(string assetName, List<StructuralSalvageDrop> results)
        {
            results.Add(new StructuralSalvageDrop(AssemblyNames.SteelSheet, 2));
            if (assetName.Contains("Glass"))
            {
                results.Add(new StructuralSalvageDrop(AssemblyNames.GlassShard, 1));
            }

            return true;
        }

        private static bool AppendFirelockDrops(string assetName, List<StructuralSalvageDrop> results)
        {
            results.Add(new StructuralSalvageDrop(AssemblyNames.SteelSheet, 1));
            if (assetName.Contains("Glass"))
            {
                results.Add(new StructuralSalvageDrop(AssemblyNames.GlassShard, 1));
            }

            return true;
        }

        private static void AppendDrops(StructuralSalvageDrop[] drops, List<StructuralSalvageDrop> results)
        {
            for (int i = 0; i < drops.Length; i++)
            {
                results.Add(drops[i]);
            }
        }

        private static Dictionary<string, SalvageEntry> BuildTable()
        {
            Dictionary<string, SalvageEntry> table = new(StringComparer.Ordinal);
            List<StructuralSalvageDrop> buffer = new(3);

            // 1. Derive directly from every RemoveTile dismantling rule in AssemblyRecipes.Steps
            //    (furniture, empty window frames, steel girders, machine frames).
            foreach (AssemblyStepRule rule in AssemblyRecipes.Steps)
            {
                if (rule.Outcome != AssemblyOutcomeKind.RemoveTile || string.IsNullOrEmpty(rule.FromNode))
                {
                    continue;
                }

                // FloorTurf is an abstract node resolved per concrete floor kind via ConstructionFloorTiles.
                if (string.Equals(rule.FromNode, AssemblyNodes.FloorTurf, StringComparison.Ordinal))
                {
                    continue;
                }

                string assetKey = string.Equals(rule.FromNode, AssemblyNodes.FrameEmpty, StringComparison.Ordinal)
                    ? AssemblyNames.AssemblyFrame
                    : rule.FromNode;

                if (table.ContainsKey(assetKey))
                {
                    continue;
                }

                buffer.Clear();
                AddDegradedDrop(buffer, rule.ReturnAssetName, rule.ReturnCount);
                AddDegradedDrop(buffer, rule.SecondaryReturnAssetName, rule.SecondaryReturnCount);

                if (buffer.Count > 0)
                {
                    table[assetKey] = new SalvageEntry(rule.Layer, buffer.ToArray());
                }
            }

            // Map-placed static MachineFrame shares AssemblyFrame's steel frame salvage.
            if (table.TryGetValue(AssemblyNames.AssemblyFrame, out SalvageEntry frameEntry)
                && !table.ContainsKey(MachineFrameAssetName))
            {
                table[MachineFrameAssetName] = frameEntry;
            }

            // 2. Constructible finished machines (AssemblyRecipes.Boards): degraded structural materials
            //    (frame steel sheets, wiring + part cables, glass -> GlassShard); delicate boards and
            //    electronic stock parts are destroyed on violent destruction (matching /tg/station).
            int frameSteelClean = GetMachineFrameSteelCount();
            foreach (AssemblyBoardRecipe board in AssemblyRecipes.Boards)
            {
                if (string.IsNullOrEmpty(board.MachineAssetName) || table.ContainsKey(board.MachineAssetName))
                {
                    continue;
                }

                int steelClean = frameSteelClean;
                int cableClean = AssemblyRecipes.WiringCableCount;
                int glassClean = 0;

                if (board.Parts != null)
                {
                    for (int i = 0; i < board.Parts.Count; i++)
                    {
                        AssemblyPartRequirement part = board.Parts[i];
                        if (string.Equals(part.AssetName, AssemblyNames.SteelSheet, StringComparison.Ordinal))
                        {
                            steelClean += part.Count;
                        }
                        else if (string.Equals(part.AssetName, AssemblyNames.ElectricalCable, StringComparison.Ordinal))
                        {
                            cableClean += part.Count;
                        }
                        else if (string.Equals(part.AssetName, AssemblyNames.GlassSheet, StringComparison.Ordinal)
                            || string.Equals(part.AssetName, AssemblyNames.GlassReinforcedSheet, StringComparison.Ordinal))
                        {
                            glassClean += part.Count;
                        }
                    }
                }

                buffer.Clear();
                AddDegradedDrop(buffer, AssemblyNames.SteelSheet, steelClean);
                AddDegradedDrop(buffer, AssemblyNames.ElectricalCable, cableClean);
                AddDegradedDrop(buffer, AssemblyNames.GlassSheet, glassClean);

                if (buffer.Count > 0)
                {
                    table[board.MachineAssetName] = new SalvageEntry(TileLayer.FurnitureBase, buffer.ToArray());
                }
            }

            // 3. Multi-step walls, plated girders, whole glazed windows, glass panels, and grilles (/tg/station parity).
            //    Dual-grid counterparts (DualGridSteelWall, DualGridSteelWindow, etc.) map via ExperimentalWallRules.ClassicFor.
            table[AssemblyNames.GirderPlated] = new SalvageEntry(TileLayer.Turf, new[]
            {
                new StructuralSalvageDrop(AssemblyNames.SteelSheet, DegradedCount(4)),
            });
            table[AssemblyNames.Wall] = new SalvageEntry(TileLayer.Turf, new[]
            {
                new StructuralSalvageDrop(AssemblyNames.SteelSheet, DegradedCount(4)),
            });
            table["SteelWallReinforced"] = new SalvageEntry(TileLayer.Turf, new[]
            {
                new StructuralSalvageDrop(AssemblyNames.SteelReinforcedSheet, 1),
                new StructuralSalvageDrop(AssemblyNames.SteelSheet, 1),
            });
            table[AssemblyNames.Window] = new SalvageEntry(TileLayer.Turf, new[]
            {
                new StructuralSalvageDrop(AssemblyNames.GlassShard, 1),
                new StructuralSalvageDrop(AssemblyNames.SteelSheet, 1),
            });
            table["SteelWindowReinforced"] = new SalvageEntry(TileLayer.Turf, new[]
            {
                new StructuralSalvageDrop(AssemblyNames.GlassShard, 1),
                new StructuralSalvageDrop(AssemblyNames.SteelRod, 1),
                new StructuralSalvageDrop(AssemblyNames.SteelSheet, 1),
            });
            table[GlassPanelRules.GlassPanel] = new SalvageEntry(TileLayer.Turf, new[]
            {
                new StructuralSalvageDrop(AssemblyNames.GlassShard, 1),
            });
            table[GlassPaneRules.AssetName] = new SalvageEntry(TileLayer.GlassPane, new[]
            {
                new StructuralSalvageDrop(AssemblyNames.GlassShard, 1),
            });
            table[GlassPanelRules.Grille] = new SalvageEntry(TileLayer.FurnitureBase, new[]
            {
                new StructuralSalvageDrop(AssemblyNames.SteelRod, 1),
            });

            return table;
        }

        private static int GetMachineFrameSteelCount()
        {
            AssemblyStepRule weldFrame = AssemblyRecipes.GetByGenericName("ConstructionWeldMachineFrame");
            return weldFrame != null && weldFrame.ReturnCount > 0
                ? weldFrame.ReturnCount
                : DefaultMachineFrameSteelSheets;
        }

        private static void AddDegradedDrop(List<StructuralSalvageDrop> target, string assetName, int cleanCount)
        {
            int count = DegradedCount(cleanCount);
            if (string.IsNullOrEmpty(assetName) || count <= 0)
            {
                return;
            }

            string degradedAsset = DegradeMaterial(assetName);
            for (int i = 0; i < target.Count; i++)
            {
                if (string.Equals(target[i].AssetName, degradedAsset, StringComparison.Ordinal))
                {
                    target[i] = new StructuralSalvageDrop(degradedAsset, target[i].Count + count);
                    return;
                }
            }

            target.Add(new StructuralSalvageDrop(degradedAsset, count));
        }
    }
}
