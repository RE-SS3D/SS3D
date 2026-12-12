using SS3D.Systems.Electricity;

namespace SS3D.UI.MachineInterface
{
    public struct ApcInterfaceSnapshot
    {
        public const int MaxDiagnostics = 6;

        public int MachineObjectId;

        public string InterfaceId;

        public string Title;

        /// <summary>Display name of the room this APC powers; empty when unassigned.</summary>
        public string AreaName;

        /// <summary>Where the three channel switches are set.</summary>
        public ApcBreakers Breakers;

        /// <summary>The channels the APC feeds now.</summary>
        public ApcControlFlags Powered;

        public bool MainBreakerOn;

        public bool ChargeModeOn;


        public byte PowerState;

        public float GridInputKw;

        public float LoadOutputKw;

        public float BatteryCharge;

        public byte BatteryState;

        /// <summary>False when the slot behind the cover is empty; the panel then reads "No power cell installed.".</summary>
        public bool CellPresent;

        public float LightingLoadKw;

        public float EquipmentLoadKw;

        public float EnvironmentLoadKw;

        public bool MultipleApcsInArea;

        public bool AccessGranted;

        public bool AccessScanning;

        public bool AccessDenied;

        public int DiagnosticCount;

        public ApcDiagnosticSnapshot Diagnostic0;

        public ApcDiagnosticSnapshot Diagnostic1;

        public ApcDiagnosticSnapshot Diagnostic2;

        public ApcDiagnosticSnapshot Diagnostic3;

        public ApcDiagnosticSnapshot Diagnostic4;

        public ApcDiagnosticSnapshot Diagnostic5;
    }
}
