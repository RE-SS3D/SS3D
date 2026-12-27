using System;
using System.Collections.Generic;
using Coimbra;
using SS3D.Attributes;
using SS3D.Logging;
using UnityEngine;

namespace SS3D.Systems.Tile.FloorVisuals
{
    /// <summary>
    /// Floor meshes with a hole in them, for <see cref="FloorCutout"/>. Every triangle is clipped against the hole's convex
    /// outline, seen from above, and what lies inside is dropped. Each floor shape and hole is cut once and shared, so the
    /// floors under a station's vents still batch.
    /// </summary>
    internal static class FloorCutMeshes
    {
        private const float Tiny = 1e-5f;

        // Rounding for the key: a thousandth of a metre, or of an axis.
        private const float KeySteps = 1000f;

        [SessionScoped]
        private static readonly Dictionary<Key, Mesh> Cuts = new();

        private readonly struct Key : IEquatable<Key>
        {
            private readonly Mesh _floor;
            private readonly Mesh _hole;
            private readonly Vector3Int _position;
            private readonly Vector3Int _right;
            private readonly Vector3Int _forward;

            public Key(Mesh floor, Mesh hole, Matrix4x4 floorToHole)
            {
                _floor = floor;
                _hole = hole;
                _position = Vector3Int.RoundToInt((Vector3)floorToHole.GetColumn(3) * KeySteps);
                _right = Vector3Int.RoundToInt((Vector3)floorToHole.GetColumn(0) * KeySteps);
                _forward = Vector3Int.RoundToInt((Vector3)floorToHole.GetColumn(2) * KeySteps);
            }

            public bool Equals(Key other) =>
                _floor == other._floor && _hole == other._hole && _position == other._position && _right == other._right
                && _forward == other._forward;

            public override bool Equals(object other) => other is Key key && Equals(key);

            public override int GetHashCode() => HashCode.Combine(_floor, _hole, _position, _right, _forward);
        }

        /// <summary>A point of the floor: where it is on the hole's plane, and all it is drawn with.</summary>
        private readonly struct Corner
        {
            public readonly Vector2 Plan;
            public readonly Vector3 Position;
            public readonly Vector3 Normal;
            public readonly Vector4 Tangent;
            public readonly Vector2 Uv;

            public Corner(Vector2 plan, Vector3 position, Vector3 normal, Vector4 tangent, Vector2 uv)
            {
                Plan = plan;
                Position = position;
                Normal = normal;
                Tangent = tangent;
                Uv = uv;
            }

            public static Corner Lerp(in Corner a, in Corner b, float t) => new(
                Vector2.LerpUnclamped(a.Plan, b.Plan, t),
                Vector3.LerpUnclamped(a.Position, b.Position, t),
                Vector3.LerpUnclamped(a.Normal, b.Normal, t),
                Vector4.LerpUnclamped(a.Tangent, b.Tangent, t),
                Vector2.LerpUnclamped(a.Uv, b.Uv, t));
        }

        /// <summary>
        /// <paramref name="floor"/> without what lies inside <paramref name="outline"/>. Null, with a warning, for a mesh whose
        /// import doesn't let scripts read it, which a build can't cut.
        /// </summary>
        /// <param name="floorToHole">From the floor mesh's space to the hole's, whose XZ plane the outline is on.</param>
        public static Mesh Get(Mesh floor, Mesh hole, Vector2[] outline, Matrix4x4 floorToHole)
        {
            if (floor == null || outline.Length < 3)
                return null;

            Key key = new(floor, hole, floorToHole);
            if (Cuts.TryGetValue(key, out Mesh cut) && cut != null)
                return cut;

            if (!floor.isReadable)
            {
                Log.Warning(typeof(FloorCutMeshes), "{mesh} can't be cut: turn on Read/Write in its import settings", Logs.Generic, floor.name);
                return null;
            }

            cut = Cut(floor, outline, floorToHole);
            Cuts[key] = cut;
            return cut;
        }

        /// <summary>The outer corners of a flat, convex mesh, counter-clockwise across its XZ plane.</summary>
        public static Vector2[] OutlineOf(Mesh shape)
        {
            if (shape == null)
                return Array.Empty<Vector2>();

            List<Vector2> corners = new();
            Vector2 middle = Vector2.zero;
            foreach (Vector3 vertex in shape.vertices)
            {
                Vector2 corner = new(vertex.x, vertex.z);
                if (corners.Exists(other => (other - corner).sqrMagnitude < Tiny * Tiny))
                    continue;

                corners.Add(corner);
                middle += corner;
            }

            middle /= Mathf.Max(corners.Count, 1);
            corners.Sort((a, b) => Mathf.Atan2(a.y - middle.y, a.x - middle.x).CompareTo(Mathf.Atan2(b.y - middle.y, b.x - middle.x)));
            return corners.ToArray();
        }

        internal static Mesh Cut(Mesh floor, Vector2[] outline, Matrix4x4 floorToHole)
        {
            Corner[] corners = ReadCorners(floor, floorToHole);
            List<List<Corner>>[] parts = new List<List<Corner>>[floor.subMeshCount];
            List<Vector3> seams = new();
            for (int part = 0; part < parts.Length; part++)
            {
                parts[part] = new List<List<Corner>>();
                int[] triangles = floor.GetTriangles(part);
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    List<Corner> triangle = new() { corners[triangles[i]], corners[triangles[i + 1]], corners[triangles[i + 2]] };
                    Subtract(triangle, outline, parts[part], seams);
                }
            }

            return Build(floor, parts, seams);
        }

        private static Corner[] ReadCorners(Mesh floor, Matrix4x4 floorToHole)
        {
            Vector3[] positions = floor.vertices;
            Vector3[] normals = floor.normals;
            Vector4[] tangents = floor.tangents;
            Vector2[] uvs = floor.uv;
            Corner[] corners = new Corner[positions.Length];
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 over = floorToHole.MultiplyPoint3x4(positions[i]);
                corners[i] = new Corner(
                    new Vector2(over.x, over.z),
                    positions[i],
                    normals.Length > 0 ? normals[i] : Vector3.up,
                    tangents.Length > 0 ? tangents[i] : new Vector4(1f, 0f, 0f, 1f),
                    uvs.Length > 0 ? uvs[i] : Vector2.zero);
            }

            return corners;
        }

        /// <summary>
        /// Slices off what lies outside each side of the outline in turn; the rest is inside it. A triangle that misses the hole
        /// is kept as it was.
        /// </summary>
        private static void Subtract(List<Corner> triangle, Vector2[] outline, List<List<Corner>> kept, List<Vector3> seams)
        {
            List<List<Corner>> slices = new();
            List<Corner> inside = triangle;
            for (int i = 0; i < outline.Length; i++)
            {
                Split(inside, outline[i], outline[(i + 1) % outline.Length], out List<Corner> outer, out inside);
                if (outer.Count > 2)
                    slices.Add(outer);

                if (inside.Count < 3)
                {
                    kept.Add(triangle);
                    return;
                }
            }

            foreach (List<Corner> slice in slices)
            {
                kept.Add(slice);
                foreach (Corner corner in slice)
                {
                    if (!seams.Contains(corner.Position))
                        seams.Add(corner.Position);
                }
            }
        }

        private static void Split(List<Corner> polygon, Vector2 from, Vector2 to, out List<Corner> outer, out List<Corner> inner)
        {
            outer = new List<Corner>();
            inner = new List<Corner>();
            Vector2 side = (to - from).normalized;
            bool anyOuter = false;
            bool anyInner = false;
            for (int i = 0; i < polygon.Count; i++)
            {
                Corner corner = polygon[i];
                Corner next = polygon[(i + 1) % polygon.Count];
                float here = Inside(corner.Plan);
                float there = Inside(next.Plan);
                anyOuter |= here < -Tiny;
                anyInner |= here > Tiny;
                if (here <= Tiny)
                    outer.Add(corner);

                if (here >= -Tiny)
                    inner.Add(corner);

                if ((here < -Tiny && there > Tiny) || (here > Tiny && there < -Tiny))
                {
                    Corner crossing = Corner.Lerp(corner, next, here / (here - there));
                    outer.Add(crossing);
                    inner.Add(crossing);
                }
            }

            // A polygon that only touches the line is all on one side of it.
            if (!anyOuter)
                outer.Clear();

            if (!anyInner)
                inner.Clear();

            // How far inside the outline's side a point is.
            float Inside(Vector2 point) => (side.x * (point.y - from.y)) - (side.y * (point.x - from.x));
        }

        private static Mesh Build(Mesh floor, List<List<Corner>>[] parts, List<Vector3> seams)
        {
            List<Vector3> positions = new();
            List<Vector3> normals = new();
            List<Vector4> tangents = new();
            List<Vector2> uvs = new();
            Dictionary<(Vector3, Vector3, Vector2), int> known = new();
            Mesh cut = new() { name = $"{floor.name} (cut)", hideFlags = HideFlags.DontSave, subMeshCount = parts.Length };
            List<int>[] triangles = new List<int>[parts.Length];
            for (int part = 0; part < parts.Length; part++)
            {
                triangles[part] = new List<int>();
                foreach (List<Corner> polygon in parts[part])
                    Fan(polygon, triangles[part]);
            }

            cut.SetVertices(positions);
            cut.SetNormals(normals);
            cut.SetTangents(tangents);
            cut.SetUVs(0, uvs);
            for (int part = 0; part < parts.Length; part++)
                cut.SetTriangles(triangles[part], part);

            // The whole floor's bounds, so nothing that reads them (culling, overlays) changes with the hole.
            cut.bounds = floor.bounds;
            return cut;

            // A slice that ends partway along another's edge would leave pinholes there, so every edge takes the corners that
            // lie on it, and such a polygon fans out from its middle.
            void Fan(List<Corner> polygon, List<int> into)
            {
                List<Corner> ring = WithSeams(polygon, seams);
                if (ring.Count == polygon.Count)
                {
                    for (int i = 2; i < ring.Count; i++)
                        Triangle(ring[0], ring[i - 1], ring[i], into);

                    return;
                }

                Corner middle = polygon[0];
                for (int i = 1; i < polygon.Count; i++)
                    middle = Corner.Lerp(middle, polygon[i], 1f / (i + 1));

                for (int i = 0; i < ring.Count; i++)
                    Triangle(middle, ring[i], ring[(i + 1) % ring.Count], into);
            }

            void Triangle(in Corner a, in Corner b, in Corner c, List<int> into)
            {
                into.Add(Index(a));
                into.Add(Index(b));
                into.Add(Index(c));
            }

            int Index(in Corner corner)
            {
                (Vector3, Vector3, Vector2) key = (corner.Position, corner.Normal, corner.Uv);
                if (known.TryGetValue(key, out int index))
                    return index;

                index = positions.Count;
                known[key] = index;
                positions.Add(corner.Position);
                normals.Add(corner.Normal);
                tangents.Add(corner.Tangent);
                uvs.Add(corner.Uv);
                return index;
            }
        }

        private static List<Corner> WithSeams(List<Corner> polygon, List<Vector3> seams)
        {
            List<Corner> ring = new();
            List<float> along = new();
            for (int i = 0; i < polygon.Count; i++)
            {
                Corner from = polygon[i];
                Corner to = polygon[(i + 1) % polygon.Count];
                ring.Add(from);
                Vector3 edge = to.Position - from.Position;
                float length = edge.magnitude;
                if (length < Tiny)
                    continue;

                along.Clear();
                foreach (Vector3 seam in seams)
                {
                    float t = Vector3.Dot(seam - from.Position, edge) / (length * length);
                    if (t * length > Tiny && (1f - t) * length > Tiny && (from.Position + (edge * t) - seam).sqrMagnitude < Tiny * Tiny)
                        along.Add(t);
                }

                along.Sort();
                foreach (float t in along)
                    ring.Add(Corner.Lerp(from, to, t));
            }

            return ring;
        }

        /// <summary>The meshes aren't assets, so nothing else frees them.</summary>
        [SessionReset(StateScope.Session, ResetExpect.Clears, Reason = "The cut floors of the last session's stations; the next one cuts its own.")]
        private static int ResetCuts()
        {
            int found = Cuts.Count;
            foreach (Mesh cut in Cuts.Values)
            {
                if (cut != null)
                    cut.Dispose(true);
            }

            Cuts.Clear();
            return found;
        }
    }
}
