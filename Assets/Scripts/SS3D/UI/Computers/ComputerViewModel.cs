using SS3D.UI.MachineInterface;

namespace SS3D.UI.Computers
{
    /// <summary>The snapshot, as the machine window host passes it on.</summary>
    public sealed class ComputerViewModel : IMachineInterfaceViewModel
    {
        public ComputerViewModel(ComputerSnapshot device) => Device = device;

        public ComputerSnapshot Device { get; }

        public string Title => Device.DeviceName;
    }
}
