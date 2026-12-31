using System.Collections.Generic;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cargo.Bounties
{
    /// <summary>What on the pad a bounty is for, and the sending of it (/tg/ <c>applies_to</c> and <c>ship</c>).</summary>
    public static class BountyShipment
    {
        /// <summary>A measure that comes out a hair under a whole mL is that mL.</summary>
        private const float Hair = 0.001f;

        /// <summary>How much of what <paramref name="bounty"/> wants <paramref name="thing"/> is; 0 when it isn't for it.</summary>
        public static int AmountFor(Bounty bounty, GameObject thing)
        {
            if (thing == null || bounty.IsDone || (thing.TryGetComponent(out Item item) && item.Deleting))
            {
                return 0;
            }

            switch (bounty.Row.Kind)
            {
                case BountyKind.Goods:
                    return Wanted(bounty, thing) ? ExportAppraiser.Pieces(thing) : 0;
                case BountyKind.StockedToolbox:
                    return Wanted(bounty, thing) && ToolsIn(bounty.Row, thing).Count == bounty.Row.Tools.Count ? 1 : 0;
                case BountyKind.Reagent:
                    return item != null && bounty.Reagent != ReagentRegistry.None && thing.TryGetComponent(out SubstanceContainer container)
                        ? Mathf.FloorToInt(container.GetVolume(bounty.Reagent) + Hair)
                        : 0;
                default:
                    return 0;
            }
        }

        /// <summary>True when one of <paramref name="goods"/> is for <paramref name="bounty"/>.</summary>
        public static bool AnyFor(Bounty bounty, IReadOnlyList<GameObject> goods)
        {
            foreach (GameObject thing in goods)
            {
                if (AmountFor(bounty, thing) > 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Server: sends whatever of <paramref name="goods"/> one of <paramref name="bounties"/> wants, for the crew record
        /// <paramref name="from"/>. What was packed in it and isn't wanted is set down on the pad. Gives how many things went.
        /// </summary>
        public static int ServerSend(IReadOnlyList<GameObject> goods, IReadOnlyList<Bounty> bounties, uint from)
        {
            List<GameObject> sent = new();
            foreach (GameObject thing in goods)
            {
                foreach (Bounty bounty in bounties)
                {
                    int amount = AmountFor(bounty, thing);
                    if (amount <= 0)
                    {
                        continue;
                    }

                    if (bounty.Row.Kind == BountyKind.StockedToolbox)
                    {
                        // The tools go with the box.
                        foreach (Item tool in ToolsIn(bounty.Row, thing))
                        {
                            ItemLifecycle.ServerDelete(tool);
                        }
                    }

                    bounty.Ship(from, amount);
                    sent.Add(thing);
                    break;
                }
            }

            ExportSale.ServerTake(sent);
            return sent.Count;
        }

        private static bool Wanted(Bounty bounty, GameObject thing) => bounty.Row.Wants(ExportAppraiser.AssetIdOf(thing));

        /// <summary>One of each tool on the packing list that is in the box.</summary>
        private static List<Item> ToolsIn(BountyRow row, GameObject box)
        {
            List<Item> found = new();
            foreach (Data.AssetDatabases.ObjectAssetReference tool in row.Tools)
            {
                foreach (AttachedContainer container in box.GetComponentsInChildren<AttachedContainer>(true))
                {
                    Item match = null;
                    foreach (Item stored in container.Items)
                    {
                        if (stored != null && !stored.Deleting && !found.Contains(stored)
                            && ExportAppraiser.AssetIdOf(stored.gameObject) == tool.Id)
                        {
                            match = stored;
                            break;
                        }
                    }

                    if (match != null)
                    {
                        found.Add(match);
                        break;
                    }
                }
            }

            return found;
        }
    }
}
