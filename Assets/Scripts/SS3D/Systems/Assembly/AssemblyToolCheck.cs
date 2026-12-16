using System;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Lightweight snapshot of the item held in the actor's selected hand, used by pure recipe checks
    /// so EditMode tests run without scene items.
    /// </summary>
    public readonly struct AssemblyInputInfo
    {
        public readonly string AssetName;
        public readonly int Count;
        public readonly AssemblyToolKind Tool;
        public readonly bool IsFloorTile;

        public AssemblyInputInfo(string assetName, int count = 1, AssemblyToolKind tool = AssemblyToolKind.None, bool isFloorTile = false)
        {
            AssetName = assetName;
            Count = count;
            Tool = tool;
            IsFloorTile = isFloorTile || AssemblyToolCheck.IsFloorTileAsset(assetName);
        }

        public bool IsEmpty => string.IsNullOrEmpty(AssetName) && Tool == AssemblyToolKind.None;

        public static AssemblyInputInfo Empty => default;
    }

    /// <summary>
    /// One shared tool and held-item resolver for assembly steps: reads the actor's selected hand so
    /// verbs work identically from world clicks and from the inventory HUD radial (decision 21).
    /// </summary>
    public static class AssemblyToolCheck
    {
        /// <summary>Resolves the hand executing <paramref name="interactionEvent"/>.</summary>
        public static Hand GetActingHand(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Source == null)
            {
                return null;
            }

            if (interactionEvent.Source is Hand directHand)
            {
                return directHand;
            }

            if (interactionEvent.Source.GetRootSource() is Hand rootHand)
            {
                return rootHand;
            }

            Hands hands = interactionEvent.Source.GetActorComponent<Hands>();
            return hands != null ? hands.SelectedHand : null;
        }

        /// <summary>
        /// The item held in the actor's selected hand. Works both when the world pipeline sets
        /// <c>Source</c> to the held <see cref="Item"/> and when the HUD radial sets <c>Source</c> to the <see cref="Hand"/>.
        /// </summary>
        public static Item GetHeldItem(InteractionEvent interactionEvent)
        {
            Hand hand = GetActingHand(interactionEvent);
            if (hand != null)
            {
                return hand.ItemInHand;
            }

            return interactionEvent?.Source as Item;
        }

        /// <summary>True when either hand of the acting body holds <paramref name="targetItem"/> (decision 20).</summary>
        public static bool IsItemInActorHands(IInteractionSource source, Item targetItem)
        {
            if (source == null || targetItem == null)
            {
                return false;
            }

            Hands hands = source.GetActorComponent<Hands>();
            if (hands == null && source is Hand directHand)
            {
                hands = directHand.GetComponentInParent<Hands>();
            }

            if (hands == null)
            {
                return false;
            }

            foreach (Hand candidate in hands.PlayerHands)
            {
                if (candidate != null && candidate.ItemInHand == targetItem)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Optional hook registered by <c>ConstructionFloorTiles</c> to recognize every floor tile item.</summary>
        public static Func<string, bool> FloorTileAssetMatcher;

        /// <summary>Optional hook registered by <c>ConstructionFloorTiles</c> to map a pryable floor turf name to its loose floor tile item.</summary>
        public static Func<string, string> FloorTileItemForTurfResolver;

        /// <summary>Returns the loose floor tile item name for a pryable floor turf, or null when non-pryable.</summary>
        public static string ResolveFloorTileItemForTurf(string turfName)
        {
            if (string.IsNullOrEmpty(turfName) || FloorTileItemForTurfResolver == null)
            {
                return null;
            }

            return FloorTileItemForTurfResolver(turfName);
        }

        /// <summary>True when <paramref name="assetName"/> is a floor tile stack item.</summary>
        public static bool IsFloorTileAsset(string assetName)
        {
            if (string.IsNullOrEmpty(assetName))
            {
                return false;
            }

            return FloorTileAssetMatcher != null
                ? FloorTileAssetMatcher(assetName)
                : assetName.StartsWith(AssemblyNames.FloorTileItem, StringComparison.Ordinal);
        }

        /// <summary>Matches a held item against <paramref name="tool"/> (decision 21).</summary>
        public static bool MatchesTool(Item item, AssemblyToolKind tool)
        {
            if (item == null || tool == AssemblyToolKind.None)
            {
                return false;
            }

            return tool switch
            {
                AssemblyToolKind.Welder => HasAssetId(item, Items.Welder),
                AssemblyToolKind.Crowbar => HasAssetId(item, Items.Crowbar),
                AssemblyToolKind.Screwdriver => HasAssetId(item, Items.ScrewdriverBlue),
                AssemblyToolKind.Wirecutters => HasAssetId(item, Items.Wirecutters),
                AssemblyToolKind.Wrench => HasAssetId(item, Items.Wrench),
                AssemblyToolKind.Hatchet => HasAssetId(item, Items.Hatchet),
                _ => false,
            };
        }

        /// <summary>The <see cref="AssemblyToolKind"/> this item satisfies, or <see cref="AssemblyToolKind.None"/>.</summary>
        public static AssemblyToolKind GetToolKind(Item item)
        {
            if (item == null)
            {
                return AssemblyToolKind.None;
            }

            if (HasAssetId(item, Items.Welder))
            {
                return AssemblyToolKind.Welder;
            }

            if (HasAssetId(item, Items.Crowbar))
            {
                return AssemblyToolKind.Crowbar;
            }

            if (HasAssetId(item, Items.ScrewdriverBlue))
            {
                return AssemblyToolKind.Screwdriver;
            }

            if (HasAssetId(item, Items.Wirecutters))
            {
                return AssemblyToolKind.Wirecutters;
            }

            if (HasAssetId(item, Items.Wrench))
            {
                return AssemblyToolKind.Wrench;
            }

            if (HasAssetId(item, Items.Hatchet))
            {
                return AssemblyToolKind.Hatchet;
            }

            return AssemblyToolKind.None;
        }

        /// <summary>
        /// Resolves an item's catalog name (<c>GenericObjectSo.NameString</c>) from <see cref="TileSubSystem"/>,
        /// falling back to the asset reference or GameObject name when the subsystem is unavailable.
        /// </summary>
        public static string ResolveAssetName(Item item)
        {
            if (item == null)
            {
                return string.Empty;
            }

            if (item.Asset != null && UnityEngine.Application.isPlaying && SubSystems.TryGet(out TileSubSystem tiles))
            {
                GenericObjectSo asset = tiles.GetAsset(item.Asset);
                if (asset != null && !string.IsNullOrEmpty(asset.NameString))
                {
                    return asset.NameString;
                }
            }

            if (item.Asset != null && !string.IsNullOrEmpty(item.Asset.name))
            {
                return item.Asset.name;
            }

            string objectName = item.gameObject.name;
            const string cloneSuffix = "(Clone)";
            return objectName.EndsWith(cloneSuffix, StringComparison.Ordinal)
                ? objectName[..^cloneSuffix.Length].TrimEnd()
                : objectName;
        }

        /// <summary>Snapshots a held <see cref="Item"/> for recipe evaluation.</summary>
        public static AssemblyInputInfo Describe(Item item)
        {
            if (item == null)
            {
                return AssemblyInputInfo.Empty;
            }

            return new AssemblyInputInfo(ResolveAssetName(item), Math.Max(1, item.StackCount), GetToolKind(item));
        }

        private static bool HasAssetId(Item item, string assetId) =>
            item.Asset != null && string.Equals(item.Asset.Id, assetId, StringComparison.Ordinal);
    }
}
