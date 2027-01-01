using System;
using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    /// <summary>FishNet serializer for <see cref="CargoConsoleSnapshot"/>. Lists are capped; the ledger and orders keep their newest lines.</summary>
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
            }

            int orderLength = snapshot.Orders?.Length ?? 0;
            int orderCount = Math.Min(orderLength, CargoConsoleSnapshot.MaxOrders);
            writer.WriteUInt8Unpacked((byte)orderCount);
            for (int i = orderLength - orderCount; i < orderLength; i++)
            {
                CargoOrderSnapshot order = snapshot.Orders[i];
                writer.WriteInt32(order.Id);
                writer.WriteString(order.PackName);
                writer.WriteInt32(order.Cost);
                writer.WriteString(order.OrderedBy);
                writer.WriteString(order.PaidBy);
                writer.WriteString(order.Note);
                writer.WriteUInt8Unpacked(order.State);
                writer.WriteString(order.DecidedBy);
                writer.WriteInt32(order.ArrivesInSeconds);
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

            writer.WriteInt32(snapshot.ExportPads);
            int exportCount = Math.Min(snapshot.Exports?.Length ?? 0, CargoConsoleSnapshot.MaxExports);
            writer.WriteUInt8Unpacked((byte)exportCount);
            for (int i = 0; i < exportCount; i++)
            {
                CargoExportSnapshot export = snapshot.Exports[i];
                writer.WriteString(export.Name);
                writer.WriteInt32(export.Amount);
                writer.WriteInt32(export.Credits);
            }

            writer.WriteInt32(snapshot.ExportTotal);
            writer.WriteInt32(snapshot.ExportsLeft);
            writer.WriteBoolean(snapshot.ExportsBlocked);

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
                };
            }

            snapshot.Orders = new CargoOrderSnapshot[Math.Min((int)reader.ReadUInt8Unpacked(), CargoConsoleSnapshot.MaxOrders)];
            for (int i = 0; i < snapshot.Orders.Length; i++)
            {
                snapshot.Orders[i] = new CargoOrderSnapshot
                {
                    Id = reader.ReadInt32(),
                    PackName = reader.ReadStringAllocated(),
                    Cost = reader.ReadInt32(),
                    OrderedBy = reader.ReadStringAllocated(),
                    PaidBy = reader.ReadStringAllocated(),
                    Note = reader.ReadStringAllocated(),
                    State = reader.ReadUInt8Unpacked(),
                    DecidedBy = reader.ReadStringAllocated(),
                    ArrivesInSeconds = reader.ReadInt32(),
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

            snapshot.ExportPads = reader.ReadInt32();
            snapshot.Exports = new CargoExportSnapshot[Math.Min((int)reader.ReadUInt8Unpacked(), CargoConsoleSnapshot.MaxExports)];
            for (int i = 0; i < snapshot.Exports.Length; i++)
            {
                snapshot.Exports[i] = new CargoExportSnapshot
                {
                    Name = reader.ReadStringAllocated(),
                    Amount = reader.ReadInt32(),
                    Credits = reader.ReadInt32(),
                };
            }

            snapshot.ExportTotal = reader.ReadInt32();
            snapshot.ExportsLeft = reader.ReadInt32();
            snapshot.ExportsBlocked = reader.ReadBoolean();

            snapshot.RefusalSequence = reader.ReadInt32();
            snapshot.RefusalText = reader.ReadStringAllocated();
            snapshot.NoticeSequence = reader.ReadInt32();
            snapshot.NoticeText = reader.ReadStringAllocated();
            return snapshot;
        }
    }
}
