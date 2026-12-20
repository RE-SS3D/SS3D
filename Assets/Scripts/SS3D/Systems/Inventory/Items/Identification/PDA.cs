#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet.Object;
using System.Collections.Generic;
using System.Linq;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Roles;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items.Generic
{
    /// <summary>
    /// Personal digital assistant with an internal ID card slot.
    /// </summary>
    public class PDA : Item, IIdentification
    {
        private AttachedContainer _attachedContainer;

        [HideInInspector] public Item StartingIDCard;

        public override void OnStartServer()
        {
            base.OnStartServer();
            EnsureStartingIdCardInserted();
        }

        [Server]
        public void EnsureStartingIdCardInserted()
        {
            if (_attachedContainer == null)
            {
                _attachedContainer = GetComponent<AttachedContainer>();
            }

            if (StartingIDCard == null || _attachedContainer == null)
            {
                return;
            }

            if (GetInsertedIdCard() != null)
            {
                return;
            }

            _attachedContainer.AddItem(StartingIDCard);
        }

        public IDCard GetInsertedIdCard()
        {
            // Clients never run EnsureStartingIdCardInserted, so resolve the container here too.
            if (_attachedContainer == null)
            {
                _attachedContainer = GetComponent<AttachedContainer>();
            }

            if (_attachedContainer == null)
            {
                return null;
            }

            return _attachedContainer.Items.FirstOrDefault() as IDCard;
        }

        public bool HasPermission(IDPermission permission)
        {
            IDCard idCard = GetInsertedIdCard();
            return idCard != null && idCard.HasPermission(permission);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            List<IInteraction> interactions = base.CreateTargetInteractions(interactionEvent).ToList();
            return interactions.ToArray();
        }
    }
}
