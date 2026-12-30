using System;

namespace SS3D.Systems.Evacuation
{
    public enum EvacPhase : byte
    {
        /// <summary>No shuttle.</summary>
        Idle,

        /// <summary>On its way to the station.</summary>
        Called,

        /// <summary>At the dock, taking people aboard.</summary>
        Docked,

        /// <summary>On its way to CentCom, its roster locked.</summary>
        InTransit,

        /// <summary>At CentCom. It ends the round.</summary>
        Arrived,

        /// <summary>Recalled, flying back.</summary>
        Returning,
    }

    /// <summary>Why a call or a recall is refused.</summary>
    public enum EvacRefusal
    {
        None,
        NoRound,

        /// <summary>The map has no evac dock.</summary>
        NoDock,

        /// <summary>The round has only just started.</summary>
        TooEarly,

        /// <summary>A shuttle is on its way, docked, or gone already.</summary>
        AlreadyCalled,

        /// <summary>A recalled shuttle isn't back yet.</summary>
        StillReturning,

        /// <summary>There is no shuttle on its way.</summary>
        NothingToRecall,

        /// <summary>The shuttle was called automatically.</summary>
        RecallLocked,

        /// <summary>The game has no shuttle to send: its template or prefab is missing.</summary>
        NoShuttle,
    }

    /// <summary>
    /// The evacuation as a clock (<c>round-end.md</c> §3): what phase it is in and how long that lasts. Whoever ticks it
    /// leaves out the time the round's clock stands still. Pure C#.
    /// </summary>
    public sealed class EvacStateMachine
    {
        public EvacPhase Phase { get; private set; }

        /// <summary>Until the next phase; 0 while <see cref="EvacPhase.Idle"/> or <see cref="EvacPhase.Arrived"/>.</summary>
        public float SecondsLeft { get; private set; }

        /// <summary>Called automatically, so nobody recalls it.</summary>
        public bool RecallLocked { get; private set; }

        /// <summary>From the call until CentCom or a recall, the round timer waits.</summary>
        public bool HoldsRoundTimer => Phase is EvacPhase.Called or EvacPhase.Docked or EvacPhase.InTransit or EvacPhase.Arrived;

        /// <summary>How long the shuttle has been flying in.</summary>
        private float _flown;

        /// <summary>Why a call made <paramref name="roundSeconds"/> into the round is refused.</summary>
        public EvacRefusal CallRefusal(float roundSeconds, bool hasDock) => Phase switch
        {
            _ when !hasDock => EvacRefusal.NoDock,
            EvacPhase.Returning => EvacRefusal.StillReturning,
            not EvacPhase.Idle => EvacRefusal.AlreadyCalled,
            _ => roundSeconds < EvacTimes.EarliestCall ? EvacRefusal.TooEarly : EvacRefusal.None,
        };

        public EvacRefusal RecallRefusal() =>
            Phase != EvacPhase.Called ? EvacRefusal.NothingToRecall
            : RecallLocked ? EvacRefusal.RecallLocked : EvacRefusal.None;

        public EvacRefusal Call(float roundSeconds, bool hasDock)
        {
            EvacRefusal refusal = CallRefusal(roundSeconds, hasDock);
            if (refusal == EvacRefusal.None)
                SetOut(EvacTimes.Arrival);
            return refusal;
        }

        /// <summary>
        /// The automatic call: faster, at any time of the round, and for good. One already on its way hurries and can't be
        /// recalled any more. False when it changes nothing; one flying back is waited for.
        /// </summary>
        public bool CallAutomatically(bool hasDock)
        {
            if (!hasDock || RecallLocked || Phase is not (EvacPhase.Idle or EvacPhase.Called))
                return false;

            const float seconds = EvacTimes.Arrival * EvacTimes.AutomaticShare;
            if (Phase == EvacPhase.Idle)
                SetOut(seconds);
            else
                SecondsLeft = Math.Min(SecondsLeft, seconds);

            RecallLocked = true;
            return true;
        }

        /// <summary>
        /// The call when the station's last console is gone: slower, at any time of the round, and recalled like any other. False
        /// when one is under way already.
        /// </summary>
        public bool CallWithoutConsole(bool hasDock)
        {
            if (!hasDock || Phase != EvacPhase.Idle)
                return false;

            SetOut(EvacTimes.Arrival * EvacTimes.NoConsoleShare);
            return true;
        }

        public EvacRefusal Recall()
        {
            EvacRefusal refusal = RecallRefusal();
            if (refusal == EvacRefusal.None)
                Enter(EvacPhase.Returning, Math.Max(_flown, EvacTimes.ShortestReturn));
            return refusal;
        }

        /// <summary>An admin's skip of the countdown <paramref name="phase"/> is in; false when it isn't in it.</summary>
        public bool Skip(EvacPhase phase)
        {
            if (Phase != phase || phase is not (EvacPhase.Called or EvacPhase.Docked))
                return false;

            SecondsLeft = Math.Min(SecondsLeft, EvacTimes.Skipped);
            return true;
        }

        /// <summary>Lets <paramref name="seconds"/> pass; true when that starts another phase.</summary>
        public bool Tick(float seconds)
        {
            if (Phase is EvacPhase.Idle or EvacPhase.Arrived)
                return false;

            if (Phase == EvacPhase.Called)
                _flown += seconds;
            SecondsLeft = Math.Max(0f, SecondsLeft - seconds);
            if (SecondsLeft > 0f)
                return false;

            switch (Phase)
            {
                case EvacPhase.Called:
                    Enter(EvacPhase.Docked, EvacTimes.Boarding);
                    break;
                case EvacPhase.Docked:
                    Enter(EvacPhase.InTransit, EvacTimes.Transit);
                    break;
                case EvacPhase.InTransit:
                    Enter(EvacPhase.Arrived, 0f);
                    break;
                default:
                    Reset();
                    break;
            }

            return true;
        }

        public void Reset()
        {
            Enter(EvacPhase.Idle, 0f);
            RecallLocked = false;
            _flown = 0f;
        }

        private void SetOut(float seconds)
        {
            _flown = 0f;
            Enter(EvacPhase.Called, seconds);
        }

        private void Enter(EvacPhase phase, float seconds)
        {
            Phase = phase;
            SecondsLeft = seconds;
        }
    }
}
