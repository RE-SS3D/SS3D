using System.Collections.Generic;
using FishNet.Object;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    public partial class Ragdoll
    {
        internal static readonly HashSet<Ragdoll> WindBodies = new();

        /// <summary>
        /// Time on the ground after a gust knocks a body down. 3 s lay still too long before the get-up
        /// (owner hand test, 2026-11-09). Recovery still waits for floor support.
        /// </summary>
        private const float WindKnockdownSeconds = 1.5f;

        /// <summary>A gust while already down keeps the body down at least this long.</summary>
        private const float WindKnockdownHoldSeconds = 1f;
        private bool _windKnockdown;
        private Vector3 _windTarget;
        private Vector3 _windFelt;
        private float _windExpires;

        /// <summary>The empty frames and grilles strong wind is carrying this body through (<see cref="WindPassable"/>).</summary>
        private readonly WindPassage _windPassage = new();
        private List<Collider> _windColliders;

        /// <summary>Whether decompression is carrying this body through an empty window frame or a grille now.</summary>
        internal bool IsPassingWindObstacles => _windPassage.IsPassing;

        public override void OnStopNetwork()
        {
            WindBodies.Remove(this);
            base.OnStopNetwork();
        }

        public Vector3 WindSamplePosition => _hips != null && IsKnockedDown ? _hips.position : transform.position;

        /// <summary>Server: the air's speed the body feels now, until the gust's hold runs out. An owned body's step eases toward it.</summary>
        public Vector3 ServerWindTarget => Time.time < _windExpires ? _windTarget : Vector3.zero;

        /// <summary>Wind and shoves move the body's root: it stands, with its controller (P4.4).</summary>
        public bool TakesUprightPushes => _currentState == RagdollState.Walking && !IsKnockedDown;

        [Server]
        public void ServerApplyWind(Vector3 wind)
        {
            if (wind.sqrMagnitude < AtmosWind.MinSpeed * AtmosWind.MinSpeed) return;
            // Boots hold an upright body; wind it already felt fades by itself (armor.md §3).
            if (TryGetComponent(out EvaGearController gear) && gear.ServerAnchored()) return;
            // Do not convert an existing health-owned timeless collapse to a timed knockdown. A floating body is
            // pushed along, never floored: there is no floor (M15 R3).
            bool floating = TryGetComponent(out HumanoidBodyStateMachine body) && body.Snapshot.IsFloating;
            if (ZeroGravityRules.WindKnocksDown(wind.magnitude, IsKnockedDown, floating))
            {
                _windKnockdown = true;
                ServerKnockdown(WindKnockdownSeconds);
            }
            else if (_isKnockdownTimed)
                _knockdownTimer = Mathf.Max(_knockdownTimer, WindKnockdownHoldSeconds);

            // The server's step pushes an owned body standing or floating (P4.4); lying, the server's bones feel it (Phase 5).
            FeelWind(wind);
        }

        private void FeelWind(Vector3 wind)
        {
            _windTarget = wind;
            _windExpires = Time.time + AtmosWind.HoldSeconds;
            // Human.prefab ships this component disabled until something needs its updates.
            enabled = true;
        }

        /// <summary>Eases the 5 Hz field and pushes an upright owner a little every frame.</summary>
        private void TickWind(float seconds)
        {
            Vector3 target = Time.time < _windExpires ? _windTarget : Vector3.zero;
            bool stepPasses = IsOwner && !IsServerInitialized && TakesUprightPushes;
            if (target == Vector3.zero && _windFelt == Vector3.zero)
            {
                if (!stepPasses && _windPassage.IsPassing) _windPassage.Restore(WindColliders());
                return;
            }

            _windFelt = AtmosWind.Follow(_windFelt, target, seconds);
            if (target == Vector3.zero && _windFelt.sqrMagnitude < 0.0001f) _windFelt = Vector3.zero;

            // Decompression carries the body out through what a broken window leaves (an empty frame, a grille), where
            // its physics runs. Here: the server, every body; an owner, its bones while it lies. An owner's upright body
            // is moved by its predicted step, which passes the step's own wind (PassWind).
            if (!stepPasses) PassWind(_windFelt);

            // An owned body's movement step takes the wind (P4.4); here only the server's for a body nobody owns.
            if (!MovesUprightHere()) return;
            MoveUpright(_windFelt * seconds);
        }

        private bool MovesUprightHere() =>
            _currentState == RagdollState.Walking && !Owner.IsValid && IsRagdollPhysicsAuthority() && _characterController != null;

        /// <summary>
        /// Lets the body through the empty frames and grilles near it while <paramref name="wind"/> carries it
        /// (<see cref="WindPassage"/>), or collides with them again once it doesn't.
        /// </summary>
        internal void PassWind(Vector3 wind)
        {
            if (wind == Vector3.zero && !_windPassage.IsPassing) return;
            _windPassage.Update(WindColliders(), WindSamplePosition, wind);
        }

        private List<Collider> WindColliders()
        {
            if (_windColliders == null)
            {
                _windColliders = new List<Collider>();
                GetComponentsInChildren(true, _windColliders);
            }

            return _windColliders;
        }

        private void MoveUpright(Vector3 motion)
        {
            // Nobody owns this body, so the server moves it. The controller stays on only for the move,
            // so that it never adds a capsule to server raycasts or blocks a teleport.
            _characterController.enabled = true;
            _characterController.Move(motion);
            _characterController.enabled = false;
        }

        private void FixedUpdate()
        {
            TickShockSpasm();
            if (_windFelt == Vector3.zero || _currentState != RagdollState.Ragdoll || !IsRagdollPhysicsAuthority())
                return;

            foreach (Transform part in _ragdollParts)
            {
                Rigidbody body = part.GetComponent<Rigidbody>();
                if (!body.isKinematic)
                    body.AddForce(AtmosWind.DragAcceleration(_windFelt, body.linearVelocity), ForceMode.Acceleration);
            }
        }
    }
}
