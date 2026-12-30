#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using Coimbra;
using SS3D.Attributes;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using SS3D.Rendering.URP;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile.FloorVisuals;
using UnityEngine;
using UnityEngine.Rendering;
using Actor = SS3D.Core.Behaviours.Actor;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Renders a coloured mesh outline for interaction feedback on a <see cref="Selectable"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InteractionOutlineView : Actor
    {
        public enum OutlineState
        {
            Hidden,
            Pending,
            Available,
            Unavailable,
            /// <summary>Open in the admin inspector; held by <see cref="SetInspected"/> over hover and pending.</summary>
            Inspected,
            /// <summary>Aimed at with a tool that would work on it (<see cref="IAimMarker"/>); shows with hover hints off too.</summary>
            AimReady,
            /// <summary>Aimed at with a tool that can do nothing to it; shows with hover hints off too.</summary>
            AimRefused,
        }

        /// <summary>Name of the child GameObjects that hold outline shells.</summary>
        public const string OutlineObjectName = "InteractionOutline";

        private static readonly HashSet<int> PendingSelectableIds = new();
        private static readonly Dictionary<int, InteractionOutlineView> PendingViews = new();

        private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        private static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
        /// <summary>Screen pixels; the shader extrudes the hull in clip space so this holds at any distance.</summary>
        private const float OutlineWidth = 2f;
        private static readonly Color PendingColor = new(0.55f, 0.85f, 1f, 1f);
        private static readonly Color AvailableColor = new(0.15f, 0.95f, 0.35f, 1f);
        private static readonly Color UnavailableColor = new(0.98f, 0.88f, 0.15f, 1f);
        private static readonly Color RefusedColor = new(1f, 0.15f, 0.1f, 1f);
        private static readonly Color InspectedColor = new(1f, 0.35f, 0.35f, 1f);
        private static InteractionOutlineView InspectedView;

        private static readonly int CullId = Shader.PropertyToID("_Cull");
        private static readonly int OffsetFactorId = Shader.PropertyToID("_OffsetFactor");
        private static readonly int OffsetUnitsId = Shader.PropertyToID("_OffsetUnits");
        private static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
        private static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");

        /// <summary>A mesh flatter than this (world metres) is a floor or plating: it gets the fill, not the hull.</summary>
        private const float FlatMeshHeight = 0.12f;
        private const float FillAlpha = 0.35f;

        private static Material OutlineMaterial;
        private static Material FillMaterial;

        private readonly List<OutlineEntry> _entries = new();
        private OutlineState _currentState = OutlineState.Hidden;
        private bool _built;

        private struct OutlineEntry
        {
            public Renderer Renderer;
            public MaterialPropertyBlock PropertyBlock;
            public bool Fill;

            /// <summary>The renderer the shell outlines, whose doorway box (an airlock leaf) the shell clips to.</summary>
            public Renderer Source;
        }

        public void SetState(OutlineState state)
        {
            // The admin inspector holds its outline: hover and pending can't repaint the thing it has open.
            if (InspectedView == this)
            {
                state = OutlineState.Inspected;
            }

            if (!HoverHints.Enabled && state is not (OutlineState.Inspected or OutlineState.AimReady or OutlineState.AimRefused))
            {
                // Hover hints are off (player setting): nothing draws but what a tool's aim marks, hover and pending alike. The driver keeps
                // evaluating, so gameplay that reads it (the construction ghost) behaves the same. Skip building
                // shells nobody will see.
                state = OutlineState.Hidden;
                if (!_built)
                {
                    return;
                }
            }

            if (!_built)
            {
                Build();
            }

            PruneDestroyedEntries();

            if (_entries.Count == 0)
            {
                _currentState = OutlineState.Hidden;
                return;
            }

            if (state == OutlineState.Hidden)
            {
                // Always force renderers off, even if _currentState already reads Hidden: external code
                // (e.g. Item.SetVisibility) can force-enable renderers without going through this view.
                _currentState = state;
                SetRenderersEnabled(false);
                return;
            }

            if (_currentState == state)
            {
                return;
            }

            _currentState = state;

            Color color = state switch
            {
                OutlineState.Pending => PendingColor,
                OutlineState.Available => AvailableColor,
                OutlineState.Unavailable => UnavailableColor,
                OutlineState.Inspected => InspectedColor,
                OutlineState.AimReady => AvailableColor,
                OutlineState.AimRefused => RefusedColor,
                _ => AvailableColor,
            };

            foreach (OutlineEntry entry in _entries)
            {
                if (entry.Renderer == null)
                {
                    continue;
                }

                entry.PropertyBlock.SetColor(OutlineColorId, entry.Fill ? new Color(color.r, color.g, color.b, FillAlpha) : color);

                // A leaf's shell ends at the doorway like the leaf. The shell draws the mesh's first slot, so that
                // slot's material holds the box; zero rows keep everything.
                DoorwayClipShader.TryGetRows(entry.Source != null ? entry.Source.sharedMaterial : null,
                    out Vector4 row0, out Vector4 row1, out Vector4 row2);
                DoorwayClipShader.SetRows(entry.PropertyBlock, row0, row1, row2);
                entry.Renderer.SetPropertyBlock(entry.PropertyBlock);
                entry.Renderer.enabled = true;
            }
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();

            int selectableId = GetComponent<Selectable>()?.GetInstanceID() ?? 0;
            if (selectableId != 0)
            {
                PendingSelectableIds.Remove(selectableId);
                PendingViews.Remove(selectableId);
            }

            foreach (OutlineEntry entry in _entries)
            {
                if (entry.Renderer != null)
                {
                    entry.Renderer.gameObject.Dispose(true);
                }
            }

            _entries.Clear();
        }

        /// <summary>
        /// Outline shells own their own <see cref="Renderer.enabled"/> state. Bulk renderer toggles
        /// (map editor show-all, layer dimming, item visibility) must skip them, or every object that
        /// was ever hovered keeps a visible outline.
        /// </summary>
        public static bool IsOutlineRenderer(Renderer renderer) =>
            renderer != null && renderer.transform.name == OutlineObjectName;

        /// <summary>
        /// Removes every outline shell under <paramref name="root"/>, a throwaway preview clone, so none shows in the icon it is
        /// rendered for. Must DestroyImmediate: Coimbra Dispose → Destroy is end-of-frame, but the preview camera renders in this
        /// frame while hover shells are still enabled.
        /// </summary>
        public static void DestroyShells(Transform root)
        {
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                Transform child = root.GetChild(i);
                if (child.name == OutlineObjectName)
                {
                    UnityEngine.Object.DestroyImmediate(child.gameObject);
                    continue;
                }

                DestroyShells(child);
            }
        }

        /// <summary>
        /// Holds the admin inspector's outline on <paramref name="selectable"/> (Decision 9), whatever hover does, until
        /// another selectable or null replaces it. Shows with hover hints off too.
        /// </summary>
        public static void SetInspected(Selectable selectable)
        {
            InteractionOutlineView next = selectable != null ? GetOrCreate(selectable) : null;
            if (InspectedView == next)
            {
                return;
            }

            InteractionOutlineView previous = InspectedView;
            InspectedView = next;
            if (previous)
            {
                previous.SetState(OutlineState.Hidden);
            }

            if (next)
            {
                next.SetState(OutlineState.Inspected);
            }
        }

        [SessionReset(StateScope.Session, ResetExpect.Clears, Reason = "the view under inspection belongs to the session")]
        private static int ResetInspected()
        {
            int found = InspectedView != null ? 1 : 0;
            InspectedView = null;
            return found;
        }

        public static bool IsPending(Selectable selectable)
        {
            return selectable != null && PendingSelectableIds.Contains(selectable.GetInstanceID());
        }

        public static void TryBeginPending(IInteraction interaction, InteractionEvent interactionEvent)
        {
            if (interaction is IDelayedInteraction)
            {
                return;
            }

            if (!TryGetSelectable(interactionEvent, out Selectable selectable))
            {
                return;
            }

            InteractionOutlineView view = GetOrCreate(selectable);
            int selectableId = selectable.GetInstanceID();
            PendingSelectableIds.Add(selectableId);
            PendingViews[selectableId] = view;
            view.SetState(OutlineState.Pending);
        }

        public static void ClearPendingExcept(Selectable hovered)
        {
            int hoveredId = hovered != null ? hovered.GetInstanceID() : 0;

            foreach (int selectableId in new List<int>(PendingSelectableIds))
            {
                if (selectableId == hoveredId)
                {
                    continue;
                }

                ClearPendingView(selectableId);
            }
        }

        public static void ClearPending()
        {
            foreach (int selectableId in new List<int>(PendingSelectableIds))
            {
                ClearPendingView(selectableId);
            }

            PendingSelectableIds.Clear();
            PendingViews.Clear();
        }

        private static void ClearPendingView(int selectableId)
        {
            if (PendingViews.TryGetValue(selectableId, out InteractionOutlineView view) && view != null)
            {
                view.SetState(OutlineState.Hidden);
            }

            PendingSelectableIds.Remove(selectableId);
            PendingViews.Remove(selectableId);
        }

        public static InteractionOutlineView GetOrCreate(Selectable selectable)
        {
            if (!selectable.TryGetComponent(out InteractionOutlineView outlineView))
            {
                outlineView = selectable.gameObject.AddComponent<InteractionOutlineView>();
            }

            return outlineView;
        }

        private static bool TryGetSelectable(InteractionEvent interactionEvent, out Selectable selectable)
        {
            selectable = null;

            if (interactionEvent?.Target is not IGameObjectProvider provider)
            {
                return false;
            }

            selectable = provider.GameObject.GetComponentInParent<Selectable>();
            return selectable != null;
        }

        private void Build()
        {
            EnsureMaterial();
            CollectOutlineRenderers(transform, GetComponent<Selectable>());
            _built = true;
        }

        private static void EnsureMaterial()
        {
            if (OutlineMaterial != null)
            {
                return;
            }

            // Must stay in GraphicsSettings Always Included Shaders — no prefab/material
            // reference pulls this into player builds, and Shader.Find then returns null.
            Shader shader = Shader.Find("Custom/InteractionOutline");
            if (shader == null)
            {
                Log.Warning(
                    typeof(InteractionOutlineView),
                    "Custom/InteractionOutline missing from the player (stripped). Add it to Always Included Shaders.",
                    Logs.Important);
                return;
            }

            OutlineMaterial = new Material(shader)
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            OutlineMaterial.SetFloat(OutlineWidthId, OutlineWidth);

            // Same shader, so no second Always Included entry: a flat tile's normals face the camera and a
            // hull draws nothing, so it gets a translucent tint drawn just in front of its own surface.
            FillMaterial = new Material(shader)
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            FillMaterial.SetFloat(OutlineWidthId, 0f);
            FillMaterial.SetFloat(CullId, (float)CullMode.Back);
            FillMaterial.SetFloat(OffsetFactorId, -1f);
            FillMaterial.SetFloat(OffsetUnitsId, -1f);
            FillMaterial.SetFloat(SrcBlendId, (float)BlendMode.SrcAlpha);
            FillMaterial.SetFloat(DstBlendId, (float)BlendMode.OneMinusSrcAlpha);
        }

        private void CollectOutlineRenderers(Transform root, Selectable ownerSelectable)
        {
            if (OutlineMaterial == null)
            {
                return;
            }

            if (root.name == OutlineObjectName || root.TryGetComponent(out FloorInsetLid _))
            {
                return;
            }

            Selectable nestedSelectable = root.GetComponent<Selectable>();
            if (nestedSelectable != null && nestedSelectable != ownerSelectable)
            {
                return;
            }

            MeshRenderer meshRenderer = root.GetComponent<MeshRenderer>();
            if (meshRenderer != null)
            {
                TryAddMeshOutline(meshRenderer);
            }

            SkinnedMeshRenderer skinnedMeshRenderer = root.GetComponent<SkinnedMeshRenderer>();
            if (skinnedMeshRenderer != null)
            {
                TryAddSkinnedOutline(skinnedMeshRenderer);
            }

            for (int i = 0; i < root.childCount; i++)
            {
                CollectOutlineRenderers(root.GetChild(i), ownerSelectable);
            }
        }

        private void TryAddMeshOutline(MeshRenderer source)
        {
            // What can't be picked isn't outlined: the goods behind a vending machine's glass.
            MeshFilter meshFilter = source.GetComponent<MeshFilter>();
            if (meshFilter == null || meshFilter.sharedMesh == null
                || (source.renderingLayerMask & SelectionRenderingLayers.ExcludeFromSelectionPick) != 0)
            {
                return;
            }

            GameObject outlineObject = new(OutlineObjectName);
            outlineObject.transform.SetParent(source.transform, false);
            outlineObject.layer = source.gameObject.layer;

            MeshFilter outlineFilter = outlineObject.AddComponent<MeshFilter>();
            outlineFilter.sharedMesh = meshFilter.sharedMesh;

            bool fill = source.bounds.size.y < FlatMeshHeight;
            MeshRenderer outlineRenderer = outlineObject.AddComponent<MeshRenderer>();
            outlineRenderer.sharedMaterial = fill ? FillMaterial : OutlineMaterial;
            outlineRenderer.shadowCastingMode = ShadowCastingMode.Off;
            outlineRenderer.receiveShadows = false;
            outlineRenderer.renderingLayerMask = SelectionRenderingLayers.ExcludeFromSelectionPick;
            outlineRenderer.enabled = false;

            _entries.Add(new OutlineEntry
            {
                Renderer = outlineRenderer,
                PropertyBlock = new MaterialPropertyBlock(),
                Fill = fill,
                Source = source,
            });
        }

        private void TryAddSkinnedOutline(SkinnedMeshRenderer source)
        {
            if (source.sharedMesh == null)
            {
                return;
            }

            GameObject outlineObject = new(OutlineObjectName);
            outlineObject.transform.SetParent(source.transform, false);
            outlineObject.layer = source.gameObject.layer;

            SkinnedMeshRenderer outlineRenderer = outlineObject.AddComponent<SkinnedMeshRenderer>();
            outlineRenderer.sharedMesh = source.sharedMesh;
            outlineRenderer.sharedMaterials = new[] { OutlineMaterial };
            outlineRenderer.bones = source.bones;
            outlineRenderer.rootBone = source.rootBone;
            outlineRenderer.shadowCastingMode = ShadowCastingMode.Off;
            outlineRenderer.receiveShadows = false;
            outlineRenderer.renderingLayerMask = SelectionRenderingLayers.ExcludeFromSelectionPick;
            outlineRenderer.enabled = false;

            _entries.Add(new OutlineEntry
            {
                Renderer = outlineRenderer,
                PropertyBlock = new MaterialPropertyBlock(),
                Source = source,
            });
        }

        private void SetRenderersEnabled(bool enabled)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Renderer renderer = _entries[i].Renderer;
                if (renderer == null)
                {
                    _entries.RemoveAt(i);
                    continue;
                }

                renderer.enabled = enabled;
            }
        }

        /// <summary>
        /// Outline MeshRenderers are parented under source meshes. Structural destruction can wipe
        /// those children while this view (on the Selectable) still lives — drop stale refs.
        /// </summary>
        private void PruneDestroyedEntries()
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (_entries[i].Renderer == null)
                {
                    _entries.RemoveAt(i);
                }
            }
        }
    }
}
