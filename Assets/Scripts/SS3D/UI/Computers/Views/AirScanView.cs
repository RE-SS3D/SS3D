using System.IO;
using SS3D.Systems.Atmospherics;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>Pressure, temperature and what the air is made of, read again every second.</summary>
    public sealed class AirScanView : ComputerAppView
    {
        private const float ZeroCelsius = 273.15f;

        private AirReading _air = new();

        public override string Id => AirScanApp.AppId;

        protected override void Read(BinaryReader data) => _air = AirReading.Read(data);

        protected override void Draw(ComputerPage page)
        {
            if (!_air.HasAir)
            {
                page.Body.Add(ComputerParts.Prompt("No air here"));
                return;
            }

            page.AddRow(ComputerParts.Fact("Pressure", $"{_air.Kpa:0.0} kPa"));
            page.AddRow(ComputerParts.Fact("Heat", $"{_air.Kelvin - ZeroCelsius:0} °C ({_air.Kelvin:0} K)"));
            page.AddRow(ComputerParts.Head("Gases"));
            foreach ((string name, float share, bool toxic) in _air.Gases)
            {
                VisualElement gas = ComputerParts.Measured(name, $"{100f * share:0.0}%", share);
                gas.EnableInClassList("is-danger", toxic);
                page.AddRow(gas);
            }
        }
    }
}
