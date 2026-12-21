#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Modelled damage on a wall: one piece on each flat face of the wall's current mesh that looks a different way.
    /// A piece stays on its face and is only ever scaled evenly, so nothing wraps a corner or stretches. Over wall and
    /// pieces alike lies a broad scorch (WallDamageShade), worked out from world position.
    /// </summary>
    internal sealed class WallDamagePieces
    {
        internal const string PieceName = "Steel wall damage piece";
        internal const string ShadeName = "Steel wall damage shade";

        /// <summary>The middle of the damage as a share of the wall's height, so classic and tall walls agree.</summary>
        private const float HeightShare = 0.57f;

        private static readonly int StrengthId = Shader.PropertyToID("_Strength");
        private static readonly int CentreId = Shader.PropertyToID("_Centre");
        private static readonly int HalfHeightId = Shader.PropertyToID("_HalfHeight");
        private static readonly Dictionary<Mesh, List<Face>> FacesByMesh = new();
        private static Material ShadeMaterial;

        private readonly MeshRenderer _surface;
        private readonly MeshFilter _surfaceFilter;
        private readonly Transform _holder;
        private readonly List<(MeshFilter Filter, MeshFilter Shade)> _pieces = new();
        private readonly List<MeshRenderer> _drawn = new();
        private readonly MeshFilter _wallShade;
        private readonly int _seed;
        private Mesh[] _variants;
        private Mesh _placedOn;
        private float _size;
        private float _darkness;

        public WallDamagePieces(MeshRenderer surface, int seed)
        {
            _surface = surface;
            _surfaceFilter = surface.GetComponent<MeshFilter>();
            _seed = seed;
            _holder = new GameObject("Damage pieces").transform;
            _holder.SetParent(surface.transform, false);

            // Classic walls squash every mesh under a wall; a squashed piece would be a stretched one.
            _holder.gameObject.AddComponent<ClassicHeightIgnore>();
            _wallShade = CreateShade(_holder);
        }

        /// <param name="variants">The stage's meshes, modelled lying on a wall: Y up, +Z out of the face.</param>
        /// <param name="size">Scale on a face wide enough for it.</param>
        /// <param name="darkness">How far the scorch darkens its middle, 0 to 1.</param>
        public void Show(Mesh[] variants, float size, float darkness)
        {
            _variants = variants;
            _size = size;
            _darkness = darkness;
            _placedOn = null;
            _holder.gameObject.SetActive(true);
            Sync();
        }

        public void Hide()
        {
            _variants = null;
            _holder.gameObject.SetActive(false);
        }

        /// <summary>Moves the pieces when the wall takes another mesh, and hides them with the wall.</summary>
        public void Sync()
        {
            if (_variants == null || _surfaceFilter.sharedMesh == null)
                return;

            if (_surfaceFilter.sharedMesh != _placedOn)
                Place(_surfaceFilter.sharedMesh);

            bool hidden = !_surface.enabled || _surface.forceRenderingOff;
            foreach (MeshRenderer renderer in _drawn)
                renderer.forceRenderingOff = hidden;
        }

        private void Place(Mesh wall)
        {
            _placedOn = wall;
            List<Face> faces = FacesOf(wall);
            for (int i = 0; i < faces.Count; i++)
            {
                if (i == _pieces.Count)
                    _pieces.Add(CreatePiece());

                Face face = faces[i];
                Mesh mesh = Fitting(face.Width, _seed + i);
                Bounds bounds = mesh.bounds;
                float scale = Mathf.Min(_size, face.Width * 0.97f / bounds.size.x,
                    (face.Top - face.Bottom) * 0.97f / bounds.size.y);
                float slack = Mathf.Max(0f, (face.Width - bounds.size.x * scale) * 0.5f);
                float reach = Mathf.Max(-bounds.min.y, bounds.max.y) * scale;
                float height = wall.bounds.max.y * HeightShare + (Roll(_seed + i * 17) - 0.5f) * 0.24f;
                height = Mathf.Clamp(height, face.Bottom + reach, Mathf.Max(face.Bottom + reach, face.Top - reach));

                Transform piece = _pieces[i].Filter.transform;
                piece.localPosition = face.Middle + face.Along * (slack * (Roll(_seed + i * 31) - 0.5f) * 1.2f)
                    + Vector3.up * height;
                piece.localRotation = Quaternion.LookRotation(face.Normal, Vector3.up);
                piece.localScale = Vector3.one * scale;
                _pieces[i].Filter.sharedMesh = mesh;
                _pieces[i].Shade.sharedMesh = mesh;
                piece.gameObject.SetActive(true);
            }

            for (int i = faces.Count; i < _pieces.Count; i++)
                _pieces[i].Filter.gameObject.SetActive(false);

            Scorch(wall);
        }

        /// <summary>Lays the shade over the wall mesh and every piece, round one centre so they darken as one.</summary>
        private void Scorch(Mesh wall)
        {
            _wallShade.sharedMesh = wall;
            float height = wall.bounds.max.y;
            MaterialPropertyBlock block = new();
            block.SetVector(CentreId, _surface.transform.position + Vector3.up * (height * HeightShare));
            block.SetFloat(HalfHeightId, height * 0.52f);

            if (ShadeMaterial == null)
            {
                Shader shader = Resources.Load<Shader>("StructuralDamage/WallDamageShade");
                if (shader == null)
                    return;

                ShadeMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            foreach (MeshRenderer renderer in _drawn)
            {
                if (renderer.name != ShadeName)
                    continue;

                Material[] materials = new Material[renderer.GetComponent<MeshFilter>().sharedMesh.subMeshCount];
                System.Array.Fill(materials, ShadeMaterial);
                renderer.sharedMaterials = materials;

                // Lighter on the pieces, so their facets still read against the blackened wall.
                block.SetFloat(StrengthId, renderer.gameObject == _wallShade.gameObject ? _darkness : _darkness * 0.55f);
                renderer.SetPropertyBlock(block);
            }
        }

        /// <summary>One of the widest variants that fit the face, else one of the narrowest to be scaled down.</summary>
        private Mesh Fitting(float faceWidth, int pick)
        {
            float best = float.MaxValue;
            foreach (Mesh variant in _variants)
                best = Mathf.Min(best, variant.bounds.size.x);

            foreach (Mesh variant in _variants)
            {
                float width = variant.bounds.size.x;
                if (width * _size <= faceWidth)
                    best = Mathf.Max(best, width);
            }

            // Variants of one build differ by a little; treat them as the same width.
            List<Mesh> candidates = new();
            foreach (Mesh variant in _variants)
            {
                if (Mathf.Abs(variant.bounds.size.x - best) < 0.1f)
                    candidates.Add(variant);
            }

            return candidates[pick % candidates.Count];
        }

        private (MeshFilter Filter, MeshFilter Shade) CreatePiece()
        {
            MeshFilter filter = CreateRenderer(PieceName, _holder);

            // The wall's own palette material: the pieces are coloured and lit like the rest of the station.
            _drawn[^1].sharedMaterial = _surface.sharedMaterial;
            return (filter, CreateShade(filter.transform));
        }

        private MeshFilter CreateShade(Transform parent)
        {
            MeshFilter filter = CreateRenderer(ShadeName, parent);
            _drawn[^1].receiveShadows = false;
            return filter;
        }

        private MeshFilter CreateRenderer(string name, Transform parent)
        {
            GameObject part = new(name) { layer = _surface.gameObject.layer };
            part.transform.SetParent(parent, false);
            MeshFilter filter = part.AddComponent<MeshFilter>();
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.renderingLayerMask = _surface.renderingLayerMask;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            _drawn.Add(renderer);
            return filter;
        }

        /// <summary>
        /// The upright faces of the painted submesh that pass the impact height, widest first, skipping any that look
        /// within 60° of one already taken (a chamfer beside its wall face).
        /// </summary>
        private static List<Face> FacesOf(Mesh wall)
        {
            if (FacesByMesh.TryGetValue(wall, out List<Face> chosen))
                return chosen;

            Vector3[] vertices = wall.vertices;
            int[] triangles = wall.GetTriangles(0);
            Dictionary<Vector3Int, Plane> planes = new();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]];
                Vector3 normal = Vector3.Cross(vertices[triangles[i + 1]] - a, vertices[triangles[i + 2]] - a);
                if (normal.sqrMagnitude < 1e-8f)
                    continue;

                normal.Normalize();
                if (Mathf.Abs(normal.y) > 0.1f)
                    continue;

                Vector3Int key = new(Mathf.RoundToInt(normal.x * 20f), Mathf.RoundToInt(normal.z * 20f),
                    Mathf.RoundToInt(Vector3.Dot(normal, a) * 50f));
                if (!planes.TryGetValue(key, out Plane plane))
                    planes.Add(key, plane = new Plane(new Vector3(normal.x, 0f, normal.z).normalized, Vector3.Dot(normal, a)));

                for (int corner = 0; corner < 3; corner++)
                    plane.Add(vertices[triangles[i + corner]]);
            }

            float impact = wall.bounds.max.y * HeightShare;
            List<Face> faces = new();
            foreach (Plane plane in planes.Values)
            {
                if (plane.Bottom < impact - 0.2f && plane.Top > impact + 0.2f)
                    faces.Add(plane.ToFace());
            }

            faces.Sort((x, y) => Mathf.Abs(x.Width - y.Width) > 0.01f ? y.Width.CompareTo(x.Width)
                : Mathf.Atan2(x.Normal.z, x.Normal.x).CompareTo(Mathf.Atan2(y.Normal.z, y.Normal.x)));

            chosen = new List<Face>();
            foreach (Face face in faces)
            {
                if (chosen.TrueForAll(other => Vector3.Dot(other.Normal, face.Normal) < 0.5f))
                    chosen.Add(face);
            }

            FacesByMesh.Add(wall, chosen);
            return chosen;
        }

        private static float Roll(int seed) => Mathf.Repeat(Mathf.Sin(seed * 127.1f) * 43758.5453f, 1f);

        private readonly struct Face
        {
            public Face(Vector3 normal, Vector3 along, Vector3 middle, float width, float bottom, float top)
            {
                Normal = normal;
                Along = along;
                Middle = middle;
                Width = width;
                Bottom = bottom;
                Top = top;
            }

            public Vector3 Normal { get; }
            public Vector3 Along { get; }

            /// <summary>The middle of the face's width, at floor height.</summary>
            public Vector3 Middle { get; }

            public float Width { get; }
            public float Bottom { get; }
            public float Top { get; }
        }

        private sealed class Plane
        {
            private readonly Vector3 _normal;
            private readonly Vector3 _along;
            private readonly float _distance;
            private float _left = float.MaxValue;
            private float _right = float.MinValue;

            public Plane(Vector3 normal, float distance)
            {
                _normal = normal;
                _along = Vector3.Cross(Vector3.up, normal);
                _distance = distance;
            }

            public float Bottom { get; private set; } = float.MaxValue;
            public float Top { get; private set; } = float.MinValue;

            public void Add(Vector3 point)
            {
                float u = Vector3.Dot(point, _along);
                _left = Mathf.Min(_left, u);
                _right = Mathf.Max(_right, u);
                Bottom = Mathf.Min(Bottom, point.y);
                Top = Mathf.Max(Top, point.y);
            }

            public Face ToFace() => new(_normal, _along, _normal * _distance + _along * ((_left + _right) * 0.5f),
                _right - _left, Bottom, Top);
        }
    }
}
