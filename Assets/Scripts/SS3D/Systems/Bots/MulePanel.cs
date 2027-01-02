using System;
using System.Collections.Generic;
using SS3D.Systems.Engineering;
using SS3D.Systems.Furniture.TrashRoom;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>
    /// The screen on a MULEbot (/tg/ <c>Mule.jsx</c>): its charge, what it is about and what it carries, and with its controls
    /// unlocked everything it can be told, but for its number, which the app changes.
    /// </summary>
    [RequireComponent(typeof(MuleControls))]
    public sealed class MulePanel : MonoBehaviour, IMachinePanel
    {
        private const int DestinationBack = 100;
        private const int DestinationOn = 101;
        private const int HomeBack = 102;
        private const int HomeOn = 103;

        private readonly List<DeliveryBeacon> _beacons = new();
        private MuleControls _controls;

        public string PanelTitle => Controls.BotName;

        public string PanelModel => "NT Mule";

        public string PanelPurpose => "Crate delivery";

        private MuleControls Controls => _controls != null ? _controls : _controls = GetComponent<MuleControls>();

        public string DescribePanel(List<PanelRow> rows)
        {
            MuleControls mule = Controls;
            MuleBrain brain = mule.Brain;
            bool open = !mule.IsLocked;
            rows.Add(new PanelRow("Charge", mule.Cell.Cell != null ? $"{mule.Cell.Cell.Percent}%" : "No power cell"));
            rows.Add(Row(open && mule.Load.IsLoaded, "Load", mule.Load.IsLoaded ? mule.Load.LoadName : "None", Button("Unload", MuleOrder.Unload)));
            if (!open)
            {
                return mule.IsOn ? MuleBrain.Describe(brain.Mode) + ". Controls locked" : "Off. Controls locked";
            }

            rows.Add(new PanelRow("Power", mule.IsOn ? "On" : "Off", Button(mule.IsOn ? "Turn off" : "Turn on", MuleOrder.Power)));
            rows.Add(new PanelRow("Orders", MuleBrain.Describe(brain.Mode),
                Button("Go", MuleOrder.Go), Button("Stop", MuleOrder.Stop), Button("Home", MuleOrder.Home)));
            rows.Add(new PanelRow("Destination", Named(brain.Destination), new PanelButton("<", DestinationBack), new PanelButton(">", DestinationOn)));
            rows.Add(new PanelRow("Home", Named(brain.Home), new PanelButton("<", HomeBack), new PanelButton(">", HomeOn)));
            rows.Add(Toggle("Auto-return home", brain.AutoReturn, MuleOrder.AutoReturn));
            rows.Add(Toggle("Auto-pickup crate", brain.AutoPickup, MuleOrder.AutoPickup));
            rows.Add(Toggle("Report delivery", brain.ReportDelivery, MuleOrder.Report));
            return mule.IsOn ? MuleBrain.Describe(brain.Mode)
                : GetComponent<MaintenancePanel>().IsOpen ? "Off. Maintenance panel open"
                : mule.WiringPowered ? "Off"
                : "Off. No power";
        }

        public void ServerPanelAction(int action)
        {
            if (Controls.IsLocked)
            {
                return;
            }

            switch (action)
            {
                case DestinationBack or DestinationOn:
                    Controls.ServerOrder(MuleOrder.SetDestination, Next(Controls.Brain.Destination, action == DestinationOn ? 1 : -1));
                    break;
                case HomeBack or HomeOn:
                    Controls.ServerOrder(MuleOrder.SetHome, Next(Controls.Brain.Home, action == HomeOn ? 1 : -1));
                    break;
                case > 0 and < DestinationBack:
                    Controls.ServerOrder((MuleOrder)action);
                    break;
            }
        }

        private static string Named(string beacon) => string.IsNullOrEmpty(beacon) ? "None" : beacon;

        private static PanelButton Button(string text, MuleOrder order) => new(text, (int)order);

        private static PanelRow Row(bool withButton, string label, string value, PanelButton button) =>
            new(label, value, withButton ? new[] { button } : Array.Empty<PanelButton>());

        private static PanelRow Toggle(string label, bool on, MuleOrder order) =>
            new(label, on ? "On" : "Off", Button(on ? "Turn off" : "Turn on", order));

        /// <summary>The beacon <paramref name="step"/> places on from <paramref name="now"/> in the station's list, round and round.</summary>
        private string Next(string now, int step)
        {
            DeliveryBeacons.Collect(_beacons);
            if (_beacons.Count == 0)
            {
                return string.Empty;
            }

            int index = _beacons.FindIndex(each => each.Name == now);
            index = index < 0 ? (step > 0 ? 0 : _beacons.Count - 1) : (index + step + _beacons.Count) % _beacons.Count;
            return _beacons[index].Name;
        }
    }
}
