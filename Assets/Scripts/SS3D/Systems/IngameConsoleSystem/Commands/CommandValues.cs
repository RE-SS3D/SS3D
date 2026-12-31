using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Permissions;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Npc;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Where the console's suggestions come from, as <see cref="CommandValueSource"/>s: what this client knows. Each is empty
    /// before its system is up.
    /// </summary>
    public static class CommandValues
    {
        /// <summary>What <see cref="CommandResolver"/> takes as a target: you, the nearest person, players, creatures.</summary>
        public static IEnumerable<CommandValue> Targets(ServerRoleTypes role)
        {
            yield return new CommandValue(CommandResolver.MeToken, "you", "user");
            yield return new CommandValue(CommandResolver.NearestToken, $"the closest person within {CommandResolver.NearestRange:0} m", "target");
            foreach (CommandValue player in Players(role))
            {
                yield return player;
            }

            foreach ((string id, string name) in EntityKinds.All())
            {
                if (id != EntityKinds.Person)
                {
                    yield return new CommandValue(id, $"the closest {name.ToLowerInvariant()} within {CommandResolver.CreatureRange:0} m", "creature");
                }
            }
        }

        /// <summary>Everyone online by ckey. Only an admin is told who plays which character: it would give people away.</summary>
        public static IEnumerable<CommandValue> Players(ServerRoleTypes role)
        {
            if (!SubSystems.TryGet(out PlayerSubSystem players))
            {
                return Enumerable.Empty<CommandValue>();
            }

            EntitySubSystem entities = role >= ServerRoleTypes.Administrator && SubSystems.TryGet(out EntitySubSystem found) ? found : null;
            return players.OnlinePlayers
                .Where(player => !string.IsNullOrEmpty(player.Ckey))
                .OrderBy(player => player.Ckey, StringComparer.OrdinalIgnoreCase)
                .Select(player => new CommandValue(player.Ckey, entities != null ? CharacterOf(entities.GetSpawnedEntity(player)) : null, "users"))
                .ToList();
        }

        /// <summary>
        /// What <see cref="CommandResolver.TryResolveItem"/> takes: kinds of bodies, items by prefab name, then furniture. Not
        /// the parts of a suit, which are never on their own.
        /// </summary>
        public static IEnumerable<CommandValue> Items(ServerRoleTypes role)
        {
            List<CommandValue> values = EntityKinds.All().Select(kind => new CommandValue(kind.Id, kind.Name + ", a body", "creature")).ToList();
            AssetDatabase database = Assets.GetDatabase(AssetDatabases.Items);
            if (database?.Assets == null)
            {
                return values;
            }

            List<CommandValue> items = new();
            foreach (UnityEngine.Object asset in database.Assets.Values)
            {
                Item item = asset switch
                {
                    Item direct => direct,
                    GameObject prefab => prefab.GetComponent<Item>(),
                    _ => null,
                };

                if (item != null && !SuitBoundItem.IsBound(item))
                {
                    items.Add(new CommandValue(item.gameObject.name, item.Name, "box"));
                }
            }

            values.AddRange(items.OrderBy(item => item.Value, StringComparer.OrdinalIgnoreCase));
            values.AddRange(CommandResolver.Furniture()
                .Select(tile => new CommandValue(tile.NameString, "furniture", "box"))
                .OrderBy(tile => tile.Value, StringComparer.OrdinalIgnoreCase));
            return values;
        }

        /// <summary>Every kind of body, people included.</summary>
        public static IEnumerable<CommandValue> Bodies(ServerRoleTypes role) =>
            EntityKinds.All().Select(kind => new CommandValue(kind.Id, kind.Name, "creature"));

        /// <summary>Kinds of bodies but people.</summary>
        public static IEnumerable<CommandValue> Creatures(ServerRoleTypes role) =>
            EntityKinds.All().Where(kind => kind.Id != EntityKinds.Person).Select(kind => new CommandValue(kind.Id, kind.Name, "creature"));

        public static IEnumerable<CommandValue> Reagents(ServerRoleTypes role) =>
            SubSystems.TryGet(out SubstancesSubSystem substances) && substances.Registry != null
                ? substances.Registry.Definitions
                    .Where(reagent => reagent != null)
                    .Select(reagent => new CommandValue(reagent.Id, reagent.DisplayName, "beaker"))
                    .OrderBy(value => value.Value, StringComparer.Ordinal)
                : Enumerable.Empty<CommandValue>();

        /// <summary>The reagents a floor can hold.</summary>
        public static IEnumerable<CommandValue> Liquids(ServerRoleTypes role) =>
            FloorLiquidKinds.Current is { } kinds
                ? kinds.Ids.OrderBy(id => id, StringComparer.Ordinal).Select(id => new CommandValue(id, null, "beaker"))
                : Enumerable.Empty<CommandValue>();

        public static IEnumerable<CommandValue> AccessLevels(ServerRoleTypes role) =>
            AccessLevelCatalog.AllEditableLevels.Select(entry => new CommandValue(entry.Level.ToString(), entry.DisplayName, "key"));

        public static IEnumerable<CommandValue> AmbienceProfiles(ServerRoleTypes role) =>
            AmbienceProfileCatalog.Instance != null
                ? AmbienceProfileCatalog.Instance.ProfileIds.Select(id => new CommandValue(id))
                : Enumerable.Empty<CommandValue>();

        private static string CharacterOf(Entity entity) =>
            entity != null && entity.Mind != null ? entity.Mind.CharacterName.Value : null;
    }
}
