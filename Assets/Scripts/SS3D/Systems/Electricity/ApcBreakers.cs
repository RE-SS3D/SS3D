using System;

namespace SS3D.Systems.Electricity
{
    /// <summary>A channel's switch on the APC panel, /tg/'s three.</summary>
    public enum ApcChannelSetting : byte
    {
        Off = 0,
        On = 1,
        Auto = 2,
    }

    /// <summary>
    /// The three channel switches. Auto feeds until a low cell cuts the channel (<see cref="ApcLoadShedding"/>); On feeds
    /// until the cell is empty, then drops to Off (/tg/ <c>autoset</c>).
    /// </summary>
    [Serializable]
    public struct ApcBreakers
    {
        /// <summary>The channels set to On or Auto.</summary>
        public ApcControlFlags Enabled;

        /// <summary>The channels set to On.</summary>
        public ApcControlFlags Forced;

        public static ApcBreakers AllAuto => new() { Enabled = ApcControlFlags.All };

        public ApcChannelSetting SettingOf(ApcControlFlags channel)
        {
            if ((Forced & channel) != 0)
            {
                return ApcChannelSetting.On;
            }

            return (Enabled & channel) != 0 ? ApcChannelSetting.Auto : ApcChannelSetting.Off;
        }

        public ApcBreakers With(ApcControlFlags channel, ApcChannelSetting setting) => new()
        {
            Enabled = setting == ApcChannelSetting.Off ? Enabled & ~channel : Enabled | channel,
            Forced = setting == ApcChannelSetting.On ? Forced | channel : Forced & ~channel,
        };

        /// <summary>The channels fed while a low cell cuts <paramref name="shed"/>.</summary>
        public ApcControlFlags Feeding(ApcControlFlags shed) => Enabled & (Forced | ~shed);

        /// <summary>The switches after the cell runs out or is taken: a channel forced On is now Off.</summary>
        public ApcBreakers WithForcedOff() => new() { Enabled = Enabled & ~Forced };
    }
}
