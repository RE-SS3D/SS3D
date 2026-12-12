using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Audio;
using SS3D.Systems.Health;
using System;
using System.Collections.Generic;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// The root of a server-run creature (npcs.md): ties its brain, mover, bite and health together. Not an <c>Entity</c>:
    /// it has no mind, job or inventory, and the systems that walk players (round end, airlock proximity, lockers) must not
    /// see it. <see cref="NpcSubSystem"/> thinks for every NPC a few times a second and moves them every network tick.
    /// </summary>
    [RequireComponent(typeof(NpcHealth), typeof(NpcFlyerMover))]
    public sealed class NpcActor : NetworkActor
    {
        [SerializeField]
        private NpcProfile _profile;

        private readonly SyncVar<NpcBrainState> _activity = new();
        private readonly List<NpcSeenTarget> _seen = new();

        private NpcHealth _health;
        private NpcFlyerMover _mover;
        private NpcBrain _brain;
        private NpcBite _bite;
        private NpcIntent _intent;
        private bool _wasHit;
        private Vector3 _hitFrom;

        /// <summary>Clients: a bite's lunge started.</summary>
        public event Action BiteStarted;

        /// <summary>Clients: something hurt or stunned it, and it lived.</summary>
        public event Action Flinched;

        /// <summary>Clients: it noticed someone and gnashes.</summary>
        public event Action Aggro;

        /// <summary>Client: something bit this player, by its name. The HUD shows the bitten chip (npcs.md §5).</summary>
        public static event Action<string> LocalPlayerBitten;

        public NpcProfile Profile => _profile;

        public string DisplayName => _profile != null ? _profile.DisplayName : name;

        public bool IsDead => _health != null && _health.IsDead;

        public NpcBrainState Activity => _activity.Value;

        public NpcHealth Health => _health;

        /// <summary>Server: the last brain's intent, for tests and the debug log.</summary>
        public NpcIntent Intent => _intent;

        public NpcBrainState BrainState => _brain?.State ?? NpcBrainState.Idle;

        protected override void OnAwake()
        {
            base.OnAwake();
            _health = GetComponent<NpcHealth>();
            _mover = GetComponent<NpcFlyerMover>();
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SceneRegistry<NpcActor>.Register(this);
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            SceneRegistry<NpcActor>.Unregister(this);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            int seed = ObjectId ^ Environment.TickCount;
            _brain = new NpcBrain(_profile.BrainSettings, seed);
            _bite = new NpcBite(_profile, transform, seed * 31);
            _mover.Init(_profile);
            _health.ServerHit += HandleServerHit;
            _health.ServerDied += HandleServerDied;
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _health.ServerHit -= HandleServerHit;
            _health.ServerDied -= HandleServerDied;
        }

        /// <summary>Server, a few times a second: look, decide.</summary>
        public void ServerThink(float now, float deltaTime)
        {
            _health.ServerTick(now, deltaTime);
            bool stunned = _health.IsStunned(now);
            NpcSenses senses = new()
            {
                Now = now,
                Position = transform.position,
                IsDead = IsDead,
                IsStunned = stunned,
                HealthLost = _health.ServerHealthLost,
                Seen = _seen,
                WasHit = _wasHit,
                HitFrom = _hitFrom,
                PathFailed = _mover.ConsumePathFailed(),
                Breaking = _mover.TryGetObstacle(out _),
            };

            _wasHit = false;
            NpcPerception.GatherSeen(transform.position, _profile.VisionRange, _seen);
            HumanHealthController target = null;
            if (_brain.TargetId >= 0)
            {
                senses.TargetStillValid = NpcPerception.TryFindValid(_brain.TargetId, out target);
                senses.TargetPosition = target != null ? target.transform.position : default;
            }

            _intent = _brain.Tick(senses);
            if (_intent.TargetId >= 0 && (target == null || target.NetworkObject.ObjectId != _intent.TargetId))
            {
                NpcPerception.TryFindValid(_intent.TargetId, out target);
            }

            bool lowHover = target != null && target.Snapshot.State == HealthState.Downed && _intent.WantsBite;
            _mover.SetIntent(_intent, lowHover, target != null ? target.transform : null);
            if (_intent.Aggro)
            {
                RpcAggro();
                PlayAggroSound();
            }

            if (stunned || IsDead)
            {
                _bite.Cancel();
            }
            else if (_bite.TryStart(_intent, now)
                || (_intent.TargetId >= 0 && _mover.TryGetObstacle(out Vector2Int obstacle) && _bite.TryStartOnObstacle(obstacle, now)))
            {
                RpcBiteStarted();
            }

            _activity.Value = _intent.State;
        }

        /// <summary>Server, every network tick: move, land a bite whose wind-up is over.</summary>
        public void ServerStep(float now, float deltaTime, NpcNavigator navigator)
        {
            _mover.Step(now, deltaTime, navigator, _health.IsStunned(now), IsDead);
            if (!IsDead && _bite.Step(now, this, navigator) == NpcBiteResult.Refused)
            {
                _mover.GiveUpOnObstacle();
            }
        }

        private void PlayAggroSound()
        {
            if (!string.IsNullOrEmpty(_profile.AggroSoundId) && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, _profile.AggroSoundId, transform.position, NetworkObject, volume: 0.8f,
                    maxRange: 15f);
            }
        }

        /// <summary>Server: a bite landed. Logs it and tells the bitten player.</summary>
        public void ServerNoteBite(HumanHealthController target)
        {
            NetworkConnection bitten = target.NetworkObject.Owner;
            if (bitten != null && bitten.IsValid)
            {
                TargetBitten(bitten);
            }

            Log.Debug(this, "{npc} bites {target}", Logs.Generic, LogName, target.name);
        }

        public string LogName => $"{DisplayName} #{ObjectId}";

        private void HandleServerHit(CreatureHit hit)
        {
            _wasHit = true;
            _hitFrom = hit.From;
            if (!IsDead)
            {
                RpcFlinched();
            }
        }

        private void HandleServerDied()
        {
            _bite.Cancel();
            _activity.Value = NpcBrainState.Dead;
            Log.Information(this, "{npc} died at {position}", Logs.Generic, LogName, transform.position);
        }

        [TargetRpc]
        private void TargetBitten(NetworkConnection conn) => LocalPlayerBitten?.Invoke(DisplayName);

        [ObserversRpc(RunLocally = true)]
        private void RpcBiteStarted() => BiteStarted?.Invoke();

        [ObserversRpc(RunLocally = true)]
        private void RpcFlinched() => Flinched?.Invoke();

        [ObserversRpc(RunLocally = true)]
        private void RpcAggro() => Aggro?.Invoke();
    }
}
