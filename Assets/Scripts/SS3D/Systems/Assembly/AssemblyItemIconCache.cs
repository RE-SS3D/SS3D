#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Systems.Tile;
using SS3D.Utils;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Client-side cache of rendered preview sprites for buildable/craftable assembly assets so leaf radial
    /// petals display the actual item or furniture object icon beside its name. Returns null safely on
    /// dedicated servers, headless batchmode, or EditMode.
    /// </summary>
    public static class AssemblyItemIconCache
    {
        private const int IconSize = 128;

        private static readonly Dictionary<string, Sprite> Cache = new(StringComparer.Ordinal);
        private static readonly HashSet<string> Failed = new(StringComparer.Ordinal);

        public static Sprite GetOrCreate(string assetName)
        {
#if UNITY_SERVER
            return null;
#else
            if (string.IsNullOrEmpty(assetName)
                || !UnityEngine.Application.isPlaying
                || UnityEngine.Application.isBatchMode
                || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return null;
            }

            if (Cache.TryGetValue(assetName, out Sprite cached) && cached != null)
            {
                return cached;
            }

            if (Failed.Contains(assetName))
            {
                return null;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.GetAsset(assetName) is not GenericObjectSo asset)
            {
                return null;
            }

            if (asset.icon != null)
            {
                Cache[assetName] = asset.icon;
                return asset.icon;
            }

            if (asset.PrefabAsset == null || string.IsNullOrEmpty(asset.PrefabAsset.Id))
            {
                Failed.Add(assetName);
                return null;
            }

            GameObject prefab = Assets.Get<GameObject>(AssetDatabases.Items, asset.PrefabAsset.Id);
            if (prefab == null)
            {
                return null;
            }

            Texture2D texture = IconPreviewGenerator.Generate(prefab.transform, IconSize, IconSize, shouldCloneModel: true);
            if (texture == null)
            {
                Failed.Add(assetName);
                return null;
            }

            Sprite sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                100f);
            sprite.name = $"AssemblyPreview_{assetName}";
            Cache[assetName] = sprite;
            return sprite;
#endif
        }

        public static void Clear()
        {
            Cache.Clear();
            Failed.Clear();
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Clear();
            return 0;
        }
    }
}
