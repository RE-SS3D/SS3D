using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Turns target and item tokens into game objects. <see cref="CommandRegistry"/> takes it as a dependency
    /// so EditMode tests can bind arguments with a fake.
    /// </summary>
    public interface ICommandResolver
    {
        /// <summary>Resolve <c>me</c>, a ckey (case-sensitive) or <c>nearest</c>.</summary>
        bool TryResolveTarget(string token, CommandContext context, out CommandTarget target, out string error);

        /// <summary>
        /// Resolve an item by asset id or name, a body by its kind (<c>human</c>, <c>carp</c>), which wins, or a piece of
        /// furniture by its map editor name (<c>Janicart</c>).
        /// </summary>
        bool TryResolveItem(string token, out CommandItem item, out string error);
    }

    /// <summary>A resolved item prefab and the asset id to spawn it by, a kind of body, or a piece of furniture.</summary>
    public sealed class CommandItem
    {
        public CommandItem(string token, Item prefab, string assetId)
        {
            Token = token;
            Prefab = prefab;
            AssetId = assetId;
        }

        /// <summary>A body rather than an item: <paramref name="bodyKind"/> is an <see cref="Npc.EntityKinds"/> id.</summary>
        public CommandItem(string token, string bodyKind)
        {
            Token = token;
            BodyKind = bodyKind;
        }

        /// <summary>A piece of furniture, which stands on a tile, rather than an item.</summary>
        public CommandItem(string token, TileObjectSo furniture)
        {
            Token = token;
            Furniture = furniture;
        }

        public string Token { get; }

        /// <summary>The kind of body to spawn; null for anything else.</summary>
        public string BodyKind { get; }

        /// <summary>The furniture to stand on a tile; null for anything else.</summary>
        public TileObjectSo Furniture { get; }

        /// <summary>Null for a body or furniture, and in tests with a fake resolver.</summary>
        public Item Prefab { get; }

        public string AssetId { get; }
    }
}
