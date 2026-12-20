using System;

namespace SS3D.Systems.Substances
{
    /// <summary>The kinds of place that hold matter (2026-12_matter-model.md, Reservoirs), and the External accounts.</summary>
    public enum MatterSiteKind : byte
    {
        None = 0,

        /// <summary>A gas cell, by atmos's cell index.</summary>
        Cell = 1,

        /// <summary>A floor tile's liquid, by atmos's cell index.</summary>
        Floor = 2,

        /// <summary>A container, by the slot it registered.</summary>
        Container = 3,

        /// <summary>A body's stomach and blood, by the slot it registered.</summary>
        Body = 4,

        /// <summary>A gas pipe network, by its network id.</summary>
        Pipe = 5,

        /// <summary>A gas canister, by the slot it registered.</summary>
        Canister = 6,

        /// <summary>A gas tank, by the slot it registered.</summary>
        Tank = 7,

        /// <summary>Outside every reservoir: one of the <see cref="MatterAccount"/>s, which never limit.</summary>
        External = 8,
    }

    /// <summary>
    /// Where matter comes from or goes when it leaves every reservoir (Decision 63). Each keeps a running balance, so a test can
    /// check that what was booked to it is what left the reservoirs (Decision 66).
    /// </summary>
    public enum MatterAccount : byte
    {
        /// <summary>Space: what a breach vents and what radiates away.</summary>
        Space = 0,

        /// <summary>The station's walls, floors and machines: latent heat, the damp they take up (Decision 68), what a freezer or heater moves.</summary>
        Structure = 1,

        /// <summary>Bodies' chemistry: oxygen used, carbon dioxide made.</summary>
        Metabolism = 2,

        /// <summary>Burning: a flame's or spark's heat, and the heat a floor fire's fuel held. What burns is a recipe's conversion, not an account's.</summary>
        Fire = 3,

        /// <summary>Admin, debug, console and test tools (Decision 72).</summary>
        Admin = 4,
        /// <summary>The station's plumbing and stock: what a sink's tap gives and its drain takes, and what a reagent dispenser pours.</summary>
        /// <summary>The station's plumbing: what a sink's tap gives and its drain takes.</summary>
        Supply = 5,

        /// <summary>The supermatter: the plasma, oxygen and heat the crystal gives off, and the bodies it turns to ash.</summary>
        Supermatter = 6,

        /// <summary>Air a disposal unit holds or its flush is carrying down the pipes.</summary>
        Disposal = 7,
    }

    /// <summary>One place in the ledger: a kind and an index within it (Decision 63).</summary>
    public readonly struct MatterSite : IEquatable<MatterSite>
    {
        public readonly MatterSiteKind Kind;
        public readonly int Index;

        public MatterSite(MatterSiteKind kind, int index)
        {
            Kind = kind;
            Index = index;
        }

        public static int AccountCount => 8;

        public bool IsExternal => Kind == MatterSiteKind.External;

        public bool IsNone => Kind == MatterSiteKind.None;

        public MatterAccount Account => (MatterAccount)Index;

        public static MatterSite Cell(int cellIndex) => new(MatterSiteKind.Cell, cellIndex);

        public static MatterSite Floor(int cellIndex) => new(MatterSiteKind.Floor, cellIndex);

        public static MatterSite Container(int slot) => new(MatterSiteKind.Container, slot);

        public static MatterSite Body(int slot) => new(MatterSiteKind.Body, slot);

        public static MatterSite Pipe(int networkId) => new(MatterSiteKind.Pipe, networkId);

        public static MatterSite Canister(int slot) => new(MatterSiteKind.Canister, slot);

        public static MatterSite Tank(int slot) => new(MatterSiteKind.Tank, slot);

        public static MatterSite External(MatterAccount account) => new(MatterSiteKind.External, (int)account);

        public bool Equals(MatterSite other) => Kind == other.Kind && Index == other.Index;

        public override bool Equals(object obj) => obj is MatterSite other && Equals(other);

        public override int GetHashCode() => ((int)Kind << 24) ^ Index;

        public override string ToString() => IsExternal ? $"External({Account})" : $"{Kind}({Index})";

        /// <summary>A sort key: kind first, then index.</summary>
        internal long Key => ((long)Kind << 32) | (uint)Index;
    }
}
