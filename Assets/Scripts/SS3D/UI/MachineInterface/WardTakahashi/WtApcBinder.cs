using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>
    /// Binds the Ward-Takahashi APC terminal (WtApcInterface.uxml) to <see cref="ApcInterfaceViewModel"/> and the
    /// <see cref="MachineInterfaceControlIds.Apc"/> controls.
    /// </summary>
    public sealed class WtApcBinder : WtBinder<WtApcScreen>
    {
        public WtApcBinder(VisualElement root)
            : base(root)
        {
            if (Screen == null)
            {
                return;
            }

            // One action both ways: the server locks an open APC, and reads the ID at a locked one.
            Screen.LockPressed += () => SendAction(MachineInterfaceControlIds.Apc.ReadId, 0);
            Screen.BreakerSwitched += on => SendBool(MachineInterfaceControlIds.Apc.MainBreaker, on);
            Screen.ChargeModeSwitched += on => SendBool(MachineInterfaceControlIds.Apc.ChargeMode, on);
            Screen.Equipment.Chosen += setting => SendAction(MachineInterfaceControlIds.Apc.Equipment, (int)setting);
            Screen.Lighting.Chosen += setting => SendAction(MachineInterfaceControlIds.Apc.Lighting, (int)setting);
            Screen.Environment.Chosen += setting => SendAction(MachineInterfaceControlIds.Apc.Environment, (int)setting);
        }

        public override void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not ApcInterfaceViewModel model)
            {
                return;
            }

            ShowShell(model.ModelLabel, model.ChassisPowerOk);
            Screen?.Show(model);
        }
    }
}
