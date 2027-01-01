using SS3D.Systems.Electricity;

namespace SS3D.UI.MachineInterface
{
    public struct ApcInterfaceSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public string Title;

        /// <summary>Display name of the room this APC powers; empty when unassigned.</summary>
        public string AreaName;

        /// <summary>Where the three channel switches are set.</summary>
        public ApcBreakers Breakers;

        /// <summary>The channels the APC feeds now.</summary>
        public ApcControlFlags Powered;

        /// <summary>The channels a low cell cuts while they are on Auto, wherever their switches are now.</summary>
        public ApcControlFlags Shed;

        /// <summary>A power wire is cut or was pulsed: nothing is fed, whatever the switches say.</summary>
        public bool Shorted;

        public bool MainBreakerOn;

        public bool ChargeModeOn;

        public byte PowerState;

        public float GridInputKw;

        /// <summary>What the grid could give the room, however little of it the room draws.</summary>
        public float GridAvailableKw;

        public float LoadOutputKw;

        public float BatteryCharge;

        public byte BatteryState;

        public float LightingLoadKw;

        public float EquipmentLoadKw;

        public float EnvironmentLoadKw;

        public bool MultipleApcsInArea;

        public bool AccessGranted;

        public bool AccessScanning;

        public bool AccessDenied;
    }
}
