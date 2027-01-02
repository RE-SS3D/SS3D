using System.Collections.Generic;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Cargo.Mail;
using SS3D.Systems.Construction;
using SS3D.Systems.Economy;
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
    /// Server: selling what the cargo shuttle brought to CentCom (cargo.md §7, /tg/ <c>docking_port/mobile/supply/proc/sell</c>).
    /// All of it goes: what the price table buys is paid for, and what it doesn't list is thrown away.
    /// </summary>
    public static class ExportSale
    {
        /// <summary>
        /// Sells <paramref name="goods"/>: the prices fall, the crew named on barcodes get their cuts, each kind of thing is a
        /// line in <paramref name="ledger"/> and one for CentCom's message in <paramref name="lines"/>, and everything is gone. The
        /// stamped packing slips among it are graded (<see cref="PackingSlipAudit"/>).
        /// </summary>
        public static ExportReport Sell(IReadOnlyList<GameObject> goods, ExportCatalog catalog, CargoLedger ledger, int roundSeconds, List<string> lines)
        {
            ExportReport report = new();
            foreach (GameObject thing in goods)
            {
                ExportAppraiser.Appraise(thing, catalog, ExportMarket.Shared, report);
            }

            foreach (ExportLine line in report.Lines)
            {
                ledger.PostExport(roundSeconds, line);
                lines.Add($"+{line.Credits} credits: Received {line.Row.Name} ({line.Amount}).");
            }

            if (SubSystems.TryGet(out EconomySubSystem economy))
            {
                foreach (KeyValuePair<uint, int> cut in report.Cuts)
                {
                    // An account that has gone since leaves its cut unpaid.
                    economy.ServerCredit(new CrewRecordId(cut.Key), cut.Value, "Export sale");
                }
            }

            ServerSettleSlips(goods, ledger, roundSeconds, lines);
            foreach (GameObject thing in goods)
            {
                ServerRemove(thing);
            }

            return report;
        }

        private static void ServerSettleSlips(IReadOnlyList<GameObject> goods, CargoLedger ledger, int roundSeconds, List<string> lines)
        {
            List<NetworkedCanvas> slips = new();
            foreach (GameObject thing in goods)
            {
                FindPages(thing, canvas => PackingSlipReceipts.TryGet(canvas, out _), slips);
            }

            foreach (NetworkedCanvas slip in slips)
            {
                PackingSlipReceipts.TryGet(slip, out PackingSlipRecord record);
                PaperworkVerdict verdict = PackingSlipReceipts.Grade(slip, record);
                PackingSlipReceipts.Forget(slip);
                if (ledger.PostPaperwork(record.OrderId, verdict, !slip.HasFlag(PackingSlipReceipts.DeniedFlag), roundSeconds))
                {
                    lines.Add($"{(verdict.Delta > 0 ? "+" : string.Empty)}{verdict.Delta} credits: Received the manifest of order #{record.OrderId}. {verdict.Summary}");
                }
            }
        }

        /// <summary>The <paramref name="wanted"/> pages on a thing and in it, however deep.</summary>
        internal static void FindPages(GameObject thing, System.Predicate<NetworkedCanvas> wanted, List<NetworkedCanvas> pages)
        {
            if (thing == null)
            {
                return;
            }

            if (thing.TryGetComponent(out NetworkedCanvas canvas) && wanted(canvas) && !pages.Contains(canvas))
            {
                pages.Add(canvas);
            }

            foreach (AttachedContainer container in thing.GetComponentsInChildren<AttachedContainer>(true))
            {
                foreach (Item stored in container.Items)
                {
                    if (stored != null && !stored.Deleting && stored.gameObject != thing)
                    {
                        FindPages(stored.gameObject, wanted, pages);
                    }
                }
            }
        }

        /// <summary>
        /// Whether <paramref name="thing"/> may leave the station: no body, creature, dead or alive, brain that may be somebody, or
        /// nuclear disk, wherever it is packed (/tg/ <c>blacklisted_cargo_types</c>), and no department's crate that never got there.
        /// </summary>
        internal static bool MaySend(GameObject thing)
        {
            if (thing.TryGetComponent(out ICreatureHealth _) || thing.TryGetComponent(out MayHoldMind _) || thing.TryGetComponent(out StationBound _)
                || thing.TryGetComponent(out MailPiece _)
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

        /// <summary>Takes away what a bounty asked for. What was in it and wasn't asked for is set down.</summary>
        internal static void ServerTake(IReadOnlyList<GameObject> sent)
        {
            foreach (GameObject thing in sent)
            {
                if (thing != null)
                {
                    ServerSetDownUnsold(thing, thing.GetComponent<Item>());
                    ServerRemove(thing);
                }
            }
        }

        private static void ServerRemove(GameObject thing)
        {
            if (thing == null)
            {
                return;
            }

            if (thing.TryGetComponent(out Item item))
            {
                ItemLifecycle.ServerDelete(item);
                return;
            }

            ItemLifecycle.ServerDeleteContents(thing);
            if (!ServerClearTile(thing))
            {
                InstanceFinder.ServerManager.Despawn(thing);
            }
        }

        /// <summary>
        /// What was packed in it and nobody asked for goes down where it stood, with any packing slip taped to it. The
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

        /// <summary>A crate or a machine comes off the tile map, which frees its tile. False when it isn't on it.</summary>
        private static bool ServerClearTile(GameObject thing) =>
            thing.TryGetComponent(out PlacedTileObject placed) && SubSystems.TryGet(out TileSubSystem tiles) && tiles.Construction != null
            && tiles.Construction.On(placed.MapId).TryClearTile(new Vector3(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y),
                placed.Layer, placed.Direction).Success;
    }
}
