using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;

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

        /// <summary>Server: whether a map with no generator has gravity. Only the <c>gravity</c> command turns it off.</summary>
        private bool _gravityWithoutGenerators = true;

        public bool StationHasGravity => _stationGravity.Value;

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

            int generators = 0;
            int producing = 0;
            IReadOnlyList<GravityGenerator> all = SceneRegistry<GravityGenerator>.All;
            for (int i = 0; i < all.Count; i++)
            {
                GravityGenerator generator = all[i];
                if (generator == null || generator == leaving)
                    continue;

                generators++;
                if (generator.ProducesGravity)
                    producing++;
            }

            bool hasGravity = GravityGeneratorRules.StationHasGravity(generators, producing, _gravityWithoutGenerators);
            if (hasGravity == _stationGravity.Value)
                return;

            _stationGravity.Value = hasGravity;
            if (announce)
                RpcGravityShifted();
        }

        /// <summary>Clients only (host included): a dedicated server has nothing to show.</summary>
        [ObserversRpc]
        private void RpcGravityShifted() => GravityShiftPresentation.Play();
    }
}
