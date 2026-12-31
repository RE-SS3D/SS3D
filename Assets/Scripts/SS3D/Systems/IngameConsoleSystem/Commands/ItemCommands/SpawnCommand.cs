using System;
using System.Collections.Generic;
using System.Globalization;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Npc;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.IngameConsoleSystem.Commands.ItemCommands
{
    /// <summary>
    /// Spawns an item at the caller's feet or into their selected hand, which scenarios use to arm a body; people, creatures
    /// and bots in front of them (<see cref="EntityKinds"/>); or furniture on a free tile beside them, as a janicart is no item.
    /// </summary>
    public class SpawnCommand : Command
    {
        private const string Feet = "feet";
        private const string Hand = "hand";
        private const string What = "item|body";
        private const string Where = "feet|hand|count";
        private const float BodyDistance = 2f;

        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Item(What),
            P.Text(Where).Default(Feet).Suggest((_, before) => TakesPlace(before) ? Places : Array.Empty<CommandValue>()),
        };

        private static readonly IReadOnlyList<CommandValue> Places = new CommandValue[]
        {
            new(Feet, "on the floor (default)", "arrow"),
            new(Hand, "in your selected hand", "hand"),
        };

        public override string Name => "spawn";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Spawn an item at your feet or in your empty selected hand (a two-handed rifle needs both), or bodies or furniture in front of you: human, carp, Janicart...";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "carp 3";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            Entity entity = context.CallerEntity;
            if (entity == null)
            {
                return CommandResult.Error("you have no body to spawn next to");
            }

            CommandItem item = args.Item(What);
            string where = args.Text(Where);
            if (item.BodyKind != null)
            {
                return SpawnBodies(entity, item.BodyKind, args.WasSupplied(Where) ? where : "1");
            }

            if (item.Furniture != null)
            {
                return args.WasSupplied(Where)
                    ? CommandResult.Error($"{item.Furniture.NameString} is furniture: it stands on the tile in front of you, one at a time")
                    : StandFurniture(entity, item.Furniture);
            }

            bool inHand = string.Equals(where, Hand, StringComparison.OrdinalIgnoreCase);
            if (!inHand && !string.Equals(where, Feet, StringComparison.OrdinalIgnoreCase))
            {
                return CommandResult.Error($"an item goes to your {Feet} or {Hand}, not '{where}'");
            }

            if (SuitBoundItem.IsBound(item.Prefab))
            {
                return CommandResult.Error($"{item.Prefab.Name} is part of a suit and cannot be spawned on its own");
            }

            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();

            if (inHand)
            {
                HumanInventory inventory = entity.GetComponentInParent<HumanInventory>();
                Hands hands = inventory != null ? inventory.Hands : null;
                Hand selected = hands != null ? hands.SelectedHand : null;
                if (selected == null)
                {
                    return CommandResult.Error("you have no hands");
                }

                // The selected hand may refuse it (full, or resting on a gun held with both hands), and the item would stay
                // where it spawned, at the origin. Ask the way a pickup does.
                if (!TwoHandedWeaponRules.TryResolveHandForItem(hands, item.Prefab, selected, out Hand hand))
                {
                    return CommandResult.Error("your selected hand is not empty");
                }

                Item spawned = items.SpawnItemInContainer(item.Prefab.GameObject, hand.Container);
                return spawned != null
                    ? CommandResult.Success($"item {spawned.Name} spawned in hand")
                    : CommandResult.Error($"{item.Prefab.Name} does not fit in your hand");
            }

            Vector3 position = entity.transform.position;
            items.SpawnItemAtRest(item.AssetId, position, entity.transform.eulerAngles.y);
            return CommandResult.Success($"item {item.Prefab.Name} spawned at {position}");
        }

        /// <summary>An item does. Bodies take a count there, and furniture nothing.</summary>
        private static bool TakesPlace(IReadOnlyList<string> before) =>
            before.Count == 0 || (!EntityKinds.TryFind(before[0], out string _) && !CommandResolver.IsFurniture(before[0]));

        /// <summary>Stands <paramref name="tile"/> on the tile <paramref name="caller"/> faces, or a free one beside them, on the grid they are on.</summary>
        private static CommandResult StandFurniture(Entity caller, TileObjectSo tile)
        {
            TileMap map = TileMaps.MapWithId(TileMaps.TileUnder(caller.transform.position).MapId);
            if (map == null)
            {
                return CommandResult.Error("no map is loaded");
            }

            Vector3 feet = map.Frame.ToMap(caller.transform.position);
            Vector3 ahead = map.Frame.ToMap(caller.transform.position + caller.transform.forward) - feet;
            Direction facing = FreeTile.Facing(map.Frame.HeadingToMap(caller.transform.eulerAngles.y), out float _);
            if (!CarryRules.TryFindBeside(map, tile, feet, ahead, facing, out Vector2Int beside)
                || !SubSystems.Get<TileSubSystem>().Construction.On(map.MapId).TryPlaceTile(tile, new Vector3(beside.x, 0f, beside.y), facing, replaceExisting: false).Success)
            {
                return CommandResult.Error($"no free tile beside you for {tile.NameString}");
            }

            return CommandResult.Success($"{tile.NameString} stands at {map.Frame.ToWorld(new Vector3(beside.x, 0f, beside.y))}");
        }

        /// <summary>Spawns bodies on open tiles in front of <paramref name="caller"/>, turned to face them.</summary>
        internal static CommandResult SpawnBodies(Entity caller, string kind, string count)
        {
            if (!int.TryParse(count, NumberStyles.Integer, CultureInfo.InvariantCulture, out int wanted)
                || wanted < 1 || wanted > EntityKinds.MaxPerCall)
            {
                return CommandResult.Error($"count must be 1 to {EntityKinds.MaxPerCall}, got '{count}'");
            }

            Vector3 ahead = Vector3.ProjectOnPlane(caller.transform.forward, Vector3.up);
            ahead = ahead.sqrMagnitude > 0.0001f ? ahead.normalized : Vector3.forward;
            Vector3 spot = caller.transform.position + (ahead * BodyDistance);
            int spawned = EntityKinds.ServerSpawnNear(kind, spot, Quaternion.LookRotation(-ahead, Vector3.up), wanted, out string refusal);
            return spawned > 0
                ? CommandResult.Success($"spawned {spawned} {EntityKinds.NameOf(kind)} near {spot}")
                : CommandResult.Error(refusal);
        }
    }
}
