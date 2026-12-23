using SS3D.Systems.Gravity;

namespace SS3D.UI.MachineInterface
{
    /// <summary>What the gravity generator's panel shows (/tg/ <c>GravityGenerator.jsx</c>'s data, design gravity.md §3).</summary>
    public struct GravityGeneratorInterfaceSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public string Subtitle;

        /// <summary>/tg/ <c>operational</c>: false would show "No data available".</summary>
        public bool Operational;

        /// <summary>/tg/ <c>breaker</c>: the Power button.</summary>
        public bool Breaker;

        /// <summary>/tg/ <c>on</c>: it gives the station gravity.</summary>
        public bool On;

        /// <summary>/tg/ <c>charging_state</c>.</summary>
        public GravityChargeState Charging;

        /// <summary>/tg/ <c>charge_count</c>, 0 to 100.</summary>
        public byte ChargePercent;

        /// <summary>Whether its room's APC feeds it: shown under the breaker, so a tripped breaker reads apart from a dead APC.</summary>
        public bool Powered;
    }
}
