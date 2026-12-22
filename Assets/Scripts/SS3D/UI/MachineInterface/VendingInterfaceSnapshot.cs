namespace SS3D.UI.MachineInterface
{
    public struct VendingInterfaceSnapshot
    {
        public const int MaxProducts = 24;

        public const int MaxTrayItems = 4;

        public const int MaxLogEntries = 4;

        public const byte NoVendingProduct = 255;

        /// <summary><see cref="Balance"/> when the viewer's ID isn't read or has no account.</summary>
        public const int NoBalance = -1;

        public int MachineObjectId;

        public string InterfaceId;

        public string Title;

        public string Subtitle;

        public string ModelLabel;

        public string ConnectionStatus;

        public string StockedReadout;

        public bool PowerOk;

        /// <summary>What the player receiving this snapshot may do.</summary>
        public VendingIdState IdState;

        /// <summary>AccessLevel bits the machine asks for; 0 takes any crew ID.</summary>
        public ulong RequiredAccess;

        public byte VendingProductIndex;

        /// <summary>The account balance behind the viewer's ID, or <see cref="NoBalance"/>.</summary>
        public int Balance;

        /// <summary>What is on the menu now, at this viewer's prices.</summary>
        public VendingProductSnapshot[] Products;

        public byte TrayItemCount;

        public VendingTrayItemSnapshot Tray0;

        public VendingTrayItemSnapshot Tray1;

        public VendingTrayItemSnapshot Tray2;

        public VendingTrayItemSnapshot Tray3;

        public byte LogEntryCount;

        public string Log0;

        public string Log1;

        public string Log2;

        public string Log3;
    }
}
