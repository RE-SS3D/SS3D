using System.Collections.Generic;
using Coimbra.Services.Events;
using FishNet.Connection;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities.Events;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Rounds;
using SS3D.Systems.Rounds.Events;

namespace SS3D.Systems.Economy
{
    /// <summary>
    /// The server's <see cref="StationBank"/> (economy.md): opens an account for each job, pays out every five
    /// minutes of round time, and charges purchases. Clients get the department budgets here and their own
    /// account's balance on the ID card it is bound to.
    /// </summary>
    public sealed class EconomySubSystem : NetworkSubSystem
    {
        /// <summary>The header of the private feed lines a card's carrier hears.</summary>
        private const string FeedHeader = "Bank card";

        private readonly SyncDictionary<Department, int> _publishedBudgets = new();

        private readonly StationBank _bank = new(new System.Random());

        /// <summary>Each player's newest account, for a job change.</summary>
        private readonly Dictionary<string, CrewRecordId> _holdersByCkey = new();

        private int _payoutsRun;

        /// <summary>Server only: the accounts and budgets.</summary>
        public StationBank Bank => _bank;

        public override void OnStartServer()
        {
            base.OnStartServer();
            _bank.BudgetChanged += Publish;
            _bank.AccountChanged += ShowOnCards;
            foreach (DepartmentBudget budget in _bank.Budgets)
            {
                Publish(budget);
            }

            AddHandle(InitialPlayersSpawned.AddListener(HandleInitialPlayersSpawned));
            AddHandle(RoundTickUpdated.AddListener(HandleRoundTick));
            AddHandle(RoundStateUpdated.AddListener(HandleRoundStateUpdated));
        }

        public override void OnStopServer()
        {
            _bank.BudgetChanged -= Publish;
            _bank.AccountChanged -= ShowOnCards;
            base.OnStopServer();
        }

        /// <summary>What a department's budget holds, on the server and on clients. False for one without a budget.</summary>
        public bool TryGetBudget(Department department, out int balance) => _publishedBudgets.TryGetValue(department, out balance);

        /// <summary>
        /// Server: opens the account of a crew record that has just taken a job and tells its holder the number.
        /// Nothing happens for a job no department pays.
        /// </summary>
        public void ServerOpenAccount(CrewRecordId holder, string holderName, Department payDepartment, PayGrade grade,
            string ckey, NetworkConnection owner)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            BankAccount account = _bank.Open(holder, holderName, payDepartment, grade);
            if (account == null)
            {
                return;
            }

            _holdersByCkey[ckey] = holder;
            Tell(owner, $"Your bank account is #{account.Number}. It holds {account.Balance} cr.");
        }

        /// <summary>Server: the player's job changed, and with it who pays them and how much.</summary>
        public void ServerChangeJob(string ckey, Department payDepartment, PayGrade grade)
        {
            if (IsServerInitialized && _holdersByCkey.TryGetValue(ckey, out CrewRecordId holder))
            {
                _bank.ChangeJob(holder, payDepartment, grade);
            }
        }

        /// <summary>
        /// Server: a purchase. Takes the price from the holder's account, gives it to <paramref name="earner"/>'s
        /// budget and tells whoever carries the card. False, moving nothing, when the account can't cover it.
        /// </summary>
        public bool ServerTryCharge(CrewRecordId holder, int price, Department earner, string what)
        {
            if (!IsServerInitialized || !_bank.TrySpend(holder, price, earner, what, RoundSeconds()))
            {
                return false;
            }

            ServerTellCarriers(holder, $"{price} cr deducted from your account.");
            return true;
        }

        /// <summary>Server: pays <paramref name="amount"/> into the holder's account and tells whoever carries the card.</summary>
        public bool ServerCredit(CrewRecordId holder, int amount, string what)
        {
            if (!IsServerInitialized || !_bank.Credit(holder, amount, what))
            {
                return false;
            }

            ServerTellCarriers(holder, $"{what} recorded. {amount} cr added to your account.");
            return true;
        }

        /// <summary>
        /// Server: sends credits from an account to the one with this number or holder, and tells whoever carries either card.
        /// The caller has checked that the sender may spend from <paramref name="from"/>.
        /// </summary>
        public TransferResult ServerTransfer(BankAccount from, string toNumberOrName, int amount)
        {
            if (this.RefuseOnClient()) return TransferResult.NoSuchAccount;
            TransferResult result = _bank.Find(toNumberOrName, out BankAccount to);
            if (result == TransferResult.None)
            {
                result = _bank.Transfer(from, to, amount);
            }

            if (result == TransferResult.Sent)
            {
                ServerTellCarriers(from.Holder, $"You sent {amount} cr to {to.HolderName}. Your account holds {from.Balance} cr.");
                ServerTellCarriers(to.Holder, $"You received {amount} cr from {from.HolderName}.");
            }

            return result;
        }

        /// <summary>Server: the grant to every budget, then every account's paycheck.</summary>
        public void ServerRunPayout()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            _payoutsRun++;
            foreach (PaydayResult result in _bank.PayOut(RoundSeconds()))
            {
                ServerTellCarriers(result.Account.Holder, result.Paid
                    ? $"Payday processed, account now holds {result.Account.Balance} cr."
                    : "ERROR: Payday aborted, departmental funds insufficient.");
            }
        }

        private static int RoundSeconds() => SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0;

        /// <summary>Walks out of whatever holds the card (a PDA, a bag) to the body carrying it.</summary>
        public static bool TryFindCarrier(Item item, out HumanInventory carrier)
        {
            const int MaxNesting = 8;
            for (int depth = 0; item != null && depth < MaxNesting; depth++)
            {
                AttachedContainer container = item.Container;
                if (container == null)
                {
                    break;
                }

                carrier = container.GetComponentInParent<HumanInventory>();
                if (carrier != null)
                {
                    return true;
                }

                item = container.GetComponentInParent<Item>();
            }

            carrier = null;
            return false;
        }

        private static void Tell(NetworkConnection connection, string message) =>
            SubSystems.GetOrNull<CommsSubSystem>()?.SendPrivateFeed(connection, FeedHeader, message);

        public void ServerTellCarriers(CrewRecordId holder, string message)
        {
            if (!SubSystems.TryGet(out IdAccessSubSystem idAccess))
            {
                return;
            }

            HashSet<NetworkConnection> told = new();
            foreach (IDCard card in idAccess.CardsBoundTo(holder))
            {
                if (card != null && TryFindCarrier(card, out HumanInventory carrier) && told.Add(carrier.Owner))
                {
                    Tell(carrier.Owner, message);
                }
            }
        }

        private void ShowOnCards(BankAccount account)
        {
            if (!SubSystems.TryGet(out IdAccessSubSystem idAccess))
            {
                return;
            }

            foreach (IDCard card in idAccess.CardsBoundTo(account.Holder))
            {
                if (card != null)
                {
                    card.ServerShowAccount(account.PayDepartment, account.Balance);
                }
            }
        }

        private void Publish(DepartmentBudget budget) => _publishedBudgets[budget.Department] = budget.Balance;

        private void HandleInitialPlayersSpawned(ref EventContext context, in InitialPlayersSpawned e)
        {
            if (_payoutsRun == 0)
            {
                ServerRunPayout();
            }
        }

        private void HandleRoundTick(ref EventContext context, in RoundTickUpdated e)
        {
            // The first payout waits for the round-start crew to hold accounts; the rest follow the round clock.
            if (_payoutsRun > 0 && e.Seconds >= _payoutsRun * EconomyRules.PayoutIntervalSeconds
                && SubSystems.TryGet(out RoundSubSystem rounds) && rounds.CurrentRoundState == RoundState.Ongoing)
            {
                ServerRunPayout();
            }
        }

        private void HandleRoundStateUpdated(ref EventContext context, in RoundStateUpdated e)
        {
            if (e.RoundState != RoundState.Stopped)
            {
                return;
            }

            _bank.Reset();
            _holdersByCkey.Clear();
            _payoutsRun = 0;
        }
    }
}
