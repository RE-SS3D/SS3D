namespace SS3D.Systems.Electricity
{
    /// <summary>An APC that cuts its Auto channels as its cell drains.</summary>
    public interface IApcLoadShedder
    {
        /// <summary>Server: cut or restore channels for the cell's charge now.</summary>
        void ServerShedForCellCharge();
    }

    /// <summary>
    /// Which channels a cell's charge cuts, at /tg/'s numbers: equipment below 30% (<c>APC_CHANNEL_EQUIP_TRESHOLD</c>),
    /// lights below 15% (<c>APC_CHANNEL_LIGHT_TRESHOLD</c>), and everything when it is empty.
    /// </summary>
    public static class ApcLoadShedding
    {
        public const float EquipmentBelow = 0.30f;
        public const float LightingBelow = 0.15f;

        /// <summary>A cut channel comes back this far past its threshold, so a cell hovering on one doesn't strobe the room.</summary>
        public const float Margin = 0.05f;

        // A refill stage stops exactly at threshold + margin, which float sums can leave a hair short.
        private const float Rounding = 0.0001f;

        /// <param name="cellCharge">0 to 1.</param>
        /// <param name="cut">What is cut now.</param>
        public static ApcControlFlags Shed(float cellCharge, ApcControlFlags cut) =>
            CutIfLow(ApcControlFlags.Equipment, EquipmentBelow, cellCharge, cut)
            | CutIfLow(ApcControlFlags.Lighting, LightingBelow, cellCharge, cut)
            | CutIfLow(ApcControlFlags.Environment, 0f, cellCharge, cut);

        private static ApcControlFlags CutIfLow(ApcControlFlags channel, float threshold, float charge, ApcControlFlags cut)
        {
            bool low = charge <= 0f || charge < threshold || ((cut & channel) != 0 && charge < threshold + Margin - Rounding);
            return low ? channel : ApcControlFlags.None;
        }
    }
}
