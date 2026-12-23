using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// A reagent dispenser's panel (UI bible "Reagent dispensers"; chemistry §10): a press on a tap pours the vessel's own
    /// amount, the amount row sets that amount on the vessel, and Take out hands the vessel over. Open to anyone, as /tg/'s;
    /// dark without power. It closes when its viewer can no longer reach or use their hand.
    /// </summary>
    [RequireComponent(typeof(ReagentDispenser))]
    public sealed class ReagentDispenserInterfaceController : MachineInterfaceBehaviour
    {
        /// <summary>How long a press shows as just poured.</summary>
        private const float PouredShowsSeconds = 1.5f;

        [SerializeField]
        [Tooltip("The bar's drinks dispenser: its model, colour and words.")]
        private bool _drinks;

        [SerializeField, Tooltip("Which drinks dispenser this is, as its panel heads it.")]
        private string _drinksTitle;

        private readonly List<NetworkConnection> _viewerScratch = new();
        private ReagentDispenser _dispenser;

        // Server: the last press that poured, shown for a moment.
        private int _pouredTap = -1;
        private float _pouredMl;
        private float _pouredAt;

        private ReagentDispenser Dispenser => _dispenser != null ? _dispenser : _dispenser = GetComponent<ReagentDispenser>();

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

            snapshot.Contents = ContentsOf(vessel);
            return snapshot;
        }

        protected override void OnInterfaceTick()
        {
            _viewerScratch.Clear();
            _viewerScratch.AddRange(Viewers);
            foreach (NetworkConnection conn in _viewerScratch)
            {
                // A ghost watching from up to 15 m has no hands to operate it with; its range is GhostMachineViewer's.
                // An admin ghost's presses fail the same check, so Admin Interact can't pour: pouring needs a hand.
                if (!IsGhostViewer(conn) && !TryGetOperator(conn, out _))
                {
                    ServerCloseForViewer(conn);
                }
            }

            base.OnInterfaceTick();
        }

        protected override bool ApplyControl(byte controlId, bool value) => false;

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            if (!TryGetOperator(LastControlConnection, out HumanInventory inventory))
            {
                return false;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Dispenser.Tap:
                    Pour(value, inventory.NetworkObject);
                    break;
                case MachineInterfaceControlIds.Dispenser.Amount:
                    if (Dispenser.Vessel == null)
                    {
                        return false;
                    }

                    Dispenser.Vessel.ServerSetStep(value);
                    break;
                case MachineInterfaceControlIds.Dispenser.TakeOut:
                    if (!Dispenser.ServerTakeOut(FreeHand(inventory)))
                    {
                        return false;
                    }

                    _pouredTap = -1;
                    break;
                default:
                    return false;
            }

            RefreshAllViewers();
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

        private static DispenserReagentRow[] ContentsOf(SubstanceContainer vessel)
        {
            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            IReadOnlyList<MixtureEntry> entries = vessel.Entries;
            var rows = new List<DispenserReagentRow>(entries.Count);
            foreach (MixtureEntry entry in entries)
            {
                if (entry.VolumeMl <= SubstanceConstants.VolumeEpsilonMl)
                {
                    continue;
                }

                ReagentDefinition definition = registry?.Get(entry.Reagent);
                Color color = definition != null ? definition.Color : Color.gray;
                color.a = 1f;
                rows.Add(new DispenserReagentRow
                {
                    Name = definition != null ? definition.DisplayName : "Unknown",
                    Color = color,
                    Ml = entry.VolumeMl,
                });
            }

            return rows.ToArray();
        }

        /// <summary>The viewer's selected hand when it is empty, else another empty hand they can use.</summary>
        private static Hand FreeHand(HumanInventory inventory)
        {
            Hand selected = inventory.Hands.SelectedHand;
            if (selected != null && selected.IsEmpty() && selected.CanUseHand)
            {
                return selected;
            }

            foreach (Hand hand in inventory.Hands.PlayerHands)
            {
                if (hand != null && hand.IsEmpty() && hand.CanUseHand)
                {
                    return hand;
                }
            }

            return null;
        }

        /// <summary>The viewer, if they can still work the machine: hand in reach and usable, and not inside anything.</summary>
        private bool TryGetOperator(NetworkConnection conn, out HumanInventory inventory)
        {
            if (conn == null || !MachineInterfaceOperatorResolver.TryResolveInventory(conn, out inventory)
                || inventory.Hands == null || inventory.Hands.SelectedHand == null)
            {
                inventory = null;
                return false;
            }

            Hand hand = inventory.Hands.SelectedHand;
            return hand.CanUseHand && hand.CanInteract(gameObject) && !StowRegistry.IsStowed(inventory.gameObject);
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
