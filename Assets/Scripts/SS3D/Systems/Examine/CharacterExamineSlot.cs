namespace SS3D.Systems.Examine
{
    /// <summary>
    /// The conceptual equipment wells shown on the character-examine paperdoll
    /// (Documents/architecture/systems/examine.md § character examine). Distinct from
    /// <see cref="SS3D.UI.MainHud.Components.EquipmentGrid.Slot"/>/<see cref="SS3D.UI.MainHud.Components.HandsGearStrip.GearSlot"/>
    /// since the paperdoll's layout and slot set (adds Suit/Back/IdCard and the two pockets, merges gloves into one
    /// well) differs from Main HUD's. <see cref="PocketRight"/> comes last so the older values keep their numbers.
    /// </summary>
    public enum CharacterExamineSlot
    {
        Head,
        Eyes,
        Face,
        Ears,
        Suit,
        Shirt,
        Gloves,
        Back,
        Feet,
        Belt,
        IdCard,
        PocketLeft,
        HandLeft,
        HandRight,
        SuitStorage,
        PocketRight,
    }
}
