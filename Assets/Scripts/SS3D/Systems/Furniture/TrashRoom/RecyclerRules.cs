namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// How the recycler works (design disposal.md, "The trash room"). What it gets out of a thing is on that thing
    /// (<see cref="Inventory.Items.ItemMaterials"/>).
    /// </summary>
    public static class RecyclerRules
    {
        /// <summary>/tg/ <c>amount_produced</c> of the recycler as built: half of what went in.</summary>
        public const float Yield = 0.5f;

        /// <summary>/tg/ <c>SAFETY_COOLDOWN</c>, seconds.</summary>
        public const float SafetySeconds = 10f;

        /// <summary>/tg/ <c>crush_damage</c>.</summary>
        public const float CrushBrute = 1000f;
    }
}
