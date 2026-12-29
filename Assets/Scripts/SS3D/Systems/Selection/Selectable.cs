using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Rendering.URP;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Selection
{
    [DisallowMultipleComponent]
    public class Selectable : Actor, SelectionPickContext.ISelectionPickSource
    {
        Color32 _selectionColor;
        private bool _registered;
        readonly List<MeshFilter> _meshFilters = new();
        readonly List<MeshRenderer> _meshRenderers = new();
        readonly List<SkinnedMeshRenderer> _skinnedRenderers = new();
        bool _pickCacheBuilt;
        bool _canMove;

        /// <summary>
        /// The color that this Selectable will be rendered by the Selection Camera
        /// </summary>
        public Color32 SelectionColor
        {
            get => _selectionColor;
            set => _selectionColor = value;
        }

        public Vector3 PickWorldCenter => transform.position;

        public bool PreferAlwaysScan
        {
            get
            {
                EnsurePickCache();
                return _skinnedRenderers.Count > 0;
            }
        }

        /// <summary>
        /// Anything not placed on the tile map: items, characters and other free objects; and the
        /// tile objects that can leave their tile (<see cref="IMovableTileObject"/>: dragged furniture) or whose whole map
        /// moves (<see cref="IMapRoot"/>: a shuttle's walls, wall mounts and floors).
        /// Other tile objects make up nearly every source and stay put, so the pick index never polls them.
        /// </summary>
        public bool CanMove => _canMove;

        /// <summary>
        /// Whether <paramref name="source"/>'s selectable can move, as <see cref="CanMove"/> says. It is asked once, so an item
        /// (<see cref="IFreeObject"/>) counts as moving even while it starts inside a tile object.
        /// </summary>
        public static bool IsMovable(Component source) =>
            source.GetComponentInParent<IFreeObject>(true) != null
            || source.GetComponentInParent<PlacedTileObject>(true) == null || source.GetComponentInParent<IMovableTileObject>(true) != null
            || source.GetComponentInParent<IMapRoot>(true) != null;

        protected override void OnStart()
        {
            base.OnStart();
            _selectionColor = SubSystems.Get<SelectionSubSystem>().RegisterSelectable(this);
            _registered = true;
            EnsurePickCache();
            _canMove = IsMovable(this);
            SelectionPickContext.RegisterSource(this);
        }

        protected override void OnDestroyed()
        {
            SelectionPickContext.UnregisterSource(this);
            if (_registered && SubSystems.TryGet(out SelectionSubSystem selection))
            {
                selection.UnregisterSelectable(_selectionColor, this);
            }

            base.OnDestroyed();
        }

        public void CollectPickDraws(List<SelectionPickContext.PickDraw> buffer)
        {
            if (!isActiveAndEnabled)
                return;

            EnsurePickCache();

            for (int i = 0; i < _meshRenderers.Count; i++)
            {
                MeshRenderer renderer = _meshRenderers[i];
                MeshFilter filter = _meshFilters[i];
                if (renderer == null || filter == null)
                    continue;

                // DrawMesh bypasses Unity's MeshRenderer frustum cull — AOI only disables
                // off-observer tiles. Only draw selectables whose bounds the cursor ray hits.
                // First, because nearly every renderer fails it: the other tests are each a call into the engine.
                Bounds bounds = renderer.bounds;
                if (!SelectionPickContext.IsNearPickCursor(bounds) || !SelectionPickContext.IsInPickFrustum(bounds))
                    continue;

                if (!renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy || IsExcludedFromPick(renderer))
                    continue;

                Mesh mesh = filter.sharedMesh;
                if (mesh == null)
                    continue;

                Material[] materials = renderer.sharedMaterials;
                bool transparent = IsTransparent(materials);
                Matrix4x4 matrix = renderer.localToWorldMatrix;
                int submeshCount = Mathf.Min(mesh.subMeshCount, materials.Length);
                if (submeshCount <= 0)
                    submeshCount = mesh.subMeshCount;

                for (int submesh = 0; submesh < submeshCount; submesh++)
                {
                    Material material = submesh < materials.Length ? materials[submesh] : null;
                    bool submeshTransparent = submesh < materials.Length ? IsMaterialTransparent(material) : transparent;
                    DoorwayClipShader.TryGetRows(material, out Vector4 row0, out Vector4 row1, out Vector4 row2);
                    buffer.Add(new SelectionPickContext.PickDraw
                    {
                        Mesh = mesh,
                        Matrix = matrix,
                        Color = _selectionColor,
                        SubmeshIndex = submesh,
                        Transparent = submeshTransparent,
                        SkinnedRenderer = null,
                        ClipRow0 = row0,
                        ClipRow1 = row1,
                        ClipRow2 = row2,
                    });
                }
            }

            for (int i = 0; i < _skinnedRenderers.Count; i++)
            {
                SkinnedMeshRenderer renderer = _skinnedRenderers[i];
                if (renderer == null)
                    continue;

                Bounds bounds = renderer.bounds;
                if (!SelectionPickContext.IsNearPickCursor(bounds) || !SelectionPickContext.IsInPickFrustum(bounds))
                    continue;

                if (!renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy || IsExcludedFromPick(renderer))
                    continue;

                Material[] materials = renderer.sharedMaterials;
                bool transparent = IsTransparent(materials);
                int submeshCount = renderer.sharedMesh != null
                    ? Mathf.Min(renderer.sharedMesh.subMeshCount, Mathf.Max(1, materials.Length))
                    : Mathf.Max(1, materials.Length);
                for (int submesh = 0; submesh < submeshCount; submesh++)
                {
                    // A secure airlock's leaves and frame share one skinned mesh: only the leaves' slots are clipped.
                    DoorwayClipShader.TryGetRows(submesh < materials.Length ? materials[submesh] : null,
                        out Vector4 row0, out Vector4 row1, out Vector4 row2);
                    buffer.Add(new SelectionPickContext.PickDraw
                    {
                        Mesh = null,
                        Matrix = Matrix4x4.identity,
                        Color = _selectionColor,
                        SubmeshIndex = submesh,
                        Transparent = transparent,
                        SkinnedRenderer = renderer,
                        ClipRow0 = row0,
                        ClipRow1 = row1,
                        ClipRow2 = row2,
                    });
                }
            }
        }

        /// <summary>
        /// Children with meshes were added or removed after the first pick (wall panelling rebuilt): gather them again
        /// on the next one, or the new pieces are drawn but never picked.
        /// </summary>
        public void RefreshPickRenderers()
        {
            _meshFilters.Clear();
            _meshRenderers.Clear();
            _skinnedRenderers.Clear();
            _pickCacheBuilt = false;
        }

        void EnsurePickCache()
        {
            if (_pickCacheBuilt)
                return;

            CachePickRenderers(gameObject, this);
            _pickCacheBuilt = true;
        }

        void CachePickRenderers(GameObject go, Selectable initial)
        {
            Selectable current = go.GetComponent<Selectable>();
            if (current != null && current != initial)
                return;

            SkinnedMeshRenderer skinned = go.GetComponent<SkinnedMeshRenderer>();
            if (skinned != null)
            {
                _skinnedRenderers.Add(skinned);
            }
            else
            {
                MeshFilter filter = go.GetComponent<MeshFilter>();
                MeshRenderer renderer = go.GetComponent<MeshRenderer>();
                if (filter != null && renderer != null)
                {
                    _meshFilters.Add(filter);
                    _meshRenderers.Add(renderer);
                }
            }

            foreach (Transform child in go.transform)
                CachePickRenderers(child.gameObject, initial);
        }

        static bool IsExcludedFromPick(Renderer renderer)
        {
            return (renderer.renderingLayerMask & SelectionRenderingLayers.ExcludeFromSelectionPick) != 0;
        }

        static bool IsTransparent(Material[] materials)
        {
            if (materials == null)
                return false;

            for (int i = 0; i < materials.Length; i++)
            {
                if (IsMaterialTransparent(materials[i]))
                    return true;
            }

            return false;
        }

        static bool IsMaterialTransparent(Material material)
        {
            return material != null && material.renderQueue >= (int)RenderQueue.Transparent;
        }
    }
}
