using System.Globalization;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Server: what a search row picked. The client sends only an item id from its own Items database; it is checked here
    /// against the server's (TECH_DEBT §1.19), and spawned straight into a container.
    /// </summary>
    public static class InspectItems
    {
        /// <summary>The item prefab <paramref name="id"/> names; refuses with a reason when there is none.</summary>
        public static Item Resolve(string id)
        {
            if (string.IsNullOrEmpty(id) || !Assets.TryGet(AssetDatabases.Items, id, out Item prefab) || prefab == null)
            {
                throw new InspectRefusedException(string.Concat("No item \"", id, "\""));
            }

            return prefab;
        }

        /// <summary>
        /// Spawns <paramref name="count"/> of <paramref name="prefab"/> into <paramref name="container"/>: one stack of that
        /// many when it stacks, else that many items. Stops at the first that doesn't fit. Returns how many went in.
        /// </summary>
        public static int SpawnInto(AttachedContainer container, Item prefab, int count)
        {
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            if (prefab.IsStackable)
            {
                Item stack = items.SpawnItemInContainer(prefab.gameObject, container);
                if (stack == null)
                {
                    return 0;
                }

                stack.SetStackCount(System.Math.Min(count, stack.MaxStackSize));
                return stack.StackCount;
            }

            int added = 0;
            while (added < count && items.SpawnItemInContainer(prefab.gameObject, container) != null)
            {
                added++;
            }

            return added;
        }

        /// <summary>
        /// Spawns <paramref name="count"/> of item <paramref name="id"/> lying at <paramref name="position"/>: one stack
        /// of that many when it stacks, else that many items. Returns how many there are.
        /// </summary>
        public static int SpawnAt(string id, Item prefab, Vector3 position, int count)
        {
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            int spawned = 0;
            for (int i = 0; i < count; i++)
            {
                Item item = items.SpawnItemAtRest(id, position, i * 37f);
                if (item == null)
                {
                    break;
                }

                if (prefab.IsStackable)
                {
                    item.SetStackCount(System.Math.Min(count, item.MaxStackSize));
                    return item.StackCount;
                }

                spawned++;
            }

            return spawned;
        }

        /// <summary>The log line for a spawn of <paramref name="added"/> of <paramref name="wanted"/>, or a refusal when none fit.</summary>
        public static string Spawned(Item prefab, int added, int wanted, string where)
        {
            if (added == 0)
            {
                throw new InspectRefusedException(string.Concat(prefab.Name, " doesn't fit in ", where));
            }

            string count = added.ToString(CultureInfo.InvariantCulture);
            return added < wanted
                ? string.Concat("Added ", count, " ", prefab.Name, " (only ", count, " of ", wanted.ToString(CultureInfo.InvariantCulture), " fit)")
                : string.Concat("Added ", count, " ", prefab.Name);
        }
    }
}
