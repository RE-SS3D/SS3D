using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// A creature's health and stun (npcs.md §2): one pool, no zones or armour, that heals once left alone. The server keeps the numbers; clients get
    /// alive or dead and a four-step band for examine. On death the body stops blocking anything (its colliders move
    /// to Ignore Raycast and collide with nothing) and the corpse stays until the round resets.
    /// </summary>
    public sealed class NpcHealth : NetworkActor, ICreatureHealth, ICreatureTraits, IExamineContentProvider, IDragLock
    {
        /// <summary>The blast force on its tile that bursts it, alive or dead: beside a C4, well into a Syndicate bomb.</summary>
        public const float BlastGibForce = 100f;

        private const string CorpseLayerName = "Ignore Raycast";

        private readonly SyncVar<byte> _band = new();

        private float _health;
        private NpcStun _stun;
        private bool _corpse;
        private float _lastHurtAt = float.NegativeInfinity;

        public event Action<CreatureHit> ServerHit;

        public event Action ServerDied;

        public bool IsDead => (NpcHealthBand)_band.Value == NpcHealthBand.Dead;

        public NpcHealthBand Band => (NpcHealthBand)_band.Value;

        public Transform Root => transform;

        public bool KickedUnarmed => Profile.Temperament == NpcTemperament.Pet;

        public bool HasProperName => Profile.ProperName;

        public bool IsSolid => Profile.Solid;

        /// <summary>Only a dead one can be dragged (npcs.md §2).</summary>
        public bool DragLocked => !IsDead;

        public float ServerHealth => _health;

        /// <summary>Server: share of its health it has lost, 0 to 1.</summary>
        public float ServerHealthLost => 1f - Mathf.Clamp01(_health / Mathf.Max(Profile.MaxHealth, 0.0001f));

        private NpcProfile Profile => GetComponent<NpcActor>().Profile;

        public bool IsStunned(float now) => _stun.IsStunned(now);

        protected override void OnAwake()
        {
            base.OnAwake();
            _band.OnChange += HandleBandChanged;
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SceneRegistry<ICreatureHealth>.Register(this);
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            SceneRegistry<ICreatureHealth>.Unregister(this);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            NpcProfile profile = Profile;
            _health = profile.MaxHealth;
            _stun = NpcStun.Full(profile.MaxStamina);
            _band.Value = (byte)NpcHealthBand.Unhurt;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (IsDead)
            {
                BecomeCorpse();
            }
        }

        public bool ServerApplyHit(in CreatureHit hit)
        {
            if (!IsServerInitialized || IsDead)
            {
                return false;
            }

            float now = Now();
            if (Profile.Stuns)
            {
                _stun.ApplyHit(hit.StaminaDamage, hit.KnockdownSeconds, now);
            }

            if (hit.Brute + hit.Burn > 0f)
            {
                // Stamina alone doesn't put healing off (/tg/ regenerator ignores STAMINA).
                _lastHurtAt = now;
            }

            _health = Mathf.Max(0f, _health - (hit.Brute * Profile.BruteTaken) - (hit.Burn * Profile.BurnTaken));
            _band.Value = (byte)NpcHealthBands.For(_health, Profile.MaxHealth);
            ServerHit?.Invoke(hit);
            if (IsDead)
            {
                BecomeCorpse();
                ServerDied?.Invoke();
            }

            return true;
        }

        public void ServerApplyBlast(float force, Vector3 from)
        {
            if (force >= BlastGibForce && TryGetComponent(out CreatureBody body) && CreatureGibbing.TryServerGib(body, out _))
            {
                return;
            }

            ServerApplyHit(new CreatureHit(force, 0f, 0f, 0f, from));
        }

        // A bot's shell doesn't catch fire.
        public bool CanBurn => !IsDead && GetComponent<INpcMind>() == null;

        public void ServerBurn(float amount) => ServerApplyAirDamage(amount, Now());

        private static float Now() => SubSystems.TryGet(out NpcSubSystem npcs) ? npcs.Now : Time.time;

        /// <summary>
        /// Server: what bad air or fire took this second (<see cref="NpcAirExposure"/>). Not a hit: nothing to flinch at or run
        /// from, and no healing while it lasts.
        /// </summary>
        public void ServerApplyAirDamage(float amount, float now)
        {
            if (!IsServerInitialized || IsDead || amount <= 0f)
            {
                return;
            }

            _lastHurtAt = now;
            _health = Mathf.Max(0f, _health - amount);
            _band.Value = (byte)NpcHealthBands.For(_health, Profile.MaxHealth);
            if (IsDead)
            {
                BecomeCorpse();
                ServerDied?.Invoke();
            }
        }

        /// <summary>
        /// Server, each brain tick: stamina comes back once it isn't being drained, and health once nothing has hurt it for
        /// <see cref="NpcProfile.RegenDelay"/> (/tg/ <c>components/regenerator.dm</c>).
        /// </summary>
        public void ServerTick(float now, float deltaTime)
        {
            _stun.Tick(now, deltaTime);
            NpcProfile profile = Profile;
            if (IsDead || _health >= profile.MaxHealth || now - _lastHurtAt < profile.RegenDelay)
            {
                return;
            }

            _health = Mathf.Min(profile.MaxHealth, _health + (profile.RegenPerSecond * deltaTime));
            _band.Value = (byte)NpcHealthBands.For(_health, profile.MaxHealth);
        }

        /// <summary>Server: an admin kills it, whatever its health.</summary>
        public void ServerKill() => ServerApplyHit(new CreatureHit(Profile.MaxHealth / Mathf.Max(0.01f, Profile.BruteTaken), 0f, 0f, 0f, transform.position));

        /// <summary>Server: mends up to <paramref name="amount"/> (a welder on a bot). False if dead or unhurt.</summary>
        public bool ServerRepair(float amount)
        {
            if (!IsServerInitialized || IsDead || amount <= 0f || _health >= Profile.MaxHealth)
            {
                return false;
            }

            _health = Mathf.Min(Profile.MaxHealth, _health + amount);
            _band.Value = (byte)NpcHealthBands.For(_health, Profile.MaxHealth);
            return true;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            // A mind says in its own words how damaged it is.
            if (GetComponent<INpcMind>() == null)
            {
                sections.Add(new ExamineSection(NpcHealthBands.Describe(Band)));
            }
        }

        private void HandleBandChanged(byte previous, byte next, bool asServer)
        {
            if (!asServer && (NpcHealthBand)next == NpcHealthBand.Dead)
            {
                BecomeCorpse();
            }
        }

        private void BecomeCorpse()
        {
            // A host hears the death twice: once as the server, once from the band's sync.
            if (_corpse)
            {
                return;
            }

            _corpse = true;
            int corpseLayer = LayerMask.NameToLayer(CorpseLayerName);
            foreach (Collider body in GetComponentsInChildren<Collider>(true))
            {
                // Ignore Raycast alone still blocks people. Not switched off: dragging it sweeps this collider for walls.
                body.gameObject.layer = corpseLayer;
                body.excludeLayers = ~0;
            }
        }
    }
}
