using Coimbra.Services.Events;
using FishNet;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Entities;
using SS3D.Systems.Rounds;
using SS3D.Systems.Rounds.Events;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Vision;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Server: runs every NPC (npcs.md). Each thinks <see cref="ThinksPerSecond"/> times a second, in turns spread over the
    /// ticks, and moves every network tick; one with no living person within <see cref="SleepRange"/> sleeps, or, if it
    /// is a bot that works unwatched, takes a turn every <see cref="UnwatchedStride"/> ticks past <see cref="WatchedRange"/>. Spawns and clears them for the
    /// admin commands, and clears them all when the round stops. Plain and process-wide (SystemsBootstrap); it syncs
    /// nothing itself, each NPC's own NetworkObject does.
    /// </summary>
    [ProcessScoped("creature catalog service; NPCs are spawned network objects")]
    public sealed class NpcSubSystem : SubSystem
    {
        public const float ThinksPerSecond = 5f;

        /// <summary>
        /// Living hostile NPCs a server holds at once (<see cref="NpcProfile.CountsTowardCap"/>); corpses, pets and rats
        /// don't count (npcs.md §7, §8).
        /// </summary>
        public const int MaxLiving = 30;

        /// <summary>
        /// Living bots a server holds at once (<see cref="NpcProfile.CountsTowardBotCap"/>), apart from the hostiles' places
        /// (bots.md §2). 63 left the server at 60 fps and 482 took it to 1.7 (stress test, 2026-12-27).
        /// </summary>
        public const int MaxLivingBots = 60;

        /// <summary>A bot with nobody within <see cref="WatchedRange"/> thinks and moves this many times less often, as far as ever.</summary>
        public const uint UnwatchedStride = 4;

        /// <summary>Metres: nobody this close, nothing to do (/tg/ AI sleeps off-screen, <c>_ai_controller.dm</c>).</summary>
        public const float SleepRange = 24f;

        /// <summary>
        /// Metres: nobody living this close, and a working bot takes fewer turns. As far as anyone sees: zoomed out, a wide
        /// screen shows a bot well past <see cref="SleepRange"/>, where its longer steps would show as jumps.
        /// </summary>
        public const float WatchedRange = VisionSubSystem.ViewRange;

        /// <summary>The <see cref="SimulationClock"/> channel every NPC thinks and moves on (<c>SS3D.Clock.npc</c>).</summary>
        public const string ChannelName = "npc";

        private readonly NpcNavigator _navigator = new();
        private readonly List<NpcActor> _scratch = new();
        private readonly Dictionary<System.Type, object> _shared = new();
        private NpcMapMarkers _markers;
        private SimulationChannel _channel;
        private uint _tick;
        private bool _paused;
        private float _pausedAt;
        private float _pausedSeconds;

        public NpcNavigator Navigator => _navigator;

        /// <summary>
        /// Server: one <typeparamref name="T"/> that every NPC of a kind shares (which tile each bot is heading for), so the
        /// kind needs no static of its own. Dropped when the round or the server stops.
        /// </summary>
        public T Shared<T>()
            where T : class, new()
        {
            if (!_shared.TryGetValue(typeof(T), out object shared))
            {
                shared = new T();
                _shared.Add(typeof(T), shared);
            }

            return (T)shared;
        }

        /// <summary>
        /// Server: the creatures' clock (s), which stands still while the map editor pauses the round, so a wind-up or a
        /// stun doesn't run out meanwhile.
        /// </summary>
        public float Now => (_paused ? _pausedAt : Time.time) - _pausedSeconds;

        /// <summary>Living NPCs that count toward <see cref="MaxLiving"/>.</summary>
        public static int CountLiving() => CountLiving(CountsTowardCap);

        private static int CountLiving(System.Func<NpcProfile, bool> counts)
        {
            int living = 0;
            IReadOnlyList<NpcActor> all = SceneRegistry<NpcActor>.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && !all[i].IsDead && counts(all[i].Profile))
                {
                    living++;
                }
            }

            return living;
        }

        /// <summary>Whether a creature of <paramref name="profile"/> counts toward <see cref="MaxLiving"/>.</summary>
        public static bool CountsTowardCap(NpcProfile profile) => profile != null && profile.CountsTowardCap;

        /// <summary>Whether a creature of <paramref name="profile"/> counts toward <see cref="MaxLivingBots"/>.</summary>
        public static bool CountsTowardBotCap(NpcProfile profile) => profile != null && profile.CountsTowardBotCap;

        /// <summary>Whether one more of <paramref name="profile"/> fits under its cap: always, for one that doesn't count.</summary>
        public static bool HasRoomFor(NpcProfile profile) => HasRoomFor(profile, CountLiving(), CountLiving(CountsTowardBotCap));

        /// <summary>As <see cref="HasRoomFor(NpcProfile)"/>, with this many hostiles and bots alive.</summary>
        public static bool HasRoomFor(NpcProfile profile, int hostiles, int bots) =>
            (!CountsTowardCap(profile) || hostiles < MaxLiving) && (!CountsTowardBotCap(profile) || bots < MaxLivingBots);

        /// <summary>What fills the cap <paramref name="profile"/> counts toward, for a refusal: "60 living bots".</summary>
        public static string DescribeCap(NpcProfile profile) =>
            CountsTowardBotCap(profile) ? $"{MaxLivingBots} living bots" : $"{MaxLiving} living hostile NPCs";

        /// <summary>How near a living person must be for an NPC to take every turn.</summary>
        public static float NearRangeOf(bool staysAwake) => staysAwake ? WatchedRange : SleepRange;

        /// <summary>
        /// How many ticks apart an NPC's turns are: 1, each tick; 0, it sleeps. A corpse still settles and turns into its item,
        /// and a player in one is never slowed.
        /// </summary>
        public static uint StrideOf(bool isDead, bool isDriven, bool staysAwake, bool anyoneNear)
        {
            if (isDead || isDriven || anyoneNear)
            {
                return 1;
            }

            return staysAwake ? UnwatchedStride : 0;
        }

        protected override void OnStart()
        {
            base.OnStart();
            _markers = new NpcMapMarkers(this);
            AddHandle(RoundStateUpdated.AddListener(HandleRoundStateUpdated));
        }

        protected override void OnDestroyed()
        {
            Unhook();
            base.OnDestroyed();
        }

        /// <summary>
        /// Server: spawns <paramref name="prefab"/> facing <paramref name="rotation"/>. Null when its cap is full
        /// (<see cref="HasRoomFor(NpcProfile)"/>).
        /// </summary>
        public NpcActor ServerSpawn(NpcActor prefab, Vector3 position, Quaternion rotation)
        {
            if (!InstanceFinder.IsServerStarted || prefab == null || !HasRoomFor(prefab.Profile))
            {
                return null;
            }

            NpcActor npc = Instantiate(prefab, position, rotation);
            InstanceFinder.ServerManager.Spawn(npc.NetworkObject);
            Log.Information(this, "Spawned {npc} at {position}", Logs.ServerOnly, npc.LogName, position);
            return npc;
        }

        /// <summary>Server: takes <paramref name="npc"/> away; a player in it is left a ghost where it was.</summary>
        public static void ServerDespawn(NpcActor npc)
        {
            if (npc.TryGetComponent(out CreatureBody body) && body.HasMind)
            {
                SubSystems.Get<MindSubSystem>().ServerGhostize(body);
            }

            InstanceFinder.ServerManager.Despawn(npc.NetworkObject);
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
                    ServerDespawn(npc);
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
            // Joins the clock once a server runs, and lets go when it stops (a host can stop and host again). The channel
            // fires every network tick; a world suspension (map load, import, restore) holds it.
            bool server = InstanceFinder.IsServerStarted;
            if (server && _channel == null)
            {
                _channel = SimulationClock.GetOrCreate(ChannelName, (float)InstanceFinder.TimeManager.TickDelta, pausedByWorldSuspension: true);
                _channel.Subscribe(HandleTick);
            }
            else if (!server && _channel != null)
            {
                Unhook();
            }
        }

        private void Unhook()
        {
            _shared.Clear();
            _markers?.Unbind();
            if (_channel != null)
            {
                _channel.Unsubscribe(HandleTick);
                _channel = null;
            }
        }

        private void HandleTick()
        {
            // Markers stay live while paused: whoever is editing sees the creature they placed.
            _markers.Tick();
            TrackPause();
            if (_paused)
            {
                return;
            }

            IReadOnlyList<NpcActor> all = SceneRegistry<NpcActor>.All;
            if (all.Count == 0)
            {
                return;
            }

            _tick++;
            _navigator.BeginTick();
            float now = Now;
            float tickDelta = _channel.IntervalSeconds;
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

                uint stride = StrideOf(npc.IsDead, npc.IsDriven, npc.StaysAwake,
                    NpcPerception.AnyoneNear(npc.transform.position, NearRangeOf(npc.StaysAwake)));
                uint turn = _tick + (uint)i;
                if (stride == 0 || turn % stride != 0)
                {
                    continue;
                }

                if (turn % (ticksPerThink * stride) == 0)
                {
                    npc.ServerThink(now, thinkDelta * stride, _navigator);
                }

                npc.ServerStep(now, tickDelta * stride, _navigator);
            }
        }

        /// <summary>Follows the map editor's admin pause (atmos, power, round clock). Read, not pushed: Tile can't know of NPCs.</summary>
        private void TrackPause()
        {
            bool paused = SubSystems.TryGet(out MapEditorSubSystem editor) && editor.SimulationPause.IsPaused;
            if (paused == _paused)
            {
                return;
            }

            if (paused)
            {
                _pausedAt = Time.time;
            }
            else
            {
                _pausedSeconds += Time.time - _pausedAt;
            }

            _paused = paused;
        }

        private void HandleRoundStateUpdated(ref EventContext context, in RoundStateUpdated e)
        {
            // Back to the lobby: nothing from this round's station survives into the next (round-reset leak).
            if (e.RoundState == RoundState.Stopped)
            {
                ServerClearAll();
                _shared.Clear();
                _markers.StopRound();
            }
            else if (e.RoundState == RoundState.Ongoing && InstanceFinder.IsServerStarted)
            {
                // A client sees rounds too; armed here, its markers would spawn carp the next time it hosts.
                _markers.StartRound();
            }
        }
    }
}
