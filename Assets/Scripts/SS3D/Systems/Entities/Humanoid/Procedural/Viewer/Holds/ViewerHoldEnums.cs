namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>What the Item holds panel edits: the item's own grip and hold, or the hand pose its hold style gives every item.</summary>
    public enum ViewerHoldTab
    {
        /// <summary>This item: where each hand grips it, and which hold carries it.</summary>
        Grip,
        /// <summary>The hold style's hand pose (arm, wrist, fingers, grip point): shared by every item held that way.</summary>
        Pose,
    }

    /// <summary>What a combat hold's gizmo and numbers edit: the weapon's place, or where one of the hands grips it.</summary>
    public enum ViewerCombatTarget
    {
        /// <summary>Where the weapon sits (in the chest's or the body's frame); both hands follow it. Only while the weapon is placed from the body.</summary>
        Weapon,
        /// <summary>Where the hand that holds the weapon grips it (the trigger hand).</summary>
        TriggerHand,
        /// <summary>Where the other hand grips the weapon.</summary>
        OtherHand,
    }

    /// <summary>What the carry hold's gizmo and numbers move: the item and its hand together, or the item in the hand.</summary>
    public enum ViewerCarryTarget
    {
        /// <summary>The item and the hand it is in: the arm turns to follow (the item's own carry arm, over the hold style's preset).</summary>
        ItemAndHand,
        /// <summary>The item slides in the hand, which stays: this item's own grip.</summary>
        Grip,
        /// <summary>
        /// The hand moves and turns on the item, which stays where it is, as the trigger hand does on an aimed gun: the arm
        /// follows (the item's own carry arm) and the grip takes the difference.
        /// </summary>
        Hand,
    }

    /// <summary>Which carry hand pose the Hand pose tab edits: this item's own, or its hold style's (the preset every item held that way starts from).</summary>
    public enum ViewerPoseTarget
    {
        /// <summary>The bones this item sets over the preset: its own arm, wrist and fingers.</summary>
        Item,
        /// <summary>The hold style's pose in the guide, shared by every item that sits that way and has not set its own.</summary>
        Preset,
    }

    /// <summary>Which hold the Item holds mode shows: the one being edited, the one last saved, or the two side by side.</summary>
    public enum ViewerHoldCompare
    {
        /// <summary>What is being edited (the pending hold).</summary>
        Pending,
        /// <summary>What is saved: the prefab's grips and style, the hold guide's pose.</summary>
        Saved,
        /// <summary>The right hand shows the pending hold, the left the saved one.</summary>
        Split,
    }
}
