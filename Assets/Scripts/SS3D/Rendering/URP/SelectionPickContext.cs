#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Per-frame selection pick state consumed by <see cref="SelectionPickRendererFeature"/>.
    /// Selectables register as <see cref="ISelectionPickSource"/> so the pick pass can draw
    /// ID colours via transient MaterialPropertyBlocks without leaving MPBs on world MeshRenderers
    /// (which breaks SRP Batcher / GPU Instancing).
    /// </summary>
    public static class SelectionPickContext
    {
        /// <summary>
        /// Inflate renderer bounds slightly so thin floors / silhouette edges still intersect the
        /// cursor ray without pulling in the rest of the frustum.
        /// </summary>
        public const float DefaultPickBoundsExpand = 0.2f;

        /// <summary>
        /// World XZ cell size for the pick spatial index. Finer than FishNet HashGrid (16 m) so a
        /// cursor-ray DDA yields tens–low hundreds of candidates instead of tens of thousands.
        /// </summary>
        public const float PickCellSize = 4f;

        /// <summary>
        /// The furthest any part of a fixed source may be from its centre (meters): one whose centre is further from the
        /// cursor ray is not under the cursor. SelectablePickReachTests holds every prefab to it.
        /// </summary>
        public const float FixedSourceReach = 5f;

        /// <summary>Max ray length for spatial collect (meters).</summary>
        public const float MaxPickRayDistance = 100f;

        /// <summary>
        /// How far below the lowest fixed source the cursor ray is followed (meters). Sources reaching further down are
        /// still found: each ray cell is read with its neighbours.
        /// </summary>
        private const float BelowLowestSource = 1f;

        /// <summary>
        /// Sources that can move are looked up again in turns, a quarter of them a pick and never fewer than
        /// <see cref="LeastReindexed"/>: a station has some 1,500. Each ray cell is read with its neighbours, so one is
        /// still found until it is a whole cell (<see cref="PickCellSize"/>) from where it was last looked up.
        /// </summary>
        private const int ReindexTurns = 4;
        private const int LeastReindexed = 64;

        public struct Request
        {
            public Camera SourceCamera;
            public RenderTexture Target;
            public bool DebugView;
            /// <summary>Screen-space mouse position used to build the pick ray (pixels).</summary>
            public Vector2 ScreenPosition;
            public bool HasScreenPosition;
        }

        /// <summary>One mesh draw for the offscreen pick pass.</summary>
        public struct PickDraw
        {
            public Mesh Mesh;
            public Matrix4x4 Matrix;
            public Color32 Color;
            public int SubmeshIndex;
            public bool Transparent;

            /// <summary>When set, use <c>DrawRenderer</c> (skinned) instead of <c>DrawMesh</c>.</summary>
            public Renderer SkinnedRenderer;

            /// <summary>
            /// The doorway box the source draws this slot in (an airlock leaf, <see cref="DoorwayClipShader"/>), so the
            /// pick drops the same pixels; zero keeps everything.
            /// </summary>
            public Vector4 ClipRow0;
            public Vector4 ClipRow1;
            public Vector4 ClipRow2;
        }

        public interface ISelectionPickSource
        {
            void CollectPickDraws(List<PickDraw> buffer);

            /// <summary>World position used to bucket this source in the pick spatial index.</summary>
            Vector3 PickWorldCenter { get; }

            /// <summary>
            /// When true, always considered during cursor-culled collect (mobile / skinned sources
            /// that may leave their registered cell between frames).
            /// </summary>
            bool PreferAlwaysScan { get; }

            /// <summary>
            /// When true, the index keeps re-reading <see cref="PickWorldCenter"/>. Without it a
            /// source stays in the cell it registered in, and goes unpickable once it moves away.
            /// </summary>
            bool CanMove { get; }
        }

        /// <summary>A source in its cell, with the centre it registered at and whether it stays there.</summary>
        readonly struct IndexedSource
        {
            public readonly ISelectionPickSource Source;
            public readonly Vector3 Center;
            public readonly bool Fixed;

            public IndexedSource(ISelectionPickSource source, Vector3 center)
            {
                Source = source;
                Center = center;
                Fixed = !source.CanMove;
            }
        }

        static Request? CurrentRequest;
        static readonly ReferenceSet<ISelectionPickSource> Sources = new();
        [NotTileKeyed("4 m world cells for the cursor ray, whatever map a source is on")]
        static readonly Dictionary<Vector2Int, List<IndexedSource>> ByCell = new();
        static readonly Dictionary<ISelectionPickSource, Vector2Int> SourceCells = new(ReferenceComparer<ISelectionPickSource>.Instance);
        static readonly ReferenceSet<ISelectionPickSource> AlwaysScan = new();
        static readonly ReferenceSet<ISelectionPickSource> Movable = new();
        [RoundScoped]
        static int NextReindexed;
        [NotTileKeyed("the same 4 m world cells as ByCell")]
        static readonly HashSet<Vector2Int> CellsScratch = new();
        static readonly List<Vector2Int> RayCellsScratch = new();
        static readonly Plane[] CameraFrustumPlanes = new Plane[6];
        static bool HasFrustum;
        /// <summary>True when a pick request is active and cursor culling should run (fail closed if ray missing).</summary>
        static bool CursorCullArmed;
        static bool HasPickRay;
        static Ray PickRay;
        /// <summary>Height of the lowest fixed source registered, normally the floor; infinity with none.</summary>
        static float LowestSource = float.PositiveInfinity;
        static float PickBoundsExpand = DefaultPickBoundsExpand;

        /// <summary>
        /// Pixel size of the source camera's depth buffer, as the pick pass last saw it; zero before the first
        /// pick frame. Below 100% render scale this is smaller than the camera's pixel rect, and the pick target
        /// must match it to depth-test against the scene.
        /// </summary>
        public static Vector2Int RenderSize { get; set; }

        public static void SetRequest(Request request)
        {
            CurrentRequest = request;
        }

        public static void ClearRequest()
        {
            CurrentRequest = null;
            HasFrustum = false;
            CursorCullArmed = false;
            HasPickRay = false;
        }

        /// <summary>Pick sources unregister as they despawn, so a stopped round should leave none.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRoundSources()
        {
            int found = Sources.Count;
            ClearAllSources();
            return found;
        }

        /// <summary>EditMode / tests: drop all registered pick sources.</summary>
        public static void ClearAllSources()
        {
            Sources.Clear();
            ByCell.Clear();
            SourceCells.Clear();
            AlwaysScan.Clear();
            Movable.Clear();
            NextReindexed = 0;
            CellsScratch.Clear();
            RayCellsScratch.Clear();
            LowestSource = float.PositiveInfinity;
        }

        public static bool TryGetRequest(out Request request)
        {
            if (CurrentRequest.HasValue && CurrentRequest.Value.SourceCamera != null)
            {
                request = CurrentRequest.Value;
                return true;
            }

            request = default;
            return false;
        }

        public static Vector2Int GetPickCell(Vector3 worldPosition)
        {
            return new Vector2Int(
                Mathf.FloorToInt(worldPosition.x / PickCellSize),
                Mathf.FloorToInt(worldPosition.z / PickCellSize));
        }

        public static void RegisterSource(ISelectionPickSource source)
        {
            if (source == null || !Sources.Add(source))
                return;

            Vector3 center = source.PickWorldCenter;
            if (!source.CanMove)
                LowestSource = Mathf.Min(LowestSource, center.y);

            // Collected on every pick wherever it is, so it needs no cell.
            if (source.PreferAlwaysScan)
            {
                AlwaysScan.Add(source);
                return;
            }

            if (source.CanMove)
                Movable.Add(source);

            Vector2Int cell = GetPickCell(center);
            SourceCells[source] = cell;
            AddToCell(cell, source, center);
        }

        public static void UnregisterSource(ISelectionPickSource source)
        {
            if (source == null)
                return;

            if (!Sources.Remove(source))
                return;

            AlwaysScan.Remove(source);
            Movable.Remove(source);
            if (SourceCells.TryGetValue(source, out Vector2Int cell))
            {
                SourceCells.Remove(source);
                RemoveFromCell(cell, source);
            }
        }

        /// <summary>
        /// True when <paramref name="bounds"/> intersects the current pick-camera frustum
        /// (or when no frustum was refreshed — fail open so EditMode/tests still collect).
        /// </summary>
        public static bool IsInPickFrustum(Bounds bounds)
        {
            return !HasFrustum || GeometryUtility.TestPlanesAABB(CameraFrustumPlanes, bounds);
        }

        /// <summary>
        /// True when the cursor ray intersects <paramref name="bounds"/> (slightly expanded).
        /// With no active pick request: fail open (EditMode). With a request but no mouse ray: fail closed.
        /// </summary>
        public static bool IsNearPickCursor(Bounds bounds)
        {
            if (!CursorCullArmed)
                return true;

            if (!HasPickRay)
                return false;

            return RayHits(PickRay.origin, PickRay.direction, bounds.center, bounds.extents + (Vector3.one * (PickBoundsExpand * 0.5f)));
        }

        /// <summary><c>Bounds.IntersectRay</c> without the engine call: it runs for every renderer near the ray, each frame.</summary>
        static bool RayHits(Vector3 origin, Vector3 direction, Vector3 center, Vector3 extents)
        {
            float enter = 0f;
            float exit = float.PositiveInfinity;
            for (int axis = 0; axis < 3; axis++)
            {
                float offset = center[axis] - origin[axis];
                float along = direction[axis];
                if (Mathf.Abs(along) < 1e-6f)
                {
                    if (Mathf.Abs(offset) > extents[axis])
                        return false;

                    continue;
                }

                float middle = offset / along;
                float half = Mathf.Abs(extents[axis] / along);
                enter = Mathf.Max(enter, middle - half);
                exit = Mathf.Min(exit, middle + half);
            }

            return enter <= exit;
        }

        public static void CollectPickDraws(List<PickDraw> buffer)
        {
            RefreshCullStateFromRequest();
            buffer.Clear();

            if (!CursorCullArmed)
            {
                // EditMode / no request: walk all sources (fail open).
                for (int i = 0; i < Sources.Count; i++)
                {
                    ISelectionPickSource source = Sources[i];
                    if (source == null)
                        continue;

                    source.CollectPickDraws(buffer);
                }

                return;
            }

            // Live pick request without a mouse ray: fail closed (no draws, no source walk).
            if (!HasPickRay)
                return;

            CollectFromSpatialIndex(buffer);
        }

        static void CollectFromSpatialIndex(List<PickDraw> buffer)
        {
            // Before the cell walk, so a source whose turn it is is found where it is now.
            int turn = Mathf.Min(Movable.Count, Mathf.Max(LeastReindexed, (Movable.Count + ReindexTurns - 1) / ReindexTurns));
            for (int i = 0; i < turn; i++)
            {
                NextReindexed = (NextReindexed + 1) % Movable.Count;
                ReindexIfMoved(Movable[NextReindexed]);
            }

            FillRayCells(PickRay, RayCellsScratch);

            CellsScratch.Clear();
            for (int c = 0; c < RayCellsScratch.Count; c++)
            {
                Vector2Int cell = RayCellsScratch[c];
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        Vector2Int padded = new Vector2Int(cell.x + dx, cell.y + dz);
                        if (CellsScratch.Add(padded) && ByCell.TryGetValue(padded, out List<IndexedSource> list))
                            CollectFromCell(list, buffer);
                    }
                }
            }

            for (int i = 0; i < AlwaysScan.Count; i++)
                AlwaysScan[i]?.CollectPickDraws(buffer);
        }

        /// <summary>
        /// The cell's sources, less the fixed ones whose centre is over <see cref="FixedSourceReach"/> from the cursor ray: near
        /// the camera the ray is far above the floor, and nothing standing in those cells can be under the cursor.
        /// </summary>
        static void CollectFromCell(List<IndexedSource> list, List<PickDraw> buffer)
        {
            for (int i = 0; i < list.Count; i++)
            {
                IndexedSource indexed = list[i];
                if (indexed.Fixed)
                {
                    Vector3 offset = indexed.Center - PickRay.origin;
                    Vector3 across = offset - (PickRay.direction * Vector3.Dot(offset, PickRay.direction));
                    if (across.sqrMagnitude > FixedSourceReach * FixedSourceReach)
                        continue;
                }

                indexed.Source.CollectPickDraws(buffer);
            }
        }

        static void ReindexIfMoved(ISelectionPickSource source)
        {
            if (source == null || !SourceCells.TryGetValue(source, out Vector2Int oldCell))
                return;

            Vector3 center = source.PickWorldCenter;
            Vector2Int newCell = GetPickCell(center);
            if (oldCell == newCell)
                return;

            RemoveFromCell(oldCell, source);
            SourceCells[source] = newCell;
            AddToCell(newCell, source, center);
        }

        /// <summary>
        /// 2D Amanatides–Woo style march of XZ pick cells along <paramref name="ray"/>.
        /// </summary>
        static void FillRayCells(Ray ray, List<Vector2Int> cells)
        {
            cells.Clear();

            float near = 0f;
            float far = MaxPickRayDistance;
            if (TryGetRequest(out Request request) && request.SourceCamera != null)
            {
                near = Mathf.Max(0f, request.SourceCamera.nearClipPlane);
                far = Mathf.Min(MaxPickRayDistance, request.SourceCamera.farClipPlane);
            }

            // Past the floor there is nothing left to pick: the rest of the ray only crosses cells far from the cursor.
            if (ray.direction.y < 0f && LowestSource < float.PositiveInfinity)
                far = Mathf.Clamp((LowestSource - BelowLowestSource - ray.origin.y) / ray.direction.y, near, far);

            Vector3 start = ray.origin + ray.direction * near;
            Vector3 end = ray.origin + ray.direction * far;
            Vector2Int startCell = GetPickCell(start);
            Vector2Int endCell = GetPickCell(end);

            cells.Add(startCell);
            if (startCell == endCell)
                return;

            float dx = end.x - start.x;
            float dz = end.z - start.z;
            int stepX = dx > 0f ? 1 : (dx < 0f ? -1 : 0);
            int stepZ = dz > 0f ? 1 : (dz < 0f ? -1 : 0);

            float tDeltaX = stepX != 0 ? Mathf.Abs(PickCellSize / dx) : float.PositiveInfinity;
            float tDeltaZ = stepZ != 0 ? Mathf.Abs(PickCellSize / dz) : float.PositiveInfinity;

            float nextBoundaryX = (stepX > 0 ? startCell.x + 1 : startCell.x) * PickCellSize;
            float nextBoundaryZ = (stepZ > 0 ? startCell.y + 1 : startCell.y) * PickCellSize;
            float tMaxX = stepX != 0 ? (nextBoundaryX - start.x) / dx : float.PositiveInfinity;
            float tMaxZ = stepZ != 0 ? (nextBoundaryZ - start.z) / dz : float.PositiveInfinity;

            // Normalize tMax into [0,1] parameter space along start→end (dx/dz already span that).
            // tDelta/tMax above are already in that parameter space when dx = end-start.

            Vector2Int cell = startCell;
            const int maxSteps = 512;
            for (int step = 0; step < maxSteps; step++)
            {
                if (tMaxX < tMaxZ)
                {
                    tMaxX += tDeltaX;
                    cell = new Vector2Int(cell.x + stepX, cell.y);
                }
                else
                {
                    tMaxZ += tDeltaZ;
                    cell = new Vector2Int(cell.x, cell.y + stepZ);
                }

                cells.Add(cell);
                if (cell == endCell)
                    break;
            }
        }

        static void AddToCell(Vector2Int cell, ISelectionPickSource source, Vector3 center)
        {
            if (!ByCell.TryGetValue(cell, out List<IndexedSource> list))
            {
                list = new List<IndexedSource>(4);
                ByCell[cell] = list;
            }

            if (IndexIn(list, source) < 0)
                list.Add(new IndexedSource(source, center));
        }

        static void RemoveFromCell(Vector2Int cell, ISelectionPickSource source)
        {
            if (!ByCell.TryGetValue(cell, out List<IndexedSource> list))
                return;

            int index = IndexIn(list, source);
            if (index >= 0)
                list.RemoveAt(index);

            if (list.Count == 0)
                ByCell.Remove(cell);
        }

        static int IndexIn(List<IndexedSource> list, ISelectionPickSource source)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i].Source, source))
                    return i;
            }

            return -1;
        }

        static void RefreshCullStateFromRequest()
        {
            if (!TryGetRequest(out Request request) || request.SourceCamera == null)
            {
                HasFrustum = false;
                CursorCullArmed = false;
                HasPickRay = false;
                return;
            }

            GeometryUtility.CalculateFrustumPlanes(request.SourceCamera, CameraFrustumPlanes);
            HasFrustum = true;
            // Armed whenever a live pick request exists — missing mouse must not redraw the frustum.
            CursorCullArmed = true;
            PickBoundsExpand = DefaultPickBoundsExpand;

            if (!request.HasScreenPosition)
            {
                HasPickRay = false;
                return;
            }

            PickRay = request.SourceCamera.ScreenPointToRay(request.ScreenPosition);
            HasPickRay = true;
        }
    }
}
