namespace SS3D.Interactions
{
    /// <summary>
    /// The gesture a body plays for an interaction, declared by the interaction (<see cref="Interfaces.IInteraction.Clip"/>).
    /// <c>InteractionAnimation.ChooseClip</c> turns it into a take, by the height of what the hand reaches and, for a
    /// locker door, whether it shuts.
    /// </summary>
    public enum InteractionClip
    {
        None = 0,

        /// <summary>Reach for something and take it: the floor bend when it's low.</summary>
        PickUp = 1,

        /// <summary>Put the held item down: the floor bend when the spot is low.</summary>
        PutDown = 2,

        /// <summary>A standing shove; the floor bend when the spot pushed is low.</summary>
        Shove = 3,

        /// <summary>Swing a locker door open or shut.</summary>
        LockerDoor = 4,

        /// <summary>Tap a locker's lock.</summary>
        LockerTap = 5,

        LightSwitch = 6,

        Drink = 7,

        /// <summary>Open the held can with the other hand.</summary>
        OpenCan = 8,

        /// <summary>A reach out to a handle or panel: a door, a charge, the nuke, a quick hand-assembly step.</summary>
        Reach = 9,

        /// <summary>Down on one knee for a timed step at the floor.</summary>
        Kneel = 10,

        /// <summary>Both hands at a wall or frame for a timed step.</summary>
        WallWork = 11,

        /// <summary>Step in, both arms round someone, and let go.</summary>
        Hug = 12,

        /// <summary>Step in and pat someone on the head.</summary>
        PatHead = 13,

        /// <summary>Raise the held smoke to the lips for a puff.</summary>
        Smoke = 14,

        /// <summary>Keep it there for a longer drag: starts at the lips.</summary>
        SmokeHold = 15,

        /// <summary>Bring the held lighter to the smoke in the other hand.</summary>
        LightHeld = 16,

        /// <summary>Bring the held lighter up to the smoke in the mouth.</summary>
        LightMouth = 17,

        /// <summary>Put the held smoke between the lips.</summary>
        SmokeToMouth = 18,

        /// <summary>Take the smoke from the lips.</summary>
        SmokeFromMouth = 19,

        /// <summary>Flip the held pack open and pull a cigarette out with the other hand.</summary>
        TakeCigarette = 20,

        /// <summary>Hold what is in the hand out to someone, upright and level (a light); down to them on the floor.</summary>
        HoldOut = 21,

        /// <summary>Bring the held food or drink to someone's mouth and keep it there while the interaction lasts; down to them on the floor.</summary>
        ToMouth = 22,

        /// <summary>Drive the held injector into your own thigh.</summary>
        IntoThigh = 23,

        /// <summary>Press the held injector to someone else: its needle to the spot; down to them on the floor.</summary>
        Jab = 24,
    }
}
