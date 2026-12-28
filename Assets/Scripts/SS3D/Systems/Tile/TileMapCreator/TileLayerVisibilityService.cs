#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Core;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.MapEditor;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Tile.TileMapCreator
{
    /// <summary>
    /// Client-only layer visibility for the tilemap build menu. Dims layer groups locally without networking.
    /// </summary>
    public static class TileLayerVisibilityService
    {
        private const float DimmedAlpha = 0.05f;
        private const string DimShaderPath = "MapEditor/XRayDim";
        private static readonly int XRayDimId = Shader.PropertyToID("_XRayDim");

        private static readonly Dictionary<TileLayerCategory, bool> GroupVisibility = new();
        private static readonly Dictionary<Renderer, List<Material>> OriginalMaterials = new();

        private static Material DimMaterial;
        private static bool _isActive;

        public static bool IsActive => _isActive;

        public static void Activate()
        {
            if (_isActive)
                return;

            _isActive = true;
            EnsureDefaultVisibility();
            ApplyAllGroups();
        }

        public static void Deactivate()
        {
            if (!_isActive)
                return;

            RestoreAll();
            _isActive = false;
        }

        public static bool IsGroupVisible(TileLayerCategory category) =>
            GroupVisibility.TryGetValue(category, out bool visible) ? visible : category is not (TileLayerCategory.Areas or TileLayerCategory.Scripts);

        public static void SetGroupVisible(TileLayerCategory category, bool visible)
        {
            GroupVisibility[category] = visible;

            if (!_isActive)
                return;

            ApplyGroup(category);
        }

        public static void ResetGroupDefaults()
        {
            GroupVisibility.Clear();
            EnsureDefaultVisibility();
        }

        public static void TryApplyPlacedTileObject(PlacedTileObject placedObject)
        {
            if (!_isActive || placedObject == null)
                return;

            if (!TileLayerCategoryMapping.TryGetCategoryForLayer(placedObject.Layer, out TileLayerCategory category))
                return;

            ApplyToRenderers(placedObject.gameObject, IsGroupVisible(category));
        }

        public static void TryApplyPlacedItem(PlacedItemObject placedItem)
        {
            if (!_isActive || placedItem == null)
                return;

            ApplyToRenderers(placedItem.gameObject, IsGroupVisible(TileLayerCategory.Items));
        }

        /// <summary>A renderer's own materials, whether or not it is dimmed now.</summary>
        public static void GetMaterials(Renderer renderer, List<Material> materials)
        {
            if (!OriginalMaterials.TryGetValue(renderer, out List<Material> originals))
            {
                renderer.GetSharedMaterials(materials);
                return;
            }

            materials.Clear();
            materials.AddRange(originals);
        }

        /// <summary>Gives a renderer other materials of its own, however many. A dimmed one stays dimmed and shows them once it is back.</summary>
        public static void SetMaterials(Renderer renderer, List<Material> materials)
        {
            if (OriginalMaterials.TryGetValue(renderer, out List<Material> originals))
            {
                originals.Clear();
                originals.AddRange(materials);
                return;
            }

            renderer.SetSharedMaterials(materials);
        }

        private static void EnsureDefaultVisibility()
        {
            foreach (TileLayerCategory category in TileLayerCategoryMapping.AllCategories)
                GroupVisibility[category] = category is not (TileLayerCategory.Areas or TileLayerCategory.Scripts);
        }

        private static void ApplyAllGroups()
        {
            foreach (TileLayerCategory category in TileLayerCategoryMapping.AllCategories)
                ApplyGroup(category);
        }

        private static void ApplyGroup(TileLayerCategory category)
        {
            if (category == TileLayerCategory.Areas) return; // Authoring overlay owns rendering.
            bool visible = IsGroupVisible(category);

            if (TileLayerCategoryMapping.IsItemsCategory(category))
            {
                ApplyItems(visible);
                return;
            }

            if (TileLayerCategoryMapping.IsScriptsCategory(category))
            {
                MapMarkerEditorView.SetScriptsLayerVisible(visible);
                return;
            }

            if (TileLayerCategoryMapping.IsFloorDecalsCategory(category))
                return;

            TileSubSystem tileSystem = SubSystems.Get<TileSubSystem>();
            TileMap map = tileSystem?.CurrentMap;
            if (map == null)
                return;

            IReadOnlyList<TileLayer> layers = TileLayerCategoryMapping.GetLayers(category);
            foreach (TileChunk chunk in map.GetAllChunks())
            {
                foreach (PlacedTileObject placedObject in chunk.GetAllTilePlacedObjects())
                {
                    if (!ContainsLayer(layers, placedObject.Layer))
                        continue;

                    ApplyToRenderers(placedObject.gameObject, visible);
                }
            }
        }

        private static void ApplyItems(bool visible)
        {
            TileSubSystem tileSystem = SubSystems.Get<TileSubSystem>();
            TileMap map = tileSystem?.CurrentMap;
            if (map == null)
                return;

            foreach (PlacedItemObject placedItem in map.PlacedItems)
            {
                // A despawned item reads as null; touching .gameObject on it throws.
                if (placedItem != null)
                    ApplyToRenderers(placedItem.gameObject, visible);
            }

            // Pure clients never track PlacedItems (PlacedItemObject is added server-side at runtime,
            // so it is not networked). Fall back to every loose world item.
            if (FishNet.InstanceFinder.IsServerStarted)
                return;

            foreach (Item item in SceneRegistry<Item>.All)
            {
                if (!item.IsInContainer())
                    ApplyToRenderers(item.gameObject, visible);
            }
        }

        private static void ApplyToRenderers(GameObject root, bool visible)
        {
            if (root == null)
                return;

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || SS3D.Systems.Interactions.InteractionOutlineView.IsOutlineRenderer(renderer))
                    continue;

                if (visible)
                    RestoreRenderer(renderer);
                else
                    DimRenderer(renderer);
            }
        }

        private static void DimRenderer(Renderer renderer)
        {
            if (!OriginalMaterials.ContainsKey(renderer))
                OriginalMaterials[renderer] = new List<Material>(renderer.sharedMaterials);

            Material dimMaterial = GetDimMaterial();
            Material[] dimmed = new Material[renderer.sharedMaterials.Length];
            for (int i = 0; i < dimmed.Length; i++)
                dimmed[i] = dimMaterial;

            renderer.sharedMaterials = dimmed;
        }

        private static void RestoreRenderer(Renderer renderer)
        {
            if (!OriginalMaterials.TryGetValue(renderer, out List<Material> originals))
                return;

            renderer.SetSharedMaterials(originals);
            OriginalMaterials.Remove(renderer);
        }

        private static void RestoreAll()
        {
            foreach (KeyValuePair<Renderer, List<Material>> pair in OriginalMaterials)
            {
                if (pair.Key != null)
                    pair.Key.SetSharedMaterials(pair.Value);
            }

            OriginalMaterials.Clear();
        }

        private static Material GetDimMaterial()
        {
            if (DimMaterial != null)
                return DimMaterial;

            // Its own shader: Unlit's _BaseColor is overridden by the property blocks of door lights and panel indicators,
            // which drew those pieces solid black through the x-ray.
            Shader own = Resources.Load<Shader>(DimShaderPath);
            Shader shader = own != null ? own : Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");

            DimMaterial = new Material(shader)
            {
                hideFlags = HideFlags.HideAndDontSave,
            };

            if (own != null)
            {
                DimMaterial.SetColor(XRayDimId, new Color(0.85f, 0.85f, 0.85f, DimmedAlpha));
                DimMaterial.renderQueue = (int)RenderQueue.Transparent;
            }
            else if (shader.name.Contains("Universal"))
            {
                DimMaterial.SetFloat("_Surface", 1f);
                DimMaterial.SetFloat("_Blend", 0f);
                DimMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                DimMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                DimMaterial.SetFloat("_ZWrite", 0f);
                DimMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                DimMaterial.renderQueue = (int)RenderQueue.Transparent;
                DimMaterial.SetColor("_BaseColor", new Color(0.85f, 0.85f, 0.85f, DimmedAlpha));
            }
            else
            {
                DimMaterial.color = new Color(1f, 1f, 1f, DimmedAlpha);
            }

            return DimMaterial;
        }

        private static bool ContainsLayer(IReadOnlyList<TileLayer> layers, TileLayer layer)
        {
            for (int i = 0; i < layers.Count; i++)
            {
                if (layers[i] == layer)
                    return true;
            }

            return false;
        }
    }
}
