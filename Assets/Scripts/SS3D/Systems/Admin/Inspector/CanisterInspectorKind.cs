using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// A gas canister or large tank: its gas's temperature and pressure, as the Tile kind's Atmosphere section has them for
    /// a cell, beside what the casing holds and how worn it is. Both edits go through the ledger from the admin account; the
    /// canister then strains, leaks and bursts by its own rules. Unlike a cell, an empty canister has no mix to scale or heat.
    /// </summary>
    public sealed class CanisterInspectorKind : IInspectorKind
    {
        public const string TemperatureKey = "canister.temperature";
        public const string PressureKey = "canister.pressure";

        /// <summary>Over twice what a large tank holds.</summary>
        public const float MaxPressure = 100000f;

        /// <summary>Not empty: an undo could not bring back a mix it no longer has.</summary>
        private const float MinPressure = 1f;

        private const float Kelvin = 273.15f;
        private const string Gone = "It holds no gas";

        public int Order => 350;

        public bool Matches(InspectSubject subject) => subject.Root != null && subject.Root.GetComponent<GasCanister>() != null;

        public void Build(InspectSubject subject, InspectBuilder builder)
        {
            GasCanister canister = subject.Root.GetComponent<GasCanister>();
            builder.Header(GenericInspectorKind.DisplayName(subject.Root), GenericInspectorKind.PrefabId(subject.Root), "gas", "atmos");
            if (canister.IsBurst)
                builder.SetStatus("Burst", "danger", "explode");
            else if (canister.IsStraining)
                builder.SetStatus("Over its limit", "danger", "warn");
            else if (canister.IsNearLimit)
                builder.SetStatus("Near its limit", "warn", "warn");

            GasSection(builder, canister);
            CasingSection(builder, canister);
            GenericInspectorKind.ObjectSection(subject, builder);
        }

        private static void GasSection(InspectBuilder builder, GasCanister canister)
        {
            InspectSectionBuilder section = builder.Section("Gas", "gas", "atmos");
            CanisterContents contents = canister.Contents;
            if (canister.IsBurst || contents == null || contents.TotalMoles <= 0f)
            {
                section.Text("Gas", "None");
                return;
            }

            float celsius = Mathf.Round((contents.Temperature - Kelvin) * 10f) / 10f;
            float pressure = Mathf.Round(contents.PressureKpa * 10f) / 10f;
            section.Number(TemperatureKey, "Temperature", celsius, -Kelvin, TileInspectorAir.MaxCelsius, "°C",
                c => Require(contents.SetKelvinNow(Cells, c + Kelvin, MatterAccount.Admin)));
            section.Number(PressureKey, "Pressure", pressure, MinPressure, MaxPressure, "kPa",
                kpa => Require(contents.SetPressureNow(Cells, kpa, MatterAccount.Admin)));
        }

        private static void CasingSection(InspectBuilder builder, GasCanister canister)
        {
            if (canister.IsBurst || !canister.TryGetComponent(out BreakableDevice casing) || casing.MaxIntegrity <= 0f)
                return;

            InspectSectionBuilder section = builder.Section("Casing", "wrench", "atmos");
            float whole = casing.Integrity / casing.MaxIntegrity;
            section.Meter("Integrity", whole, $"{Mathf.RoundToInt(whole * 100f)}%", whole < BreakableDevice.DentedFraction ? "danger" : "ok");
            section.Text("Holds", $"{canister.ServerLimitKpa:F0} kPa");
            section.Text("Holes", canister.Holes.Count.ToString());
        }

        private static AtmosLedgerSite Cells => SubSystems.Get<AtmosSubSystem>().LedgerSite;

        private static void Require(bool done)
        {
            if (!done)
                throw new InspectRefusedException(Gone);
        }
    }
}
