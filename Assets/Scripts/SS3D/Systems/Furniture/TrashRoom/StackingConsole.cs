using System.Collections.Generic;
using SS3D.Core.Behaviours;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>The stacking machine's console (/tg/ <c>mineral/stacking_unit_console</c>): what the machine with its link number holds, and a button to let each kind out.</summary>
    [RequireComponent(typeof(MachineLink))]
    public sealed class StackingConsole : NetworkActor, IMachinePanel
    {
        private readonly List<StackingMachine> _machines = new();

        public string PanelTitle => "STACKING CONSOLE";

        public string DescribePanel(List<PanelRow> rows)
        {
            if (!TryGetMachine(out StackingMachine machine))
            {
                return "No stacking machine linked";
            }

            for (int kind = 0; kind < machine.Held.Count; kind++)
            {
                StackingMachine.HeldSheets sheets = machine.Held[kind];
                if (sheets.Count > 0)
                {
                    rows.Add(new PanelRow(sheets.Name, sheets.Count.ToString(), new PanelButton("Release", kind)));
                }
            }

            if (rows.Count == 0)
            {
                rows.Add(new PanelRow("Empty", string.Empty));
            }

            return machine.IsOff ? "Machine is switched off" : machine.IsPowered ? "Stacking " + StackingMachine.FullStack : "Machine has no power";
        }

        public void ServerPanelAction(int action)
        {
            if (TryGetMachine(out StackingMachine machine))
            {
                machine.ServerRelease(action);
            }
        }

        private bool TryGetMachine(out StackingMachine machine)
        {
            GetComponent<MachineLink>().Collect(_machines);
            machine = _machines.Count > 0 ? _machines[0] : null;
            return machine != null;
        }
    }
}
