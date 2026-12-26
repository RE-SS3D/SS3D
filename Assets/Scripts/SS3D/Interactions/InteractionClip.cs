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
    }
}
