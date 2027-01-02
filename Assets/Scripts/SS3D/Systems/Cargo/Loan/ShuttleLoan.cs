using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.Cargo.Loan
{
    /// <summary>
    /// When CentCom asks to borrow the cargo shuttle, and for what (cargo.md §6b; /tg/ <c>round_event_control/shuttle_loan</c>).
    /// Plain C# so the rules are EditMode-testable; <see cref="Shuttle.CargoShuttleSubSystem"/> has one a round. The game draws no
    /// random events, so this keeps its own times.
    /// </summary>
    public sealed class ShuttleLoan
    {
        /// <summary>/tg/ <c>max_occurrences</c>.</summary>
        public const int MostInARound = 3;

        /// <summary>/tg/ <c>earliest_start</c>.</summary>
        public const int EarliestSeconds = 7 * 60;

        public const int LatestSeconds = 20 * 60;

        /// <summary>The shortest time between one offer's end and the next. The longest is <see cref="LatestSeconds"/>.</summary>
        public const int PauseSeconds = 10 * 60;

        /// <summary>How long an offer waits for an answer: /tg/'s 500 ticks of its event.</summary>
        public const int OpenSeconds = 1000;

        /// <summary>How long the shuttle then takes to come.</summary>
        public const float TripSeconds = 5 * 60;

        private readonly Random _dice;
        private readonly List<ShuttleLoanOffer> _left = new();
        private ShuttleLoanKind? _asked;
        private int _now;
        private int _nextAt;
        private int _closesAt;
        private int _made;

        public ShuttleLoan(Random dice)
        {
            _dice = dice;
            Reset();
        }

        /// <summary>What CentCom asks, or is having done; null when nothing.</summary>
        public ShuttleLoanOffer Offer { get; private set; }

        /// <summary>The shuttle was lent and isn't back yet.</summary>
        public bool IsLent { get; private set; }

        /// <summary>It can be lent.</summary>
        public bool IsOpen => Offer != null && !IsLent;

        /// <summary>Until the offer closes, or the next comes; -1 when no more come.</summary>
        public int SecondsLeft => Offer == null && _made >= MostInARound ? -1 : Math.Max(0, (Offer != null ? _closesAt : _nextAt) - _now);

        /// <summary>The round clock moved on to <paramref name="roundSeconds"/>. True when an offer came or closed.</summary>
        public bool Tick(int roundSeconds)
        {
            _now = roundSeconds;
            if (IsLent)
            {
                return false;
            }

            if (Offer != null)
            {
                if (_now < _closesAt)
                {
                    return false;
                }

                End();
                return true;
            }

            if (_made >= MostInARound || _now < _nextAt)
            {
                return false;
            }

            // None comes twice before each has come once.
            if (_left.Count == 0)
            {
                _left.AddRange(ShuttleLoanOffer.All);
            }

            Offer = _asked is { } kind ? ShuttleLoanOffer.All.First(offer => offer.Kind == kind) : _left[_dice.Next(_left.Count)];
            _asked = null;
            _left.Remove(Offer);
            _made++;
            _closesAt = _now + OpenSeconds;
            return true;
        }

        /// <summary>Cargo lends the shuttle. False without an open offer.</summary>
        public bool Lend()
        {
            if (!IsOpen)
            {
                return false;
            }

            IsLent = true;
            return true;
        }

        /// <summary>The shuttle came with what it was lent for.</summary>
        public void Return()
        {
            if (IsLent)
            {
                End();
            }
        }

        /// <summary>An admin wants one a second from now, of <paramref name="kind"/> or any. False while one is open or under way.</summary>
        public bool Hurry(ShuttleLoanKind? kind)
        {
            if (Offer != null)
            {
                return false;
            }

            _asked = kind;
            _nextAt = _now + 1;
            _made = Math.Min(_made, MostInARound - 1);
            return true;
        }

        public void Reset()
        {
            Offer = null;
            IsLent = false;
            _left.Clear();
            _asked = null;
            _now = 0;
            _made = 0;
            _nextAt = _dice.Next(EarliestSeconds, LatestSeconds + 1);
        }

        private void End()
        {
            Offer = null;
            IsLent = false;
            _nextAt = _now + _dice.Next(PauseSeconds, LatestSeconds + 1);
        }
    }
}
