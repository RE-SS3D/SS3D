using System.Collections.Generic;

namespace SS3D.Systems.Examine
{
    /// <summary>
    /// Coarse device state lines, readable at any range (examine.md §2, §7: powered, bolted, panel open).
    /// Only power exists so far; bolts and maintenance panels add keys here when they are built.
    /// </summary>
    public static class ExamineDeviceKeys
    {
        public const string Powered = "examine.device.powered";
        public const string PoweredFallback = "<k=good>Powered</k>.";
        public const string Unpowered = "examine.device.unpowered";
        public const string UnpoweredFallback = "<k=warn>Unpowered</k>.";
        public const string ApcCoverState = "examine.apc.cover";
        public const string ApcCoverStateFallback = "Its cover is {0} and the power cell is {1}.";
        public const string PowerCellCharge = "examine.powercell.charge";
        public const string PowerCellChargeFallback = "Its charge reads <k=amount>{0}%</k>.";
        public const string CellChargerCharge = "examine.cellcharger.charge";
        public const string CellChargerChargeFallback = "Current charge: <k=amount>{0}%</k>.";

        public const string GeneratorFuel = "examine.generator.fuel";
        public const string GeneratorFuelFallback = "Plasma sheets loaded: <k=amount>{0}</k>.";
        public const string GeneratorRunning = "examine.generator.running";
        public const string GeneratorRunningFallback = "It's <k=good>running</k>, set to <k=amount>{0} kW</k>.";
        public const string GeneratorOff = "examine.generator.off";
        public const string GeneratorOffFallback = "It isn't running.";
        public const string GeneratorHot = "examine.generator.hot";
        public const string GeneratorHotFallback = "It's <k=danger>overheating</k>.";

        public const string JanitorialCart = "examine.device.janitorial_cart";
        public const string JanitorialCartFallback = "It is carrying: {0}.";
        public const string VehicleKeyIn = "examine.device.vehicle_key_in";
        public const string VehicleKeyInFallback = "Its key is in it. Whoever rides it can take the key out.";
        public const string VehicleKeyNone = "examine.device.vehicle_key_none";
        public const string VehicleKeyNoneFallback = "It has <k=warn>no key</k> in it. Click it with its key to put it in.";
        public const string JanicartUpgrade = "examine.device.janicart_upgrade";
        public const string JanicartUpgradeFallback = "It has been upgraded with a {0}. A screwdriver takes it out.";
        public const string LightReplacer = "examine.device.light_replacer";
        public const string LightReplacerFallback = "It has <k=amount>{0} lights</k> remaining (plus {1}/{2} fragments).";
        public const string SpraySpray = "examine.device.spray_nozzle_spray";
        public const string SpraySprayFallback = "Its nozzle is set to spray.";
        public const string SprayStream = "examine.device.spray_nozzle_stream";
        public const string SprayStreamFallback = "Its nozzle is set to a stream.";
        public const string GrenadeFuse = "examine.device.grenade_fuse";
        public const string GrenadeFuseFallback = "Its fuse is set to <k=amount>{0} seconds</k>.";
        public const string GrenadePrimed = "examine.device.grenade_primed";
        public const string GrenadePrimedFallback = "<k=warn>It's primed!</k>";
        public const string CardIn = "examine.device.card_in";
        public const string CardInFallback = "{0} is in its card slot.";
        public const string CardNone = "examine.device.card_none";
        public const string CardNoneFallback = "Its card slot is empty.";
        public const string PenIn = "examine.device.pen_in";
        public const string PenInFallback = "{0} is in its pen slot.";
        public const string CellNone = "examine.device.cell_none";
        public const string CellNoneFallback = "It has <k=warn>no power cell</k>.";

        public const string VentOverclocked = "examine.device.vent_overclocked";
        public const string VentOverclockedFallback = "It's <k=warn>overclocked</k>, which is wearing its fan out.";
        public const string VentFanWorn = "examine.device.vent_fan_worn";
        public const string VentFanWornFallback = "Its fan is <k=warn>{0}% worn</k>. A screwdriver would put it right.";
        public const string VentFanBroken = "examine.device.vent_fan_broken";
        public const string VentFanBrokenFallback = "Its fan is <k=danger>broken</k>. A screwdriver would put it right.";

        public static readonly (string Key, string English)[] All =
        {
            (Powered, PoweredFallback), (Unpowered, UnpoweredFallback),
            (ApcCoverState, ApcCoverStateFallback),
            (PowerCellCharge, PowerCellChargeFallback),
            (GeneratorFuel, GeneratorFuelFallback), (GeneratorRunning, GeneratorRunningFallback), (GeneratorOff, GeneratorOffFallback),
            (GeneratorHot, GeneratorHotFallback),
            (CellChargerCharge, CellChargerChargeFallback),
            (JanitorialCart, JanitorialCartFallback),
            (VehicleKeyIn, VehicleKeyInFallback), (VehicleKeyNone, VehicleKeyNoneFallback),
            (JanicartUpgrade, JanicartUpgradeFallback),
            (LightReplacer, LightReplacerFallback),
            (GrenadeFuse, GrenadeFuseFallback), (GrenadePrimed, GrenadePrimedFallback),
            (SpraySpray, SpraySprayFallback), (SprayStream, SprayStreamFallback),
            (CardIn, CardInFallback), (CardNone, CardNoneFallback),
            (PenIn, PenInFallback), (CellNone, CellNoneFallback),
            (VentOverclocked, VentOverclockedFallback), (VentFanWorn, VentFanWornFallback), (VentFanBroken, VentFanBrokenFallback),
        };

        /// <summary>The power line for a device with a power consumer.</summary>
        public static void AppendPower(bool powered, List<ExamineSection> sections)
        {
            sections?.Add(new ExamineSection(powered
                ? ExamineText.Get(Powered, PoweredFallback)
                : ExamineText.Get(Unpowered, UnpoweredFallback)));
        }
    }
}
