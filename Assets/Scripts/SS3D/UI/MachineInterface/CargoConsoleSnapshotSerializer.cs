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
            writer.WriteInt32(snapshot.ApprovalThreshold);
            writer.WriteString(snapshot.ApprovalAccess);
            writer.WriteBoolean(snapshot.Powered);

            int categoryCount = Math.Min(snapshot.Categories?.Length ?? 0, CargoConsoleSnapshot.MaxCategories);
            writer.WriteByte((byte)categoryCount);
            for (int i = 0; i < categoryCount; i++)
            {
                writer.WriteString(snapshot.Categories[i]);
            }

            int packCount = Math.Min(snapshot.Packs?.Length ?? 0, CargoConsoleSnapshot.MaxPacks);
            writer.WriteByte((byte)packCount);
            for (int i = 0; i < packCount; i++)
            {
                CargoPackSnapshot pack = snapshot.Packs[i];
                writer.WriteString(pack.Name);
                writer.WriteString(pack.Category);
                writer.WriteInt32(pack.Cost);
                writer.WriteString(pack.Description);
                writer.WriteString(pack.Manifest);
                writer.WriteString(pack.LockedTo);
                writer.WriteBoolean(pack.NeedsApproval);
            }

            int orderLength = snapshot.Orders?.Length ?? 0;
            int orderCount = Math.Min(orderLength, CargoConsoleSnapshot.MaxOrders);
            writer.WriteByte((byte)orderCount);
            for (int i = orderLength - orderCount; i < orderLength; i++)
            {
                CargoOrderSnapshot order = snapshot.Orders[i];
                writer.WriteInt32(order.Id);
                writer.WriteString(order.PackName);
                writer.WriteInt32(order.Cost);
                writer.WriteString(order.OrderedBy);
                writer.WriteByte(order.State);
                writer.WriteString(order.DecidedBy);
                writer.WriteInt32(order.ArrivesInSeconds);
            }

            int ledgerLength = snapshot.Ledger?.Length ?? 0;
            int ledgerCount = Math.Min(ledgerLength, CargoConsoleSnapshot.MaxLedgerEntries);
            writer.WriteByte((byte)ledgerCount);
            for (int i = ledgerLength - ledgerCount; i < ledgerLength; i++)
            {
                CargoLedgerSnapshot entry = snapshot.Ledger[i];
                writer.WriteInt32(entry.Number);
                writer.WriteInt32(entry.RoundSeconds);
                writer.WriteByte(entry.Kind);
                writer.WriteString(entry.Text);
                writer.WriteInt32(entry.Delta);
                writer.WriteInt32(entry.BalanceAfter);
            }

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
                InterfaceId = reader.ReadString(),
                ModelLabel = reader.ReadString(),
                LocationLabel = reader.ReadString(),
                Balance = reader.ReadInt32(),
                ApprovalThreshold = reader.ReadInt32(),
                ApprovalAccess = reader.ReadString(),
                Powered = reader.ReadBoolean(),
            };

            snapshot.Categories = new string[Math.Min((int)reader.ReadByte(), CargoConsoleSnapshot.MaxCategories)];
            for (int i = 0; i < snapshot.Categories.Length; i++)
            {
                snapshot.Categories[i] = reader.ReadString();
            }

            snapshot.Packs = new CargoPackSnapshot[Math.Min((int)reader.ReadByte(), CargoConsoleSnapshot.MaxPacks)];
            for (int i = 0; i < snapshot.Packs.Length; i++)
            {
                snapshot.Packs[i] = new CargoPackSnapshot
                {
                    Name = reader.ReadString(),
                    Category = reader.ReadString(),
                    Cost = reader.ReadInt32(),
                    Description = reader.ReadString(),
                    Manifest = reader.ReadString(),
                    LockedTo = reader.ReadString(),
                    NeedsApproval = reader.ReadBoolean(),
                };
            }

            snapshot.Orders = new CargoOrderSnapshot[Math.Min((int)reader.ReadByte(), CargoConsoleSnapshot.MaxOrders)];
            for (int i = 0; i < snapshot.Orders.Length; i++)
            {
                snapshot.Orders[i] = new CargoOrderSnapshot
                {
                    Id = reader.ReadInt32(),
                    PackName = reader.ReadString(),
                    Cost = reader.ReadInt32(),
                    OrderedBy = reader.ReadString(),
                    State = reader.ReadByte(),
                    DecidedBy = reader.ReadString(),
                    ArrivesInSeconds = reader.ReadInt32(),
                };
            }

            snapshot.Ledger = new CargoLedgerSnapshot[Math.Min((int)reader.ReadByte(), CargoConsoleSnapshot.MaxLedgerEntries)];
            for (int i = 0; i < snapshot.Ledger.Length; i++)
            {
                snapshot.Ledger[i] = new CargoLedgerSnapshot
                {
                    Number = reader.ReadInt32(),
                    RoundSeconds = reader.ReadInt32(),
                    Kind = reader.ReadByte(),
                    Text = reader.ReadString(),
                    Delta = reader.ReadInt32(),
                    BalanceAfter = reader.ReadInt32(),
                };
            }

            snapshot.RefusalSequence = reader.ReadInt32();
            snapshot.RefusalText = reader.ReadString();
            snapshot.NoticeSequence = reader.ReadInt32();
            snapshot.NoticeText = reader.ReadString();
            return snapshot;
        }
    }
}
