using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Systems.Bureaucracy;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The photocopier's window (/tg/ <c>Photocopier.jsx</c>): its toner, paper and job, how many copies, and the blank forms.
    /// Open to anyone in reach. The form picked on the list is each viewer's own.
    /// </summary>
    [RequireComponent(typeof(Photocopier))]
    public sealed class PhotocopierInterfaceController : MachineInterfaceBehaviour
    {
        private readonly List<NetworkConnection> _viewerScratch = new();
        private Photocopier _copier;

        public override string InterfaceId => MachineInterfaceIds.Photocopier;

        private Photocopier Copier => _copier != null ? _copier : _copier = GetComponent<Photocopier>();

        public override void OnStartServer()
        {
            base.OnStartServer();
            Copier.Changed += RefreshAllViewers;
        }

        public override void OnStopServer()
        {
            Copier.Changed -= RefreshAllViewers;
            base.OnStopServer();
        }

        protected override void OnInterfaceTick()
        {
            _viewerScratch.Clear();
            _viewerScratch.AddRange(Viewers);
            foreach (NetworkConnection conn in _viewerScratch)
            {
                // A ghost has no hands to work it with; its range is GhostMachineViewer's.
                if (!IsGhostViewer(conn) && !MachineInterfaceOperatorResolver.TryResolveOperator(conn, gameObject, out _))
                {
                    ServerCloseForViewer(conn);
                }
            }

            base.OnInterfaceTick();
        }

        protected override bool ApplyControl(byte controlId, bool value) => false;

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            if (!MachineInterfaceOperatorResolver.TryResolveOperator(LastControlConnection, gameObject, out HumanInventory user))
            {
                return false;
            }

            // The copier says when what it shows changed (Photocopier.Changed), which refreshes the viewers.
            switch (controlId)
            {
                case MachineInterfaceControlIds.Copier.Copies:
                    Copier.ServerSetCopies(value);
                    return true;
                case MachineInterfaceControlIds.Copier.Copy:
                    return Copier.ServerCopy(user);
                case MachineInterfaceControlIds.Copier.Print:
                    return Copier.ServerPrint(value, user);
                case MachineInterfaceControlIds.Copier.EjectOriginal:
                    return Copier.ServerEjectOriginal(FreeHand(user));
                case MachineInterfaceControlIds.Copier.EjectToner:
                    return Copier.ServerEjectToner(FreeHand(user), user);
                default:
                    return false;
            }
        }

        protected override void SendOpenToViewer(NetworkConnection conn) => TargetOpenInterface(conn, BuildSnapshot());

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, BuildSnapshot());

        /// <summary>The viewer's selected hand when it is empty, else another empty one they can use.</summary>
        private static Hand FreeHand(HumanInventory inventory)
        {
            Hand selected = inventory.Hands.SelectedHand;
            return selected != null && selected.IsEmpty() && selected.CanUseHand ? selected : SingleSlotOps.FreeHandBeside(selected);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, PhotocopierInterfaceSnapshot snapshot) => DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, PhotocopierInterfaceSnapshot snapshot) => DispatchClientRefresh(conn, snapshot);

        private PhotocopierInterfaceSnapshot BuildSnapshot()
        {
            Paper original = Copier.Original;
            TonerCartridge toner = Copier.Toner;
            return new PhotocopierInterfaceSnapshot
            {
                InterfaceId = InterfaceId,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, "Photocopier"),
                Original = original != null && original.TryGetComponent(out Item sheet) ? sheet.Name : string.Empty,
                HasToner = toner != null,
                TonerPercent = (byte)(toner != null ? Mathf.Clamp(toner.Percent, 0, 100) : 0),
                Sheets = (ushort)Copier.Sheets,
                MaxSheets = (ushort)Copier.MaxSheets,
                Copies = (byte)Copier.Copies,
                JobLeft = (byte)Copier.JobLeft,
                JobSize = (byte)Copier.JobSize,
            };
        }
    }
}
