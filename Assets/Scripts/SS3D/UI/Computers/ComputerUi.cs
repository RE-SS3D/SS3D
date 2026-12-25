using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>Tells the machine window host about this window, so that nothing in it names computers.</summary>
    public static class ComputerUi
    {
        public const string InterfaceId = "computer";

        /// <summary>In a <c>Resources</c> folder; its style sheets are named in it.</summary>
        public const string TemplatePath = "ComputerUi/ComputerInterface";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            MachineInterfaceNetworkRegistry.Register<ComputerSnapshot>(
                snapshot => snapshot.InterfaceId,
                snapshot => new ComputerViewModel(snapshot));
            MachineInterfaceRegistry.RegisterUi(new MachineInterfaceUiRegistration
            {
                InterfaceId = InterfaceId,
                Template = Resources.Load<VisualTreeAsset>(TemplatePath),
                ShellKind = MachineInterfaceShellKind.DiegeticDevice,
                CreateBinder = root => new ComputerBinder(root),
            });
        }
    }
}
