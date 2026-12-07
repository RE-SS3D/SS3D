using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Draws a sliding door's leaves only inside its doorway, so the part that slides into the wall is never seen,
    /// whatever stands beside the door (a thin wall, a window, nothing). The leaves use the <c>*Doorway</c> materials,
    /// whose shaders discard every pixel outside a box (<see cref="Keyword"/> in <c>SS3D/Station</c> and
    /// <c>SS3D/Station Glass</c>, in every pass, so shadows and depth lose the hidden part too). This gives each door
    /// its own copies of those materials and puts its box in them. The box is in this object's space,
    /// <see cref="Center"/> and <see cref="Size"/>: editable on the prefab, shown as a gizmo, and live in Play.
    /// </summary>
    public sealed class DoorwayClip : MonoBehaviour
    {
        /// <summary>The shader keyword the <c>*Doorway</c> materials ship with; only their slots are clipped.</summary>
        public const string Keyword = "_DOORWAY_CLIP";

        /// <summary>Smallest box side, so the box stays invertible while a size is typed in.</summary>
        private const float MinSide = 0.001f;

        // The rows of world space → the box's unit cube. Vectors, not a matrix: the shaders declare them as properties
        // that start at zero (keep everything), where an unset matrix would start at identity and cut every leaf away.
        private static readonly int Row0Id = Shader.PropertyToID("_DoorwayClipRow0");
        private static readonly int Row1Id = Shader.PropertyToID("_DoorwayClipRow1");
        private static readonly int Row2Id = Shader.PropertyToID("_DoorwayClipRow2");

        [Tooltip("Middle of the doorway box, in this object's space. The leaves are drawn only inside the box.")]
        [SerializeField]
        private Vector3 _center = new(0f, 1f, 0f);

        [Tooltip("Size of the doorway box, in this object's space. Along the slide its sides are the doorway's edges; the other sides only need to hold the whole leaf.")]
        [SerializeField]
        private Vector3 _size = new(1f, 3f, 1f);

        [Tooltip("The renderers that slide out of the doorway: the leaves and the panels on them.")]
        [SerializeField]
        private Renderer[] _renderers = System.Array.Empty<Renderer>();

        /// <summary>This door's copies of the doorway materials, which hold its box.</summary>
        private readonly List<Material> _copies = new();

        public Vector3 Center => _center;

        public Vector3 Size => _size;

        public IReadOnlyList<Renderer> Renderers => _renderers;

        /// <summary>Puts the box where the door stands now. Runs on its own at spawn; call it after moving a door.</summary>
        public void Refresh()
        {
            if (_copies.Count == 0)
            {
                return;
            }

            Vector3 size = new(Side(_size.x), Side(_size.y), Side(_size.z));
            Matrix4x4 worldToBox = (transform.localToWorldMatrix * Matrix4x4.TRS(_center, Quaternion.identity, size)).inverse;
            Vector4 row0 = worldToBox.GetRow(0);
            Vector4 row1 = worldToBox.GetRow(1);
            Vector4 row2 = worldToBox.GetRow(2);
            for (int i = 0; i < _copies.Count; i++)
            {
                _copies[i].SetVector(Row0Id, row0);
                _copies[i].SetVector(Row1Id, row1);
                _copies[i].SetVector(Row2Id, row2);
            }
        }

        // Start, not Awake: a tile object is instantiated first and moved onto its tile after (PlacedTileObject.Create).
        // Until then the shared materials' all-zero box keeps the whole leaf, so a door never shows without its leaves.
        private void Start()
        {
            // A dedicated server draws nothing.
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return;
            }

            UseOwnMaterials();
            Refresh();
        }

        private void OnTransformParentChanged() => Refresh();

        private void OnValidate()
        {
            if (UnityEngine.Application.isPlaying)
            {
                Refresh();
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _copies.Count; i++)
            {
                Destroy(_copies[i]);
            }

            _copies.Clear();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.9f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(_center, _size);
        }

        private static float Side(float side) => Mathf.Max(Mathf.Abs(side), MinSide);

        // One copy of each doorway material per door, shared by all its leaves: the box belongs to the door.
        // Copies rather than property blocks: the door light, the power visual and the damage tint already set
        // and clear blocks on these renderers, and would wipe the box.
        private void UseOwnMaterials()
        {
            Dictionary<Material, Material> copyOf = new();
            List<Material> slots = new();
            for (int r = 0; r < _renderers.Length; r++)
            {
                Renderer renderer = _renderers[r];
                if (renderer == null)
                {
                    continue;
                }

                renderer.GetSharedMaterials(slots);
                bool changed = false;
                for (int i = 0; i < slots.Count; i++)
                {
                    Material shared = slots[i];
                    if (shared == null || !shared.IsKeywordEnabled(Keyword))
                    {
                        continue;
                    }

                    if (!copyOf.TryGetValue(shared, out Material copy))
                    {
                        copy = new Material(shared) { name = shared.name + " (" + name + ")" };
                        copyOf.Add(shared, copy);
                        _copies.Add(copy);
                    }

                    slots[i] = copy;
                    changed = true;
                }

                if (changed)
                {
                    renderer.SetSharedMaterials(slots);
                }
            }
        }
    }
}
