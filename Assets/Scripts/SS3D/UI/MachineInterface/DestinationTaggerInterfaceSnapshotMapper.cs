using SS3D.Systems.Furniture.Disposal;

namespace SS3D.UI.MachineInterface
{
    public static class DestinationTaggerInterfaceSnapshotMapper
    {
        public static DestinationTaggerInterfaceViewModel ToViewModel(DestinationTaggerInterfaceSnapshot snapshot) => new()
        {
            Destination = (DisposalDestination)snapshot.Destination,
        };
    }
}
