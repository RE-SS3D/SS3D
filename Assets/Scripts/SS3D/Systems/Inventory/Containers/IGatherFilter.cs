using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>On a bag that gathers what it is clicked on, beside it: what kind of thing it is for.</summary>
    public interface IGatherFilter
    {
        bool Takes(Item item);
    }
}
