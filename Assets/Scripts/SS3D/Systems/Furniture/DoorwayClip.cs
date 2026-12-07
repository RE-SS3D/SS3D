using SS3D.Rendering.URP;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Draws an airlock's leaves only inside its doorway, so the part that slides into the wall (or sinks into the
    /// floor) is never seen, whatever stands beside the door (a thin wall, a window, nothing). The leaves use the
    /// <c>*Doorway</c> materials, whose shaders discard every pixel outside a box (<see cref="Keyword"/> in
    /// <c>SS3D/Station</c>, <c>SS3D/Station Glass</c> and <c>SS3D/Station Unlit</c>, in every pass, so shadows and depth
    /// lose the hidden part too). This gives each door its own copies of those materials and puts its box in them. The
    /// box is in this object's space, <see cref="Center"/> and <see cref="Size"/>: editable on the prefab, shown as a
    /// gizmo, live in Play, and it follows the door when the door moves. What rides a leaf at runtime is clipped too
    /// once it is <see cref="Attach(Renderer)"/>ed (a damage overlay) or <see cref="Attach(DecalProjector)"/>ed (a
    /// bullet hole).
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

        [Tooltip("Size of the doorway box, in this object's space. Along the way the leaves leave the doorway its sides are the doorway's edges; the other sides only need to hold the whole leaf.")]
        [SerializeField]
        private Vector3 _size = new(1f, 3f, 1f);

        [Tooltip("The renderers that leave the doorway: the leaves and the panels on them. Only their *Doorway slots are clipped.")]
        [SerializeField]
        private Renderer[] _renderers = System.Array.Empty<Renderer>();

        /// <summary>This door's copies of the doorway materials, which hold its box.</summary>
        private readonly List<Material> _copies = new();

        /// <summary>Renderers added at runtime that ride a leaf, clipped through their property blocks.</summary>
        private readonly List<Renderer> _riders = new();

        /// <summary>Decals added at runtime that ride a leaf, switched off once wholly outside the box.</summary>
        private readonly List<DecalProjector> _marks = new();

        private MaterialPropertyBlock _block;

        public Vector3 Center => _center;

        public Vector3 Size => _size;

        public IReadOnlyList<Renderer> Renderers => _renderers;

        /// <summary>
        /// Clips <paramref name="rider"/>, something that rides a leaf (a damage overlay), at the doorway too. Its shader
        /// must declare <c>_DoorwayClipRow0..2</c> and clip on them with no keyword (all zero keeps everything, see
        /// <c>SteelWallDamage.shader</c>): the box goes in through its property block, so set that block by reading it first.
        /// </summary>
        public void Attach(Renderer rider)
        {
            if (rider == null || _riders.Contains(rider))
            {
                return;
            }

            _riders.Add(rider);
            Rows(out Vector4 row0, out Vector4 row1, out Vector4 row2);
            SetRows(rider, row0, row1, row2);
        }

        /// <summary>
        /// Keeps <paramref name="mark"/>, a decal parented to a leaf (a bullet hole), to the doorway. Give it
        /// <see cref="DecalRenderingLayers.DoorwayLeaf"/> alone, which every leaf renderer here carries: it then paints
        /// only the leaves, and their pixels outside the box are discarded before decals read them. It is also switched
        /// off once wholly outside the box, where a skinned door's frame, the same renderer as its leaves, would take it.
        /// </summary>
        public void Attach(DecalProjector mark)
        {
            if (mark != null && !_marks.Contains(mark))
            {
                _marks.Add(mark);
            }
        }

        /// <summary>Stops clipping <paramref name="rider"/>, for something taken off the door: its box goes back to keep-all.</summary>
        public void Detach(Renderer rider)
        {
            if (_riders.Remove(rider) && rider != null)
            {
                SetRows(rider, Vector4.zero, Vector4.zero, Vector4.zero);
            }
        }

        /// <summary>Whether <paramref name="renderer"/> is one of the leaves this clips.</summary>
        public bool Clips(Renderer renderer) => System.Array.IndexOf(_renderers, renderer) >= 0;

        /// <summary>Puts the box where the door stands now. Runs on its own at spawn and when the door moves.</summary>
        public void Refresh()
        {
            if (_copies.Count == 0 && _riders.Count == 0)
            {
                return;
            }

            Rows(out Vector4 row0, out Vector4 row1, out Vector4 row2);
            for (int i = 0; i < _copies.Count; i++)
            {
                _copies[i].SetVector(Row0Id, row0);
                _copies[i].SetVector(Row1Id, row1);
                _copies[i].SetVector(Row2Id, row2);
            }

            for (int i = _riders.Count - 1; i >= 0; i--)
            {
                if (_riders[i] == null)
                {
                    _riders.RemoveAt(i);
                    continue;
                }

                SetRows(_riders[i], row0, row1, row2);
            }
        }

        // Start, not Awake: a tile object is instantiated first and moved onto its tile after (PlacedTileObject.Create).
        // Until then the shared materials' all-zero box keeps the whole leaf, so a door never shows without its leaves.
        private void Start()
        {
            // A dedicated server draws nothing.
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                enabled = false;
                return;
            }

            UseOwnMaterials();
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null)
                {
                    _renderers[i].renderingLayerMask |= DecalRenderingLayers.DoorwayLeaf;
                }
            }

            Refresh();
            transform.hasChanged = false;
        }

        private void LateUpdate()
        {
            // The leaves' animation moves only children, so the root's flag means the door itself moved (or its parent did).
            if (transform.hasChanged)
            {
                transform.hasChanged = false;
                Refresh();
            }

            if (_marks.Count > 0)
            {
                ShowMarks();
            }
        }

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
            _riders.Clear();
            _marks.Clear();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.9f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(_center, _size);
        }

        private static float Side(float side) => Mathf.Max(Mathf.Abs(side), MinSide);

        // Whether a mark at point, reaching reach metres around it, still touches the box's slab along this row.
        private static bool Reaches(Vector4 row, Vector4 point, float reach) =>
            Mathf.Abs(Vector4.Dot(row, point)) <= 0.5f + reach * new Vector3(row.x, row.y, row.z).magnitude;

        private void ShowMarks()
        {
            Rows(out Vector4 row0, out Vector4 row1, out Vector4 row2);
            for (int i = _marks.Count - 1; i >= 0; i--)
            {
                DecalProjector mark = _marks[i];
                if (mark == null)
                {
                    _marks.RemoveAt(i);
                    continue;
                }

                Vector3 at = mark.transform.position;
                Vector4 point = new(at.x, at.y, at.z, 1f);
                float reach = 0.5f * Mathf.Max(mark.size.x, mark.size.y);
                bool shown = Reaches(row0, point, reach) && Reaches(row1, point, reach) && Reaches(row2, point, reach);
                if (mark.enabled != shown)
                {
                    mark.enabled = shown;
                }
            }
        }

        private void Rows(out Vector4 row0, out Vector4 row1, out Vector4 row2)
        {
            Vector3 size = new(Side(_size.x), Side(_size.y), Side(_size.z));
            Matrix4x4 worldToBox = (transform.localToWorldMatrix * Matrix4x4.TRS(_center, Quaternion.identity, size)).inverse;
            row0 = worldToBox.GetRow(0);
            row1 = worldToBox.GetRow(1);
            row2 = worldToBox.GetRow(2);
        }

        private void SetRows(Renderer rider, Vector4 row0, Vector4 row1, Vector4 row2)
        {
            _block ??= new MaterialPropertyBlock();
            rider.GetPropertyBlock(_block);
            _block.SetVector(Row0Id, row0);
            _block.SetVector(Row1Id, row1);
            _block.SetVector(Row2Id, row2);
            rider.SetPropertyBlock(_block);
        }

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
