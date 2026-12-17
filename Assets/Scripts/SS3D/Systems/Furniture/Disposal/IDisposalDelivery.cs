using FishNet.Object;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// Something wrapped that a tagger marks and a sort junction reads (/tg/ <c>obj/item/delivery</c>): a parcel, or a
    /// wrapped crate or locker (<see cref="FurnitureParcel"/>).
    /// </summary>
    public interface IDisposalDelivery
    {
        NetworkObject NetworkObject { get; }

        DisposalDestination Destination { get; }

        void ServerSetDestination(DisposalDestination destination);
    }
}
