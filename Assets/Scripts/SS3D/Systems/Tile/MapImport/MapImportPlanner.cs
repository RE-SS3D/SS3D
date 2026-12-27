using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile.MapImport.Dmm;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>
    /// Builds a placement plan (Plenum + structural + infrastructure overlays) from parsed DMM cells.
    /// Does not touch the live tilemap — safe for EditMode tests.
    /// </summary>
    public static class MapImportPlanner
    {
        public const string PlenumSoName = "Plenum";

        // FurnitureBase is single-occupant: SMES > Vent > Scrubber > DisposalBin > DisposalOutlet > other furniture > Table.
        private const int FurniturePrioritySmes = 6;
        private const int FurniturePriorityVent = 5;
        private const int FurniturePriorityScrubber = 4;
        private const int FurniturePriorityDisposalBin = 3;
        private const int FurniturePriorityDisposalOutlet = 2;
        private const int FurniturePriorityOther = 1;
        private const int FurniturePriorityTable = 0;

        public static MapImportPlan Build(
            DmmMap map,
            Ss13TypeMapper mapper,
            MapImportBBox bbox = default,
            int? zFilter = null)
        {
            if (map == null)
                throw new ArgumentNullException(nameof(map));
            if (mapper == null)
                throw new ArgumentNullException(nameof(mapper));

            mapper.ResetUnmapped();
            MapImportPlan plan = new MapImportPlan();

            int originX = 0;
            int originY = 0;
            if (map.Cells.Count > 0)
            {
                originX = map.Cells.Min(c => c.X);
                originY = map.Cells.Min(c => c.Y);
            }

            // Pass 1: structural kinds for door inference + wall-neighbour checks.
            Dictionary<(int X, int Y), MapImportKind> structuralKinds = new Dictionary<(int, int), MapImportKind>();
            foreach (DmmCell cell in map.Cells)
            {
                if (zFilter.HasValue && cell.Z != zFilter.Value)
                    continue;
                if (!bbox.Contains(cell.X, cell.Y))
                    continue;
                if (TryClassifyStructural(cell, mapper, recordUnmapped: false, out MapImportKind kind, out _, out _, out _))
                    structuralKinds[(cell.X, cell.Y)] = kind;
            }

            mapper.ResetUnmapped();

            foreach (DmmCell cell in map.Cells)
            {
                if (zFilter.HasValue && cell.Z != zFilter.Value)
                {
                    plan.SkippedCells++;
                    continue;
                }

                if (!bbox.Contains(cell.X, cell.Y))
                {
                    plan.SkippedCells++;
                    continue;
                }

                int worldX = cell.X - originX;
                int worldZ = cell.Y - originY;

                if (!TryBuildCell(cell, mapper, structuralKinds, worldX, worldZ,
                        out MapImportKind structuralKind, out List<MapImportPlacement> placements,
                        out OverlayCounts overlays))
                {
                    plan.SkippedCells++;
                    continue;
                }

                MapImportCellPlan cellPlan = new MapImportCellPlan
                {
                    SourceX = cell.X,
                    SourceY = cell.Y,
                    WorldX = worldX,
                    WorldZ = worldZ,
                };
                cellPlan.Placements.AddRange(placements);
                plan.Cells.Add(cellPlan);

                switch (structuralKind)
                {
                    case MapImportKind.Floor: plan.FloorCells++; break;
                    case MapImportKind.Wall: plan.WallCells++; break;
                    case MapImportKind.Window: plan.WindowCells++; break;
                    case MapImportKind.Door: plan.DoorCells++; break;
                }

                plan.CablePlacements += overlays.Cable;
                plan.PipePlacements += overlays.Pipe;
                plan.DisposalPlacements += overlays.Disposal;
                plan.DisposalTerminalPlacements += overlays.DisposalTerminal;
                plan.VentPlacements += overlays.Vent;
                plan.ScrubberPlacements += overlays.Scrubber;
                plan.ApcPlacements += overlays.Apc;
                plan.LightPlacements += overlays.Light;
                plan.LatticePlacements += overlays.Lattice;
                plan.TablePlacements += overlays.Table;
                plan.SmesPlacements += overlays.Smes;
                plan.FurniturePlacements += overlays.Furniture;
                MapImportFixtures.AddTo(plan, cellPlan, cell, mapper, structuralKinds);
            }

            foreach (KeyValuePair<string, int> pair in mapper.UnmappedCounts)
                plan.UnmappedCounts[pair.Key] = pair.Value;

            return plan;
        }

        /// <summary>What has a cell's one furniture place so far; no atom, nothing yet.</summary>
        private struct FurnitureChoice
        {
            public int Priority;
            public string SoName;
            public MapImportKind Kind;
            public DmmAtom Atom;
        }

        private struct OverlayCounts
        {
            public int Cable;
            public int Pipe;
            public int Disposal;
            public int DisposalTerminal;
            public int Vent;
            public int Scrubber;
            public int Apc;
            public int Light;
            public int Lattice;
            public int Table;
            public int Smes;
            public int Furniture;
        }

        private static bool TryBuildCell(
            DmmCell cell,
            Ss13TypeMapper mapper,
            IReadOnlyDictionary<(int X, int Y), MapImportKind> structuralKinds,
            int worldX,
            int worldZ,
            out MapImportKind structuralKind,
            out List<MapImportPlacement> placements,
            out OverlayCounts overlays)
        {
            structuralKind = MapImportKind.Skip;
            placements = new List<MapImportPlacement>();
            overlays = default;

            bool hasStructural = TryClassifyStructural(cell, mapper, recordUnmapped: false, out structuralKind,
                out string structuralSo, out Direction structuralDir, out bool doorDirExplicit);

            // Space without even a lattice: nothing here has anything to stand on.
            if (!hasStructural && !HasLattice(cell, mapper))
            {
                ListEverything(cell, mapper);
                return false;
            }

            Ss13TypeMatch? cable = null;
            Ss13TypeMatch? disposal = null;
            DmmAtom disposalAtom = null;
            List<string> mailSorting = null;
            Ss13TypeMatch? apc = null;
            Ss13TypeMatch? light = null;
            Ss13TypeMatch? lattice = null;
            DmmAtom apcAtom = null;
            DmmAtom lightAtom = null;
            Direction apcTowardWall = MapImportDirection.ByondDefault;
            Direction lightTowardWall = MapImportDirection.ByondDefault;

            Dictionary<string, Ss13TypeMatch> pipesBySo = new Dictionary<string, Ss13TypeMatch>(StringComparer.Ordinal);

            FurnitureChoice furniture = default;
            IReadOnlyList<SavedSetupEntry> unitSetup = null;

            foreach (DmmAtom atom in cell.Atoms)
            {
                // Markers that set up the tile's mail sorter, not things to place.
                if (MapImportDisposalResolver.IsMailSortingHelper(atom.Path))
                {
                    (mailSorting ??= new List<string>()).Add(atom.Path);
                    continue;
                }

                if (!mapper.TryMatch(atom.Path, out Ss13TypeMatch match, recordUnmapped: true))
                    continue;

                switch (match.Kind)
                {
                    case MapImportKind.Skip:
                        mapper.RecordUnmapped(atom.Path);
                        break;
                    case MapImportKind.Wall:
                    case MapImportKind.Window:
                    case MapImportKind.Door:
                    case MapImportKind.Floor:
                        break;
                    case MapImportKind.Cable:
                        cable = Prefer(cable, match);
                        break;
                    case MapImportKind.Pipe:
                    {
                        string pipeSo = MapImportPipeResolver.Resolve(atom.Path, atom);
                        var resolved = new Ss13TypeMatch(MapImportKind.Pipe, pipeSo, match.MatchedPrefix);
                        if (!pipesBySo.TryGetValue(pipeSo, out Ss13TypeMatch existing) ||
                            resolved.MatchedPrefix.Length > existing.MatchedPrefix.Length)
                        {
                            pipesBySo[pipeSo] = resolved;
                        }

                        break;
                    }
                    case MapImportKind.Disposal:
                        TakeOrList(ref disposal, ref disposalAtom, match, atom, mapper);
                        break;
                    case MapImportKind.Lattice:
                        lattice = Prefer(lattice, match);
                        break;
                    case MapImportKind.Vent:
                        ConsiderFurniture(ref furniture, FurniturePriorityVent, match.SoName, MapImportKind.Vent, atom, mapper);
                        break;
                    case MapImportKind.Scrubber:
                        ConsiderFurniture(ref furniture, FurniturePriorityScrubber, match.SoName, MapImportKind.Scrubber, atom, mapper);
                        break;
                    case MapImportKind.DisposalTerminal:
                    {
                        unitSetup ??= MapImportDisposalResolver.UnitSetup(atom.Path);
                        int priority = string.Equals(match.SoName, "DisposalBin", StringComparison.Ordinal)
                            ? FurniturePriorityDisposalBin
                            : FurniturePriorityDisposalOutlet;
                        ConsiderFurniture(ref furniture, priority, match.SoName, MapImportKind.DisposalTerminal, atom, mapper);
                        break;
                    }
                    case MapImportKind.Smes:
                        ConsiderFurniture(ref furniture, FurniturePrioritySmes, match.SoName, MapImportKind.Smes, atom, mapper);
                        break;
                    case MapImportKind.Table:
                        ConsiderFurniture(ref furniture, FurniturePriorityTable, match.SoName, MapImportKind.Table, atom, mapper);
                        break;
                    case MapImportKind.Furniture:
                        ConsiderFurniture(ref furniture, FurniturePriorityOther, MapImportFixtures.Pick(match.SoName, cell, 0), MapImportKind.Furniture, atom, mapper);
                        break;
                    case MapImportKind.Apc:
                        if (TakeOrList(ref apc, ref apcAtom, match, atom, mapper))
                        {
                            if (!MapImportDirection.TryResolveExplicit(atom, out apcTowardWall))
                                apcTowardWall = MapImportDirection.ByondDefault;
                        }

                        break;
                    case MapImportKind.Light:
                        if (TakeOrList(ref light, ref lightAtom, match, atom, mapper))
                        {
                            if (!MapImportDirection.TryResolveExplicit(atom, out lightTowardWall))
                                lightTowardWall = MapImportDirection.ByondDefault;
                        }

                        break;
                }
            }

            if (hasStructural && structuralKind == MapImportKind.Door && !doorDirExplicit)
                structuralDir = MapImportDirection.InferDoorDirection(cell.X, cell.Y, structuralKinds);

            // Space + lattice (no turf) is a valid cell; lattice replaces Plenum.
            string plenumSo = lattice.HasValue ? lattice.Value.SoName : PlenumSoName;
            placements.Add(new MapImportPlacement { SoName = plenumSo, Direction = Direction.North });
            if (lattice.HasValue)
                overlays.Lattice = 1;

            if (hasStructural)
                placements.Add(new MapImportPlacement { SoName = structuralSo, Direction = structuralDir });

            if (cable.HasValue)
            {
                placements.Add(new MapImportPlacement { SoName = cable.Value.SoName, Direction = Direction.North });
                overlays.Cable = 1;
            }

            foreach (KeyValuePair<string, Ss13TypeMatch> pipe in pipesBySo)
            {
                placements.Add(new MapImportPlacement { SoName = pipe.Key, Direction = Direction.North });
                overlays.Pipe++;
            }

            if (disposal.HasValue)
            {
                placements.Add(MapImportDisposalResolver.Resolve(disposal.Value.SoName, disposalAtom, mailSorting));
                overlays.Disposal = 1;
            }

            if (furniture.Atom != null)
            {
                placements.Add(new MapImportPlacement
                {
                    SoName = furniture.SoName,
                    Direction = MapImportDirection.Resolve(furniture.Atom),
                    Setup = furniture.SoName == "DisposalBin" ? unitSetup : null,
                    CheckBuild = furniture.Kind == MapImportKind.Furniture,
                });
                switch (furniture.Kind)
                {
                    case MapImportKind.Vent:
                        overlays.Vent = 1;
                        break;
                    case MapImportKind.Scrubber:
                        overlays.Scrubber = 1;
                        break;
                    case MapImportKind.DisposalTerminal:
                        overlays.DisposalTerminal = 1;
                        break;
                    case MapImportKind.Smes:
                        overlays.Smes = 1;
                        break;
                    case MapImportKind.Table:
                        overlays.Table = 1;
                        break;
                    case MapImportKind.Furniture:
                        overlays.Furniture = 1;
                        break;
                }
            }

            // SS13 wall mounts live on the floor turf with dir toward the wall; SS3D mounts on the wall
            // tile facing into the room.
            if (apc.HasValue)
            {
                placements.Add(CreateWallMountPlacement(apc.Value.SoName, apcTowardWall, worldX, worldZ));
                overlays.Apc = 1;
            }

            if (light.HasValue)
            {
                placements.Add(CreateWallMountPlacement(light.Value.SoName, lightTowardWall, worldX, worldZ));
                overlays.Light = 1;
            }

            return true;
        }

        private static bool TryClassifyStructural(
            DmmCell cell,
            Ss13TypeMapper mapper,
            bool recordUnmapped,
            out MapImportKind kind,
            out string soName,
            out Direction dir,
            out bool dirExplicit)
        {
            kind = MapImportKind.Skip;
            soName = string.Empty;
            dir = MapImportDirection.ByondDefault;
            dirExplicit = false;

            Ss13TypeMatch? wall = null;
            Ss13TypeMatch? window = null;
            Ss13TypeMatch? door = null;
            Ss13TypeMatch? floor = null;
            Direction doorDir = MapImportDirection.ByondDefault;
            bool doorExplicit = false;

            foreach (DmmAtom atom in cell.Atoms)
            {
                if (!mapper.TryMatch(atom.Path, out Ss13TypeMatch match, recordUnmapped))
                    continue;

                switch (match.Kind)
                {
                    case MapImportKind.Wall:
                        wall = Prefer(wall, match);
                        break;
                    case MapImportKind.Window:
                        window = Prefer(window, match);
                        break;
                    case MapImportKind.Door:
                        if (TakeIfBetter(ref door, match))
                            doorExplicit = MapImportDirection.TryResolveExplicit(atom, out doorDir);
                        break;
                    case MapImportKind.Floor:
                        floor = Prefer(floor, match);
                        break;
                }
            }

            if (wall.HasValue)
            {
                kind = MapImportKind.Wall;
                soName = wall.Value.SoName;
                return true;
            }

            if (window.HasValue)
            {
                kind = MapImportKind.Window;
                soName = window.Value.SoName;
                return true;
            }

            if (door.HasValue)
            {
                kind = MapImportKind.Door;
                soName = door.Value.SoName;
                dir = doorDir;
                dirExplicit = doorExplicit;
                return true;
            }

            if (floor.HasValue)
            {
                kind = MapImportKind.Floor;
                soName = floor.Value.SoName;
                return true;
            }

            return false;
        }

        internal static MapImportPlacement CreateWallMountPlacement(
            string soName,
            Direction towardWall,
            int floorWorldX,
            int floorWorldZ)
        {
            Vector2Int step = TileHelper.CoordinateDifferenceInFrontFacingDirection(towardWall);
            return new MapImportPlacement
            {
                SoName = soName,
                Direction = TileHelper.GetOpposite(towardWall),
                HasWorldOverride = true,
                WorldX = floorWorldX + step.x,
                WorldZ = floorWorldZ + step.y,
            };
        }

        /// <summary>One piece of furniture fits in a cell. The one that loses its place goes in the gap report.</summary>
        private static void ConsiderFurniture(ref FurnitureChoice current, int priority, string soName, MapImportKind kind,
            DmmAtom atom, Ss13TypeMapper mapper)
        {
            if (current.Atom != null && priority <= current.Priority)
            {
                mapper.RecordUnmapped(atom.Path);
                return;
            }

            if (current.Atom != null)
                mapper.RecordUnmapped(current.Atom.Path);
            current = new FurnitureChoice { Priority = priority, SoName = soName, Kind = kind, Atom = atom };
        }

        private static bool HasLattice(DmmCell cell, Ss13TypeMapper mapper) => cell.Atoms.Any(atom =>
            mapper.TryMatch(atom.Path, out Ss13TypeMatch match, recordUnmapped: false) && match.Kind == MapImportKind.Lattice);

        private static void ListEverything(DmmCell cell, Ss13TypeMapper mapper)
        {
            foreach (DmmAtom atom in cell.Atoms)
            {
                if (mapper.TryMatch(atom.Path, out _, recordUnmapped: true))
                    mapper.RecordUnmapped(atom.Path);
            }
        }

        private static Ss13TypeMatch? Prefer(Ss13TypeMatch? current, Ss13TypeMatch next)
        {
            if (!current.HasValue)
                return next;
            return next.MatchedPrefix.Length > current.Value.MatchedPrefix.Length ? next : current;
        }

        /// <summary>Updates <paramref name="current"/> when <paramref name="next"/> has a longer match. Returns whether it won.</summary>
        private static bool TakeIfBetter(ref Ss13TypeMatch? current, Ss13TypeMatch next)
        {
            if (!current.HasValue || next.MatchedPrefix.Length > current.Value.MatchedPrefix.Length)
            {
                current = next;
                return true;
            }

            return false;
        }

        /// <summary>As <see cref="TakeIfBetter"/>, and the one that loses its place goes in the gap report.</summary>
        private static bool TakeOrList(ref Ss13TypeMatch? current, ref DmmAtom currentAtom, Ss13TypeMatch next, DmmAtom atom,
            Ss13TypeMapper mapper)
        {
            bool won = TakeIfBetter(ref current, next);
            DmmAtom loser = won ? currentAtom : atom;
            if (won)
                currentAtom = atom;
            if (loser != null)
                mapper.RecordUnmapped(loser.Path);
            return won;
        }

        /// <summary>Legacy entry point — prefers explicit dir / path / pixel, else BYOND South.</summary>
        public static Direction ResolveDirection(DmmAtom atom) => MapImportDirection.Resolve(atom);

        public static Direction FromByondDir(int byondDir) => MapImportDirection.FromByondDir(byondDir);
    }
}
