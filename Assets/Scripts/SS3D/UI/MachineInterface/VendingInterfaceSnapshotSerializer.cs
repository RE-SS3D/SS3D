using System;
using FishNet.Serializing;
using SS3D.Systems.Economy;

namespace SS3D.UI.MachineInterface
{
    public static class VendingInterfaceSnapshotSerializer
    {
        public static void WriteVendingInterfaceSnapshot(this Writer writer, VendingInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.Title);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteString(snapshot.ModelLabel);
            writer.WriteString(snapshot.ConnectionStatus);
            writer.WriteString(snapshot.StockedReadout);
            writer.WriteBoolean(snapshot.PowerOk);
            writer.WriteUInt8Unpacked((byte)snapshot.IdState);
            writer.WriteUInt64(snapshot.RequiredAccess);
            writer.WriteUInt8Unpacked(snapshot.VendingProductIndex);
            writer.WriteInt32(snapshot.Balance);

            int productCount = Math.Min(snapshot.Products?.Length ?? 0, VendingInterfaceSnapshot.MaxProducts);
            writer.WriteUInt8Unpacked((byte)productCount);
            for (int i = 0; i < productCount; i++)
            {
                WriteProduct(writer, snapshot.Products[i]);
            }

            int trayCount = snapshot.TrayItemCount;
            if (trayCount > VendingInterfaceSnapshot.MaxTrayItems)
            {
                trayCount = VendingInterfaceSnapshot.MaxTrayItems;
            }

            writer.WriteUInt8Unpacked((byte)trayCount);
            for (int i = 0; i < trayCount; i++)
            {
                WriteTrayItem(writer, GetTrayItem(snapshot, i));
            }

            int logCount = snapshot.LogEntryCount;
            if (logCount > VendingInterfaceSnapshot.MaxLogEntries)
            {
                logCount = VendingInterfaceSnapshot.MaxLogEntries;
            }

            writer.WriteUInt8Unpacked((byte)logCount);
            for (int i = 0; i < logCount; i++)
            {
                writer.WriteString(GetLogEntry(snapshot, i));
            }
        }

        public static VendingInterfaceSnapshot ReadVendingInterfaceSnapshot(this Reader reader)
        {
            VendingInterfaceSnapshot snapshot = new()
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                Title = reader.ReadStringAllocated(),
                Subtitle = reader.ReadStringAllocated(),
                ModelLabel = reader.ReadStringAllocated(),
                ConnectionStatus = reader.ReadStringAllocated(),
                StockedReadout = reader.ReadStringAllocated(),
                PowerOk = reader.ReadBoolean(),
                IdState = (VendingIdState)reader.ReadUInt8Unpacked(),
                RequiredAccess = reader.ReadUInt64(),
                VendingProductIndex = reader.ReadUInt8Unpacked(),
                Balance = reader.ReadInt32(),
            };

            snapshot.Products = new VendingProductSnapshot[Math.Min((int)reader.ReadUInt8Unpacked(), VendingInterfaceSnapshot.MaxProducts)];
            for (int i = 0; i < snapshot.Products.Length; i++)
            {
                snapshot.Products[i] = ReadProduct(reader);
            }

            snapshot.TrayItemCount = reader.ReadUInt8Unpacked();
            if (snapshot.TrayItemCount > VendingInterfaceSnapshot.MaxTrayItems)
            {
                snapshot.TrayItemCount = VendingInterfaceSnapshot.MaxTrayItems;
            }

            for (int i = 0; i < snapshot.TrayItemCount; i++)
            {
                VendingTrayItemSnapshot trayItem = ReadTrayItem(reader);
                SetTrayItem(ref snapshot, i, trayItem);
            }

            snapshot.LogEntryCount = reader.ReadUInt8Unpacked();
            if (snapshot.LogEntryCount > VendingInterfaceSnapshot.MaxLogEntries)
            {
                snapshot.LogEntryCount = VendingInterfaceSnapshot.MaxLogEntries;
            }

            for (int i = 0; i < snapshot.LogEntryCount; i++)
            {
                string logEntry = reader.ReadStringAllocated();
                SetLogEntry(ref snapshot, i, logEntry);
            }

            return snapshot;
        }

        private static void WriteProduct(Writer writer, VendingProductSnapshot product)
        {
            writer.WriteUInt8Unpacked(product.Index);
            writer.WriteString(product.Name);
            writer.WriteString(product.ItemId);
            writer.WriteInt32(product.Stock);
            writer.WriteInt32(product.Price);
            writer.WriteUInt8Unpacked((byte)product.Tier);
        }

        private static VendingProductSnapshot ReadProduct(Reader reader)
        {
            return new VendingProductSnapshot
            {
                Index = reader.ReadUInt8Unpacked(),
                Name = reader.ReadStringAllocated(),
                ItemId = reader.ReadStringAllocated(),
                Stock = reader.ReadInt32(),
                Price = reader.ReadInt32(),
                Tier = (VendorTier)reader.ReadUInt8Unpacked(),
            };
        }

        private static void WriteTrayItem(Writer writer, VendingTrayItemSnapshot trayItem)
        {
            writer.WriteInt32(trayItem.Id);
            writer.WriteString(trayItem.Name);
            writer.WriteString(trayItem.ItemId);
        }

        private static VendingTrayItemSnapshot ReadTrayItem(Reader reader)
        {
            return new VendingTrayItemSnapshot
            {
                Id = reader.ReadInt32(),
                Name = reader.ReadStringAllocated(),
                ItemId = reader.ReadStringAllocated(),
            };
        }

        private static VendingTrayItemSnapshot GetTrayItem(VendingInterfaceSnapshot snapshot, int index)
        {
            return index switch
            {
                0 => snapshot.Tray0,
                1 => snapshot.Tray1,
                2 => snapshot.Tray2,
                3 => snapshot.Tray3,
                _ => default,
            };
        }

        private static void SetTrayItem(ref VendingInterfaceSnapshot snapshot, int index, VendingTrayItemSnapshot trayItem)
        {
            switch (index)
            {
                case 0:
                {
                    snapshot.Tray0 = trayItem;
                    break;
                }

                case 1:
                {
                    snapshot.Tray1 = trayItem;
                    break;
                }

                case 2:
                {
                    snapshot.Tray2 = trayItem;
                    break;
                }

                case 3:
                {
                    snapshot.Tray3 = trayItem;
                    break;
                }
            }
        }

        private static string GetLogEntry(VendingInterfaceSnapshot snapshot, int index)
        {
            return index switch
            {
                0 => snapshot.Log0,
                1 => snapshot.Log1,
                2 => snapshot.Log2,
                3 => snapshot.Log3,
                _ => string.Empty,
            };
        }

        private static void SetLogEntry(ref VendingInterfaceSnapshot snapshot, int index, string value)
        {
            switch (index)
            {
                case 0:
                {
                    snapshot.Log0 = value;
                    break;
                }

                case 1:
                {
                    snapshot.Log1 = value;
                    break;
                }

                case 2:
                {
                    snapshot.Log2 = value;
                    break;
                }

                case 3:
                {
                    snapshot.Log3 = value;
                    break;
                }
            }
        }
    }
}
