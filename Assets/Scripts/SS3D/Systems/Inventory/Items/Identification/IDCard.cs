#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Roles;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items.Generic
{
    /// <summary>
    /// Physical ID token bound to a server-side crew record. Carries no independent access state.
    /// </summary>
    public class IDCard : Item, IIdentification
    {
        private readonly SyncVar<uint> _boundRecordId = new();

        private readonly SyncVar<string> _ownerName = new();

        private readonly SyncVar<string> _roleName = new();

        private readonly SyncVar<Department> _department = new();

        private readonly SyncVar<Department> _payDepartment = new();

        private readonly SyncVar<int> _accountBalance = new();

        public CrewRecordId BoundRecordId => new(_boundRecordId.Value);

        public string OwnerName => _ownerName.Value;

        public string RoleName => _roleName.Value;

        public Department Department => _department.Value;

        /// <summary>The department that pays the account behind the card (economy.md §2); None without an account.</summary>
        public Department PayDepartment => _payDepartment.Value;

        /// <summary>The balance of the account behind the card. Meaningless without one.</summary>
        public int AccountBalance => _accountBalance.Value;

        public bool HasPermission(IDPermission permission)
        {
            if (permission == null)
            {
                return true;
            }

            AccessMask required = IdAccessPermissionMapper.FromLegacyPermission(permission);
            if (required.IsNone)
            {
                return true;
            }

            if (!SubSystems.TryGet(out IdAccessSubSystem idAccess))
            {
                return false;
            }

            HumanInventory inventory = GetComponentInParent<HumanInventory>();
            if (inventory == null)
            {
                return false;
            }

            AccessMask credential = idAccess.ResolveCredentialMask(inventory);
            return credential.HasAll(required);
        }

        [Server]
        public void ServerBind(CrewRecord record)
        {
            _boundRecordId.Value = record.Id.Value;
            ServerRefreshView(record);
        }

        [Server]
        public void ServerRefreshView(CrewRecord record)
        {
            _ownerName.Value = record.Name;
            _roleName.Value = record.JobName;
            _department.Value = record.Department;
        }

        /// <summary>Server: what examining the card says about its account.</summary>
        public void ServerShowAccount(Department payDepartment, int balance)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            _payDepartment.Value = payDepartment;
            _accountBalance.Value = balance;
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            List<IInteraction> interactions = base.CreateTargetInteractions(interactionEvent).ToList();
            return interactions.ToArray();
        }
    }
}
