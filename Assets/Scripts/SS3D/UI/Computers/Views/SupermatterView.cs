using System.IO;
using SS3D.Systems.Supermatter;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>The crystal in one list: its state, its figures, the gas round it, and whether this device is alerted.</summary>
    public sealed class SupermatterView : ComputerAppView
    {
        /// <summary>Under this the figure is shown as a danger, the crystal's own danger point.</summary>
        private const float LowIntegrity = 50f;

        private SupermatterReading _crystal = new();

        public override string Id => SupermatterApp.AppId;

        internal static string StateOf(SupermatterReading crystal) => crystal.Status switch
        {
            SupermatterStatus.Inactive => "Inactive",
            SupermatterStatus.Notify => "Near its limit",
            SupermatterStatus.Warning => "Warning",
            SupermatterStatus.Danger => "Danger",
            SupermatterStatus.Emergency => "Emergency",
            SupermatterStatus.Delaminating => $"Delaminating: {Mathf.CeilToInt(crystal.Countdown)} s",
            _ => "Normal",
        };

        protected override void Read(BinaryReader data) => _crystal = SupermatterReading.Read(data);

        protected override void Draw(ComputerPage page)
        {
            if (!_crystal.HasCrystal)
            {
                page.Body.Add(ComputerParts.Prompt("No crystal found"));
                return;
            }

            page.AddRow(Marked(ComputerParts.Fact("State", StateOf(_crystal)), _crystal.Status >= SupermatterStatus.Warning));
            page.AddRow(Marked(ComputerParts.Measured("Integrity", $"{_crystal.Integrity:0.0}%", _crystal.Integrity / 100f), _crystal.Integrity < LowIntegrity));
            page.AddRow(ComputerParts.Fact("Energy", $"{_crystal.Energy:N0} MeV"));
            page.AddRow(Marked(ComputerParts.Fact("Gas", $"{_crystal.Kelvin:0} K, limit {_crystal.KelvinLimit:0} K"), _crystal.Kelvin > _crystal.KelvinLimit));
            page.AddRow(ComputerParts.Fact("Amount", $"{_crystal.Moles:0.0} mol"));
            page.AddRow(ComputerParts.Fact("Waste", $"×{_crystal.Waste:0.00}"));
            page.AddRow(ComputerParts.Choice("Alert this device", _crystal.Watched, false, () => Send(SupermatterApp.Watch, _crystal.Watched ? 0 : 1)));

            if (_crystal.Gases.Count > 0)
            {
                page.AddRow(ComputerParts.Head("Gas it takes in"));
            }

            foreach ((string name, float share) in _crystal.Gases)
            {
                page.AddRow(ComputerParts.Measured(name, $"{100f * share:0.0}%", share));
            }
        }

        private static VisualElement Marked(VisualElement fact, bool danger)
        {
            fact.EnableInClassList("is-danger", danger);
            return fact;
        }
    }
}
