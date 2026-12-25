namespace SS3D.UI.MachineInterface
{
    /// <summary>What a fuel generator's panel shows (/tg/ <c>PortableGenerator.jsx</c>'s data, electricity.md §2).</summary>
    public struct GeneratorInterfaceSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public string Subtitle;

        public bool Running;

        /// <summary>/tg/ <c>anchored</c>: it only starts bolted down.</summary>
        public bool Bolted;

        public byte Sheets;

        /// <summary>Whether it has anything left to burn: the last sheet may be out of the bay and still burning.</summary>
        public bool HasFuel;

        /// <summary>Until it runs dry at this level.</summary>
        public ushort SecondsLeft;

        public byte Level;

        public float LevelKw;

        /// <summary>The limiter is out: one more level, which overheats it.</summary>
        public bool LimiterOff;

        /// <summary>/tg/ <c>current_heat</c>; it blows up past 300.</summary>
        public ushort Heat;
    }
}
