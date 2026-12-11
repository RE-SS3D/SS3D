using Coimbra.Services.Events;
using FishNet;
using FishNet.Managing.Timing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Rounds;
using SS3D.Systems.Rounds.Events;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Server: runs every NPC (npcs.md). Each thinks <see cref="ThinksPerSecond"/> times a second, in turns spread over the
    /// ticks, and moves every network tick; one with no living person within <see cref="SleepRange"/> sleeps. Spawns and
    /// clears them for the admin commands, and clears them all when the round stops. Plain and process-wide
    /// (SystemsBootstrap); it syncs nothing itself, each NPC's own NetworkObject does.
    /// </summary>
    public sealed class NpcSubSystem : SubSystem
    {
        public const float ThinksPerSecond = 5f;

        /// <summary>Living NPCs a server holds at once; corpses don't count (npcs.md §7).</summary>
        public const int MaxLiving = 30;

        /// <summary>Metres: nobody this close, nothing to do (/tg/ AI sleeps off-screen, <c>_ai_controller.dm</c>).</summary>
        public const float SleepRange = 24f;

        private readonly NpcNavigator _navigator = new();
        private readonly List<NpcActor> _scratch = new();
        private TimeManager _timeManager;
        private uint _tick;

        public NpcNavigator Navigator => _navigator;

        public static int CountLiving()
        {
            int living = 0;
            IReadOnlyList<NpcActor> all = SceneRegistry<NpcActor>.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && !all[i].IsDead)
                {
                    living++;
                }
            }

            return living;
        }

        protected override void OnStart()
        {
            base.OnStart();
            AddHandle(RoundStateUpdated.AddListener(HandleRoundStateUpdated));
        }

        protected override void OnDestroyed()
        {
            Unhook();
            base.OnDestroyed();
        }

        /// <summary>Server: spawns <paramref name="prefab"/> facing <paramref name="rotation"/>. Null past <see cref="MaxLiving"/>.</summary>
        public NpcActor ServerSpawn(NpcActor prefab, Vector3 position, Quaternion rotation)
        {
            if (!InstanceFinder.IsServerStarted || prefab == null || CountLiving() >= MaxLiving)
            {
                return null;
            }

            NpcActor npc = Instantiate(prefab, position, rotation);
            InstanceFinder.ServerManager.Spawn(npc.NetworkObject);
            Log.Information(this, "Spawned {npc} at {position}", Logs.ServerOnly, npc.LogName, position);
            return npc;
        }

        /// <summary>Server: despawns every NPC, corpses too. Returns how many.</summary>
        public int ServerClearAll()
        {
            if (!InstanceFinder.IsServerStarted)
            {
                return 0;
            }

            SceneRegistry<NpcActor>.CopyTo(_scratch);
            int cleared = 0;
            foreach (NpcActor npc in _scratch)
            {
                if (npc != null && npc.IsSpawned)
                {
                    InstanceFinder.ServerManager.Despawn(npc.NetworkObject);
                    cleared++;
                }
            }

            if (cleared > 0)
            {
                Log.Information(this, "Cleared {count} NPCs", Logs.ServerOnly, cleared);
            }

            return cleared;
        }

        private void Update()
        {
            // Hooks the tick once a server runs, and lets go when it stops (a host can stop and host again).
            bool server = InstanceFinder.IsServerStarted;
            if (server && _timeManager == null)
            {
                _timeManager = InstanceFinder.TimeManager;
                _timeManager.OnTick += HandleTick;
            }
            else if (!server && _timeManager != null)
            {
                Unhook();
            }
        }

        private void Unhook()
        {
            if (_timeManager != null)
            {
                _timeManager.OnTick -= HandleTick;
                _timeManager = null;
            }
        }

        private void HandleTick()
        {
            IReadOnlyList<NpcActor> all = SceneRegistry<NpcActor>.All;
            if (all.Count == 0)
            {
                return;
            }

            _tick++;
            _navigator.BeginTick();
            float now = Time.time;
            float tickDelta = (float)_timeManager.TickDelta;
            uint ticksPerThink = (uint)Mathf.Max(1, Mathf.RoundToInt(1f / (ThinksPerSecond * tickDelta)));
            float thinkDelta = ticksPerThink * tickDelta;

            SceneRegistry<NpcActor>.CopyTo(_scratch);
            for (int i = 0; i < _scratch.Count; i++)
            {
                NpcActor npc = _scratch[i];
                if (npc == null || !npc.IsServerInitialized)
                {
                    continue;
                }

                bool awake = npc.IsDead || NpcPerception.AnyoneNear(npc.transform.position, SleepRange);
                if (!awake)
                {
                    continue;
                }

                if ((_tick + (uint)i) % ticksPerThink == 0)
                {
                    npc.ServerThink(now, thinkDelta);
                }

                npc.ServerStep(now, tickDelta, _navigator);
            }
        }

        private void HandleRoundStateUpdated(ref EventContext context, in RoundStateUpdated e)
        {
            // Back to the lobby: nothing from this round's station survives into the next (round-reset leak).
            if (e.RoundState == RoundState.Stopped)
            {
                ServerClearAll();
            }
        }
    }
}
