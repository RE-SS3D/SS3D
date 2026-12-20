#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using UnityEngine;
#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
namespace SS3D.Systems.Entities.Humanoid
{
    public partial class Ragdoll
    {
        internal static readonly HashSet<Ragdoll> WindBodies = new();

        /// <summary>Time down after a gust floors a body; 3 s lay still too long (owner hand test, 2026-11-09).</summary>
        private const float WindKnockdownSeconds = 1.5f;

        /// <summary>A strong gust (<see cref="ZeroGravityRules.WindHoldsDown"/>) on a body already down keeps it down at least this long.</summary>
        private const float WindKnockdownHoldSeconds = 1f;
        private bool _windKnockdown;
        private readonly BodyWind _wind = new();
        internal Vector3 WindFelt => _wind.Felt;

        public override void OnStopNetwork()
        {
            WindBodies.Remove(this);
            base.OnStopNetwork();
        }

        public Vector3 WindSamplePosition => _hips != null && IsKnockedDown ? _hips.position : transform.position;

        /// <summary>Server: the air's speed the body feels now, until the gust's hold runs out. An owned body's step eases toward it.</summary>
        public Vector3 ServerWindTarget => _wind.TargetAt(Time.time);

        /// <summary>Wind and shoves move the body's root: it stands, with its controller (P4.4).</summary>
        public bool TakesUprightPushes => _currentState == RagdollState.Walking && !IsKnockedDown;

        /// <summary>Server: one atmos wind sample on this body.</summary>
        /// <returns>True when the body hears the wind's rush now (<see cref="BodyWind.TakeRush"/>), boots or not.</returns>
        [Server]
        public bool ServerApplyWind(Vector3 wind)
        {
            if (!BodyWind.Blows(wind) || this.IsStowed()) return false;
            bool rush = _wind.TakeRush(wind, Time.time);
            // Boots hold an upright body; wind it already felt fades by itself (armor.md §3).
            if (TryGetComponent(out EvaGearController gear) && gear.ServerAnchored()) return rush;
            // Never turns a health-owned timeless collapse into a timed knockdown. Only a sustained gust floors (WindFooting), not a
            // floating body (M15 R3) nor one walking into the wind, which leans in and keeps its feet (AtmosWind.IsBraced).
            bool floating = TryGetComponent(out HumanoidBodyStateMachine body) && body.Snapshot.IsFloating;
            if (!(TryGetComponent(out HumanoidLivingController living) && AtmosWind.IsBraced(wind, living.WindBrace)) && _wind.KnocksDown(wind, Time.time, IsKnockedDown, floating))
            {
                _windKnockdown = true;
                ServerKnockdown(WindKnockdownSeconds);
            }
            else if (_isKnockdownTimed && ZeroGravityRules.WindHoldsDown(wind.magnitude))
                _knockdownTimer = Mathf.Max(_knockdownTimer, WindKnockdownHoldSeconds);

            // The server's step pushes an owned body standing or floating (P4.4); lying, the server's bones feel it (Phase 5).
            _wind.Hold(wind, Time.time);
            // Human.prefab ships this component disabled until something needs its updates.
            enabled = true;
            return rush;
        }

        /// <summary>Eases the 5 Hz field and pushes an upright owner a little every frame.</summary>
        private void TickWind(float seconds)
        {
            // An owned body's movement step takes the wind (P4.4); here only the server's for a body nobody owns.
            if (!_wind.Ease(seconds, Time.time) || !MovesUprightHere()) return;
            MoveUpright(AtmosWind.UprightPush(WindFelt) * seconds);
        }

        private bool MovesUprightHere() =>
            _currentState == RagdollState.Walking && !Owner.IsValid && IsRagdollPhysicsAuthority() && _characterController != null;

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
            if (_push.Snapping)
            {
                _push.TickSnap(_ragdollParts, _currentState == RagdollState.Ragdoll && IsRagdollPhysicsAuthority() && HasFloorSupport());
            }
            if (WindFelt == Vector3.zero || _currentState != RagdollState.Ragdoll || !IsRagdollPhysicsAuthority())
                return;

            ServerWakeRagdoll();

            foreach (Transform part in _ragdollParts)
            {
                Rigidbody body = part.GetComponent<Rigidbody>();
                if (!body.isKinematic)
                    body.AddForce(AtmosWind.BodyDragAcceleration(WindFelt, body.linearVelocity), ForceMode.Acceleration);
            }
        }
    }
}
