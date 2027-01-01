namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>Why a quick equip key did nothing. Keys in the Examine table's <c>action.</c> range.</summary>
    public static class QuickEquipLines
    {
        public const string Nothing = "action.equip_nothing";
        public const string Nowhere = "action.equip_nowhere";
        public const string NoRoom = "action.equip_no_room";
        public const string WontTake = "action.equip_wont_take";
        public const string WontGo = "action.equip_wont_go";
        public const string HandTaken = "action.equip_hand_taken";
        public const string NoBelt = "action.equip_no_belt";
        public const string NoBag = "action.equip_no_bag";
        public const string IsEmpty = "action.is_empty";
    }
}
