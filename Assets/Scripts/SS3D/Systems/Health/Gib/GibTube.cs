using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A round tube drawn through a list of points, for a length of gut (<see cref="GutRope"/>): a mesh in its parent's
    /// space, rebuilt when the points move, pinched into sausages along its length and rounded off at both ends.
    /// Every vertex samples one spot on the palette, so the tube is one flat colour that the lighting shades.
    /// </summary>
    internal sealed class GibTube
    {
        private const int Sides = 8;
        private const int CapRings = 2;

        // How thin the tube is pinched between sausages, as a share of its width.
        private const float Pinch = 0.6f;

        private readonly int _points;
        private readonly float _radius;
        private readonly float _sausages;
        private readonly Mesh _mesh;
        private readonly Vector3[] _vertices;
        private readonly Vector3[] _normals;
        private readonly GameObject _holder;
        private Vector3 _lastNormal;

        public GibTube(Transform parent, int points, float radius, float sausages, Material material, Vector2 swatch,
            int layer)
        {
            _points = points;
            _radius = radius;
            _sausages = Mathf.Max(1f, Mathf.Round(sausages));

            int rings = points + CapRings * 2;
            int vertexCount = rings * Sides + 2;
            _vertices = new Vector3[vertexCount];
            _normals = new Vector3[vertexCount];
            Vector2[] uvs = new Vector2[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                uvs[i] = swatch;
            }

            _mesh = new Mesh { name = "Gut Tube", hideFlags = HideFlags.HideAndDontSave };
            _mesh.MarkDynamic();
            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
            _mesh.uv = uvs;
            _mesh.SetIndices(Triangles(rings), MeshTopology.Triangles, 0, false);

            // The points are in the parent's space, so the tube's object sits on it.
            _holder = new GameObject("Gut Tube") { layer = layer };
            _holder.transform.SetParent(parent, false);
            _holder.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            _holder.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = _holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
        }

        /// <summary>Runs the tube through the first points of <paramref name="path"/> (as many as it was made for).</summary>
        public void Build(Vector3[] path)
        {
            int last = _points - 1;
            Vector3 startTangent = Tangent(path, 0);
            Vector3 normal = Vector3.ProjectOnPlane(_lastNormal, startTangent);
            if (normal.sqrMagnitude < 1e-6f)
            {
                normal = Vector3.ProjectOnPlane(Vector3.up, startTangent);
                if (normal.sqrMagnitude < 1e-6f)
                {
                    normal = Vector3.ProjectOnPlane(Vector3.right, startTangent);
                }
            }

            normal.Normalize();
            _lastNormal = normal;

            int vertex = 0;
            // The rounded cap at the start, from its tip to the body.
            Vector3 startRadial = normal;
            float startRadius = RadiusAt(0f);
            _vertices[vertex] = path[0] - startTangent * startRadius;
            _normals[vertex] = -startTangent;
            vertex++;
            for (int ring = 1; ring <= CapRings; ring++)
            {
                float angle = ring / (CapRings + 1f) * Mathf.PI * 0.5f;
                Vector3 centre = path[0] - startTangent * (startRadius * Mathf.Cos(angle));
                vertex = WriteRing(vertex, centre, startTangent, startRadial, startRadius * Mathf.Sin(angle),
                    Mathf.Sin(angle), -Mathf.Cos(angle));
            }

            // The body: each point's ring, its frame carried down the tube so it doesn't twist.
            Vector3 tangent = startTangent;
            for (int i = 0; i <= last; i++)
            {
                tangent = Tangent(path, i);
                Vector3 carried = Vector3.ProjectOnPlane(normal, tangent);
                if (carried.sqrMagnitude > 1e-8f)
                {
                    normal = carried.normalized;
                }

                vertex = WriteRing(vertex, path[i], tangent, normal, RadiusAt(i / (float)last), 1f, 0f);
            }

            // The rounded cap at the end, from the body to its tip.
            float endRadius = RadiusAt(1f);
            for (int ring = CapRings; ring >= 1; ring--)
            {
                float angle = ring / (CapRings + 1f) * Mathf.PI * 0.5f;
                Vector3 centre = path[last] + tangent * (endRadius * Mathf.Cos(angle));
                vertex = WriteRing(vertex, centre, tangent, normal, endRadius * Mathf.Sin(angle),
                    Mathf.Sin(angle), Mathf.Cos(angle));
            }

            _vertices[vertex] = path[last] + tangent * endRadius;
            _normals[vertex] = tangent;

            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
            _mesh.RecalculateBounds();
        }

        /// <summary>Takes the mesh away with the object it hangs on.</summary>
        public void Destroy()
        {
            Object.Destroy(_mesh);
        }

        // Writes one ring of vertices about a centre; the normals lean along the tube by `along` (for the caps).
        private int WriteRing(int vertex, Vector3 centre, Vector3 tangent, Vector3 normal, float radius, float outward,
            float along)
        {
            Vector3 binormal = Vector3.Cross(tangent, normal);
            for (int side = 0; side < Sides; side++)
            {
                float angle = side * (Mathf.PI * 2f / Sides);
                Vector3 radial = normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle);
                _vertices[vertex] = centre + radial * radius;
                _normals[vertex] = (radial * outward + tangent * along).normalized;
                vertex++;
            }

            return vertex;
        }

        // Full width along each sausage, pinched where two meet and at the ends.
        private float RadiusAt(float along)
        {
            float wave = Mathf.Sin(along * _sausages * Mathf.PI);
            return _radius * Mathf.Lerp(Pinch, 1f, wave * wave);
        }

        private Vector3 Tangent(Vector3[] path, int i)
        {
            Vector3 before = path[Mathf.Max(i - 1, 0)];
            Vector3 after = path[Mathf.Min(i + 1, _points - 1)];
            Vector3 tangent = after - before;
            return tangent.sqrMagnitude > 1e-10f ? tangent.normalized : Vector3.forward;
        }

        // The tip fans into the first ring, ring joins ring as quads, and the last ring fans into the end tip.
        private static int[] Triangles(int rings)
        {
            int[] triangles = new int[(Sides * 2 + (rings - 1) * Sides * 2) * 3];
            int t = 0;
            int lastTip = rings * Sides + 1;

            for (int side = 0; side < Sides; side++)
            {
                int next = (side + 1) % Sides;
                triangles[t++] = 0;
                triangles[t++] = 1 + next;
                triangles[t++] = 1 + side;
            }

            for (int ring = 0; ring < rings - 1; ring++)
            {
                int here = 1 + ring * Sides;
                int there = here + Sides;
                for (int side = 0; side < Sides; side++)
                {
                    int next = (side + 1) % Sides;
                    triangles[t++] = here + side;
                    triangles[t++] = here + next;
                    triangles[t++] = there + side;
                    triangles[t++] = there + side;
                    triangles[t++] = here + next;
                    triangles[t++] = there + next;
                }
            }

            int lastRing = 1 + (rings - 1) * Sides;
            for (int side = 0; side < Sides; side++)
            {
                int next = (side + 1) % Sides;
                triangles[t++] = lastTip;
                triangles[t++] = lastRing + side;
                triangles[t++] = lastRing + next;
            }

            return triangles;
        }
    }
}
