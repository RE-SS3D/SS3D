using System.Collections.Generic;
using SS3D.Rendering.URP;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Draws an airlock's leaves only inside its doorway, so the part that slides into the wall (or sinks into the
    /// floor) is never seen, whatever stands beside the door (a thin wall, a window, nothing). The leaves use the
    /// <c>*Doorway</c> materials, whose shaders discard every pixel outside a box (<see cref="DoorwayClipShader"/>: in
    /// <c>SS3D/Station</c>, <c>SS3D/Station Glass</c> and <c>SS3D/Station Unlit</c>, in every pass, so shadows and depth
    /// lose the hidden part too). This gives each door its own copies of those materials and puts its box in them. The
    /// box is in this object's space, <see cref="Center"/> and <see cref="Size"/>: editable on the prefab, shown as a
    /// gizmo, live in Play. What rides a leaf at runtime (a damage overlay) draws with this door's copy of its material,
    /// from <see cref="OwnCopy"/>, which holds the box too; a bullet hole on a leaf is <see cref="Attach"/>ed. A skinned
    /// airlock also carries the recipe's input here (its frame bones and imported mesh), so a new one needs no edit to
    /// <c>AirlockDoorwayClipRecipe</c>.
    /// </summary>
    public sealed class DoorwayClip : MonoBehaviour
    {
        [Tooltip("Middle of the doorway box, in this object's space. The leaves are drawn only inside the box.")]
        [SerializeField]
        private Vector3 _center = new(0f, 1f, 0f);

        [Tooltip("Size of the doorway box, in this object's space. Along the way the leaves leave the doorway its sides are the doorway's edges; the other sides only need to hold the whole leaf.")]
        [SerializeField]
        private Vector3 _size = new(1f, 3f, 1f);

        [Tooltip("The renderers that leave the doorway: the leaves and the panels on them. Only their *Doorway slots are clipped.")]
        [SerializeField]
        private Renderer[] _renderers = System.Array.Empty<Renderer>();

#if UNITY_EDITOR
        // Input for AirlockDoorwayClipRecipe, never read in a player.
        [Tooltip("A skinned airlock whose model is frame and leaves in one mesh: the bones whose triangles are frame, drawn whole. The recipe moves them to slots of their own on the plain materials, in <Prefab>Meshes.asset. Empty when the model is all door.")]
        [SerializeField]
        private Transform[] _frameBones = System.Array.Empty<Transform>();

        [Tooltip("The model's mesh as imported (its FBX), which the recipe splits when Frame Bones is set.")]
        [SerializeField]
        private Mesh _modelMesh;

        /// <summary>A skinned airlock's frame bones; empty when its model is all door (editor only).</summary>
        public IReadOnlyList<Transform> FrameBones => _frameBones;

        /// <summary>The imported mesh a skinned airlock's split mesh is made from (editor only).</summary>
        public Mesh ModelMesh => _modelMesh;
#endif

        /// <summary>
        /// This door's copy of each material it clips, which holds its box: the leaves' <c>*Doorway</c> materials and
        /// what rides them. Copies rather than property blocks: the door light, the power visual and the damage tint
        /// already own the leaves' blocks, and the damage overlay's block is <c>SteelWallDamageVfx</c>'s.
        /// </summary>
        private readonly Dictionary<Material, Material> _copyOf = new();

        /// <summary>Set once the door stands on its tile and its leaves draw the copies (<see cref="Start"/>).</summary>
        private bool _placed;

        /// <summary>Bullet holes riding a leaf, their objects switched off once wholly outside the box; this ticks only while there are any.</summary>
        private readonly List<DecalProjector> _marks = new();

        public Vector3 Center => _center;

        public Vector3 Size => _size;

        public IReadOnlyList<Renderer> Renderers => _renderers;

        /// <summary>Whether <paramref name="renderer"/> is one of the leaves this clips.</summary>
        public bool Clips(Renderer renderer) => System.Array.IndexOf(_renderers, renderer) >= 0;

        /// <summary>
        /// This door's copy of <paramref name="shared"/>, holding its box: draw something that rides a leaf (a damage
        /// overlay) with it, and it ends at the doorway with the leaf. Its shader must clip on <c>_DoorwayClipRow0..2</c>
        /// with or without the keyword (all zero keeps everything; see <c>SteelWallDamage.shader</c>). The same copy comes
        /// back for the same material, and goes with the door.
        /// </summary>
        public Material OwnCopy(Material shared)
        {
            if (shared == null)
            {
                return null;
            }

            if (_copyOf.TryGetValue(shared, out Material copy))
            {
                return copy;
            }

            copy = new Material(shared) { name = shared.name + " (" + name + ")" };
            _copyOf.Add(shared, copy);

            // Before the door is placed the copy keeps everything, like the leaves; Start puts the box in.
            if (_placed)
            {
                BoxRows(out Vector4 row0, out Vector4 row1, out Vector4 row2);
                DoorwayClipShader.SetRows(copy, row0, row1, row2);
            }

            return copy;
        }

        /// <summary>
        /// Keeps <paramref name="mark"/>, a decal parented to a leaf (a bullet hole), to the doorway. Give it
        /// <see cref="DecalRenderingLayers.DoorwayLeaf"/> alone, which every leaf renderer here carries: it then paints
        /// only the leaves, and their pixels outside the box are discarded before decals read them. Its object is also switched
        /// off once wholly outside the box, where a skinned door's frame, the same renderer as its leaves, would take it. The
        /// object, not the projector: a dent or hot glow stands on the hole as a mesh the box does not clip, and a dent turns
        /// the flat projector off for good (BulletHoleDent).
        /// </summary>
        public void Attach(DecalProjector mark)
        {
            if (mark == null || _marks.Contains(mark))
            {
                return;
            }

            _marks.Add(mark);
            enabled = true;
        }

        /// <summary>
        /// Puts the box where the door stands now. Runs in <see cref="Start"/>, once the door is on its tile; code that
        /// moves a door after that calls it (nothing does: a tile object is placed once, and the map editor's hologram
        /// copies switch this component off).
        /// </summary>
        public void Refresh()
        {
            if (!_placed)
            {
                return;
            }

            BoxRows(out Vector4 row0, out Vector4 row1, out Vector4 row2);
            foreach (Material copy in _copyOf.Values)
            {
                DoorwayClipShader.SetRows(copy, row0, row1, row2);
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

            _placed = true;
            Refresh();

            // No per-door tick: LateUpdate runs only while a hole rides this door (Attach turns it back on).
            enabled = _marks.Count > 0;
        }

        private void LateUpdate()
        {
            ShowMarks();
            if (_marks.Count == 0)
            {
                enabled = false;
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
            foreach (Material copy in _copyOf.Values)
            {
                Destroy(copy);
            }

            _copyOf.Clear();
            _marks.Clear();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.9f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(_center, _size);
        }

        // Whether a mark at point, reaching reach metres around it, still touches the box's slab along this row.
        private static bool Reaches(Vector4 row, Vector4 point, float reach) =>
            Mathf.Abs(Vector4.Dot(row, point)) <= 0.5f + reach * new Vector3(row.x, row.y, row.z).magnitude;

        private void ShowMarks()
        {
            BoxRows(out Vector4 row0, out Vector4 row1, out Vector4 row2);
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
                if (mark.gameObject.activeSelf != shown)
                {
                    mark.gameObject.SetActive(shown);
                }
            }
        }

        private void BoxRows(out Vector4 row0, out Vector4 row1, out Vector4 row2) =>
            DoorwayClipShader.BoxRows(transform.localToWorldMatrix, _center, _size, out row0, out row1, out row2);

        // Every leaf draws this door's copy of each doorway material, shared by all its leaves: the box belongs to the door.
        private void UseOwnMaterials()
        {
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
                    if (slots[i] != null && slots[i].IsKeywordEnabled(DoorwayClipShader.Keyword))
                    {
                        slots[i] = OwnCopy(slots[i]);
                        changed = true;
                    }
                }

                if (changed)
                {
                    renderer.SetSharedMaterials(slots);
                }
            }
        }
    }
}
