using System;
using SS3D.Systems.Electricity;
using SS3D.UI.MachineInterface.Components;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>One APC channel: its load, whether it is fed now, and its Auto, On and Off.</summary>
    public sealed class WtChannel : WtRow
    {
        public event Action<ApcChannelSetting> Chosen;

        private readonly WtReading _load = new("kW");
        private readonly WtLiveNumber _word = new("wt-row__word");
        private readonly WtSwitch _auto;
        private readonly WtSwitch _on;
        private readonly WtSwitch _off;

        public WtChannel(string icon, string text)
            : base(icon, text)
        {
            AddToClassList("wt-channel");
            _auto = Choice("auto", "AUTO", "mode-auto", ApcChannelSetting.Auto);
            _on = Choice("power", "ON", "mode-on", ApcChannelSetting.On);
            _off = Choice("off", "OFF", "mode-off", ApcChannelSetting.Off);
            Add(_load);
            Add(_word);
            Add(_auto);
            Add(_on);
            Add(_off);
        }

        public void Set(ApcChannelSetting setting, bool fed, bool cut, float loadKw)
        {
            StatusTone tone = cut ? StatusTone.Danger : StatusTone.Success;
            _load.Set($"{loadKw:0.0}", tone);
            _word.Set(fed ? "ON" : cut ? "CUT" : "OFF");
            WtParts.ApplyTone(_word, tone);
            _word.EnableInClassList("wt-row__word--off", !fed && !cut);
            EnableInClassList("wt-channel--fed", fed);
            _auto.Set(setting == ApcChannelSetting.Auto);
            _on.Set(setting == ApcChannelSetting.On);
            _off.Set(setting == ApcChannelSetting.Off);
        }

        public void SetSwitchable(bool switchable)
        {
            _auto.SetEnabled(switchable);
            _on.SetEnabled(switchable);
            _off.SetEnabled(switchable);
        }

        private WtSwitch Choice(string icon, string text, string choiceName, ApcChannelSetting setting) =>
            new(icon, text, "wt-switch--third", () => Chosen?.Invoke(setting)) { name = choiceName };
    }
}
