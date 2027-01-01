using System;
using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    /// <summary>FishNet serializer for <see cref="CargoConsoleSnapshot"/>. Lists are capped; the ledger and orders keep their last lines.</summary>
    public static class CargoConsoleSnapshotSerializer
    {
        public static void WriteCargoConsoleSnapshot(this Writer writer, CargoConsoleSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.ModelLabel);
            writer.WriteString(snapshot.LocationLabel);
            writer.WriteInt32(snapshot.Balance);
            writer.WriteString(snapshot.ApprovalAccess);
            writer.WriteBoolean(snapshot.Powered);
            writer.WriteBoolean(snapshot.MayOrder);
            writer.WriteUInt8Unpacked(snapshot.PayingDepartment);
            writer.WriteInt32(snapshot.DepartmentBalance);
            writer.WriteInt32(snapshot.Funds);
            writer.WriteInt32(snapshot.CartTotal);

            int categoryCount = Math.Min(snapshot.Categories?.Length ?? 0, CargoConsoleSnapshot.MaxCategories);
            writer.WriteUInt8Unpacked((byte)categoryCount);
            for (int i = 0; i < categoryCount; i++)
            {
                writer.WriteString(snapshot.Categories[i]);
            }

            int packCount = Math.Min(snapshot.Packs?.Length ?? 0, CargoConsoleSnapshot.MaxPacks);
            writer.WriteUInt8Unpacked((byte)packCount);
            for (int i = 0; i < packCount; i++)
            {
                CargoPackSnapshot pack = snapshot.Packs[i];
                writer.WriteString(pack.Name);
                writer.WriteString(pack.Category);
                writer.WriteInt32(pack.Cost);
                writer.WriteString(pack.Description);
                writer.WriteString(pack.Manifest);
                writer.WriteString(pack.LockedTo);
                writer.WriteBoolean(pack.IsGoody);
                writer.WriteInt32(pack.Coupon);
            }

            int orderLength = snapshot.Orders?.Length ?? 0;
            int orderCount = Math.Min(orderLength, CargoConsoleSnapshot.MaxOrders);
            writer.WriteUInt8Unpacked((byte)orderCount);
            for (int i = orderLength - orderCount; i < orderLength; i++)
            {
                CargoOrderSnapshot order = snapshot.Orders[i];
                writer.WriteInt32(order.Id);
                writer.WriteInt32(order.Amount);
                writer.WriteString(order.PackName);
                writer.WriteInt32(order.Cost);
                writer.WriteString(order.OrderedBy);
                writer.WriteString(order.PaidBy);
                writer.WriteString(order.Note);
                writer.WriteUInt8Unpacked(order.State);
                writer.WriteBoolean(order.IsDepartments);
                writer.WriteString(order.DecidedBy);
            }

            int ledgerLength = snapshot.Ledger?.Length ?? 0;
            int ledgerCount = Math.Min(ledgerLength, CargoConsoleSnapshot.MaxLedgerEntries);
            writer.WriteUInt8Unpacked((byte)ledgerCount);
            for (int i = ledgerLength - ledgerCount; i < ledgerLength; i++)
            {
                CargoLedgerSnapshot entry = snapshot.Ledger[i];
                writer.WriteInt32(entry.Number);
                writer.WriteInt32(entry.RoundSeconds);
                writer.WriteUInt8Unpacked(entry.Kind);
                writer.WriteString(entry.Text);
                writer.WriteInt32(entry.Delta);
                writer.WriteInt32(entry.BalanceAfter);
            }

            writer.WriteUInt8Unpacked(snapshot.ShuttlePlace);
            writer.WriteInt32(snapshot.ShuttleSeconds);
            writer.WriteString(snapshot.CentComMessage);

            writer.WriteInt32(snapshot.RefusalSequence);
            writer.WriteString(snapshot.RefusalText);
            writer.WriteInt32(snapshot.NoticeSequence);
            writer.WriteString(snapshot.NoticeText);
        }

        public static CargoConsoleSnapshot ReadCargoConsoleSnapshot(this Reader reader)
        {
            CargoConsoleSnapshot snapshot = new()
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                ModelLabel = reader.ReadStringAllocated(),
                LocationLabel = reader.ReadStringAllocated(),
                Balance = reader.ReadInt32(),
                ApprovalAccess = reader.ReadStringAllocated(),
                Powered = reader.ReadBoolean(),
                MayOrder = reader.ReadBoolean(),
                PayingDepartment = reader.ReadUInt8Unpacked(),
                DepartmentBalance = reader.ReadInt32(),
                Funds = reader.ReadInt32(),
                CartTotal = reader.ReadInt32(),
            };

            snapshot.Categories = new string[Math.Min((int)reader.ReadUInt8Unpacked(), CargoConsoleSnapshot.MaxCategories)];
            for (int i = 0; i < snapshot.Categories.Length; i++)
            {
                snapshot.Categories[i] = reader.ReadStringAllocated();
            }

            snapshot.Packs = new CargoPackSnapshot[Math.Min((int)reader.ReadUInt8Unpacked(), CargoConsoleSnapshot.MaxPacks)];
            for (int i = 0; i < snapshot.Packs.Length; i++)
            {
                snapshot.Packs[i] = new CargoPackSnapshot
                {
                    Name = reader.ReadStringAllocated(),
                    Category = reader.ReadStringAllocated(),
                    Cost = reader.ReadInt32(),
                    Description = reader.ReadStringAllocated(),
                    Manifest = reader.ReadStringAllocated(),
                    LockedTo = reader.ReadStringAllocated(),
                    IsGoody = reader.ReadBoolean(),
                    Coupon = reader.ReadInt32(),
                };
            }

            snapshot.Orders = new CargoOrderSnapshot[Math.Min((int)reader.ReadUInt8Unpacked(), CargoConsoleSnapshot.MaxOrders)];
            for (int i = 0; i < snapshot.Orders.Length; i++)
            {
                snapshot.Orders[i] = new CargoOrderSnapshot
                {
                    Id = reader.ReadInt32(),
                    Amount = reader.ReadInt32(),
                    PackName = reader.ReadStringAllocated(),
                    Cost = reader.ReadInt32(),
                    OrderedBy = reader.ReadStringAllocated(),
                    PaidBy = reader.ReadStringAllocated(),
                    Note = reader.ReadStringAllocated(),
                    State = reader.ReadUInt8Unpacked(),
                    IsDepartments = reader.ReadBoolean(),
                    DecidedBy = reader.ReadStringAllocated(),
                };
            }

            snapshot.Ledger = new CargoLedgerSnapshot[Math.Min((int)reader.ReadUInt8Unpacked(), CargoConsoleSnapshot.MaxLedgerEntries)];
            for (int i = 0; i < snapshot.Ledger.Length; i++)
            {
                snapshot.Ledger[i] = new CargoLedgerSnapshot
                {
                    Number = reader.ReadInt32(),
                    RoundSeconds = reader.ReadInt32(),
                    Kind = reader.ReadUInt8Unpacked(),
                    Text = reader.ReadStringAllocated(),
                    Delta = reader.ReadInt32(),
                    BalanceAfter = reader.ReadInt32(),
                };
            }

            snapshot.ShuttlePlace = reader.ReadUInt8Unpacked();
            snapshot.ShuttleSeconds = reader.ReadInt32();
            snapshot.CentComMessage = reader.ReadStringAllocated();

            snapshot.RefusalSequence = reader.ReadInt32();
            snapshot.RefusalText = reader.ReadStringAllocated();
            snapshot.NoticeSequence = reader.ReadInt32();
            snapshot.NoticeText = reader.ReadStringAllocated();
            return snapshot;
        }
    }
}
