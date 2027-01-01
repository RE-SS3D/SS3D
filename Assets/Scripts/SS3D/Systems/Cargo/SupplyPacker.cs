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

        /// <summary>What goes in this crate of <paramref name="pack"/>: its contents, or some of them at random (<see cref="SupplyPack.Picks"/>).</summary>
        public static List<ObjectAssetReference> Draw(SupplyPack pack)
        {
            if (pack.Picks == 0 || pack.Contents.Count == 0)
            {
                return new List<ObjectAssetReference>(pack.Contents);
            }

            List<ObjectAssetReference> drawn = new();
            for (int i = 0; i < pack.Picks; i++)
            {
                drawn.Add(pack.Contents[Random.Range(0, pack.Contents.Count)]);
            }

            return drawn;
        }

        /// <summary>
        /// Whether this shipment's slip is wrong, and how (<see cref="PackingSlipAudit"/>). What is in a locked crate or a case is
        /// always as listed, and nothing is missing from a wooden crate, as in /tg/.
        /// </summary>
        public static ManifestError RollError(SupplyPack pack, int packed, bool isLocked)
        {
            int seconds = SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0;
            bool canDiffer = !isLocked && packed > 0;
            return PackingSlipAudit.Roll(PackingSlipAudit.CanMisname(seconds), canDiffer,
                canDiffer && !SupplyCrateStyles.NeedsCrowbar(pack.CrateStyle), share => Random.value < share);
        }

        /// <summary>
        /// Puts <paramref name="contents"/> in <paramref name="storage"/>, all but a few for <see cref="ManifestError.MissingItem"/>.
        /// When it is full they go in the toolboxes and the like already in it, and what they cannot take is set down beside
        /// <paramref name="holder"/> rather than lost. Furniture goes in <paramref name="furniture"/>, which the crate keeps.
        /// </summary>
        public static void Fill(ItemSubSystem items, SupplyPack pack, List<ObjectAssetReference> contents, AttachedContainer storage,
            Transform holder, ManifestError error, List<ObjectAssetReference> furniture = null)
        {
            // Each goody by itself, so that one's tools don't end up in another's toolbox. Nothing is ever missing from them.
            if (pack.Goodies.Count > 0)
            {
                foreach (SupplyPack goody in pack.Goodies)
                {
                    Fill(items, goody, Draw(goody), storage, holder, ManifestError.None, furniture);
                }

                return;
            }

            List<ObjectAssetReference> packed = new(contents);
            for (int lost = (error & ManifestError.MissingItem) != 0 ? PackingSlipAudit.Lost(packed.Count) : 0; lost > 0; lost--)
            {
                packed.RemoveAt(Random.Range(0, packed.Count));
            }

            List<AttachedContainer> places = new();
            if (storage != null)
            {
                places.Add(storage);
            }

            int overflow = 0;
            string lastId = null;
            Item last = null;
            AttachedContainer box = null;
            foreach (ObjectAssetReference reference in packed)
            {
                if (reference == null || string.IsNullOrEmpty(reference.Id))
                {
                    continue;
                }

                if (furniture != null && SupplyCrateSpawner.IsFurniture(reference))
                {
                    furniture.Add(reference);
                    continue;
                }

                // Fifty planks are one stack, not fifty planks spawned and merged.
                if (reference.Id == lastId && (pack.IsByPiece || last.InitialStackCount == 1) && ItemStackRules.CanMerge(last.StackCount, 1, last.MaxStackSize))
                {
                    last.SetStackCount(last.StackCount + 1);
                    continue;
                }

                last = Pack(items, reference.Id, places, box);
                if (pack.IsByPiece && last != null)
                {
                    last.SetStackCount(1);
                }

                if (pack.FillsBoxes && last != null && last.TryGetComponent(out AttachedContainer opened))
                {
                    box = opened;
                }

                lastId = last != null ? reference.Id : null;
                if (last != null)
                {
                    continue;
                }

                Vector3 beside = holder.position + (holder.right * (OverflowDistance + (0.15f * overflow))) + (Vector3.up * 0.1f);
                last = items.SpawnItemAtRest(reference.Id, beside, holder.eulerAngles.y);
                if (pack.IsByPiece && last != null)
                {
                    last.SetStackCount(1);
                    lastId = reference.Id;
                }

                overflow++;
            }

            if (overflow > 0)
            {
                Debug.LogWarning($"Supply pack {pack.Name}: {overflow} item(s) did not fit and were set down beside it", holder);
            }
        }

        /// <summary>
        /// A packing slip in <paramref name="place"/>, printed with the order, where it goes and what's in it (or, now and then,
        /// with a mistake). Stamped and sent back on the cargo shuttle, it's graded (<see cref="PackingSlipReceipts"/>).
        /// </summary>
        public static void AddSlip(ItemSubSystem items, string sheet, AttachedContainer place, Transform holder, SupplyPack pack,
            List<ObjectAssetReference> contents, CrateShipment shipment, ManifestError error)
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

            List<KeyValuePair<string, int>> lines = SupplyManifest.Count(contents, pack.Creature);
            if ((error & ManifestError.Unlisted) != 0)
            {
                LeaveOut(lines, Random.Range(1, PackingSlipAudit.MostUnlisted(contents.Count) + 1));
            }

            PackingSlipData data = new()
            {
                OrderId = shipment.OrderId,
                OrderNumbers = shipment.OrderNumbers,
                PackName = pack.Name,
                Cost = shipment.Price > 0 ? shipment.Price : pack.Cost,
                OrderedBy = shipment.OrderedBy.Trim(),
                PaidBy = shipment.ChargedTo != Department.None ? DepartmentDisplay.GetName(shipment.ChargedTo) : string.Empty,
                ApprovedBy = shipment.ApprovedBy,
                Destination = (error & ManifestError.WrongStation) != 0 ? StationNames.Other() : StationNames.Current,
                ShippedAtSeconds = SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0,
                Lines = lines,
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

        /// <summary>In <paramref name="box"/> if it is given and takes it, else in the first of <paramref name="places"/> that takes it; what can hold things itself is another place from then on. Null when none does.</summary>
        private static Item Pack(ItemSubSystem items, string id, List<AttachedContainer> places, AttachedContainer box)
        {
            if (box != null && items.SpawnItemInContainer(id, box) is { } boxed)
            {
                return boxed;
            }

            foreach (AttachedContainer place in places)
            {
                Item item = items.SpawnItemInContainer(id, place);
                if (item == null)
                {
                    continue;
                }

                if (item.TryGetComponent(out AttachedContainer inside))
                {
                    places.Add(inside);
                }

                return item;
            }

            return null;
        }

        private static void LeaveOut(List<KeyValuePair<string, int>> lines, int amount)
        {
            for (; amount > 0 && lines.Count > 0; amount--)
            {
                int i = Random.Range(0, lines.Count);
                (string name, int count) = lines[i];
                if (count > 1)
                {
                    lines[i] = new KeyValuePair<string, int>(name, count - 1);
                }
                else
                {
                    lines.RemoveAt(i);
                }
            }
        }
    }
}
