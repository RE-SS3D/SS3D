using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.Economy;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.Systems.Cargo.Bounties
{
    /// <summary>
    /// What a finished bounty comes to (cargo.md §7a, /tg/ <c>obj/item/bounty_cube</c>): sold off the cargo shuttle, it pays Cargo,
    /// whoever did the bounty, and whoever scanned it there for the handling tip. It is worth a fifth more until Cargo has
    /// had to be reminded of it. One that was never filled is worth nothing.
    /// </summary>
    [RequireComponent(typeof(Item))]
    public sealed class BountyCube : NetworkActor, IExamineContentProvider, IExamineNameProvider, IExamineDescriptionProvider
    {
        /// <summary>/tg/ <c>speed_bonus</c> and <c>handler_tip</c>.</summary>
        public const float SpeedBonus = 0.2f;
        public const float HandlerShare = 0.1f;

        /// <summary>/tg/ <c>nag_cooldown</c>, and how much longer each next one takes.</summary>
        private const float FirstReminder = 300f;
        private const float ReminderGrowth = 1.25f;

        private const float Hair = 0.001f;

        private readonly SyncVar<int> _value = new();
        private readonly SyncVar<int> _bonusUntil = new();
        private readonly SyncVar<bool> _late = new();
        private readonly SyncVar<bool> _handled = new();
        private readonly SyncVar<string> _doneBy = new(string.Empty);
        private readonly SyncVar<string> _bounty = new(string.Empty);

        private readonly Dictionary<uint, int> _doers = new();
        private uint _handler;
        private float _reminder = FirstReminder;
        private int _nextReminder;
        private float _nextLook;

        /// <summary>What the ledger and the scanner count cubes as; what one pays is its own (<see cref="Price"/>).</summary>
        public static ExportRow Row { get; } = ExportRow.Create("bounty-cube", "completed bounty cubes", ExportMeasure.Each, 1f, null, drop: 0f);

        /// <summary>The bounty's reward; 0 for an empty cube.</summary>
        public int Value => _value.Value;

        /// <summary>What Central pays for it now.</summary>
        public int Price => Mathf.CeilToInt((Value * (_late.Value ? 1f : 1f + SpeedBonus)) - Hair);

        /// <summary>The crew record that gets the handling tip; 0 for nobody.</summary>
        public uint Handler => _handler;

        private string Title => $"{Value} cr bounty cube";

        private static int RoundSeconds => SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0;

        /// <summary>Server: fills it with <paramref name="bounty"/>, done by the holder of a card in this name and job.</summary>
        public void ServerFill(Bounty bounty, string holder, string job)
        {
            if (this.RefuseOnClient()) return;
            _value.Value = bounty.Reward;
            _doneBy.Value = string.IsNullOrEmpty(job) ? holder : $"{holder} ({job})";
            _bounty.Value = bounty.Name;
            _nextReminder = RoundSeconds + (int)FirstReminder;
            _bonusUntil.Value = _nextReminder;
            foreach (KeyValuePair<uint, int> doer in bounty.Contributions)
            {
                _doers[doer.Key] = doer.Value;
            }

            BountySubSystem.ServerRadio($"A {Value} cr bounty cube has been created in {BountySubSystem.PlaceName(transform.position)} by "
                + $"{_doneBy.Value}. Speedy delivery bonus lost in {Clock(FirstReminder)}.");
        }

        /// <summary>
        /// Who gets what of <paramref name="price"/>: three tenths between those who did it, by how much each brought, and a
        /// tenth to whoever handled it. Somebody who is both gets whichever is more.
        /// </summary>
        public IEnumerable<(uint Payee, int Credits)> Cuts(int price)
        {
            int brought = 0;
            foreach (int amount in _doers.Values)
            {
                brought += amount;
            }

            float handling = _handler != 0 ? HandlerShare : 0f;
            foreach (KeyValuePair<uint, int> doer in _doers)
            {
                float share = Bounty.DoerShare * doer.Value / brought;
                if (doer.Key == _handler)
                {
                    share = Mathf.Max(share, handling);
                    handling = 0f;
                }

                yield return (doer.Key, Mathf.RoundToInt(price * share));
            }

            if (handling > 0f)
            {
                yield return (_handler, Mathf.RoundToInt(price * handling));
            }
        }

        /// <summary>
        /// Server: a universal scanner reads it for <paramref name="user"/>, who gets the handling tip when it stands on
        /// the cargo shuttle. Gives what the scanner says of it, or null for an empty cube.
        /// </summary>
        public string ServerScan(HumanInventory user)
        {
            if (this.RefuseOnClient()) return null;
            if (Value <= 0)
            {
                return null;
            }

            if (!SubSystems.TryGet(out CargoShuttleSubSystem shuttle) || !shuttle.ServerIsAboard(this))
            {
                return "Shuttle placement not detected. Handling tip not registered.";
            }

            if (_handler != 0)
            {
                return "Bank account for handling tip already registered!";
            }

            if (!AccessCredentialResolver.TryResolveBoundRecord(user, out CrewRecordId record, out _)
                || !SubSystems.TryGet(out EconomySubSystem economy) || !economy.Bank.TryGetAccount(record, out BankAccount account))
            {
                return "Bank account not detected. Handling tip not registered.";
            }

            _handler = record.Value;
            _handled.Value = true;
            string job = SubSystems.TryGet(out IdAccessSubSystem ids) && ids.TryGetRecord(record, out CrewRecord crew) ? $" ({crew.JobName})" : string.Empty;
            TellDoers($"{Title} was scanned in the {BountySubSystem.PlaceName(transform.position)} by {account.HolderName}{job}.");
            return $"Bank account for {Mathf.RoundToInt(Price * HandlerShare)} credits handling tip successfully registered.";
        }

        string IExamineNameProvider.ExamineName(string name) => Value > 0 ? Title : name;

        string IExamineDescriptionProvider.Describe(string staticDescription) => Value > 0
            ? $"{staticDescription} The sales tag indicates it was {_doneBy.Value}'s reward for completing the {_bounty.Value} bounty."
            : staticDescription;

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (Value <= 0)
            {
                return;
            }

            if (!_late.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.CubeBonus, ExamineCargoKeys.CubeBonusFallback,
                    Clock(_bonusUntil.Value - RoundSeconds), Mathf.RoundToInt(Value * SpeedBonus)), ExamineBand.Close));
            }

            if (!_handled.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.CubeTip, ExamineCargoKeys.CubeTipFallback,
                    Mathf.RoundToInt(Value * HandlerShare)), ExamineBand.Close));
            }
        }

        /// <summary>"4:59".</summary>
        private static string Clock(float seconds) => Paper.PackingSlip.Clock((int)seconds);

        private void Update()
        {
            if (!IsServerInitialized || Value <= 0 || Time.time < _nextLook)
            {
                return;
            }

            _nextLook = Time.time + 1f;
            if (RoundSeconds >= _nextReminder)
            {
                ServerRemind();
            }
        }

        /// <summary>It should have been sold by now: Cargo hears of it, and it loses what it had over for being quick.</summary>
        private void ServerRemind()
        {
            string where = $"The {Title} is unsent in {BountySubSystem.PlaceName(transform.position)}.";
            BountySubSystem.ServerRadio(_late.Value ? where
                : $"{where} Speedy delivery bonus of {Mathf.RoundToInt(Value * SpeedBonus)} credits lost.");
            _late.Value = true;
            TellDoers(where);
            if (_handler != 0 && !_doers.ContainsKey(_handler))
            {
                BountySubSystem.ServerTell(_handler, where);
            }

            _reminder *= ReminderGrowth;
            _nextReminder = RoundSeconds + (int)_reminder;
        }

        private void TellDoers(string text)
        {
            foreach (uint doer in _doers.Keys)
            {
                BountySubSystem.ServerTell(doer, text);
            }
        }
    }
}
