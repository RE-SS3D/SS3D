using FishNet.Object;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// Something wrapped that a tagger marks and a sort junction reads (/tg/ <c>obj/item/delivery</c>). Parcels are; a
    /// wrapped crate or locker will be (design disposal.md §12).
    /// </summary>
    public interface IDisposalDelivery
    {
        NetworkObject NetworkObject { get; }

        DisposalDestination Destination { get; }

        void ServerSetDestination(DisposalDestination destination);
    }
}
