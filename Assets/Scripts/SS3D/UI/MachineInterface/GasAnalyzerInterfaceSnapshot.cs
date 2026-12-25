using SS3D.Systems.Atmospherics.Pipes;

namespace SS3D.UI.MachineInterface
{
    /// <summary>One reading of a handheld gas analyzer (/tg/ <c>gas_mixture_parser</c>).</summary>
    public struct GasAnalyzerInterfaceSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public GasAnalyzerSubjectKind Kind;

        public string Subject;

        /// <summary>False once the holder walked off: the last reading stays on screen.</summary>
        public bool Live;

        public float TemperatureKelvin;

        public float Moles;

        /// <summary>Zero when it isn't known.</summary>
        public float VolumeLitres;

        public GasPanelRow[] Gases;

        public GasLineReading Reading;

        /// <summary>What is wrong with the air, judged by the server on the exact shares; none for a container's gas.</summary>
        public AirAlarmState Hazards;
    }
}
