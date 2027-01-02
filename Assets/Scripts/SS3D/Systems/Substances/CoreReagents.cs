#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The registry indices of the reagents gameplay code names (<see cref="ReagentIds"/>), resolved once for the registry in
    /// use and again only when it changes: runtime code passes these, never the ids (analyzer rule SS3D0010). Each is
    /// <see cref="ReagentRegistry.None"/> before substances are up.
    /// </summary>
    [ReagentIdBoundary("resolves the core reagents' ids once a registry")]
    public static class CoreReagents
    {
        private static ReagentRegistry Resolved;
        private static Indices Cached;

        public static ushort Blood => Resolve() ? Cached.Blood : ReagentRegistry.None;

        public static ushort Water => Resolve() ? Cached.Water : ReagentRegistry.None;

        public static ushort Vomit => Resolve() ? Cached.Vomit : ReagentRegistry.None;

        public static ushort Urine => Resolve() ? Cached.Urine : ReagentRegistry.None;

        public static ushort Feces => Resolve() ? Cached.Feces : ReagentRegistry.None;

        public static ushort Oxygen => Resolve() ? Cached.Oxygen : ReagentRegistry.None;

        public static ushort Plasma => Resolve() ? Cached.Plasma : ReagentRegistry.None;

        public static ushort CarbonDioxide => Resolve() ? Cached.CarbonDioxide : ReagentRegistry.None;

        public static ushort WeldingFuel => Resolve() ? Cached.WeldingFuel : ReagentRegistry.None;

        public static ushort SpaceCleaner => Resolve() ? Cached.SpaceCleaner : ReagentRegistry.None;

        public static ushort Oil => Resolve() ? Cached.Oil : ReagentRegistry.None;

        private static bool Resolve()
        {
            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            if (registry == null)
            {
                return false;
            }

            if (!ReferenceEquals(registry, Resolved))
            {
                Cached = new Indices(registry);
                Resolved = registry;
            }

            return true;
        }

        private readonly struct Indices
        {
            public readonly ushort Blood;
            public readonly ushort Water;
            public readonly ushort Vomit;
            public readonly ushort Urine;
            public readonly ushort Feces;
            public readonly ushort Oxygen;
            public readonly ushort Plasma;
            public readonly ushort CarbonDioxide;
            public readonly ushort WeldingFuel;
            public readonly ushort SpaceCleaner;
            public readonly ushort Oil;

            public Indices(ReagentRegistry registry)
            {
                Blood = registry.IndexOf(ReagentIds.Blood);
                Water = registry.IndexOf(ReagentIds.Water);
                Vomit = registry.IndexOf(ReagentIds.Vomit);
                Urine = registry.IndexOf(ReagentIds.Urine);
                Feces = registry.IndexOf(ReagentIds.Feces);
                Oxygen = registry.IndexOf(ReagentIds.Oxygen);
                Plasma = registry.IndexOf(ReagentIds.Plasma);
                CarbonDioxide = registry.IndexOf(ReagentIds.CarbonDioxide);
                WeldingFuel = registry.IndexOf(ReagentIds.WeldingFuel);
                SpaceCleaner = registry.IndexOf(ReagentIds.SpaceCleaner);
                Oil = registry.IndexOf(ReagentIds.Oil);
            }
        }
    }
}
