using System;
using SS3D.Systems.Computers;
using SS3D.UI.MachineInterface.WardTakahashi;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>The second or so a device takes to start, checking itself as the SMES terminal does. A tap or a click skips it.</summary>
    internal sealed class ComputerBoot : ComputerTap
    {
        private const long Ms = 1500;

        public ComputerBoot(in ComputerSnapshot device, Action done)
            : base(null, "pda-boot")
        {
            Add(ComputerParts.Box("pda-boot__logo"));
            Add(ComputerParts.Text("NANOTRASEN", "pda-boot__brand"));
            Add(ComputerParts.Text(SystemName, "pda-boot__line"));
            Add(ComputerParts.Text("ROM CHECK .......... OK", "pda-boot__line"));
            Add(ComputerParts.Text(device.HasCard ? "ID CARD ............ OK" : "ID CARD .......... NONE", "pda-boot__line"));
            Add(ComputerParts.Text(device.Kind == ComputerKinds.Computer ? "NETWORK ......... WIRED" : device.HasSignal ? "NETWORK ............ OK" : "NETWORK ..... NO SIGNAL", "pda-boot__line"));
            VisualElement bar = ComputerParts.Box("pda-boot__bar");
            VisualElement fill = ComputerParts.Box("pda-boot__fill");
            bar.Add(fill);
            Add(bar);

            schedule.Execute(() => fill.AddToClassList("is-full")).StartingIn(30);
            schedule.Execute(End).StartingIn(Ms);
            RegisterCallback<AttachToPanelEvent>(_ => new WtTyping(this).Play(this));
            RegisterCallback<DetachFromPanelEvent>(_ => done());
        }

        public static string SystemName => "NT-OS 1.0";

        public override void Tap() => End();

        private void End() => RemoveFromHierarchy();
    }
}
