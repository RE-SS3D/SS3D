using System.Collections.Generic;
using Coimbra.Services.Events;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Rounds;
using RoundStateUpdated = SS3D.Systems.Rounds.Events.RoundStateUpdated;

namespace SS3D.Systems.Gravity
{
    /// <summary>
    /// Whether the station has gravity, for every peer (design gravity.md §2). The server works it out from the
    /// <see cref="GravityGenerator"/>s whenever one turns on or off, spawns or goes; with none on the map the station keeps
    /// gravity. When it changes, every client shakes and hears the alert (/tg/ <c>shake_everyone()</c>).
    /// Lives on the <c>NetworkSystemsHub</c> (GravityHubRecipe).
    /// </summary>
    public sealed class GravitySubSystem : NetworkSubSystem
    {
        private readonly SyncVar<bool> _stationGravity = new(true);

        /// <summary>
        /// Server: whether a map with no generator has gravity. Only the <c>gravity</c> command turns it off, for the round:
        /// the hub outlives it, so the end of the round turns it back on.
        /// </summary>
        private bool _gravityWithoutGenerators = true;

        public bool StationHasGravity => _stationGravity.Value;

        protected override void OnStart()
        {
            base.OnStart();
            AddHandle(RoundStateUpdated.AddListener(HandleRoundStateUpdated));
        }

        /// <summary>
        /// Server, the <c>gravity</c> command: turns the station's gravity on or off at once. Every generator is forced to
        /// match (<see cref="GravityGenerator.ServerForce"/>); a map with none holds the setting itself. Returns how many
        /// generators it set.
        /// </summary>
        public int ServerSetGravity(bool on)
        {
            if (!IsServerInitialized)
                return 0;

            _gravityWithoutGenerators = on;
            int forced = 0;
            IReadOnlyList<GravityGenerator> all = SceneRegistry<GravityGenerator>.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] == null)
                    continue;

                all[i].ServerForce(on);
                forced++;
            }

            ServerRefresh(true);
            return forced;
        }

        /// <summary>
        /// Server: counts the generators and publishes the result. <paramref name="announce"/> shakes everyone if it
        /// changed; a generator spawning or going with the map stays quiet. <paramref name="leaving"/> is one that is going.
        /// </summary>
        public void ServerRefresh(bool announce, GravityGenerator leaving = null)
        {
            if (!IsServerInitialized)
                return;

            bool hasGravity = Recount(SceneRegistry<GravityGenerator>.All, leaving, _gravityWithoutGenerators);
            if (hasGravity == _stationGravity.Value)
                return;

            _stationGravity.Value = hasGravity;
            if (announce)
                RpcGravityShifted();
        }

        /// <summary>
        /// The station's gravity from the generators in <paramref name="all"/>, without the one that is
        /// <paramref name="leaving"/> (<see cref="GravityGeneratorRules.StationHasGravity"/>).
        /// </summary>
        internal static bool Recount(IReadOnlyList<GravityGenerator> all, GravityGenerator leaving, bool withoutGenerators)
        {
            int generators = 0;
            int producing = 0;
            for (int i = 0; i < all.Count; i++)
            {
                GravityGenerator generator = all[i];
                if (generator == null || generator == leaving)
                    continue;

                generators++;
                if (generator.ProducesGravity)
                    producing++;
            }

            return GravityGeneratorRules.StationHasGravity(generators, producing, withoutGenerators);
        }

        /// <summary>Server: back to the lobby, a map with no generator has gravity again; `gravity off` was for the round that ended.</summary>
        internal void ServerHandleRoundState(RoundState state)
        {
            if (state != RoundState.Stopped || !IsServerInitialized)
                return;

            _gravityWithoutGenerators = true;
            ServerRefresh(false);
        }

        private void HandleRoundStateUpdated(ref EventContext context, in RoundStateUpdated e) => ServerHandleRoundState(e.RoundState);

        /// <summary>Clients only (host included): a dedicated server has nothing to show.</summary>
        [ObserversRpc]
        private void RpcGravityShifted() => GravityShiftPresentation.Play();
    }
}
