using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>Server: fills what an order ships in (<see cref="SupplyCrate"/>, <see cref="OrderCase"/>) and prints its packing slip.</summary>
    public static class SupplyPacker
    {
        private const float OverflowDistance = 0.9f;

        /// <summary>
        /// Whether this shipment's slip is wrong, and how (<see cref="PackingSlipAudit"/>). A mistake only it can make: a missing item
        /// needs contents, a wrong name needs an orderer, and goodies always come as listed, as in /tg/.
        /// </summary>
        public static ManifestError RollError(SupplyPack pack, string orderedBy)
        {
            if (Random.value >= PackingSlipAudit.ErrorChance)
            {
                return ManifestError.None;
            }

            List<ManifestError> possible = new();
            if (!pack.IsGoody)
            {
                possible.Add(ManifestError.WrongPack);
                if (pack.Contents.Count > 0)
                {
                    possible.Add(ManifestError.MissingItem);
                }
            }

            if (!string.IsNullOrEmpty(orderedBy))
            {
                possible.Add(ManifestError.WrongOrderer);
            }

            return possible.Count > 0 ? possible[Random.Range(0, possible.Count)] : ManifestError.None;
        }

        /// <summary>
        /// Puts the contents in <paramref name="storage"/>, all but one of them for <see cref="ManifestError.MissingItem"/>. What it
        /// cannot take is set down beside <paramref name="holder"/> rather than lost.
        /// </summary>
        public static void Fill(ItemSubSystem items, SupplyPack pack, AttachedContainer storage, Transform holder, ManifestError error)
        {
            int skipped = error == ManifestError.MissingItem ? Random.Range(0, pack.Contents.Count) : -1;
            int overflow = 0;
            for (int i = 0; i < pack.Contents.Count; i++)
            {
                ObjectAssetReference reference = pack.Contents[i];
                if (reference == null || string.IsNullOrEmpty(reference.Id) || i == skipped
                    || SupplyCrateSpawner.ServerStandBeside(reference, holder.position)
                    || (storage != null && items.SpawnItemInContainer(reference.Id, storage) != null))
                {
                    continue;
                }

                Vector3 beside = holder.position + (holder.right * (OverflowDistance + (0.15f * overflow))) + (Vector3.up * 0.1f);
                items.SpawnItemAtRest(reference.Id, beside, holder.eulerAngles.y);
                overflow++;
            }

            if (overflow > 0)
            {
                Debug.LogWarning($"Supply pack {pack.Name}: {overflow} item(s) did not fit and were set down beside it", holder);
            }
        }

        /// <summary>
        /// A packing slip in <paramref name="place"/>, printed with the order, what it ships in and what's in it (or, now and then,
        /// with a mistake). Stamped and sent back on the cargo shuttle, it's graded (<see cref="PackingSlipReceipts"/>).
        /// </summary>
        public static void AddSlip(ItemSubSystem items, string sheet, AttachedContainer place, Transform holder, SupplyPack pack,
            CrateShipment shipment, ManifestError error, string container)
        {
            Item slip = place != null ? items.SpawnItemInContainer(sheet, place) : null;
            if (slip == null)
            {
                Vector3 beside = holder.position - (holder.right * OverflowDistance) + (Vector3.up * 0.1f);
                slip = items.SpawnItemAtRest(sheet, beside, holder.eulerAngles.y);
            }

            if (slip == null || !slip.TryGetComponent(out NetworkedCanvas canvas))
            {
                return;
            }

            string orderedBy = shipment.OrderedBy.Trim();
            PackingSlipData data = new()
            {
                OrderId = shipment.OrderId,
                OrderNumbers = shipment.OrderNumbers,
                PackName = error == ManifestError.WrongPack ? Decoy(PackingSlipAudit.DecoyPacks, pack.Name) : pack.Name,
                Cost = shipment.Price > 0 ? shipment.Price : pack.Cost,
                OrderedBy = error == ManifestError.WrongOrderer ? Decoy(PackingSlipAudit.DecoyNames, orderedBy) : orderedBy,
                PaidBy = shipment.ChargedTo != Department.None ? DepartmentDisplay.GetName(shipment.ChargedTo) : string.Empty,
                ApprovedBy = shipment.ApprovedBy,
                Crate = container,
                Secure = shipment.IsSecure(pack),
                ShippedAtSeconds = SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0,
                Lines = SupplyManifest.Count(pack),
            };
            canvas.ServerPrint(0, PackingSlip.Build(data, PaperSettings.Get().PrintFont));
            // A quick stamp (a click with a stamp) lands in the slip's box.
            canvas.ServerSetStampArea(PackingSlip.StampBox);
            PackingSlipReceipts.Register(canvas, new PackingSlipRecord
            {
                OrderId = shipment.OrderId,
                Cost = pack.Cost,
                Error = error,
            });
        }

        /// <summary>
        /// Closes the storage panel of every <see cref="ContainerViewer"/> still showing something in <paramref name="holder"/>, so
        /// no panel outlives a shut lid (as <c>Locker.CloseStorageUIs</c>).
        /// </summary>
        public static void CloseStorageUIs(Component holder)
        {
            foreach (AttachedContainer container in holder.GetComponentsInChildren<AttachedContainer>())
            {
                if (!container.HasUi)
                {
                    continue;
                }

                foreach (ContainerViewer viewer in SceneRegistry<ContainerViewer>.All)
                {
                    if (viewer != null && viewer.HasContainer(container))
                    {
                        viewer.CloseContainerUI(container);
                    }
                }
            }
        }

        private static string Decoy(string[] decoys, string real)
        {
            string decoy = decoys[Random.Range(0, decoys.Length)];
            return decoy == real ? decoys[(System.Array.IndexOf(decoys, decoy) + 1) % decoys.Length] : decoy;
        }
    }
}
