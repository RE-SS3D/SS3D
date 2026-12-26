using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// A smoke's mesh burning down along its Z (smoking.md §2): its ash and ember slide down it whole, and the body above where
    /// they sit is folded flat into them, as wide as the smoke is there. No vertex is added or taken away. EditMode tests:
    /// <c>BurningMeshTests</c>.
    /// </summary>
    internal sealed class BurningMesh
    {
        private readonly Vector3[] _whole;
        private readonly Vector3[] _shaped;
        private readonly List<Vector2> _outline = new();
        private readonly float _tipLength;

        /// <param name="whole">The vertices of the whole one: the lit end is its highest Z, the mouth end its lowest.</param>
        /// <param name="tipLength">Metres of ash and ember at the lit end.</param>
        public BurningMesh(Vector3[] whole, float tipLength)
        {
            _whole = whole;
            _shaped = new Vector3[whole.Length];
            _tipLength = tipLength;
            Rear = float.MaxValue;
            Front = float.MinValue;
            foreach (Vector3 vertex in whole)
            {
                Rear = Mathf.Min(Rear, vertex.z);
                Front = Mathf.Max(Front, vertex.z);
            }

            // How wide the body is, ring by ring from the mouth end.
            SortedDictionary<int, float> rings = new();
            foreach (Vector3 vertex in whole)
            {
                if (vertex.z <= Front - tipLength + 0.0005f)
                {
                    int ring = Mathf.RoundToInt((vertex.z - Rear) * 1000f);
                    float radius = new Vector2(vertex.x, vertex.y).magnitude;
                    rings[ring] = rings.TryGetValue(ring, out float known) ? Mathf.Max(known, radius) : radius;
                }
            }

            foreach (KeyValuePair<int, float> ring in rings)
            {
                _outline.Add(new Vector2(Rear + (ring.Key / 1000f), ring.Value));
            }
        }

        /// <summary>The mouth end.</summary>
        public float Rear { get; }

        /// <summary>The lit end of the whole one.</summary>
        public float Front { get; }

        /// <summary>The vertices with the lit end at <paramref name="front"/>. The array is reused.</summary>
        public Vector3[] Shape(float front)
        {
            front = Mathf.Clamp(front, Rear + _tipLength, Front);
            float slide = Front - front;
            float cut = front - _tipLength;
            float wholeCut = Front - _tipLength;
            float wide = RadiusAt(cut) / Mathf.Max(RadiusAt(wholeCut), 0.0001f);
            for (int i = 0; i < _whole.Length; i++)
            {
                Vector3 vertex = _whole[i];
                if (vertex.z > wholeCut - 0.0005f)
                {
                    vertex = new Vector3(vertex.x * wide, vertex.y * wide, vertex.z - slide);
                }
                else if (vertex.z > cut)
                {
                    float narrow = RadiusAt(cut) / Mathf.Max(RadiusAt(vertex.z), 0.0001f);
                    vertex = new Vector3(vertex.x * Mathf.Min(1f, narrow), vertex.y * Mathf.Min(1f, narrow), cut);
                }

                _shaped[i] = vertex;
            }

            return _shaped;
        }

        /// <summary>The body's radius at <paramref name="z"/>.</summary>
        public float RadiusAt(float z)
        {
            for (int i = 1; i < _outline.Count; i++)
            {
                if (z <= _outline[i].x)
                {
                    return Mathf.Lerp(_outline[i - 1].y, _outline[i].y, Mathf.InverseLerp(_outline[i - 1].x, _outline[i].x, z));
                }
            }

            return _outline.Count > 0 ? _outline[^1].y : 0f;
        }
    }
}
