namespace SS3D.Systems.Electricity
{
    /// <summary>What an APC's panel shows of its switches, for those who read it from afar.</summary>
    public interface IApcPanel : IApcChannelSource, IPowerStorage
    {
        /// <summary>False while the panel is dead: broken, no cell, or a flat one with no grid.</summary>
        bool PanelLit { get; }

        bool MainBreakerOn { get; }

        ApcChannelSetting SettingOf(ApcControlFlags channel);
    }
}
