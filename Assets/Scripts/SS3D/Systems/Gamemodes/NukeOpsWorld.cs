using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.Roles;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.Systems.Gamemodes
{
    /// <summary>
    /// Server: reads the world into a <see cref="NukeOpsSnapshot"/> for <see cref="NukeOpsRules"/>. An operative's
    /// entity is found through its mind, so a death (body swapped for a ghost) reads as dead and an SSD body
    /// still reads as up. The disk's carrier is found by walking up its container tree.
    /// </summary>
    public static class NukeOpsWorld
    {
        /// <param name="evacuation">The evacuation that ended the round, if one did.</param>
        public static NukeOpsSnapshot Read(IEvacuationResult evacuation = null)
        {
            if (PeerGuard.RefuseOnClient(typeof(NukeOpsWorld))) return default;
            if (!SubSystems.TryGet(out RoleSubSystem roles) || !SubSystems.TryGet(out EntitySubSystem entities))
                return new NukeOpsSnapshot(null, null);

            List<OperativeBody> squad = new();
            Dictionary<Entity, string> livingOperatives = new();
            foreach (Player player in roles.Operatives)
            {
                if (player == null)
                    continue;

                Entity entity = FindEntity(entities, player);
                bool connected = player.Owner != null && player.Owner.IsActive;
                if (entity == null)
                {
                    squad.Add(new OperativeBody(player.Ckey, hasBody: false, dead: false, connected));
                    continue;
                }

                bool dead = IsDead(entity);
                squad.Add(new OperativeBody(player.Ckey, hasBody: true, dead, connected, BodyRestraint.Holds(entity)));
                if (!dead)
                    livingOperatives[entity] = player.Ckey;
            }

            return new NukeOpsSnapshot(squad, FindDiskCarrier(livingOperatives), DiskInDevice(), DiskAboard(evacuation));
        }

        /// <summary>The body the player is in, or null.</summary>
        private static Entity FindEntity(EntitySubSystem entities, Player player)
        {
            foreach (Entity entity in entities.SpawnedPlayers)
            {
                if (entity != null && entity.Mind != null && entity.Mind.player.Value == player)
                    return entity;
            }

            return null;
        }

        private static bool IsDead(Entity entity) =>
            entity is not Human // A ghost, or a player an admin put in a creature.
            || (entity.TryGetComponent(out HumanHealthController health) && health.Snapshot.State == HealthState.Dead);

        /// <summary>Any nuclear device has a disk seated in its slot.</summary>
        private static bool DiskInDevice()
        {
            foreach (Nuke nuke in SceneRegistry<Nuke>.All)
            {
                if (nuke != null && nuke.LoadedDisk != null)
                    return true;
            }

            return false;
        }

        private static bool DiskAboard(IEvacuationResult evacuation)
        {
            if (evacuation == null)
                return false;

            foreach (NukeCard disk in SceneRegistry<NukeCard>.All)
            {
                if (disk != null && evacuation.IsAboard(disk))
                    return true;
            }

            return false;
        }

        /// <summary>The ckey of the living operative holding any disk, else null.</summary>
        private static string FindDiskCarrier(Dictionary<Entity, string> livingOperatives)
        {
            if (livingOperatives.Count == 0)
                return null;

            foreach (NukeCard disk in SceneRegistry<NukeCard>.All)
            {
                string ckey = NukeOpsRules.CarrierCkey<Component>(disk, HolderOf,
                    node => node is Entity entity && livingOperatives.TryGetValue(entity, out string carrier) ? carrier : null);
                if (ckey != null)
                    return ckey;
            }

            return null;
        }

        /// <summary>
        /// What holds a node: an item's container belongs to another item (a bag) or to a body. A body holds
        /// nothing further up.
        /// </summary>
        internal static Component HolderOf(Component node)
        {
            if (node is not Item item || item.Container == null)
                return null;

            Item bag = item.Container.GetComponentInParent<Item>();
            if (bag != null && bag != item)
                return bag;

            return item.Container.GetComponentInParent<Entity>();
        }
    }
}
