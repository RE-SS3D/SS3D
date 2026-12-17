namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// A stack that, coming to a body whose hand already holds its like with room for it, joins that stack instead of
    /// taking a second hand (a package wrapper): picked up, or given back by a box cutter.
    /// <see cref="Containers.Hands.ServerGather"/> does it.
    /// </summary>
    public interface IGathersInHand
    {
    }
}
