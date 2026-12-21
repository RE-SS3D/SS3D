#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Systems.Tile;
using SS3D.Utils;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// Client: a picture of each loose piece for the dispenser's menu, rendered once from the meshes it shows lying loose.
    /// Null where nothing can be drawn (a dedicated server, batch mode).
    /// </summary>
    public static class DisposalPieceIcons
    {
        private const int Size = 128;

        /// <summary>
        /// Flat pipes are told apart by their plan: from the usual corner a junction reads as a Y-junction. The trunk bends up,
        /// which only the corner shows.
        /// </summary>
        private static readonly Vector3 Overhead = new(0f, -1f, 0.25f);

        private static readonly Dictionary<DisposalPiece, Sprite> Cache = new();

        public static Sprite Get(DisposalPiece piece)
        {
            if (Cache.TryGetValue(piece, out Sprite cached) && cached != null)
            {
                return cached;
            }

            if (!UnityEngine.Application.isPlaying || UnityEngine.Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                || !TryGetPrefab(out DisposalConstruct prefab))
            {
                return null;
            }

            Texture2D texture = Render(prefab, piece);
            if (texture == null)
            {
                return null;
            }

            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
            sprite.name = $"DisposalPiece_{piece}";
            Cache[piece] = sprite;
            return sprite;
        }

        /// <summary>The picture itself, also in the editor. The caller owns the texture.</summary>
        public static Texture2D Render(DisposalConstruct prefab, DisposalPiece piece)
        {
            GameObject model = prefab.BuildModel(piece);
            if (model == null)
            {
                return null;
            }

            Vector3 direction = RuntimePreviewGenerator.PreviewDirection;
            if (DisposalPieces.IsPipe(piece) && piece != DisposalPiece.Trunk)
            {
                RuntimePreviewGenerator.PreviewDirection = Overhead;
            }

            try
            {
                return IconPreviewGenerator.Generate(model.transform, Size, Size);
            }
            finally
            {
                RuntimePreviewGenerator.PreviewDirection = direction;
                Object.DestroyImmediate(model);
            }
        }

        internal static bool TryGetPrefab(out DisposalConstruct prefab)
        {
            prefab = null;
            if (!SubSystems.TryGet(out TileSubSystem tiles)
                || tiles.GetAsset(DisposalConstruct.ItemName) is not GenericObjectSo asset
                || asset.PrefabAsset == null)
            {
                return false;
            }

            GameObject item = Assets.Get<GameObject>(AssetDatabases.Items, asset.PrefabAsset.Id);
            return item != null && item.TryGetComponent(out prefab);
        }
    }
}
