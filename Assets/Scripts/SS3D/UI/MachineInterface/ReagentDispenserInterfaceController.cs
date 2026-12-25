using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// A reagent dispenser's panel (UI bible "Reagent dispensers"; chemistry §10): a press on a tap pours the vessel's own
    /// amount, the amount row sets that amount on the vessel, and Take out hands the vessel over.
    /// Dark without power.
    /// </summary>
    [RequireComponent(typeof(ReagentDispenser))]
    public sealed class ReagentDispenserInterfaceController : VesselMachineInterfaceBehaviour
    {
        /// <summary>How long a press shows as just poured.</summary>
        private const float PouredShowsSeconds = 1.5f;

        [SerializeField]
        [Tooltip("The bar's drinks dispenser: its model, colour and words.")]
        private bool _drinks;

        [SerializeField, Tooltip("Which drinks dispenser this is, as its panel heads it.")]
        private string _drinksTitle;

        // Server: the last press that poured, shown for a moment.
        private int _pouredTap = -1;
        private float _pouredMl;
        private float _pouredAt;

        private ReagentDispenser Dispenser => (ReagentDispenser)Machine;

        public override string InterfaceId => MachineInterfaceIds.ReagentDispenser;

        /// <summary>What its panel shows: <paramref name="pouredTap"/> just poured <paramref name="pouredMl"/> (-1, 0: none did).</summary>
        public static ReagentDispenserInterfaceSnapshot Snapshot(ReagentDispenser dispenser, bool drinks, string subtitle,
            int pouredTap, float pouredMl)
        {
            var taps = new DispenserReagentRow[dispenser.TapCount];
            for (int i = 0; i < taps.Length; i++)
            {
                taps[i] = new DispenserReagentRow { Name = dispenser.TapName(i), Color = dispenser.TapColor(i) };
            }

            var snapshot = new ReagentDispenserInterfaceSnapshot
            {
                InterfaceId = MachineInterfaceIds.ReagentDispenser,
                Subtitle = subtitle,
                Drinks = drinks,
                Taps = taps,
                DispenseKelvin = dispenser.DispenseKelvin,
                ChargeMl = dispenser.ChargeMl,
                StoreMl = dispenser.StoreMl,
                RefillMlPerSecond = dispenser.RechargeMlPerSecond,
                PouredTap = pouredTap,
                PouredMl = pouredMl,
                StepIndex = -1,
                StepsMl = System.Array.Empty<int>(),
                Contents = System.Array.Empty<DispenserReagentRow>(),
            };

            SubstanceContainer vessel = dispenser.Vessel;
            if (vessel == null)
            {
                return snapshot;
            }

            Item item = vessel.GetComponent<Item>();
            snapshot.HasVessel = true;
            snapshot.VesselName = item != null ? item.Name : vessel.name;
            snapshot.VesselOpen = vessel.CanTakeIn;
            snapshot.CapacityMl = vessel.CapacityMl;
            snapshot.VolumeMl = vessel.CurrentVolumeMl;
            snapshot.VesselKelvin = vessel.TemperatureKelvin;
            snapshot.StepIndex = vessel.StepIndex;
            snapshot.StepsMl = new int[vessel.TransferStepsMl.Count];
            for (int i = 0; i < snapshot.StepsMl.Length; i++)
            {
                snapshot.StepsMl[i] = vessel.TransferStepsMl[i];
            }

            snapshot.Contents = VesselSnapshot.ContentsOf(vessel);
            return snapshot;
        }

        protected override bool ServerPress(byte controlId, int value, HumanInventory presser)
        {
            switch (controlId)
            {
                case MachineInterfaceControlIds.Dispenser.Tap:
                    Pour(value, presser.NetworkObject);
                    break;
                case MachineInterfaceControlIds.Dispenser.Amount:
                    if (Dispenser.Vessel == null)
                    {
                        return false;
                    }

                    Dispenser.Vessel.ServerSetStep(value);
                    break;
                case MachineInterfaceControlIds.Dispenser.TakeOut:
                    if (!ServerTakeOut(presser))
                    {
                        return false;
                    }

                    _pouredTap = -1;
                    break;
                default:
                    return false;
            }

            return true;
        }

        protected override void SendOpenToViewer(NetworkConnection conn)
        {
            TargetOpenInterface(conn, BuildSnapshot());
        }

        protected override void SendRefreshToViewer(NetworkConnection conn)
        {
            TargetRefreshInterface(conn, BuildSnapshot());
        }

        private void Pour(int tap, NetworkObject actor)
        {
            SubstanceContainer vessel = Dispenser.Vessel;
            float poured = Dispenser.ServerDispense(tap);
            if (!SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages = null;
            }

            if (poured > 0f)
            {
                _pouredTap = tap;
                _pouredMl = poured;
                _pouredAt = Time.time;
                messages?.Narrate(DispenserLines.Dispensed, actor, NetworkObject, vessel.NetworkObject, ActionVisibility.TargetOnly, poured);
            }
            else if (vessel != null && Dispenser.IsPowered && vessel.RemainingVolumeMl > 0f && vessel.CanTakeIn)
            {
                messages?.Warn(DispenserLines.Drained, actor);
            }
        }

        private ReagentDispenserInterfaceSnapshot BuildSnapshot()
        {
            bool showPour = _pouredTap >= 0 && Time.time - _pouredAt < PouredShowsSeconds;
            string kind = _drinks ? ReagentDispenserInterfaceViewModel.DrinksDeviceKind : ReagentDispenserInterfaceViewModel.ChemDeviceKind;
            ReagentDispenserInterfaceSnapshot snapshot = Snapshot(Dispenser, _drinks, MachineAreaLabel.ComposeForDevice(this, kind),
                showPour ? _pouredTap : -1, showPour ? _pouredMl : 0f);
            snapshot.Title = _drinksTitle;
            snapshot.MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0;
            return snapshot;
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, ReagentDispenserInterfaceSnapshot snapshot)
        {
            DispatchClientOpen(conn, snapshot);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, ReagentDispenserInterfaceSnapshot snapshot)
        {
            DispatchClientRefresh(conn, snapshot);
        }
    }
}
