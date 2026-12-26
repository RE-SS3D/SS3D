using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>
    /// Binds the Ward-Takahashi SMES terminal (WtSmesInterface.uxml) to <see cref="SmesInterfaceViewModel"/> and the
    /// <see cref="MachineInterfaceControlIds.Smes"/> controls.
    /// </summary>
    public sealed class WtSmesBinder : WtBinder<WtSmesScreen>
    {
        public WtSmesBinder(VisualElement root)
            : base(root)
        {
            if (Screen == null)
            {
                return;
            }

            WtConsole console = Screen.Console;
            console.SwipeRequested += ReadId;
            console.LockRequested += ReadId;
            console.Input.Switched += on => SendBool(MachineInterfaceControlIds.Smes.Input, on);
            console.Output.Switched += on => SendBool(MachineInterfaceControlIds.Smes.Output, on);
            console.Input.LimitStepped += step => SendNumeric(MachineInterfaceControlIds.Smes.Input, step);
            console.Output.LimitStepped += step => SendNumeric(MachineInterfaceControlIds.Smes.Output, step);
        }

        public override void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not SmesInterfaceViewModel model)
            {
                return;
            }

            ShowShell(model.ModelLabel, model.ChassisPowerOk);
            Screen?.Show(model);
        }

        private void ReadId() => SendAction(MachineInterfaceControlIds.Smes.ReadId, 0);
    }
}
