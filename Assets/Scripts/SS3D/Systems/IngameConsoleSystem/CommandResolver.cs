using System;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.IngameConsoleSystem.Commands;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Npc;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;

namespace SS3D.Systems.IngameConsoleSystem
{
    /// <summary>
    /// The live <see cref="ICommandResolver"/>: <c>me</c> is the caller's body or ghost, a ckey is that player's
    /// body or ghost (exact, case-sensitive match, as <see cref="PlayerSubSystem.GetPlayer(string)"/>), and
    /// <c>nearest</c> is the closest other person within <see cref="NearestRange"/>, so mindless bodies such as combat
    /// dummies can be targeted. A creature's name (<c>carp</c>) is the closest living one, when no player goes by it. Server
    /// commands resolve on the server.
    /// </summary>
    public sealed class CommandResolver : ICommandResolver
    {
        public const string MeToken = "me";

        public const string NearestToken = "nearest";

        /// <summary>Starts a target given by its body's network object id, as the entity debug menu does (<c>#12</c>).</summary>
        public const char ObjectIdPrefix = '#';

        /// <summary>Metres. Keeps <c>kill nearest</c> from reaching a player across the station.</summary>
        public const float NearestRange = 5f;

        /// <summary>Metres. Further than <see cref="NearestRange"/>: a creature named by its kind won't sit still for it.</summary>
        public const float CreatureRange = 20f;

        public bool TryResolveTarget(string token, CommandContext context, out CommandTarget target, out string error)
        {
            target = null;
            error = null;

            if (string.Equals(token, MeToken, StringComparison.OrdinalIgnoreCase))
            {
                if (context?.CallerEntity == null)
                {
                    error = "you have no body or ghost to target";
                    return false;
                }

                target = FromEntity(token, context.CallerEntity);
                return true;
            }

            if (string.Equals(token, NearestToken, StringComparison.OrdinalIgnoreCase))
            {
                return TryResolveNearest(token, context, out target, out error);
            }

            if (token.Length > 1 && token[0] == ObjectIdPrefix && int.TryParse(token.Substring(1), out int objectId))
            {
                return TryResolveObject(token, objectId, out target, out error);
            }

            if (!SubSystems.TryGet(out PlayerSubSystem players) || !SubSystems.TryGet(out EntitySubSystem entities))
            {
                error = "no players are loaded";
                return false;
            }

            Player player = players.GetPlayer(token);
            if (player == null && EntityKinds.TryFind(token, out string kind) && kind != EntityKinds.Person)
            {
                return TryResolveCreature(token, kind, context, out target, out error);
            }

            if (player == null)
            {
                error = $"no player with ckey '{token}' (ckeys are case-sensitive; or use me / nearest / a creature's name)";
                return false;
            }

            Entity entity = entities.GetSpawnedEntity(player);
            if (entity == null)
            {
                error = $"player '{token}' has no body or ghost";
                return false;
            }

            target = new CommandTarget(token, player.Ckey, entity, player);
            return true;
        }

        private static bool TryResolveNearest(string token, CommandContext context, out CommandTarget target, out string error)
        {
            target = null;
            error = null;
            Entity caller = context?.CallerEntity;
            if (caller == null)
            {
                error = "nearest needs you to have a body or ghost";
                return false;
            }

            Vector3 origin = caller.transform.position;
            Entity best = null;
            float bestDistance = NearestRange;
            foreach (HumanHealthController health in SceneRegistry<HumanHealthController>.All)
            {
                if (health == null || !health.isActiveAndEnabled)
                {
                    continue;
                }

                Entity entity = health.GetComponent<Entity>();
                if (entity == null || entity == caller)
                {
                    continue;
                }

                float distance = Vector3.Distance(origin, entity.transform.position);
                if (distance <= bestDistance)
                {
                    best = entity;
                    bestDistance = distance;
                }
            }

            if (best == null)
            {
                error = $"no body within {NearestRange:0} m";
                return false;
            }

            target = FromEntity(token, best);
            return true;
        }

        private static bool TryResolveCreature(string token, string kind, CommandContext context, out CommandTarget target, out string error)
        {
            target = null;
            error = null;
            Entity caller = context?.CallerEntity;
            Vector3 origin = caller != null ? caller.transform.position : Vector3.zero;
            float bestDistance = caller != null ? CreatureRange : float.MaxValue; // The server's own console stands nowhere.
            foreach (NpcActor npc in SceneRegistry<NpcActor>.All)
            {
                if (!EntityKinds.IsLiving(npc, kind) || !npc.TryGetComponent(out Entity body) || body == caller)
                {
                    continue;
                }

                float distance = Vector3.Distance(origin, npc.transform.position);
                if (distance <= bestDistance)
                {
                    target = FromEntity(token, body);
                    bestDistance = distance;
                }
            }

            error = target == null ? $"no living {EntityKinds.NameOf(kind)} within {CreatureRange:0} m" : null;
            return target != null;
        }

        /// <summary>Server: the body spawned under that network object id.</summary>
        private static bool TryResolveObject(string token, int objectId, out CommandTarget target, out string error)
        {
            target = null;
            if (InstanceFinder.ServerManager == null
                || !InstanceFinder.ServerManager.Objects.Spawned.TryGetValue(objectId, out NetworkObject spawned)
                || !spawned.TryGetComponent(out Entity entity))
            {
                error = $"no body with network id {objectId}";
                return false;
            }

            error = null;
            target = FromEntity(token, entity);
            return true;
        }

        private static CommandTarget FromEntity(string token, Entity entity)
        {
            Player player = entity.Mind != null ? entity.Mind.player.Value : null;
            string name = player != null && !string.IsNullOrEmpty(player.Ckey) ? player.Ckey : entity.name;
            return new CommandTarget(token, name, entity, player);
        }

        /// <summary>What an admin who named an unknown body is told: the ones there are.</summary>
        public static string NoSuchBody(string token) =>
            $"no body called '{token}' (use {string.Join(", ", EntityKinds.All().Select(kind => kind.Id))})";

        public bool TryResolveItem(string token, out CommandItem item, out string error)
        {
            if (EntityKinds.TryFind(token, out string body))
            {
                item = new CommandItem(token, body);
                error = null;
                return true;
            }

            if (TryResolveItemAsset(token, out Item prefab, out string assetId))
            {
                item = new CommandItem(token, prefab, assetId);
                error = null;
                return true;
            }

            TileObjectSo furniture = Furniture().FirstOrDefault(tile => IsNamed(tile, token));
            if (furniture != null)
            {
                item = new CommandItem(token, furniture);
                error = null;
                return true;
            }

            item = null;
            error = TileAssets().Any(tile => IsNamed(tile, token))
                ? $"'{token}' is built into the station: place it from the map editor"
                : $"no item or furniture named '{token}', and {NoSuchBody(token)}";
            return false;
        }

        /// <summary>
        /// The furniture a console may stand on a tile: one-off pieces such as a janicart, a locker or a chair, by the map
        /// editor's own measure (<see cref="MapEditorPlacementRules.AllowsFreeRotation"/>), not what joins a run or a pipe.
        /// </summary>
        public static IEnumerable<TileObjectSo> Furniture() =>
            TileAssets().Where(tile => tile.PrefabAsset != null && MapEditorPlacementRules.AllowsFreeRotation(tile));

        /// <summary>Whether <see cref="TryResolveItem"/> takes <paramref name="token"/> for furniture: an item of that name goes first.</summary>
        public static bool IsFurniture(string token) =>
            Furniture().Any(tile => IsNamed(tile, token)) && !TryResolveItemAsset(token, out Item _, out string _);

        private static IEnumerable<TileObjectSo> TileAssets() =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.Loader != null && tiles.Loader.Assets != null
                ? tiles.Loader.Assets.OfType<TileObjectSo>()
                : Enumerable.Empty<TileObjectSo>();

        private static bool IsNamed(TileObjectSo tile, string token) => string.Equals(tile.NameString, token, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Resolve by asset id (Items.* constants), else by prefab name, else by item name, case-insensitively. The prefab
        /// name goes first because variants share an item name: every small cell, the Admin one too, is a "PowerCell".
        /// Assets.Get would log an error for a name, so only TryGet is used.
        /// </summary>
        public static bool TryResolveItemAsset(string itemNameOrId, out Item item, out string assetId)
        {
            if (Assets.TryGet(AssetDatabases.Items, itemNameOrId, out item) && item != null)
            {
                assetId = itemNameOrId;
                return true;
            }

            AssetDatabase database = Assets.GetDatabase(AssetDatabases.Items);
            Item named = null;
            string namedId = null;
            if (database?.Assets != null)
            {
                foreach (var pair in database.Assets)
                {
                    Item candidate = pair.Value switch
                    {
                        Item direct => direct,
                        GameObject go => go.GetComponent<Item>(),
                        _ => null,
                    };

                    if (candidate == null)
                    {
                        continue;
                    }

                    if (string.Equals(candidate.gameObject.name, itemNameOrId, StringComparison.OrdinalIgnoreCase))
                    {
                        item = candidate;
                        assetId = pair.Key;
                        return true;
                    }

                    if (named == null && string.Equals(candidate.Name, itemNameOrId, StringComparison.OrdinalIgnoreCase))
                    {
                        named = candidate;
                        namedId = pair.Key;
                    }
                }
            }

            item = named;
            assetId = namedId;
            return named != null;
        }
    }
}
