using SS3D.Systems.Furniture.TrashRoom;

namespace SS3D.UI.MachineInterface
{
    /// <summary>What a plain console's window shows (<see cref="IMachinePanel"/>).</summary>
    public struct MachinePanelInterfaceSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public string Title;

        public string Model;

        public string Purpose;

        public string Status;

        public PanelRow[] Rows;
    }
}
