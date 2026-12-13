using SS3D.Systems.Electricity;
using System;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>One APC channel: whether it is fed now, its load, and its Off / On / Auto switch.</summary>
    [UxmlElement]
    public partial class ChannelRow : VisualElement
    {
        public event Action<ApcChannelSetting> SettingChanged;

        private const string ActiveModeClass = "channel-row__mode--active";

        private readonly VisualElement _dot;
        private readonly Label _nameLabel;
        private readonly Label _loadLabel;
        private readonly Button[] _modes = new Button[3];
        private ApcChannelSetting _setting;
        private bool _isOn = true;
        private float _loadKw;

        public ChannelRow()
        {
            AddToClassList("channel-row");

            _dot = new VisualElement();
            _dot.AddToClassList("channel-row__dot");

            VisualElement textColumn = new();
            textColumn.AddToClassList("channel-row__text");

            _nameLabel = new Label("Channel");
            _nameLabel.AddToClassList("channel-row__name");
            _nameLabel.AddToClassList("font-body");

            _loadLabel = new Label("0.0 kW");
            _loadLabel.AddToClassList("channel-row__load");
            _loadLabel.AddToClassList("font-terminal");

            textColumn.Add(_nameLabel);
            textColumn.Add(_loadLabel);

            VisualElement modes = new();
            modes.AddToClassList("channel-row__modes");
            AddMode(modes, ApcChannelSetting.Off, "OFF");
            AddMode(modes, ApcChannelSetting.On, "ON");
            AddMode(modes, ApcChannelSetting.Auto, "AUTO");

            Add(_dot);
            Add(textColumn);
            Add(modes);

            Setting = ApcChannelSetting.Auto;
        }

        [UxmlAttribute]
        public string ChannelName
        {
            get => _nameLabel.text;
            set => _nameLabel.text = value;
        }

        [UxmlAttribute]
        public float LoadKw
        {
            get => _loadKw;
            set
            {
                _loadKw = value;
                _loadLabel.text = $"{value:0.0} kW";
            }
        }

        [UxmlAttribute]
        public ApcChannelSetting Setting
        {
            get => _setting;
            set
            {
                _setting = value;
                for (int i = 0; i < _modes.Length; i++)
                {
                    _modes[i].EnableInClassList(ActiveModeClass, i == (int)value);
                }
            }
        }

        /// <summary>Whether the APC feeds the channel now.</summary>
        [UxmlAttribute]
        public bool IsOn
        {
            get => _isOn;
            set
            {
                _isOn = value;
                EnableInClassList("channel-row--off", !value);
                _dot.EnableInClassList("channel-row__dot--off", !value);
            }
        }

        private void AddMode(VisualElement parent, ApcChannelSetting setting, string text)
        {
            Button mode = new(() => Choose(setting)) { text = text, name = $"mode-{text.ToLowerInvariant()}" };
            mode.AddToClassList("channel-row__mode");
            mode.AddToClassList("font-arcade");
            _modes[(int)setting] = mode;
            parent.Add(mode);
        }

        private void Choose(ApcChannelSetting setting)
        {
            if (setting == _setting)
            {
                return;
            }

            Setting = setting;
            SettingChanged?.Invoke(setting);
        }
    }
}
