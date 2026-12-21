#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using FishNet.Connection;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.PlayerControl;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Server: how each owner's movement inputs reached the step (Documents/architecture/systems/body-network.md, Pitfalls).
    /// Every <see cref="IntervalSeconds"/>, one <c>BodyInput</c> line per player who stepped: how many steps ran on a stand-in
    /// for a missing input (<see cref="ServerMoveInputs"/>), in how many runs and the longest, and how many inputs the server
    /// held unstepped behind the one it ran (the deepest, and how many steps ran with more than <see cref="DeepQueueTicks"/>).
    /// A long stand-in run is a client freeze or a network gap; a deep queue after it is the burst that followed. Both put
    /// the server's body behind the owner's, which reach checks then refuse.
    /// </summary>
    public static class BodyInputCounters
    {
        public const float IntervalSeconds = 60f;

        /// <summary>Queued inputs past which a running body trails by more than <see cref="ReachLead.MaxMetres"/> (~0.13 m a tick).</summary>
        public const long DeepQueueTicks = 4;

        /// <summary>One player's window, pure so EditMode tests it (<c>BodyInputCountersTests</c>).</summary>
        public sealed class Tally
        {
            public int Steps;
            public int StandIns;
            public int StandInRuns;
            public int LongestStandInRun;
            public long MaxQueued;
            public int DeepQueueSteps;
            private int _run;

            /// <summary>One server step: whether it stood in for a missing input, and the inputs queued behind a real one.</summary>
            public void Add(bool standIn, long queued)
            {
                Steps++;
                if (standIn)
                {
                    StandIns++;
                    if (_run == 0)
                    {
                        StandInRuns++;
                    }

                    _run++;
                    LongestStandInRun = Mathf.Max(LongestStandInRun, _run);
                    return;
                }

                _run = 0;
                queued = System.Math.Max(0L, queued);
                MaxQueued = System.Math.Max(MaxQueued, queued);
                if (queued > DeepQueueTicks)
                {
                    DeepQueueSteps++;
                }
            }

            /// <summary>A new window; a stand-in run still going carries on into it.</summary>
            public void Clear()
            {
                Steps = 0;
                StandIns = 0;
                StandInRuns = 0;
                LongestStandInRun = 0;
                MaxQueued = 0;
                DeepQueueSteps = 0;
            }
        }

        private static readonly Dictionary<NetworkConnection, Tally> Owners = new();
        private static readonly List<NetworkConnection> Idle = new();
        private static float WindowStart = -1f;

        /// <summary>Statics outlive a play session when domain reload is off.</summary>
        [SessionReset(StateScope.Session, ResetExpect.Clears, Reason = "per-connection telemetry, pruned only at the next window's flush")]
        private static int ResetStatics()
        {
            int found = Owners.Count;
            Owners.Clear();
            WindowStart = -1f;
            return found;
        }

        /// <summary>Server: one step of <paramref name="owner"/>'s body; logs the window when it is up.</summary>
        public static void AddStep(NetworkConnection owner, bool standIn, long queued)
        {
            if (owner == null || !owner.IsValid)
            {
                return;
            }

            if (!Owners.TryGetValue(owner, out Tally tally))
            {
                tally = new Tally();
                Owners.Add(owner, tally);
            }

            tally.Add(standIn, queued);
            if (WindowStart < 0f)
            {
                WindowStart = Time.unscaledTime;
                return;
            }

            if (Time.unscaledTime - WindowStart >= IntervalSeconds)
            {
                Flush();
                WindowStart = Time.unscaledTime;
            }
        }

        private static void Flush()
        {
            Idle.Clear();
            PlayerSubSystem players = SubSystems.TryGet(out PlayerSubSystem found) ? found : null;
            foreach (KeyValuePair<NetworkConnection, Tally> owner in Owners)
            {
                Tally tally = owner.Value;
                if (tally.Steps == 0 || !owner.Key.IsActive)
                {
                    Idle.Add(owner.Key);
                    continue;
                }

                Log.Information(null, "BodyInput {ckey} steps={steps} standIns={standIns} standInRuns={standInRuns} "
                    + "longestStandInTicks={longest} maxQueued={maxQueued} deepQueueSteps={deep} client={clientId}",
                    Logs.ServerOnly, players != null ? players.GetCkey(owner.Key) ?? "?" : "?", tally.Steps, tally.StandIns,
                    tally.StandInRuns, tally.LongestStandInRun, tally.MaxQueued, tally.DeepQueueSteps, owner.Key.ClientId);
                tally.Clear();
            }

            foreach (NetworkConnection owner in Idle)
            {
                Owners.Remove(owner);
            }
        }
    }
}
