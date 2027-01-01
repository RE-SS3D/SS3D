using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Economy;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;

namespace SS3D.Systems.Cargo.Mail
{
    /// <summary>
    /// A bill (economy.md §7, /tg/ <c>spacecash</c>): used on an ID card it is paid into the account behind the card. A PDA or
    /// computer with a card in it takes it too (<see cref="SS3D.Systems.Computers.DeviceSlots"/>). It comes in the mail.
    /// </summary>
    public sealed class SpaceCash : NetworkActor, ICash, IInteractionSourceExtension, IExamineNameProvider, IPersistentSetup
    {
        private const int SmallBill = 50;
        private const int UsualBill = 100;

        [SerializeField] private MeshFilter _shown;

        [SerializeField, Tooltip("A bill of 50 credits.")]
        private Mesh _small;

        [SerializeField, Tooltip("Any bigger bill.")]
        private Mesh _big;

        private readonly SyncVar<int> _credits = new(UsualBill);

        private bool _spent;

        public int Credits => _credits.Value;

        protected override void OnAwake()
        {
            base.OnAwake();
            _credits.OnChange += (_, _, _) => ApplyLook();
        }

        public void ServerSetCredits(int credits)
        {
            if (this.RefuseOnClient()) return;
            _credits.Value = credits;
            ApplyLook();
        }

        /// <summary>Server: pays it into the account behind <paramref name="card"/>. False, keeping it, when there is none.</summary>
        public bool ServerDeposit(IDCard card)
        {
            if (this.RefuseOnClient()) return false;
            if (_spent || card == null || !TryGetComponent(out Item bill) || !SubSystems.TryGet(out EconomySubSystem economy)
                || !economy.ServerCredit(card.BoundRecordId, Credits, "Cash deposit"))
            {
                return false;
            }

            _spent = true;
            bill.Delete();
            return true;
        }

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            foreach (IInteractionTarget target in targets)
            {
                DepositInteraction deposit = new(this, target);
                if (deposit.CanInteract(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, deposit));
                }
            }
        }

        string IExamineNameProvider.ExamineName(string name) =>
            ExamineText.Get(ExamineCargoKeys.Cash, ExamineCargoKeys.CashFallback, Credits);

        string IPersistentSetup.SetupKey => "cash.credits";

        string IPersistentSetup.CaptureSetup() => Credits == UsualBill ? null : JsonUtility.ToJson(new BillSetup { credits = Credits });

        void IPersistentSetup.RestoreSetup(string json)
        {
            if (this.RefuseOnClient()) return;
            ServerSetCredits(string.IsNullOrEmpty(json) ? UsualBill : JsonUtility.FromJson<BillSetup>(json).credits);
        }

        private void ApplyLook()
        {
            if (_shown != null)
            {
                _shown.sharedMesh = Credits <= SmallBill ? _small : _big;
            }
        }

        [System.Serializable]
        private sealed class BillSetup
        {
            public int credits;
        }

        private sealed class DepositInteraction : IInteraction
        {
            private readonly SpaceCash _cash;
            private readonly IInteractionTarget _target;

            public DepositInteraction(SpaceCash cash, IInteractionTarget target)
            {
                _cash = cash;
                _target = target;
            }

            public int Priority => 45;

            private IDCard Card => _target as IDCard;

            public string GetName(InteractionEvent interactionEvent) => "Deposit cash";

            public Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Dispose);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _cash != null && Card != null && HeldBy.CanReach(interactionEvent, Card);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && !_cash.ServerDeposit(Card) && SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    NetworkObject actor = InteractionActor.Of(interactionEvent);
                    messages.Warn(ActionMessageKeys.CashNoAccount, actor);
                }

                return false;
            }
        }
    }
}
