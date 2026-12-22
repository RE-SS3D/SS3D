using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// A creature or bot as a body a player can be in (observer.md §5), beside its <see cref="NpcActor"/>. While a connected
    /// player is in it the brain stands aside, as /tg/'s AI controllers do, and what they press goes to the server, which
    /// moves and bites for them with the brain's own mover, bite and numbers. A player who disconnects leaves it to the brain
    /// until they are back.
    /// </summary>
    [RequireComponent(typeof(NpcActor), typeof(NpcHealth))]
    public sealed class CreatureBody : Entity, IAirLockPasser
    {
        private NpcActor _actor;
        private NpcHealth _health;
        private CreatureInput _input;
        private Vector2 _biteToward;
        private bool _bites;

        /// <summary>Server: which way the player moves it, planar and at most 1 long.</summary>
        public Vector2 Drive { get; private set; }

        /// <summary>Server: the player runs rather than walks.</summary>
        public bool Hurries { get; private set; }

        /// <summary>Server: a connected player is in it, and it lives.</summary>
        public bool IsDriven => HasMind && Owner.IsValid && !_actor.IsDead;

        public NpcActor Actor => _actor;

        public override bool CanDie => !_actor.IsDead;

        /// <summary>On the floor under a creature that hovers.</summary>
        public override Vector3 FeetPosition => new(transform.position.x, 0f, transform.position.z);

        /// <summary>It is hidden out of sight by its <see cref="Vision.VisionCulledBody"/>, and pushes no locker door.</summary>
        protected override bool ListedAsPerson => false;

        Vector3 IAirLockPasser.Position => FeetPosition;

        /// <summary>No ID: it opens the doors anyone may, as a mob without one does on /tg/ (<c>door.dm</c> <c>bumpopen</c>).</summary>
        AccessMask IAirLockPasser.Access => AccessMask.None;

        bool IAirLockPasser.Passing => IsDriven;

        protected override void OnAwake()
        {
            base.OnAwake();
            _actor = GetComponent<NpcActor>();
            _health = GetComponent<NpcHealth>();
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            ReleaseInput();
            SceneRegistry<IAirLockPasser>.Unregister(this);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _health.ServerDied += HandleServerDied;

            // A bot opens doors by its own card already.
            if (!TryGetComponent(out INpcMind _))
            {
                SceneRegistry<IAirLockPasser>.Register(this);
            }
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _health.ServerDied -= HandleServerDied;
            SceneRegistry<IAirLockPasser>.Unregister(this);
        }

        public override void OnOwnershipServer(NetworkConnection prevOwner)
        {
            base.OnOwnershipServer(prevOwner);
            Drive = Vector2.zero;
            Hurries = false;
            _bites = false;
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            ReleaseInput();
            if (IsOwner)
            {
                _input = new CreatureInput(this);
            }
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            ReleaseInput();
        }

        /// <summary>Server: the way of a bite the player asked for since the last call, if any.</summary>
        public bool ServerTakeBite(out Vector2 toward)
        {
            toward = _biteToward;
            bool bites = _bites;
            _bites = false;
            return bites;
        }

        public override void Kill() => _health.ServerKill();

        public override bool TryServerGib(out string refusal) => CreatureGibbing.TryServerGib(this, out refusal);

        public override bool TryServerDust(out string refusal) => CreatureGibbing.TryServerDust(this, out refusal);

        /// <summary>The owner only: which way to go, camera-relative input already turned to the world. The server bounds it.</summary>
        [ServerRpc]
        public void CmdDrive(Vector2 way, bool hurries)
        {
            Drive = CreatureSteering.Bound(way);
            Hurries = hurries;
        }

        /// <summary>The owner only: they clicked, so bite whatever is that way. The server picks who is in reach and in sight.</summary>
        [ServerRpc]
        public void CmdBite(Vector2 toward)
        {
            _biteToward = CreatureSteering.Bound(toward);
            _bites = _biteToward != Vector2.zero;
        }

        private void HandleServerDied()
        {
            Log.Information(this, "Death of {creature} with {ckey} in it at {position}", Logs.ServerOnly, _actor.LogName,
                Ckey ?? "no player", transform.position);
            ServerLeaveAsGhost();
        }

        private void ReleaseInput()
        {
            _input?.Dispose();
            _input = null;
        }
    }
}
