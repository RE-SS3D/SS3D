using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Logging;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Turning a body to ash (health.md §4, /tg/ <c>mob/living/death.dm</c> <c>dust</c>): it dies the ordinary way, so
    /// its player becomes a ghost; everything it carries is destroyed, except what is <see cref="StationBound"/>, which
    /// moves to a random floor tile; the body is replaced by a pile of ash. Nothing is left to revive or gib.
    /// </summary>
    public static class HumanDusting
    {
        /// <summary>Item id of the ash pile left behind (an asset GUID, as every Items id is).</summary>
        public const string AshItemId = Items.AshPile;

        /// <summary>Server: dusts the body <paramref name="health"/> belongs to; <paramref name="refusal"/> says why not.</summary>
        /// <param name="burnt">It burnt to ash: what it carried falls loose instead of being destroyed (<see cref="CorpseRuin"/>).</param>
        public static bool TryServerDust(HumanHealthController health, out string refusal, bool burnt = false)
        {
            if (health == null || !health.IsServerInitialized)
            {
                refusal = "only the server can dust a body";
                return false;
            }

            NetworkObject body = health.NetworkObject;
            if (body == null || !body.IsSpawned || HumanGibbing.HasBurst(body))
            {
                refusal = "it is already gone";
                return false;
            }

            if (health.Snapshot.State != HealthState.Dead)
                health.ForceBrainDeath();

            // As a gib: a player who couldn't leave for a ghost keeps the body.
            if (body.TryGetComponent(out Entity entity) && entity.HasMind)
            {
                refusal = "it died, but its player couldn't leave it for a ghost";
                return false;
            }

            Vector3 position = health.transform.position;
            int destroyed = 0;
            if (burnt)
            {
                // Worn cuffs are no item until they come off.
                if (body.TryGetComponent(out BodyRestraint restraint))
                    restraint.ServerRelease();
                HumanGibbing.ReleaseCarried(health.gameObject);
            }
            else
                destroyed = DestroyCarried(health.gameObject);
            LeaveAsh(position);

            // What the body held is gone with it, on the books (2026-12_matter-model.md, Decision 63).
            if (body.TryGetComponent(out BodyReagents reagents))
                reagents.ServerRelease(burnt ? MatterAccount.Fire : MatterAccount.Supermatter);

            Log.Information(health, "Dusted {Body} at {Position}, {Destroyed} carried item(s) destroyed", Logs.ServerOnly,
                health.name, position, destroyed);
            body.ServerManager.Despawn(body);
            refusal = null;
            return true;
        }

        /// <summary>
        /// Server: destroys an item and everything inside it; station-bound items move instead. Returns how many items
        /// were destroyed.
        /// </summary>
        public static int DestroyItem(Item item)
        {
            if (item == null)
                return 0;

            var items = new List<Item> { item };
            Collect(item.gameObject, items);
            return DestroyAll(items);
        }

        /// <summary>Server: destroys everything in <paramref name="body"/>'s containers, as <see cref="DestroyItem"/> does.</summary>
        internal static int DestroyCarried(GameObject body)
        {
            var items = new List<Item>();
            Collect(body, items);
            return DestroyAll(items);
        }

        /// <summary>Every item in every container under <paramref name="root"/>, containers inside items included.</summary>
        private static void Collect(GameObject root, List<Item> items)
        {
            foreach (AttachedContainer container in root.GetComponentsInChildren<AttachedContainer>(true))
            {
                foreach (Item carried in container.Items)
                {
                    if (carried != null && !items.Contains(carried))
                        items.Add(carried);
                }
            }
        }

        private static int DestroyAll(List<Item> items)
        {
            // Station-bound items first, so none is still inside a bag when the bag goes.
            int destroyed = 0;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (StationBound.TryRescue(items[i]))
                    items.RemoveAt(i);
            }

            for (int i = items.Count - 1; i >= 0; i--)
            {
                Item item = items[i];
                if (item == null || item.NetworkObject == null || !item.NetworkObject.IsSpawned)
                    continue;

                item.Delete();
                destroyed++;
            }

            return destroyed;
        }

        /// <summary>Server: a pile of ash at <paramref name="position"/>.</summary>
        internal static void LeaveAsh(Vector3 position)
        {
            if (!SubSystems.TryGet(out ItemSubSystem items) || !Assets.TryGet(AssetDatabases.Items, AshItemId, out Item ash)
                || ash == null)
                return;

            items.SpawnItemAtRest(AshItemId, position);
        }
    }
}
