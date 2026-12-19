using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// A machine part's family and grade, on its own prefab (/tg/'s <c>/obj/item/stock_parts</c> <c>rating</c>, and a
    /// <c>power_store</c>'s grade by capacity). <see cref="StockPartCatalog"/> reads every prefab in the item database that
    /// has one, so a new grade is a new prefab, not a code change (construction.md §9a, TECH_DEBT §1.33).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StockPart : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("The kind of part a circuit board asks for. Any grade of a family fills that family's slot.")]
        private StockPartFamily _family;

        [SerializeField]
        [Min(1)]
        [Tooltip("1 is the basic part a board lists; /tg/ stock parts go to 4, cells by capacity to 6.")]
        private int _tier = 1;

        [SerializeField]
        [Tooltip("Lower-case name for examine and chat, e.g. \"advanced capacitor\".")]
        private string _displayName;

        [SerializeField]
        [TextArea]
        [Tooltip("English examine description the stock part recipe writes into the Examine string table.")]
        private string _description;

        public StockPartFamily Family => _family;

        public int Tier => _tier;

        public string DisplayName => _displayName;

        public string Description => _description;
    }
}
