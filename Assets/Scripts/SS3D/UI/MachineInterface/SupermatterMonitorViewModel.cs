using System.Collections.Generic;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>One line under a headline row or a gas: a factor's name and value.</summary>
    public sealed class SupermatterFactorView
    {
        public string Name { get; set; }

        public string ValueText { get; set; }

        public StatusTone Tone { get; set; } = StatusTone.Neutral;
    }

    /// <summary>A headline row: its value, its bar and, when opened, the factors behind it.</summary>
    public sealed class SupermatterMetricView
    {
        /// <summary>Stable key the binder remembers open rows by.</summary>
        public string Key { get; set; }

        public string Name { get; set; }

        /// <summary>Small text after the name, e.g. the temperature limit; empty for none.</summary>
        public string Sub { get; set; } = string.Empty;

        public string ValueText { get; set; }

        /// <summary>Bar fill, 0–100.</summary>
        public float BarPercent { get; set; }

        /// <summary>Where the limit tick sits, 0–100; below 0 for no tick.</summary>
        public float LimitPercent { get; set; } = -1f;

        public StatusTone Tone { get; set; } = StatusTone.Neutral;

        public List<SupermatterFactorView> Factors { get; } = new();
    }

    /// <summary>A gas in the absorbed mix and what it does to the crystal at 100 %.</summary>
    public sealed class SupermatterGasView
    {
        public string Symbol { get; set; }

        public string Name { get; set; }

        public Color Color { get; set; }

        public float Percent { get; set; }

        public string PercentText { get; set; }

        public string Words { get; set; }

        public List<SupermatterFactorView> Effects { get; } = new();
    }

    public sealed class SupermatterMonitorViewModel : IMachineInterfaceViewModel
    {
        public const string DefaultDeviceKind = "Supermatter Monitor";

        public string Title { get; set; } = "SUPERMATTER";

        public string ModelLabel { get; set; } = "SM-1 · supermatter monitor";

        public string Subtitle { get; set; } = DefaultDeviceKind;

        public bool Powered { get; set; } = true;

        public bool HasCrystal { get; set; }

        public StatusTone StatusTone { get; set; } = StatusTone.Neutral;

        public string StatusText { get; set; } = "No crystal";

        public string StatusDetail { get; set; } = string.Empty;

        /// <summary>The chip's short code beside the headline, as the other panels' (NOMINAL, OVER …).</summary>
        public string StatusBadge { get; set; } = "NONE";

        public bool CountdownVisible { get; set; }

        public string CountdownTitle { get; set; } = string.Empty;

        public string CountdownWords { get; set; } = string.Empty;

        public float CountdownPercent { get; set; }

        public List<SupermatterMetricView> Metrics { get; } = new();

        public List<GasMixSegment> Segments { get; } = new();

        public List<SupermatterGasView> Gases { get; } = new();

        /// <summary>Under the gas rows: the mix's moles and temperature, or that there's none.</summary>
        public string GasSummary { get; set; } = "No gas absorbed";
    }
}
