using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// A creature's health and stun (npcs.md §2): one pool, no zones or armour. The server keeps the numbers; clients get
    /// alive or dead and a four-step band for examine. On death the body stops blocking anything (its collider moves to
    /// Ignore Raycast, which neither people nor shots nor sight test) and the corpse stays until the round resets.
    /// </summary>
    public sealed class NpcHealth : NetworkActor, ICreatureHealth, IExamineContentProvider
    {
        private const string CorpseLayerName = "Ignore Raycast";

        private readonly SyncVar<byte> _band = new();

        private float _health;
        private NpcStun _stun;
        private bool _corpse;

        public event Action<CreatureHit> ServerHit;

        public event Action ServerDied;

        /// <summary>Server and clients: raised when the creature dies, after its collider stopped blocking.</summary>
        public event Action Died;

        public bool IsDead => (NpcHealthBand)_band.Value == NpcHealthBand.Dead;

        public NpcHealthBand Band => (NpcHealthBand)_band.Value;

        public Transform Root => transform;

        public float ServerHealth => _health;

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

            float now = Time.time;
            _stun.ApplyHit(hit.StaminaDamage, hit.KnockdownSeconds, now);
            _health = Mathf.Max(0f, _health - hit.Brute - hit.Burn);
            _band.Value = (byte)NpcHealthBands.For(_health, Profile.MaxHealth);
            ServerHit?.Invoke(hit);
            if (IsDead)
            {
                BecomeCorpse();
                ServerDied?.Invoke();
            }

            return true;
        }

        /// <summary>Server, each brain tick: stamina comes back once it isn't being drained.</summary>
        public void ServerTick(float now, float deltaTime) => _stun.Tick(now, deltaTime);

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections.Add(new ExamineSection(NpcHealthBands.Describe(Band)));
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
                body.gameObject.layer = corpseLayer;
            }

            Died?.Invoke();
        }
    }
}
