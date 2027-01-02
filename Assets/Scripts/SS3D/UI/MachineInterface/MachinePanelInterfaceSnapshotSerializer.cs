using FishNet.Serializing;
using SS3D.Systems.Furniture.TrashRoom;

namespace SS3D.UI.MachineInterface
{
    public static class MachinePanelInterfaceSnapshotSerializer
    {
        public static void WriteMachinePanelInterfaceSnapshot(this Writer writer, MachinePanelInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.Title);
            writer.WriteString(snapshot.Model);
            writer.WriteString(snapshot.Purpose);
            writer.WriteString(snapshot.Status);
            int rows = snapshot.Rows?.Length ?? 0;
            writer.WriteUInt8Unpacked((byte)rows);
            for (int i = 0; i < rows; i++)
            {
                PanelRow row = snapshot.Rows[i];
                writer.WriteString(row.Label);
                writer.WriteString(row.Value);
                int buttons = row.Buttons?.Length ?? 0;
                writer.WriteUInt8Unpacked((byte)buttons);
                for (int b = 0; b < buttons; b++)
                {
                    writer.WriteString(row.Buttons[b].Text);
                    writer.WriteInt32(row.Buttons[b].Action);
                }
            }
        }

        public static MachinePanelInterfaceSnapshot ReadMachinePanelInterfaceSnapshot(this Reader reader)
        {
            MachinePanelInterfaceSnapshot snapshot = new()
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                Title = reader.ReadStringAllocated(),
                Model = reader.ReadStringAllocated(),
                Purpose = reader.ReadStringAllocated(),
                Status = reader.ReadStringAllocated(),
                Rows = new PanelRow[reader.ReadUInt8Unpacked()],
            };
            for (int i = 0; i < snapshot.Rows.Length; i++)
            {
                string label = reader.ReadStringAllocated();
                string value = reader.ReadStringAllocated();
                PanelButton[] buttons = new PanelButton[reader.ReadUInt8Unpacked()];
                for (int b = 0; b < buttons.Length; b++)
                {
                    string text = reader.ReadStringAllocated();
                    buttons[b] = new PanelButton(text, reader.ReadInt32());
                }

                snapshot.Rows[i] = new PanelRow(label, value, buttons);
            }

            return snapshot;
        }
    }
}
