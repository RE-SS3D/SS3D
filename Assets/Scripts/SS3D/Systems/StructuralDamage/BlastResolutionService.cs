using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Blast spread, strongest force first: open hops via BlockedEdges (same rules as atmos CanFlow) through plenum
    /// volume only, structural force on blocking turf, cascade when Destroyed clears an edge. Diagonal hops cost √2 of
    /// a straight one, so open-space force contours are near-circular octagons rather than the diamonds a four-way
    /// spread draws; a diagonal needs both straight routes round its corner open, so it never slips between walls.
    /// </summary>
    public sealed class BlastResolutionService : IBlastResolutionService
    {
        public const float MinUsefulForce = 1f;

        private static readonly ProfilerMarker SpreadMarker = new("SS3D.Blast.Spread");
        private static readonly ProfilerMarker CrewMarker = new("SS3D.Blast.Crew");
        private static readonly ProfilerMarker FloorsMarker = new("SS3D.Blast.Floors");

        private static readonly Direction[] Cardinals =
        {
            Direction.North, Direction.East, Direction.South, Direction.West,
        };

        private readonly ITileQueryService _query;
        private readonly IStructuralDamageService _structural;
        private readonly Action<TileCoord, float> _applyCrewBrute;
        private readonly Action<TileCoord, float> _applyFloorDamage;
        private readonly Action<TileCoord, IReadOnlyDictionary<TileCoord, float>> _applyCrewPush;
        private readonly float _roughness;
        private readonly TileSeams _seams;

        /// <summary>
        /// Cells read during one spread. A big blast reads each tile about ten times (as a hop's source, its target and a
        /// diagonal's corners), and a wall's read works out its adjacency: 70 ms of a Syndicate bomb on Firststation.
        /// A hit that lands drops the cell and its neighbours, whose wall joins may have changed with it.
        /// </summary>
        private readonly Dictionary<TileCoord, (bool Found, BlastCell Cell)> _cells = new();

        /// <summary>Force a diagonal hop costs, in straight hops.</summary>
        public const float DiagonalCost = 1.41421356f;

        /// <summary>
        /// Default per-hop jitter for game blasts (<see cref="StructuralDamageSubSystem"/>): each hop's falloff varies by up
        /// to this share, fixed per tile and epicenter, so the edge of a big blast comes out ragged rather than a
        /// clean polygon. Tests leave it at 0 for exact forces.
        /// </summary>
        public const float GameRoughness = 0.12f;

        /// <summary>
        /// Hops into tiles this close to the epicenter (straight-line tiles) are never jittered: what a charge does at
        /// point blank, such as force 90 knocking someone down, stays exact. Only the edge frays.
        /// </summary>
        public const float SmoothRadius = 2f;

        /// <param name="applyCrewBrute">
        /// Optional; invoked once per tile per detonation as (tile, final force), after every pass, so a body takes one hit
        /// from one blast (tech-debt P2.5). It used to run on every BFS visit, so a shaped charge's two passes hit twice.
        /// </param>
        /// <param name="applyCrewPush">Optional; invoked once per detonation as (epicenter, force per tile, summed over passes).</param>
        /// <param name="roughness">Per-hop falloff jitter, 0 for none; see <see cref="GameRoughness"/>.</param>
        /// <param name="seams">
        /// Where maps are docked. A blast stays on the map it went off on, but goes from one to the other through a seam as it
        /// does through any open edge, and strikes the door there that is shut.
        /// </param>
        public BlastResolutionService(
            ITileQueryService query,
            IStructuralDamageService structural,
            Action<TileCoord, float> applyCrewBrute = null,
            Action<TileCoord, float> applyFloorDamage = null,
            Action<TileCoord, IReadOnlyDictionary<TileCoord, float>> applyCrewPush = null,
            float roughness = 0f,
            TileSeams seams = null)
        {
            _seams = seams;
            _roughness = Mathf.Clamp(roughness, 0f, 0.5f);
            _query = query;
            _structural = structural;
            _applyCrewBrute = applyCrewBrute;
            _applyFloorDamage = applyFloorDamage;
            _applyCrewPush = applyCrewPush;
        }

        public void Resolve(TileCoord epicenter, float yield, float falloff)
            => FinishBlast(epicenter, ResolveInternal(epicenter, yield, falloff, Vector2.zero));

        /// <summary>Additional shaped-charge force in a 90-degree cone. Still respects barriers and plenum.</summary>
        public void ResolveCone(TileCoord epicenter, float yield, float falloff, Vector2 forward)
        {
            if (forward.sqrMagnitude < 0.01f) return;
            FinishBlast(epicenter, ResolveInternal(epicenter, yield, falloff, forward.normalized));
        }

        public void ResolveShaped(TileCoord epicenter, float radialYield, float radialFalloff,
            float coneYield, float coneFalloff, Vector2 forward)
        {
            Dictionary<TileCoord, float> forces = ResolveInternal(epicenter, radialYield, radialFalloff, Vector2.zero);
            if (forward.sqrMagnitude > 0.01f)
                foreach (KeyValuePair<TileCoord, float> entry in ResolveInternal(epicenter, coneYield, coneFalloff, forward.normalized))
                {
                    forces.TryGetValue(entry.Key, out float existing);
                    forces[entry.Key] = existing + entry.Value;
                }
            FinishBlast(epicenter, forces);
        }

        private void FinishBlast(TileCoord epicenter, Dictionary<TileCoord, float> forces)
        {
            using (CrewMarker.Auto())
            {
                if (_applyCrewBrute != null)
                    foreach (KeyValuePair<TileCoord, float> entry in forces) _applyCrewBrute(entry.Key, entry.Value);
            }

            using (FloorsMarker.Auto())
            {
                if (_applyFloorDamage != null)
                    foreach (KeyValuePair<TileCoord, float> entry in forces) _applyFloorDamage(entry.Key, entry.Value);
            }

            using (CrewMarker.Auto())
            {
                if (forces.Count > 0) _applyCrewPush?.Invoke(epicenter, forces);
            }
        }

        /// <summary>
        /// The most force a blast can have left <paramref name="apart"/> tiles from where it goes off, with nothing in its way: for
        /// one who must know beforehand what it would break.
        /// </summary>
        public static float MostForceAt(float yield, float falloff, Vector2Int apart)
        {
            int x = Mathf.Abs(apart.x);
            int y = Mathf.Abs(apart.y);
            int diagonals = Mathf.Min(x, y);
            float hops = (diagonals * DiagonalCost) + Mathf.Max(x, y) - diagonals;
            bool isSmooth = ((Vector2)apart).sqrMagnitude <= SmoothRadius * SmoothRadius;
            return yield - (falloff * hops * (isSmooth ? 1f : 1f - GameRoughness));
        }

        public static bool IsInCone(Vector2 offset, Vector2 forward) => offset.sqrMagnitude < 0.001f
            || Vector2.Dot(offset.normalized, forward.normalized) >= 0.707f;

        private Dictionary<TileCoord, float> ResolveInternal(TileCoord epicenter, float yield, float falloff, Vector2 forward)
        {
            if (_query == null || _structural == null || !float.IsFinite(yield) || !float.IsFinite(falloff)
                || yield < MinUsefulForce || falloff < 0f)
            {
                return new Dictionary<TileCoord, float>();
            }

            using ProfilerMarker.AutoScope spread = SpreadMarker.Auto();
            _structural.BeginBlast();
            try
            {
                return Spread(epicenter, yield, falloff, forward);
            }
            finally
            {
                _structural.EndBlast();
            }
        }

        private Dictionary<TileCoord, float> Spread(TileCoord epicenter, float yield, float falloff, Vector2 forward)
        {
            _cells.Clear();
            var bestForce = new Dictionary<TileCoord, float>();
            var queue = new ForceHeap();
            queue.Push(epicenter, yield);

            while (queue.Count > 0)
            {
                (TileCoord coord, float force) = queue.Pop();
                if (force < MinUsefulForce)
                {
                    continue;
                }

                // Strongest first, so the first visit is the best one: each tile is hit once, at its full force.
                if (bestForce.ContainsKey(coord))
                {
                    continue;
                }

                bestForce[coord] = force;

                if (_structural.TryApplyStructuralDamage(coord, force, StructuralDamageSource.Blast))
                    ForgetCellsAround(coord);

                // A charge on the outside of a hull can hang past the last tile its map keeps: open space, as any other there.
                if (!TryGetCell(coord, out BlastCell from) && coord != epicenter)
                {
                    continue;
                }

                for (int i = 0; i < Cardinals.Length; i++)
                {
                    Direction direction = Cardinals[i];
                    if (!TryStep(coord, direction, forward, out TileCoord neighbor, out Direction entering))
                    {
                        continue;
                    }

                    float nextForce = force - falloff * HopCost(epicenter, neighbor, 1f);
                    if (nextForce < MinUsefulForce || bestForce.ContainsKey(neighbor))
                    {
                        continue;
                    }

                    if (forward.sqrMagnitude > 0f && !IsInCone((Vector2)(neighbor.Grid - epicenter.Grid), forward))
                        continue;
                    if (!TryGetCell(neighbor, out BlastCell to))
                    {
                        continue;
                    }

                    // Open hops only through station volume (plenum). Empty chunk cells report
                    // BlockedEdges=0 and would otherwise flank barriers through the void.
                    if (IsOpen(from, to, direction, entering))
                    {
                        if (to.Occupancy.HasPlenum)
                        {
                            queue.Push(neighbor, nextForce);
                        }

                        continue;
                    }

                    // The cell's own glass pane on this side took the blast with the cell and still stands.
                    if ((from.Occupancy.PaneEdges & GlassPaneRules.Edge(direction)) != 0)
                        continue;

                    // Blocked edge: spend force on the neighbor's pane facing us, else on its structural turf; cascade if it clears.
                    if (!StrikeBarrier(neighbor, to, TileHelper.GetOpposite(entering), nextForce))
                    {
                        continue;
                    }

                    ForgetCellsAround(neighbor);

                    if ((!TryGetCell(coord, out from) && coord != epicenter) || !TryGetCell(neighbor, out to))
                    {
                        continue;
                    }

                    if (IsOpen(from, to, direction, entering) && to.Occupancy.HasPlenum)
                    {
                        queue.Push(neighbor, nextForce);
                    }
                }

                // Diagonals only travel through open space; they never strike walls, which straight hops do.
                for (int i = 0; i < Diagonals.Length; i++)
                {
                    (Direction dx, Direction dy) = Diagonals[i];
                    TileCoord across = GetNeighbourCoord(GetNeighbourCoord(coord, dx), dy);
                    float nextForce = force - falloff * HopCost(epicenter, across, DiagonalCost);
                    if (nextForce < MinUsefulForce || bestForce.ContainsKey(across))
                    {
                        continue;
                    }

                    if (forward.sqrMagnitude > 0f && !IsInCone((Vector2)(across.Grid - epicenter.Grid), forward))
                        continue;
                    if (CanCrossDiagonally(coord, from, dx, dy))
                    {
                        queue.Push(across, nextForce);
                    }
                }
            }
            return bestForce;
        }

        /// <summary>
        /// The tile one goes to from <paramref name="from"/>, and which way one is going on its map. Across a seam that is the
        /// docked map's, and a shaped charge's cone, which is a direction of one map, doesn't go there. False when nothing is next.
        /// </summary>
        private bool TryStep(TileCoord from, Direction direction, Vector2 forward, out TileCoord to, out Direction entering)
        {
            to = GetNeighbourCoord(from, direction);
            entering = direction;
            if (_seams == null || !_seams.Cuts(from, direction))
            {
                return true;
            }

            if (forward.sqrMagnitude > 0f || !_seams.TryCross(new TileEdge(from, direction), out TileEdge across))
            {
                return false;
            }

            to = across.Tile;
            entering = TileHelper.GetOpposite(across.Outward);
            return true;
        }

        private bool IsCut(TileCoord from, Direction direction) => _seams != null && _seams.Cuts(from, direction);

        /// <param name="facing">The side of <paramref name="coord"/> the blast comes from.</param>
        private bool StrikeBarrier(TileCoord coord, BlastCell cell, Direction facing, float force)
        {
            if ((cell.Occupancy.PaneEdges & GlassPaneRules.Edge(facing)) == 0)
                return _structural.TryApplyStructuralDamage(coord, force, StructuralDamageSource.Blast);

            // Only the pane: what stands behind it is hit when the blast gets in.
            return _query.TryGetOccupant(coord, TileLayer.GlassPane, facing, out ITileOccupant occupant)
                && occupant is PlacedTileObject pane
                && _structural.TryApplyStructuralDamage(new StructuralHitTarget(pane, StructuralPiece.Whole), coord, force,
                    StructuralDamageSource.Blast);
        }

        private static readonly (Direction, Direction)[] Diagonals =
        {
            (Direction.East, Direction.North), (Direction.East, Direction.South),
            (Direction.West, Direction.North), (Direction.West, Direction.South),
        };

        /// <summary>
        /// A diagonal hop is open when both straight routes round the corner are: from → side → across, for each side,
        /// with plenum on all three tiles. So two walls meeting at a corner still seal it.
        /// </summary>
        private bool CanCrossDiagonally(TileCoord from, BlastCell fromCell, Direction dx, Direction dy)
        {
            TileCoord sideX = GetNeighbourCoord(from, dx);
            TileCoord sideY = GetNeighbourCoord(from, dy);
            TileCoord across = GetNeighbourCoord(sideX, dy);
            return !IsCut(from, dx) && !IsCut(from, dy) && !IsCut(sideX, dy) && !IsCut(sideY, dx)
                && TryGetCell(sideX, out BlastCell x) && x.Occupancy.HasPlenum
                && TryGetCell(sideY, out BlastCell y) && y.Occupancy.HasPlenum
                && TryGetCell(across, out BlastCell a) && a.Occupancy.HasPlenum
                && IsOpen(fromCell, x, dx, dx) && IsOpen(x, a, dy, dy)
                && IsOpen(fromCell, y, dy, dy) && IsOpen(y, a, dx, dx);
        }

        /// <summary>
        /// A cell as the blast sees it: its occupancy, and whether its turf is destroyed but still standing. A destroyed
        /// plenum or firelock still standing reads as gone (<see cref="ReadCell"/>).
        /// </summary>
        private readonly struct BlastCell
        {
            public readonly TileOccupancy Occupancy;

            /// <summary>Destroyed and waiting to come off the map (<see cref="StructuralDamageService.DefersBlastDemolition"/>): open.</summary>
            public readonly bool Wrecked;

            /// <summary>An airtight wall or glazed window still standing: it seals itself off from a wrecked neighbour.</summary>
            public readonly bool Solid;

            public BlastCell(TileOccupancy occupancy, bool wrecked, bool solid)
            {
                Occupancy = occupancy;
                Wrecked = wrecked;
                Solid = solid;
            }
        }

        private void ForgetCellsAround(TileCoord coord)
        {
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    _cells.Remove(new TileCoord(coord.MapId, coord.Grid.x + dx, coord.Grid.y + dy));
        }

        private bool TryGetCell(TileCoord coord, out BlastCell cell)
        {
            if (_cells.TryGetValue(coord, out (bool Found, BlastCell Cell) cached))
            {
                cell = cached.Cell;
                return cached.Found;
            }

            bool found = ReadCell(coord, out cell);
            _cells[coord] = (found, cell);
            return found;
        }

        private bool ReadCell(TileCoord coord, out BlastCell cell)
        {
            if (!_query.TryGetOccupancy(coord, out TileOccupancy occupancy))
            {
                cell = default;
                return false;
            }

            bool wrecked = false;
            bool solid = false;
            bool turfBlocks = false;
            if (occupancy.HasTurf && _query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out ITileOccupant occupant)
                && occupant is PlacedTileObject turf)
            {
                wrecked = turf.IntegrityStage == StructuralIntegrityStage.Destroyed;
                solid = !wrecked && occupancy.HasWall && turf.tileObjectSO != null && turf.tileObjectSO.airtight;
                turfBlocks = occupancy.HasWall
                    || (turf.GenericType == TileObjectGenericType.Door && !(turf.TryGetComponent(out IDynamicTileOccupant door) && door.IsOpen));
            }

            // Only a shut firelock reports door edges without a door: it counts for what the blast left of it.
            PlacedTileObject shutter = occupancy.IsDoor ? ShutFirelock(coord) : null;
            if (shutter == null)
            {
                if (wrecked)
                    occupancy.BlockedEdges = 0;
            }
            else if (shutter.IntegrityStage == StructuralIntegrityStage.Destroyed && (wrecked || !turfBlocks))
            {
                occupancy.BlockedEdges = 0;
            }

            // A blown-out plenum still waiting to go is no station volume, as if it were already off the map.
            if (occupancy.HasPlenum && _query.TryGetOccupant(coord, TileLayer.Plenum, Direction.North, out ITileOccupant under)
                && under is PlacedTileObject plenum && plenum.IntegrityStage == StructuralIntegrityStage.Destroyed)
                occupancy.HasPlenum = false;

            cell = new BlastCell(occupancy, wrecked, solid);
            return true;
        }

        /// <summary>The firelock down over <paramref name="coord"/>, standing or destroyed and still waiting to go.</summary>
        private PlacedTileObject ShutFirelock(TileCoord coord) =>
            _query.TryGetOccupant(coord, TileLayer.Firelock, Direction.North, out ITileOccupant occupant)
            && occupant is PlacedTileObject firelock && firelock.TryGetComponent(out IDynamicTileOccupant state) && !state.IsOpen
                ? firelock
                : null;

        /// <summary>
        /// <see cref="CanHop"/>, with destroyed pieces still standing taken as gone: a wrecked cell is open, and a wall
        /// beside it is closed towards it. A wall leaves its edge towards a joined wall open (wall adjacency), which only
        /// matters once that neighbour is off the map, and the map then reports the edge closed; a wrecked neighbour is
        /// still on the map, so the edge is closed here instead.
        /// </summary>
        private static bool IsOpen(BlastCell from, BlastCell to, Direction leaving, Direction entering) =>
            CanHop(from.Occupancy, to.Occupancy, leaving, entering) && !(from.Wrecked && to.Solid);

        /// <summary>
        /// Falloff multiplier for the hop into <paramref name="to"/>: its length, jittered by up to the roughness, fixed
        /// per tile and epicenter so a blast is deterministic but no two have the same edge.
        /// </summary>
        private float HopCost(TileCoord epicenter, TileCoord to, float length)
        {
            if (_roughness <= 0f || to.MapId != epicenter.MapId
                || ((Vector2)(to.Grid - epicenter.Grid)).sqrMagnitude <= SmoothRadius * SmoothRadius)
            {
                return length;
            }

            unchecked
            {
                uint h = (uint)(to.Grid.x * 73856093) ^ (uint)(to.Grid.y * 19349663)
                    ^ (uint)(epicenter.Grid.x * 83492791) ^ (uint)(epicenter.Grid.y * 2654435761u);
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                float jitter = (h & 0xFFFF) / 65535f * 2f - 1f;
                return length * (1f + _roughness * jitter);
            }
        }

        /// <summary>Max-heap on force: the spread always takes the strongest open tile next.</summary>
        private sealed class ForceHeap
        {
            private readonly List<(TileCoord Coord, float Force)> _items = new();

            public int Count => _items.Count;

            public void Push(TileCoord coord, float force)
            {
                _items.Add((coord, force));
                int i = _items.Count - 1;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (_items[parent].Force >= _items[i].Force)
                        break;
                    (_items[parent], _items[i]) = (_items[i], _items[parent]);
                    i = parent;
                }
            }

            public (TileCoord Coord, float Force) Pop()
            {
                (TileCoord, float) top = _items[0];
                int last = _items.Count - 1;
                _items[0] = _items[last];
                _items.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int left = i * 2 + 1, right = left + 1, largest = i;
                    if (left < _items.Count && _items[left].Force > _items[largest].Force) largest = left;
                    if (right < _items.Count && _items[right].Force > _items[largest].Force) largest = right;
                    if (largest == i)
                        break;
                    (_items[largest], _items[i]) = (_items[i], _items[largest]);
                    i = largest;
                }

                return top;
            }
        }

        /// <summary>Same edge rules as atmos <c>CanFlow</c> — kept local to avoid Atmospherics.internal coupling.</summary>
        internal static bool CanHop(TileOccupancy from, TileOccupancy to, Direction direction) => CanHop(from, to, direction, direction);

        /// <summary>Between two maps the way out of one is another direction than the way into the other.</summary>
        private static bool CanHop(TileOccupancy from, TileOccupancy to, Direction leaving, Direction entering)
        {
            int edgeIndex = DirectionToEdgeIndex(leaving);
            int enteringIndex = DirectionToEdgeIndex(entering);
            if (edgeIndex < 0 || enteringIndex < 0)
            {
                return false;
            }

            int oppositeEdge = (enteringIndex + 2) % 4;
            if ((from.BlockedEdges & (1 << edgeIndex)) != 0)
            {
                return false;
            }

            if ((to.BlockedEdges & (1 << oppositeEdge)) != 0)
            {
                return false;
            }

            return true;
        }

        internal static TileCoord GetNeighbourCoord(TileCoord coord, Direction direction)
        {
            Tuple<int, int> vector = TileHelper.ToCardinalVector(direction);
            return new TileCoord(coord.MapId, coord.Grid.x + vector.Item1, coord.Grid.y + vector.Item2);
        }

        private static int DirectionToEdgeIndex(Direction direction)
        {
            return direction switch
            {
                Direction.North => 0,
                Direction.East => 1,
                Direction.South => 2,
                Direction.West => 3,
                _ => -1,
            };
        }
    }
}
