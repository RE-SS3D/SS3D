using SS3D.Systems.Furniture.Disposal;

namespace SS3D.UI.MachineInterface
{
    public sealed class DestinationTaggerInterfaceViewModel : IMachineInterfaceViewModel
    {
        public string Title { get; set; } = "DESTINATION TAGGER";

        public string ModelLabel { get; set; } = "TagMaster 2.2";

        public DisposalDestination Destination { get; set; } = DisposalDestination.Disposals;
    }
}
