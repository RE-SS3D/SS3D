using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Entities.Grabbing
{
    /// <summary>How tight the grip on a dragged person is (main-hud.md §7). Each step takes another Ctrl + click on them.</summary>
    public enum GrabStage : byte
    {
        /// <summary>The plain drag: they trail on the rope, and walk out of it.</summary>
        Drag = 0,

        /// <summary>Held against the holder's chest: they can't walk off, and their hands do nothing.</summary>
        Hold = 1,

        /// <summary>Held by the neck: they can't breathe (<c>ChokeModifier</c>).</summary>
        Choke = 2,
    }

    /// <summary>
    /// The grip on a dragged body as every peer knows it: the hand that has them, how tight, and whether they are struggling.
    /// It travels as the detail byte of the body's drag event (<c>BodyTimeline</c>), so a hold needs no synced state of its own:
    /// bit 0 the hand, bits 1 and 2 the stage, bit 3 the struggle.
    /// </summary>
    public readonly struct GrabGrip
    {
        private const int StageShift = 1;
        private const int StageMask = 0b11;
        private const int StrugglingBit = 1 << 3;

        public GrabGrip(HandSide hand, GrabStage stage = GrabStage.Drag, bool struggling = false)
        {
            Hand = hand;
            Stage = stage;
            Struggling = struggling;
        }

        public HandSide Hand { get; }

        public GrabStage Stage { get; }

        /// <summary>They are working their way out of it.</summary>
        public bool Struggling { get; }

        public byte Packed => (byte)((int)Hand | ((int)Stage << StageShift) | (Struggling ? StrugglingBit : 0));

        public static GrabGrip Unpack(byte packed) => new((HandSide)(packed & 1), (GrabStage)((packed >> StageShift) & StageMask),
            (packed & StrugglingBit) != 0);

        /// <summary>
        /// The same hand with another stage. A struggle goes on against the new grip, or easing a choke and closing it again
        /// would undo one; a plain drag leaves nothing to struggle against.
        /// </summary>
        public GrabGrip At(GrabStage stage) => new(Hand, stage, Struggling && stage != GrabStage.Drag);

        public GrabGrip With(bool struggling) => new(Hand, Stage, struggling);
    }
}
