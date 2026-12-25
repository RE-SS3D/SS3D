#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Which piece of a cell a structural hit lands on (owner, 2026-12-05: "by where the hit lands"). A cell can hold
    /// more than one piece: a glazed dual-grid window is its glass and its frame (<see cref="WindowFrameIntegrity"/>), and
    /// the glass panel stands on a grille (<see cref="GlassPanelRules"/>). Walls carry one collider the size of the whole
    /// tile, so the contact point is on that box, not on what is drawn: the hit is followed on into the cell, along the
    /// shot (or the camera ray a swing aims with), and the first piece whose mesh it meets takes it. That is the piece
    /// under the cursor, or in the bullet's path. A hit with no point (console, a swing that found its wall by facing),
    /// or one that meets no mesh, takes the first piece: the glass before its frame, Turf before FurnitureBase, as
    /// before. Server-side, on the meshes the connectors assign (they are readable: merged at runtime from a Read/Write
    /// model).
    /// </summary>
    public static class StructuralHitResolver
    {
        /// <summary>The glass child of a dual-grid wall (DualGridWallPrefabRecipe.PaneChild).</summary>
        public const string PaneChild = "Pane";

        /// <summary>How far back from the contact point the ray starts, so a mesh face on the collider's face still counts.</summary>
        private const float BackOff = 0.02f;

        /// <summary>Longest path through one cell: its diagonal, and up a wall.</summary>
        private const float MaxDistance = 3f;

        private const int MeshCacheLimit = 256;

        private static readonly Dictionary<Mesh, (Vector3[] Vertices, int[] Triangles)> MeshCache = new();
        private static readonly List<MeshFilter> Filters = new();

        /// <summary>
        /// Every piece in <paramref name="coord"/> a structural hit can land on, the default first: a shut firelock, a Turf structure (its
        /// glass, then its frame, for a glazed dual-grid window), then the glass panes on its sides, then a FurnitureBase one, then the machine on top of it.
        /// </summary>
        public static void CollectPieces(ITileQueryService query, TileCoord coord, List<StructuralHitTarget> into)
        {
            into.Clear();
            if (query == null)
                return;

            // A shut firelock stands around the doorway's airlock, so it takes the hit first. An open one is under the floor.
            if (TryGetFirelock(query, coord, open: false, out PlacedTileObject firelock))
                into.Add(new StructuralHitTarget(firelock, StructuralPiece.Whole));

            if (query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out ITileOccupant turf)
                && turf is PlacedTileObject structure && StructuralIntegrityRules.IsStructural(structure))
            {
                if (HasSeparateFrame(structure))
                {
                    into.Add(new StructuralHitTarget(structure, StructuralPiece.Glass));
                    into.Add(new StructuralHitTarget(structure, StructuralPiece.Frame));
                }
                else
                {
                    into.Add(new StructuralHitTarget(structure, StructuralPiece.Whole));
                }
            }

            int panes = 0;
            foreach (Direction side in GlassPaneRules.Sides)
            {
                if (query.TryGetOccupant(coord, TileLayer.GlassPane, side, out ITileOccupant glass)
                    && glass is PlacedTileObject pane && StructuralIntegrityRules.IsStructural(pane))
                {
                    into.Add(new StructuralHitTarget(pane, StructuralPiece.Whole));
                    panes++;
                }
            }

            if (query.TryGetOccupant(coord, TileLayer.FurnitureBase, Direction.North, out ITileOccupant furniture)
                && furniture is PlacedTileObject table && StructuralIntegrityRules.IsStructural(table))
                into.Add(new StructuralHitTarget(table, StructuralPiece.Whole));

            if (query.TryGetOccupant(coord, TileLayer.FurnitureTop, Direction.North, out ITileOccupant top)
                && top is PlacedTileObject machine && StructuralIntegrityRules.IsStructural(machine))
                into.Add(new StructuralHitTarget(machine, StructuralPiece.Whole));

            // An open firelock and a disposal pipe are under the floor: they take a hit only where the plating is bare and
            // nothing stands on it. A glass pane stands on a side of the tile, not over them.
            if (into.Count > panes || query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out _))
                return;

            if (TryGetFirelock(query, coord, open: true, out PlacedTileObject retracted))
                into.Add(new StructuralHitTarget(retracted, StructuralPiece.Whole));

            if (query.TryGetOccupant(coord, TileLayer.Disposal, Direction.North, out ITileOccupant below)
                && below is PlacedTileObject pipe && StructuralIntegrityRules.IsStructural(pipe))
                into.Add(new StructuralHitTarget(pipe, StructuralPiece.Whole));
        }

        /// <summary>The firelock of <paramref name="coord"/> that can be damaged, if it is open or shut as asked.</summary>
        public static bool TryGetFirelock(ITileQueryService query, TileCoord coord, bool open, out PlacedTileObject firelock)
        {
            firelock = query.TryGetOccupant(coord, TileLayer.Firelock, Direction.North, out ITileOccupant occupant)
                && occupant is PlacedTileObject placed && placed.TryGetComponent(out IDynamicTileOccupant state)
                && state.IsOpen == open && StructuralIntegrityRules.IsStructural(placed)
                    ? placed
                    : null;
            return firelock != null;
        }

        /// <summary>Whether <paramref name="placed"/> is a glazed window whose frame takes hits on its own.</summary>
        public static bool HasSeparateFrame(PlacedTileObject placed) =>
            placed != null && placed.TryGetComponent(out WindowFrameIntegrity frame) && frame.EmptyFrame != null;

        /// <summary>
        /// The piece of <paramref name="coord"/> a hit at <paramref name="point"/> travelling along
        /// <paramref name="direction"/> lands on. A zero direction takes the first piece.
        /// </summary>
        public static bool TryResolve(ITileQueryService query, TileCoord coord, Vector3 point, Vector3 direction,
            out StructuralHitTarget target)
        {
            List<StructuralHitTarget> pieces = new(3);
            CollectPieces(query, coord, pieces);
            return TryPick(pieces, point, direction, out target);
        }

        /// <summary>
        /// The piece of <paramref name="pieces"/> a ray from <paramref name="point"/> meets first. One that meets none takes
        /// what lies bare under the floor, as a hit on that has no surface to give, and otherwise the first piece.
        /// </summary>
        public static bool TryPick(IReadOnlyList<StructuralHitTarget> pieces, Vector3 point, Vector3 direction,
            out StructuralHitTarget target)
        {
            target = default;
            if (pieces == null || pieces.Count == 0)
                return false;

            target = pieces[0];
            if (pieces.Count == 1 || direction.sqrMagnitude < 1e-8f)
                return true;

            direction.Normalize();
            Ray ray = new(point - (direction * BackOff), direction);
            float best = float.PositiveInfinity;
            int bare = -1;

            // Glass panes share their tile with furniture whose meshes may not be readable: there, every piece by its colliders.
            bool byCollider = false;
            for (int i = 0; i < pieces.Count; i++)
                byCollider |= pieces[i].Placed != null && pieces[i].Placed.tileObjectSO != null && pieces[i].Placed.Layer == TileLayer.GlassPane;

            for (int i = 0; i < pieces.Count; i++)
            {
                float distance;
                bool met = byCollider && pieces[i].Placed != null
                    ? TryRaycastColliders(pieces[i].Placed, ray, out distance)
                    : TryRaycastPiece(pieces[i], ray, out distance);
                if (met && distance < best)
                {
                    best = distance;
                    target = pieces[i];
                }

                if (bare < 0 && pieces[i].Placed != null && pieces[i].Placed.tileObjectSO != null
                    && pieces[i].Placed.Layer is TileLayer.Firelock or TileLayer.Disposal)
                    bare = i;
            }

            if (float.IsPositiveInfinity(best) && bare >= 0)
                target = pieces[bare];

            return true;
        }

        /// <summary>The nearest point along <paramref name="ray"/> where it meets a mesh of <paramref name="piece"/>.</summary>
        public static bool TryRaycastPiece(StructuralHitTarget piece, Ray ray, out float distance)
        {
            distance = float.PositiveInfinity;
            if (piece.Placed == null)
                return false;

            // A table and the machine on it have colliders that fit them, and furniture meshes aren't readable in a build.
            TileObjectSo so = piece.Placed.tileObjectSO;
            if (so != null && (so.tabletop || so.surfaceHeight > 0f))
                return TryRaycastColliders(piece.Placed, ray, out distance);

            Filters.Clear();
            piece.Placed.GetComponentsInChildren(true, Filters);
            bool hit = false;
            foreach (MeshFilter filter in Filters)
            {
                if (!BelongsTo(filter, piece))
                    continue;

                if (TryRaycast(filter, ray, MaxDistance, out float d) && d < distance)
                {
                    distance = d;
                    hit = true;
                }
            }

            Filters.Clear();
            return hit;
        }

        private static bool TryRaycastColliders(PlacedTileObject placed, Ray ray, out float distance)
        {
            distance = float.PositiveInfinity;
            foreach (Collider collider in placed.GetComponentsInChildren<Collider>())
            {
                if (!collider.isTrigger && collider.GetComponentInParent<SS3D.Systems.Inventory.Items.Item>() == null
                    && collider.Raycast(ray, out RaycastHit hit, MaxDistance) && hit.distance < distance)
                    distance = hit.distance;
            }

            return !float.IsPositiveInfinity(distance);
        }

        /// <summary>Whether <paramref name="filter"/> draws <paramref name="piece"/>: its own meshes, not overlays, outlines or what it holds.</summary>
        private static bool BelongsTo(MeshFilter filter, StructuralHitTarget piece)
        {
            if (filter.sharedMesh == null || filter.name == SteelWallDamageVfx.OverlayName
                || filter.GetComponentInParent<PlacedTileObject>() != piece.Placed
                || filter.GetComponentInParent<SS3D.Systems.Inventory.Items.Item>() != null
                || (filter.TryGetComponent(out MeshRenderer renderer)
                    && SS3D.Systems.Interactions.InteractionOutlineView.IsOutlineRenderer(renderer)))
                return false;

            bool pane = filter.name == PaneChild;
            return piece.Piece switch
            {
                StructuralPiece.Glass => pane,
                StructuralPiece.Frame => !pane,
                _ => true,
            };
        }

        /// <summary>Ray against one mesh's triangles, both faces, in world distance.</summary>
        public static bool TryRaycast(MeshFilter filter, Ray worldRay, float maxDistance, out float distance)
        {
            distance = float.PositiveInfinity;
            Mesh mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable)
                return false;

            Matrix4x4 toLocal = filter.transform.worldToLocalMatrix;
            Vector3 origin = toLocal.MultiplyPoint3x4(worldRay.origin);
            Vector3 along = toLocal.MultiplyVector(worldRay.direction);
            if (along.sqrMagnitude < 1e-12f)
                return false;

            Bounds bounds = mesh.bounds;
            bounds.Expand(0.002f);
            if (!bounds.Contains(origin) && !bounds.IntersectRay(new Ray(origin, along)))
                return false;

            (Vector3[] vertices, int[] triangles) = Geometry(mesh);
            float bestT = float.PositiveInfinity;
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                if (IntersectTriangle(origin, along, vertices[triangles[i]], vertices[triangles[i + 1]],
                        vertices[triangles[i + 2]], out float t) && t < bestT)
                    bestT = t;
            }

            if (float.IsPositiveInfinity(bestT))
                return false;

            Vector3 worldHit = filter.transform.localToWorldMatrix.MultiplyPoint3x4(origin + (along * bestT));
            distance = Vector3.Distance(worldRay.origin, worldHit);
            return distance <= maxDistance;
        }

        /// <summary>Möller–Trumbore; <paramref name="t"/> in units of <paramref name="direction"/>, forward only.</summary>
        private static bool IntersectTriangle(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            Vector3 ab = b - a;
            Vector3 ac = c - a;
            Vector3 p = Vector3.Cross(direction, ac);
            float det = Vector3.Dot(ab, p);
            if (Mathf.Abs(det) < 1e-10f)
                return false;

            float inverse = 1f / det;
            Vector3 s = origin - a;
            float u = Vector3.Dot(s, p) * inverse;
            if (u < 0f || u > 1f)
                return false;

            Vector3 q = Vector3.Cross(s, ab);
            float v = Vector3.Dot(direction, q) * inverse;
            if (v < 0f || u + v > 1f)
                return false;

            t = Vector3.Dot(ac, q) * inverse;
            return t >= 0f;
        }

        /// <summary>A mesh's vertices and triangles, read once: the wall meshes are shared per shape and don't change.</summary>
        private static (Vector3[] Vertices, int[] Triangles) Geometry(Mesh mesh)
        {
            if (MeshCache.TryGetValue(mesh, out var cached) && cached.Vertices.Length == mesh.vertexCount)
                return cached;

            if (MeshCache.Count >= MeshCacheLimit)
                MeshCache.Clear();

            cached = (mesh.vertices, mesh.triangles);
            MeshCache[mesh] = cached;
            return cached;
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            MeshCache.Clear();
            Filters.Clear();
            return 0;
        }
    }
}
