using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>A spawn marker's pin on the map (<see cref="MapMarkerEditorView"/>), for the Select tool to pick. It goes when the markers change.</summary>
    public sealed class MapMarkerPin : MonoBehaviour
    {
        /// <summary>From just over the floor to the name above the pin (metres).</summary>
        private const float Foot = 0.15f;
        private const float Top = 1.7f;

        /// <summary>How far beside the pin a click still takes it: a little more than its head.</summary>
        private const float Reach = 0.25f;

        /// <summary>Where its marker is.</summary>
        public Vector3 Position { get; private set; }

        public string Label { get; private set; }

        public void Set(Vector3 position, string label)
        {
            Position = position;
            Label = label;
        }

        /// <summary>Whether <paramref name="ray"/> passes a pin standing at <paramref name="position"/>, and how far along it.</summary>
        public static bool IsHit(Ray ray, Vector3 position, out float distance)
        {
            // The closest points of the ray and the upright pin.
            Vector3 up = Vector3.up * (Top - Foot);
            Vector3 off = ray.origin - (position + (Vector3.up * Foot));
            float across = Vector3.Dot(ray.direction, up);
            float along = Vector3.Dot(ray.direction, off);
            float parallel = up.sqrMagnitude - (across * across);
            float height = parallel < 1e-5f ? 0f : Mathf.Clamp01((Vector3.Dot(up, off) - (across * along)) / parallel);
            distance = Mathf.Max(0f, (height * across) - along);
            return (off + (ray.direction * distance) - (up * height)).sqrMagnitude <= Reach * Reach;
        }
    }
}
