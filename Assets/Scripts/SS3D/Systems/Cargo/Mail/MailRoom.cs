using System;

namespace SS3D.Systems.Cargo.Mail
{
    /// <summary>
    /// How much mail is waiting at CentCom for the next cargo shuttle, and how much the crew opened (cargo.md §6a; /tg/
    /// <c>economy.dm</c> <c>mail_waiting</c>, <c>mail_opened</c>). Plain C# so the rules are EditMode-testable;
    /// <see cref="Shuttle.CargoShuttleSubSystem"/> has one a round.
    /// </summary>
    public sealed class MailRoom
    {
        /// <summary>More comes in every other payday, /tg/'s ten minutes.</summary>
        public const int IntervalSeconds = 600;

        /// <summary>/tg/ <c>MAX_MAIL_PER_MINUTE</c> over two paydays.</summary>
        public const int MostAtOnce = 6;

        /// <summary>Pieces for each of the living crew: /tg/'s share with prices steady.</summary>
        private const int PerPerson = 2;

        private int _comesAt = IntervalSeconds;
        private int _now;
        private bool _isHurried;

        public int Waiting { get; private set; }

        /// <summary>How long until more comes in.</summary>
        public int SecondsLeft => Math.Max(0, _comesAt - _now);

        /// <summary>How many pieces reached whoever they were for. Junk mail doesn't count.</summary>
        public int Opened { get; private set; }

        /// <summary>What the round's summary says of it.</summary>
        public string Summary => $"The crew delivered and opened {Opened} {(Opened == 1 ? "piece" : "pieces")} of mail{(Opened > 1 ? "!" : "...")}";

        /// <summary>Whether CentCom's post runs on <paramref name="day"/>: not on Sundays.</summary>
        public static bool RunsOn(DayOfWeek day) => day != DayOfWeek.Sunday;

        /// <summary>The round clock moved on to <paramref name="roundSeconds"/>: mail comes in when it is due.</summary>
        /// <param name="livingCrew">Counted only when mail is due.</param>
        public void Tick(int roundSeconds, DayOfWeek day, Func<int> livingCrew)
        {
            _now = roundSeconds;
            if (roundSeconds < _comesAt)
            {
                return;
            }

            _comesAt += IntervalSeconds;
            bool comes = RunsOn(day) || _isHurried;
            _isHurried = false;
            if (comes)
            {
                Waiting += Math.Clamp(livingCrew() * PerPerson, 1, MostAtOnce);
            }
        }

        /// <summary>An admin wants it now: it comes in a second from now, whatever day it is, and ten minutes after that again.</summary>
        public void Hurry()
        {
            _comesAt = _now + 1;
            _isHurried = true;
        }

        /// <summary>The shuttle takes the mail, as much as its crate holds; the rest is lost, as in /tg/.</summary>
        public int Take(int crateHolds)
        {
            int taken = Math.Min(Waiting, crateHolds);
            Waiting = 0;
            return taken;
        }

        public void CountOpened() => Opened++;

        /// <summary>A new round starts with none.</summary>
        public void Reset()
        {
            _comesAt = IntervalSeconds;
            _now = 0;
            _isHurried = false;
            Waiting = 0;
            Opened = 0;
        }
    }
}
