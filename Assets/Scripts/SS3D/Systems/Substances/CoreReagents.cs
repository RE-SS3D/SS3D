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
        private static ushort CachedBlood = ReagentRegistry.None;
        private static ushort CachedWater = ReagentRegistry.None;
        private static ushort CachedVomit = ReagentRegistry.None;
        private static ushort CachedUrine = ReagentRegistry.None;
        private static ushort CachedFeces = ReagentRegistry.None;

        public static ushort Blood => Resolve() ? CachedBlood : ReagentRegistry.None;

        public static ushort Water => Resolve() ? CachedWater : ReagentRegistry.None;

        public static ushort Vomit => Resolve() ? CachedVomit : ReagentRegistry.None;

        public static ushort Urine => Resolve() ? CachedUrine : ReagentRegistry.None;

        public static ushort Feces => Resolve() ? CachedFeces : ReagentRegistry.None;

        private static bool Resolve()
        {
            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            if (registry == null)
            {
                return false;
            }

            if (!ReferenceEquals(registry, Resolved))
            {
                CachedBlood = registry.IndexOf(ReagentIds.Blood);
                CachedWater = registry.IndexOf(ReagentIds.Water);
                CachedVomit = registry.IndexOf(ReagentIds.Vomit);
                CachedUrine = registry.IndexOf(ReagentIds.Urine);
                CachedFeces = registry.IndexOf(ReagentIds.Feces);
                Resolved = registry;
            }

            return true;
        }
    }
}
