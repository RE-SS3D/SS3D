using System.Collections.Generic;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Construction;
using SS3D.Systems.Economy;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Health;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// Server: selling what stands on the export pads (cargo.md §7, /tg/ <c>docking_port/mobile/supply/proc/sell</c>). What the
    /// price table buys goes, with its own workings; what it doesn't list is set down on the pad, out of whatever held it.
    /// </summary>
    public static class ExportSale
    {

        /// <summary>
        /// What stands on every pad, or false when something there may never be sent: a body, a creature, dead or alive, a
        /// brain that may be somebody, or the nuclear disk, wherever it is packed (/tg/ <c>blacklisted_cargo_types</c>), or a
        /// department's crate that never got there.
        /// </summary>
        public static bool Gather(List<GameObject> goods)
        {
            goods.Clear();
            HashSet<GameObject> found = new(); // a wide thing stands on more than one pad
            bool clear = true;
            foreach (ExportPad pad in SceneRegistry<ExportPad>.All)
            {
                clear &= pad == null || pad.Look(found);
            }

            foreach (GameObject thing in found)
            {
                goods.Add(thing);
                clear &= MaySend(thing);
            }

            return clear;
        }

        /// <summary>What sending <paramref name="goods"/> now would pay.</summary>
        public static ExportReport Quote(IReadOnlyList<GameObject> goods, ExportCatalog catalog)
        {
            ExportReport report = new();
            ExportMarket market = ExportMarket.Shared.Copy();
            foreach (GameObject thing in goods)
            {
                ExportAppraiser.Appraise(thing, catalog, market, report);
            }

            return report;
        }

        /// <summary>
        /// Sells <paramref name="goods"/>: the prices fall, the crew named on barcodes get their cuts, each kind of thing is a
        /// line in <paramref name="ledger"/>, and what was sold is gone.
        /// </summary>
        public static ExportReport Sell(IReadOnlyList<GameObject> goods, ExportCatalog catalog, CargoLedger ledger, int roundSeconds)
        {
            ExportReport report = new();
            foreach (GameObject thing in goods)
            {
                ExportAppraiser.Appraise(thing, catalog, ExportMarket.Shared, report);
            }

            foreach (ExportLine line in report.Lines)
            {
                ledger.PostExport(roundSeconds, line);
            }

            if (SubSystems.TryGet(out EconomySubSystem economy))
            {
                foreach (KeyValuePair<uint, int> cut in report.Cuts)
                {
                    // An account that has gone since leaves its cut unpaid.
                    economy.ServerCredit(new CrewRecordId(cut.Key), cut.Value, "Export sale");
                }
            }

            ServerTake(report.Sold);
            ServerTakePaper(goods);
            return report;
        }

        /// <summary>The packing slips on the pads, loose or taped to something: a stamped one is sent back with the goods.</summary>
        public static void GatherSlips(IReadOnlyList<GameObject> goods, List<Item> slips)
        {
            slips.Clear();
            foreach (GameObject thing in goods)
            {
                foreach (NetworkedCanvas canvas in thing.GetComponentsInChildren<NetworkedCanvas>(true))
                {
                    if (PackingSlipReceipts.TryGet(canvas, out _) && canvas.TryGetComponent(out Item slip) && !slips.Contains(slip))
                    {
                        slips.Add(slip);
                    }
                }
            }
        }

        private static bool MaySend(GameObject thing)
        {
            if (thing.TryGetComponent(out ICreatureHealth _) || thing.TryGetComponent(out MayHoldMind _) || thing.TryGetComponent(out StationBound _)
                || (thing.TryGetComponent(out CrateDeliveryLock delivery) && delivery.IsLocked))
            {
                return false;
            }

            foreach (AttachedContainer container in thing.GetComponentsInChildren<AttachedContainer>(true))
            {
                foreach (Item stored in container.Items)
                {
                    if (stored != null && !stored.Deleting && stored.gameObject != thing && !MaySend(stored.gameObject))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>Takes away what was sold, what was inside a thing before the thing.</summary>
        internal static void ServerTake(IReadOnlyList<GameObject> sold)
        {
            foreach (GameObject thing in sold)
            {
                if (thing == null)
                {
                    continue;
                }

                Item item = thing.GetComponent<Item>();
                ServerSetDownUnsold(thing, item);
                if (item != null)
                {
                    ItemLifecycle.ServerDelete(item);
                }
                else if (!ServerClearTile(thing))
                {
                    ItemLifecycle.ServerDeleteContents(thing);
                    InstanceFinder.ServerManager.Despawn(thing);
                }
            }
        }

        /// <summary>
        /// What was packed in a sold thing and nobody buys goes down where it stood, with any packing slip taped to it. The
        /// thing's own workings (a machine's parts, a gun's magazine) stay in it, and any other paper on it goes with it.
        /// </summary>
        private static void ServerSetDownUnsold(GameObject thing, Item asItem)
        {
            Vector3 floor = thing.transform.position;
            foreach (AttachedContainer container in thing.GetComponentsInChildren<AttachedContainer>(true))
            {
                if (container.GetComponentInParent<Item>(true) != asItem)
                {
                    continue; // something else's, inside it
                }

                foreach (Item stored in new List<Item>(ItemsOf(container)))
                {
                    bool slip = stored.TryGetComponent(out NetworkedCanvas canvas) && PackingSlipReceipts.TryGet(canvas, out _);
                    if (container.IsInteractive || slip)
                    {
                        Vector2 aside = Random.insideUnitCircle * 0.25f;
                        ItemLifecycle.ServerReleaseToWorld(stored, floor + new Vector3(aside.x, 0.02f, aside.y),
                            Quaternion.Euler(0f, Random.value * 360f, 0f), onSurface: true, ignoreConditions: true);
                    }
                }
            }
        }

        private static IEnumerable<Item> ItemsOf(AttachedContainer container)
        {
            foreach (Item stored in container.Items)
            {
                if (stored != null && !stored.Deleting)
                {
                    yield return stored;
                }
            }
        }

        /// <summary>A parcel sold empty leaves no paper behind.</summary>
        private static void ServerTakePaper(IReadOnlyList<GameObject> goods)
        {
            foreach (GameObject thing in goods)
            {
                if (thing != null && thing.TryGetComponent(out Parcel parcel) && parcel.TryGetComponent(out Item paper) && !paper.Deleting
                    && !ItemsOf(parcel.Contents).GetEnumerator().MoveNext())
                {
                    ItemLifecycle.ServerDelete(paper);
                }
            }
        }

        /// <summary>A crate or a machine comes off the tile map, which frees its tile. False when it isn't on it.</summary>
        private static bool ServerClearTile(GameObject thing) =>
            thing.TryGetComponent(out PlacedTileObject placed) && SubSystems.TryGet(out TileSubSystem tiles) && tiles.Construction != null
            && tiles.Construction.On(placed.MapId).TryClearTile(new Vector3(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y),
                placed.Layer, placed.Direction).Success;
    }
}
