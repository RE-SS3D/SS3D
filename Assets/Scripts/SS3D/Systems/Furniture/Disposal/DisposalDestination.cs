namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// Where a tagged parcel is bound, /tg/'s <c>TAGGERLOCATIONS</c> in its order, so sort junctions imported from a /tg/
    /// map keep their meaning. Append only: maps save these numbers. Whatever isn't a tagged parcel is <see cref="Disposals"/>.
    /// </summary>
    public enum DisposalDestination : byte
    {
        None = 0,
        Disposals = 1,
        CargoBay = 2,
        QmOffice = 3,
        Engineering = 4,
        CeOffice = 5,
        Atmospherics = 6,
        Security = 7,
        HosOffice = 8,
        Medbay = 9,
        CmoOffice = 10,
        Chemistry = 11,
        Research = 12,
        RdOffice = 13,
        Robotics = 14,
        HopOffice = 15,
        Library = 16,
        Chapel = 17,
        Theatre = 18,
        Bar = 19,
        Kitchen = 20,
        Hydroponics = 21,
        JanitorCloset = 22,
        Genetics = 23,
        ExperimentorLab = 24,
        Ordnance = 25,
        Dormitories = 26,
        Virology = 27,
        Xenobiology = 28,
        LawOffice = 29,
        DetectivesOffice = 30,
    }

    public static class DisposalDestinations
    {
        private static readonly string[] Names =
        {
            "nowhere", "Disposals", "Cargo Bay", "QM Office", "Engineering", "CE Office", "Atmospherics", "Security",
            "HoS Office", "Medbay", "CMO Office", "Chemistry", "Research", "RD Office", "Robotics", "HoP Office", "Library",
            "Chapel", "Theatre", "Bar", "Kitchen", "Hydroponics", "Janitor Closet", "Genetics", "Experimentor Lab",
            "Ordnance", "Dormitories", "Virology", "Xenobiology", "Law Office", "Detective's Office",
        };

        public const int Count = 31;

        public static string NameOf(DisposalDestination destination) =>
            (int)destination < Names.Length ? Names[(int)destination] : Names[0];

        /// <summary>The bit a sort junction's filter keeps <paramref name="destination"/> in.</summary>
        public static long Bit(DisposalDestination destination) => destination == DisposalDestination.None
            ? 0
            : 1L << (int)destination;
    }
}
