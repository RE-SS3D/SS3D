#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using FishNet;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Navigation;
using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// The root of a server-run creature (npcs.md): ties its brain, mover, bite and health together. The <c>Entity</c> a player
    /// can be in is the <see cref="CreatureBody"/> beside it. <see cref="NpcSubSystem"/> thinks for every NPC a few times a second and moves them every network tick.
    /// </summary>
    [RequireComponent(typeof(NpcHealth), typeof(NpcMover))]
    public sealed class NpcActor : NetworkActor, IInteractionTarget
    {
        /// <summary>A pat's happy bark: at most one this often (s), and only this share of pats (/tg/ <c>pet_bonus</c>).</summary>
        private const float HappyBarkCooldown = 1f;
        private const double HappyBarkChance = 0.33;

        /// <summary>A hurt pet yelps: its bark, pitched up.</summary>
        private const float YelpPitch = 1.5f;

        private const float BarkRange = 15f;

        /// <summary>A rat's squeak carries less far than a bark.</summary>
        private const float SqueakRange = 8f;

        /// <summary>Someone's feet this close (m, flat) are over a rat: it squeaks, at most once a second (/tg/ mouse <c>on_entered</c>).</summary>
        private const float SteppedOverDistance = 0.3f;
        private const float SqueakCooldown = 1f;

        /// <summary>A walker looks from this high (m), so its line of sight doesn't skim the floor.</summary>
        public const float WalkerEyeHeight = 0.2f;

        /// <summary>
        /// A creature with a <see cref="NpcProfile.CorpseItem"/> turns into the item this long (s) after it dies (npcs.md
        /// §8: a dead rat): its <see cref="DeathClipSeconds"/> Death clip, then a beat lying still.
        /// </summary>
        public const float CorpseItemSeconds = 2.5f;

        /// <summary>
        /// How long such a creature's Death clip plays (s). The rat's roll onto its back is a third of its clip: played
        /// faster, a 25 cm rat flipped over in a quarter second and read as a snap (owner hand test, 2026-12-12).
        /// </summary>
        public const float DeathClipSeconds = 2f;

        [SerializeField]
        private NpcProfile _profile;

        private readonly List<NpcSeenTarget> _seen = new();

        private NpcHealth _health;
        private NpcMover _mover;
        private INpcMind _mind;
        private CreatureBody _body;
        private bool _wasDriven;
        private NpcBrain _brain;
        private NpcBite _bite;
        private NpcIntent _intent;
        private bool _wasHit;
        private Vector3 _hitFrom;
        private NpcAirExposure _air;
        private Func<bool> _airIsDangerous;
        private Func<float> _fireDamage;
        private System.Random _soundRandom;
        private float _happyBarkReadyAt;
        private float _squeakReadyAt;
        private float _lastSqueakAt = float.NegativeInfinity;
        private bool _steppedOver;
        private float _corpseItemAt = float.PositiveInfinity;

        /// <summary>Clients: a bite's lunge started.</summary>
        public event Action BiteStarted;

        /// <summary>Clients: something hurt or stunned it, and it lived.</summary>
        public event Action Flinched;

        /// <summary>Clients: someone petted this pet; it shows a heart (npcs.md §8).</summary>
        public event Action Petted;

        /// <summary>Client: something bit this player, by its name. The HUD shows the bitten chip (npcs.md §5).</summary>
        public static event Action<string> LocalPlayerBitten;

        public NpcProfile Profile => _profile;

        public string DisplayName => _profile != null ? _profile.DisplayName : name;

        public bool IsDead => _health != null && _health.IsDead;

        /// <summary>Server: it was gibbed or dusted, and only waits to be taken away (<see cref="CreatureGibbing"/>).</summary>
        public bool IsGone { get; private set; }

        public NpcHealth Health => _health;

        /// <summary>Server: the last brain's intent, for tests and the debug log.</summary>
        public NpcIntent Intent => _intent;

        /// <summary>Server: where it is by its own steps (<see cref="NpcMover.Position"/>).</summary>
        public Vector3 SteppedPosition => _mover.Position;

        public NpcBrainState BrainState => _brain?.State ?? NpcBrainState.Idle;

        /// <summary>
        /// Server: it thinks and moves with nobody near (a bot that is switched on, a player in it, a carp on its way in,
        /// or a creature thrown into space).
        /// </summary>
        public bool StaysAwake => (_mind != null && _mind.StaysAwake) || IsDriven || _brain is { IsMigrating: true } || (_mover != null && _mover.IsFlung);

        /// <summary>Server: a player moves it, not its brain.</summary>
        public bool IsDriven => _body != null && _body.IsDriven;

        protected override void OnAwake()
        {
            base.OnAwake();
            _health = GetComponent<NpcHealth>();
            _mover = GetComponent<NpcMover>();
            _mind = GetComponent<INpcMind>();
            _body = GetComponent<CreatureBody>();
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
            _mover.OpensDoor = _mind?.OpensDoor;
            _mind?.ServerStart(this);
            _air = new NpcAirExposure(_profile.AtmosDamagePerSecond);
            _airIsDangerous = IsAirDangerous;
            _fireDamage = _health.CanBurn ? FireDamage : null;
            _soundRandom = new System.Random(seed * 17);
            _health.ServerHit += HandleServerHit;
            _health.ServerDied += HandleServerDied;
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _health.ServerHit -= HandleServerHit;
            _health.ServerDied -= HandleServerDied;
        }

        /// <summary>Server: it makes for <paramref name="goal"/>, awake all the way, for at most <paramref name="seconds"/> (<see cref="NpcBrain.Migrate"/>).</summary>
        public void ServerMigrate(Vector3 goal, float seconds) => _brain?.Migrate(goal, Now() + seconds);

        /// <summary>Server, a few times a second: look, decide.</summary>
        public void ServerThink(float now, float deltaTime, NpcNavigator navigator)
        {
            _health.ServerTick(now, deltaTime);
            if (!IsDead)
            {
                float airDamage = _air.Tick(now, _airIsDangerous, _fireDamage);
                if (airDamage > 0f)
                {
                    _health.ServerApplyAirDamage(airDamage, now);
                }
            }

            if (IsDriven)
            {
                return;
            }

            if (_mind != null)
            {
                ServerThinkAsMind(now, navigator);
                return;
            }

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
                Area = _profile.NavMode == NavMode.Walker ? navigator.Walkers : null,
            };

            _wasHit = false;
            NpcPerception.GatherSeen(EyePosition, _profile.VisionRange, _seen);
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
                PlaySound(_profile.AggroSoundIds, 0.8f);
            }

            if (_intent.Bark)
            {
                PlaySound(_profile.BarkSoundIds, 0.7f);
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
        }

        private void ServerThinkAsMind(float now, NpcNavigator navigator)
        {
            if (IsDead)
            {
                return;
            }

            NpcSenses senses = new()
            {
                Now = now,
                Position = transform.position,
                PathFailed = _mover.ConsumePathFailed(),
                Area = navigator.Walkers,
            };

            _intent = _mind.ServerThink(senses, navigator);
            _mover.SetIntent(_intent, lowHover: false, quarry: null);
        }

        private Vector3 EyePosition => transform.position + (Vector3.up * (_profile.NavMode == NavMode.Walker ? WalkerEyeHeight : 0f));

        /// <summary>Server, every network tick a player is in it: the brain stands aside, and the mover gets their way.</summary>
        private void StepDriver(float now, NpcNavigator navigator)
        {
            bool driven = IsDriven;
            if (driven && !_wasDriven)
            {
                _bite.Cancel();
                _mind?.ServerPause();
                _intent = new NpcIntent { TargetId = -1 };
                _mover.SetIntent(_intent, lowHover: false, quarry: null);
            }

            _wasDriven = driven;
            if (!driven)
            {
                _mover.SetDrive(null);
                return;
            }

            float speed = _body.Hurries ? _profile.ChaseSpeed : _profile.CruiseSpeed;
            bool canMove = _mind == null || _mind.CanMove;
            _mover.SetDrive(canMove ? new Vector3(_body.Drive.x, 0f, _body.Drive.y) * speed : Vector3.zero);
            if (_body.ServerTakeBite(out Vector2 toward))
            {
                BiteToward(toward, now, navigator);
            }
        }

        /// <summary>
        /// Server: the player's bite, by the brain's rules: only a hostile creature bites, whoever is in reach and in sight
        /// nearest the way they clicked, else the door or window there if it bites through those.
        /// </summary>
        private void BiteToward(Vector2 toward, float now, NpcNavigator navigator)
        {
            if (_profile.Temperament != NpcTemperament.Hostile || _health.IsStunned(now))
            {
                return;
            }

            Vector3 way = new Vector3(toward.x, 0f, toward.y).normalized;
            _mover.LookToward(way);
            NpcPerception.GatherSeen(EyePosition, _profile.BiteReach, _seen);
            int bitten = CreatureSteering.PickBitten(transform.position, toward, _seen);
            Vector2Int ahead = navigator.ToCell(transform.position + way);
            bool started = bitten >= 0
                ? _bite.TryStart(new NpcIntent { TargetId = bitten, WantsBite = true }, now)
                : _profile.BreaksObstacles && navigator.IsBreakableNow(_profile.NavMode, ahead) && _bite.TryStartOnObstacle(ahead, now);
            if (started)
            {
                RpcBiteStarted();
            }
        }

        /// <summary>
        /// Server, every network tick: move, land a bite whose wind-up is over, squeak under someone's feet, and turn a
        /// corpse whose time is up into its item.
        /// </summary>
        public void ServerStep(float now, float deltaTime, NpcNavigator navigator)
        {
            StepDriver(now, navigator);
            _mover.Step(now, deltaTime, navigator, _health.IsStunned(now), IsDead);
            if (IsDead)
            {
                if (now >= _corpseItemAt)
                {
                    ServerBecomeCorpseItem();
                }

                return;
            }

            if (_mind != null)
            {
                return;
            }

            if (_bite.Step(now, this, navigator) == NpcBiteResult.Refused)
            {
                _mover.GiveUpOnObstacle();
            }

            if (_profile.SqueakSoundIds.Length > 0)
            {
                TrackSteppedOver(now);
            }
        }

        /// <summary>Squeaks when someone's feet come over it, not while they stay there (edge-triggered).</summary>
        private void TrackSteppedOver(float now)
        {
            Vector3 here = transform.position;
            bool over = false;
            List<HumanoidLivingController> bodies = BodySoftContact.Bodies;
            for (int i = 0; i < bodies.Count && !over; i++)
            {
                HumanoidLivingController body = bodies[i];
                if (body == null)
                {
                    continue;
                }

                Vector3 feet = body.transform.position;
                float dx = feet.x - here.x;
                float dz = feet.z - here.z;
                over = (dx * dx) + (dz * dz) <= SteppedOverDistance * SteppedOverDistance;
            }

            if (over && !_steppedOver && now >= _squeakReadyAt)
            {
                _squeakReadyAt = now + SqueakCooldown;
                Squeak(now);
            }

            _steppedOver = over;
        }

        private void Squeak(float now)
        {
            _lastSqueakAt = now;
            PlaySound(_profile.SqueakSoundIds, 0.6f, SoundPitch.Vary(), SqueakRange);
        }

        /// <summary>Server: it was gibbed or dusted, so neither its corpse item nor a machine's parts come of it.</summary>
        internal void ServerLeaveNoRemains()
        {
            IsGone = true;
            _corpseItemAt = float.PositiveInfinity;
        }

        /// <summary>
        /// Server: swaps the corpse for its item where it lies, turned as it was (/tg/ mouse <c>death()</c> →
        /// <c>/obj/item/food/deadmouse</c>). A map marker keeps its entry, so it doesn't bring a new rat this round.
        /// </summary>
        private void ServerBecomeCorpseItem()
        {
            _corpseItemAt = float.PositiveInfinity;
            if (_mind != null)
            {
                _mind.ServerDestroyed();
                InstanceFinder.ServerManager.Despawn(NetworkObject);
                return;
            }

            Vector3 at = transform.position;
            if (SubSystems.TryGet(out ItemSubSystem items))
            {
                Item item = items.SpawnItemAtRest(_profile.CorpseItem.Id, at, transform.eulerAngles.y);
                Log.Information(this, "{npc} became {item} at {position}", Logs.ServerOnly, LogName, item.name, at);
            }

            InstanceFinder.ServerManager.Despawn(NetworkObject);
        }

        /// <summary>Server: one of a profile sound field's clips, at random, at the creature. None: silent.</summary>
        private void PlaySound(string[] clips, float volume, float pitch = 1f, float maxRange = BarkRange)
        {
            if (clips == null || clips.Length == 0 || !SubSystems.TryGet(out AudioSubSystem audio))
            {
                return;
            }

            string clip = clips[_soundRandom.Next(clips.Length)];
            audio.PlayAudioSource(AudioType.Sfx, clip, transform.position, NetworkObject, volume: volume, pitch: pitch,
                maxRange: maxRange);
        }

        /// <summary>Its tile's air is bad enough to set off an air alarm (npcs.md §8; <see cref="AirHazard"/>).</summary>
        private bool IsAirDangerous()
        {
            return SubSystems.TryGet(out AtmosSubSystem atmos)
                && AirHazard.TileIsDangerous(atmos.Simulation, TileMaps.TileUnder(transform.position), withMargin: false);
        }

        // Only while its tile's gas is alight: hot, cold or thin air alone does nothing to a carp (npcs.md §6).
        private float FireDamage()
        {
            return SubSystems.TryGet(out AtmosSubSystem atmos) && atmos.Simulation != null
                && atmos.Simulation.TryGetCellDebugInfo(TileMaps.TileUnder(transform.position), out AtmosCellDebugInfo info)
                && info.BurnIntensity > 0f
                ? HealthEnvironmentExposure.EnvironmentalBurnDamage(info.Temperature, info.BurnIntensity, coldProtection: 1f)
                : 0f;
        }

        /// <summary>
        /// Server: someone petted it (<see cref="NpcPetInteraction"/>). A pet shows a heart, and a third of the time
        /// barks happily, at most once a second.
        /// </summary>
        public void ServerPetted()
        {
            if (IsDead || _profile.Temperament != NpcTemperament.Pet)
            {
                return;
            }

            RpcPetted();
            float now = Now();
            if (now >= _happyBarkReadyAt && _soundRandom.NextDouble() < HappyBarkChance)
            {
                _happyBarkReadyAt = now + HappyBarkCooldown;
                PlaySound(_profile.HappySoundIds, 0.7f);
            }
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            IsDead || _mind != null ? Array.Empty<IInteraction>() : new IInteraction[] { new NpcPetInteraction(this) };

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

        private static float Now() => SubSystems.TryGet(out NpcSubSystem npcs) ? npcs.Now : Time.time;

        private void HandleServerHit(CreatureHit hit)
        {
            if (_mind != null)
            {
                _mind.ServerHit(hit);
                if (!IsDead)
                {
                    RpcFlinched();
                }

                return;
            }

            _wasHit = true;
            _hitFrom = hit.From;
            if (!IsDead)
            {
                RpcFlinched();
                if (_profile.Temperament == NpcTemperament.Pet)
                {
                    PlaySound(_profile.BarkSoundIds, 0.8f, YelpPitch);
                }
            }

            // A rat squeaks at every hit, the killing one too.
            Squeak(Now());
        }

        private void HandleServerDied()
        {
            _bite.Cancel();
            float now = Now();
            if (_mind != null)
            {
                _corpseItemAt = now; // It falls apart at the next step, after whatever hit it is done with it.
                Log.Information(this, "{npc} destroyed at {position}", Logs.Generic, LogName, transform.position);
                return;
            }

            if (now > _lastSqueakAt)
            {
                Squeak(now); // Bad air: no hit squeaked for it.
            }

            if (_profile.CorpseItem != null)
            {
                _corpseItemAt = now + CorpseItemSeconds;
            }

            Log.Information(this, "{npc} died at {position}", Logs.Generic, LogName, transform.position);
        }

        [TargetRpc]
        private void TargetBitten(NetworkConnection conn) => LocalPlayerBitten?.Invoke(DisplayName);

        [ObserversRpc(RunLocally = true)]
        private void RpcBiteStarted() => BiteStarted?.Invoke();

        [ObserversRpc(RunLocally = true)]
        private void RpcFlinched() => Flinched?.Invoke();

        [ObserversRpc(RunLocally = true)]
        private void RpcPetted() => Petted?.Invoke();
    }
}
