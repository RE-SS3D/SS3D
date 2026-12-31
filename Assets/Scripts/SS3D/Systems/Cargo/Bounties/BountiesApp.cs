using System;
using System.Collections.Generic;
using System.IO;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Computers;
using SS3D.Systems.Economy;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Paper;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.Systems.Cargo.Bounties
{
    /// <summary>
    /// The civilian bounty control terminal (cargo.md §7a; /tg/ <c>piratepad_control/civilian</c>), on a computer set up for it
    /// (<see cref="BountyTerminal"/>). The card the computer goes by is given bounties and gets the pay; what is on the pad near it
    /// (<see cref="BountyPad"/>) is sent for that card's bounty, or for the station's.
    /// </summary>
    public sealed class BountiesApp : ComputerApp
    {
        public const string AppId = "bounties";

        /// <summary>Says whether something on the pad is for the card's bounty.</summary>
        public const byte Check = 1;

        /// <summary>Sends what is on the pad for the card's bounty; for the station's with a <see cref="ComputerInput.Value"/> of 1.</summary>
        public const byte Send = 2;

        public const byte Stop = 3;

        /// <summary>Asks for bounties to pick from.</summary>
        public const byte Offer = 4;

        /// <summary>Takes the one at <see cref="ComputerInput.Value"/>.</summary>
        public const byte Pick = 5;

        public const byte StartList = 6;

        public const byte Print = 7;

        /// <summary>/tg/ <c>warmup_time</c>.</summary>
        private const float WarmUp = 3f;

        /// <summary>/tg/ <c>sheet_printer_cooldown</c>.</summary>
        private const float PrintSeconds = 4f;

        /// <summary>/tg/ <c>wewewew.ogg</c>, <c>synth_yes.ogg</c>, <c>synth_no.ogg</c>, <c>data_transmission.ogg</c> and <c>printer.ogg</c>.</summary>
        private const string SendSound = "0e4fa1df7d0f424e8cf27196966d606e";
        private const string YesSound = "136846dc5d364ce9885822efc679ae4c";
        private const string NoSound = "7b4221a971ed4d4a805039bf4baf0c19";
        private const string ListSound = "113d441ef45c4509a55dcf8bfab0812f";
        private const string PrintSound = "8789ef674da54ba9a4b29d4f1adefb9a";

        private string _status = "Ready for delivery.";
        private bool _sending;

        // Who it sends for, also when they step away meanwhile.
        private IDCard _sender;
        private bool _forStation;
        private float _warmUpLeft;
        private float _printAgain;
        private int _shown;

        public override string Id => AppId;

        /// <summary>What it is sending goes on when the card is changed.</summary>
        public override bool IsTheCards => false;

        private static BountySubSystem Bounties => SubSystems.GetOrNull<BountySubSystem>();

        private static int RoundSeconds => SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0;

        private BountyPad Pad => BountyPad.Near(Device.transform.position);

        /// <summary>The crew record behind the card the computer goes by, when it has an account to pay; 0 otherwise.</summary>
        private uint Holder => AccountOf(Device.Card);

        public override void Write(BinaryWriter data)
        {
            BountiesReport report = new()
            {
                HasPad = Pad != null,
                Sending = _sending,
                Status = _status,
                Card = Device.Card != null ? Device.Card.OwnerName ?? string.Empty : string.Empty,
            };
            if (Bounties != null)
            {
                BountyBoard board = Bounties.Board;
                uint holder = Holder;
                report.Wait = board.WaitOf(holder, RoundSeconds);
                report.Current = BountiesReport.Offer.Of(board.CurrentOf(holder));
                report.Served = board.Served;
                report.HasList = board.Station.Count > 0 || board.Served > 0 || Bounties.IsDrawing;
                foreach (Bounty bounty in board.ChoicesOf(holder))
                {
                    report.Choices.Add(BountiesReport.Offer.Of(bounty));
                }

                foreach (Bounty bounty in board.Station)
                {
                    report.Station.Add(BountiesReport.Offer.Of(bounty));
                }
            }

            report.Write(data);
        }

        public override void Input(in ComputerInput input)
        {
            if (Bounties == null)
            {
                return;
            }

            switch (input.Action)
            {
                case Check when !_sending:
                    CheckPad();
                    break;
                case Send when !_sending:
                    StartSending(input.Value == 1);
                    break;
                case Stop when _sending:
                    StopSending("Ready for delivery.");
                    break;
                case Offer:
                    AskForBounties();
                    break;
                case Pick:
                    if (Bounties.Board.TryPick(Holder, input.Value))
                    {
                        Bounties.ServerShowOnCard(Holder);
                    }
                    else
                    {
                        Play(NoSound);
                    }

                    break;
                case StartList:
                    Bounties.ServerStartList();
                    Play(ListSound);
                    break;
                case Print:
                    PrintList();
                    break;
                default:
                    return;
            }

            Changed();
        }

        public override void Run(float seconds)
        {
            _printAgain -= seconds;
            if (_sending && (_warmUpLeft -= seconds) <= 0f)
            {
                SendGoods();
                Changed();
            }

            int now = Look();
            if (IsOpen && now != _shown)
            {
                _shown = now;
                Changed();
            }
        }

        public override void OnWentDark()
        {
            if (_sending)
            {
                StopSending("Ready for delivery.");
            }
        }

        protected override void OnRemoved() => OnWentDark();

        /// <summary>Everything on the screen that can change without anybody touching it.</summary>
        private int Look()
        {
            HashCode look = default;
            look.Add(Pad != null);
            if (Bounties != null)
            {
                uint holder = Holder;
                look.Add(holder);
                look.Add(Bounties.Board.WaitOf(holder, RoundSeconds));
                look.Add(Bounties.Board.CurrentOf(holder)?.Quantity);
                look.Add(Bounties.Board.Served);
                foreach (Bounty bounty in Bounties.Board.Station)
                {
                    look.Add(bounty.Name);
                    look.Add(bounty.Shipped);
                }
            }

            return look.ToHashCode();
        }

        private void CheckPad()
        {
            Bounty bounty = Bounties.Board.CurrentOf(Holder);
            BountyPad pad = Pad;
            bool applies = bounty != null && pad != null && BountyShipment.AnyFor(bounty, pad.ServerLook());
            _status = Device.Card == null ? "Please wear or insert your ID first."
                : bounty == null ? "Please accept a new civilian bounty first."
                : applies ? "Civilian Bounty: Target Applicable."
                : "Civilian Bounty: Not Applicable.";
            Play(applies ? YesSound : NoSound);
        }

        private void StartSending(bool forStation)
        {
            BountyPad pad = Pad;
            string refusal = pad == null ? "No pad detected. Build or link a pad."
                : pad.PanelOpen ? "Please screwdrive pad closed to send."
                : Device.Card == null ? "Please wear or insert your ID first."
                : Holder == 0 ? "This ID card has no bank account registered!"
                : !forStation && Bounties.Board.CurrentOf(Holder) == null ? "Please accept a new civilian bounty first."
                : null;
            if (refusal != null)
            {
                _status = refusal;
                Play(NoSound);
                return;
            }

            _sending = true;
            _sender = Device.Card;
            _forStation = forStation;
            _warmUpLeft = WarmUp;
            _status = "Sending...";
            pad.ServerSetCharging(true);
        }

        private void StopSending(string status)
        {
            _sending = false;
            _status = status;
            BountyPad pad = Pad;
            if (pad != null)
            {
                pad.ServerSetCharging(false);
            }
        }

        /// <summary>The pad has charged up: what is wanted goes, and every bounty that finishes comes out as a cube.</summary>
        private void SendGoods()
        {
            BountyPad pad = Pad;
            IDCard card = _sender;
            uint holder = AccountOf(card);
            BountyBoard board = Bounties != null ? Bounties.Board : null;
            List<Bounty> asked = new();
            if (_forStation && board != null)
            {
                asked.AddRange(board.Station);
            }
            else if (board?.CurrentOf(holder) is { } own)
            {
                asked.Add(own);
            }

            Play(SendSound);
            StopSending("No applicable target found. Aborting.");
            if (pad == null || holder == 0 || asked.Count == 0)
            {
                return;
            }

            int sent = BountyShipment.ServerSend(pad.ServerLook(), asked, holder);
            List<Bounty> done = _forStation ? FinishStation(board) : FinishOwn(board, holder);
            foreach (Bounty bounty in done)
            {
                Bounties.ServerMakeCube(bounty, card, Front, Device.transform.eulerAngles.y);
            }

            Bounties.ServerShowOnCard(holder);
            if (sent == 0 && done.Count == 0)
            {
                Play(NoSound);
                return;
            }

            string found = sent > 0 ? $"Bounty Target{(sent > 1 ? "s" : string.Empty)} Found x{sent}. " : string.Empty;
            string claimed = done.Count > 0 ? $"x{done.Count} Bount{(done.Count > 1 ? "ies" : "y")} completed! Please give your bounty "
                + $"cube{(done.Count > 1 ? "s" : string.Empty)} to cargo for your automated payout shortly." : string.Empty;
            _status = (found + claimed).Trim();
            pad.ServerFlash();
            Play(YesSound);
        }

        private static List<Bounty> FinishOwn(BountyBoard board, uint holder)
        {
            Bounty own = board.CurrentOf(holder);
            if (own == null || !own.IsDone)
            {
                return new List<Bounty>();
            }

            if (own.Patrol != null)
            {
                own.Ship(holder, own.Required);
            }

            board.Finish(holder);
            return new List<Bounty> { own };
        }

        private static List<Bounty> FinishStation(BountyBoard board)
        {
            List<(uint Holder, string Name)> helpers = new();
            List<Bounty> done = board.FinishStation(helpers);
            foreach ((uint helper, string name) in helpers)
            {
                BountySubSystem.ServerTell(helper, $"Your {name} bounty has been completed for matching the completed station bounty!");
                Bounties.ServerShowOnCard(helper);
            }

            return done;
        }

        private static uint AccountOf(IDCard card) => card != null && SubSystems.TryGet(out EconomySubSystem economy)
            && economy.Bank.TryGetAccount(card.BoundRecordId, out _) ? card.BoundRecordId.Value : 0;

        private void AskForBounties()
        {
            BountyPad pad = Pad;
            uint holder = Holder;
            if (pad == null || holder == 0)
            {
                _status = pad == null ? "No pad detected. Build or link a pad."
                    : Device.Card == null ? "Please wear or insert your ID first."
                    : "Requesting ID card has no job assignment registered!";
                Play(NoSound);
                return;
            }

            if (!Bounties.Board.TryOffer(holder, Device.Card.RoleName, RoundSeconds, pad.SoonerSeconds))
            {
                Play(NoSound);
            }
        }

        private void PrintList()
        {
            if (_printAgain > 0f || !SubSystems.TryGet(out ItemSubSystem items))
            {
                _status = "Printer spooling!";
                return;
            }

            _printAgain = PrintSeconds;
            // Turned to be read by whoever stands at the computer.
            Item sheet = items.SpawnItemAtRest(Items.Paper, Front, Device.transform.eulerAngles.y + 180f);
            if (sheet != null && sheet.TryGetComponent(out NetworkedCanvas canvas))
            {
                canvas.ServerPrint(0, BountySheet.Build(Bounties.Board.Station, PaperSettings.Get().PrintFont));
                canvas.ServerSetTitle("Paper - Bounties");
                Play(PrintSound);
            }
        }

        /// <summary>The floor in front of the computer.</summary>
        private Vector3 Front => Device.transform.position + (Device.transform.forward * 0.75f);

        private void Play(string sound) => DisposalEffects.Play(sound, Device.transform.position);
    }
}
