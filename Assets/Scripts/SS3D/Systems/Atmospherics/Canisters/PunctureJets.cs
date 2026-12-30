using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>
    /// Server: pushes the punctured handheld vessels every physics step (<see cref="PunctureThrust"/>). A vessel joins when it is
    /// first holed, so a whole one costs nothing. One that is held, worn or stored is kinematic and isn't pushed. Item physics
    /// is the server's alone, and reaches clients by NetworkTransform.
    /// </summary>
    public sealed class PunctureJets
    {
        private readonly List<IPunctureJet> _jets = new();
        // Physics steps each has hung against something, or has left to coast after a kick (below zero), by the same index.
        private readonly List<int> _stalled = new();

        public void Add(IPunctureJet jet)
        {
            if (_jets.Contains(jet))
                return;

            _jets.Add(jet);
            _stalled.Add(0);
        }

        public void Remove(IPunctureJet jet)
        {
            int index = _jets.IndexOf(jet);
            if (index < 0)
                return;

            _jets.RemoveAt(index);
            _stalled.RemoveAt(index);
        }

        /// <summary>Once per physics step.</summary>
        public void ApplyForces()
        {
            for (int i = 0; i < _jets.Count; i++)
                _stalled[i] = Apply(_jets[i], _stalled[i]);
        }

        // Returns the jet's next entry in _stalled.
        private static int Apply(IPunctureJet jet, int stalled)
        {
            Rigidbody body = jet.JetBody;
            float gauge = jet.GaugeKpa;
            if (body == null || body.isKinematic || gauge <= 0f)
                return 0;

            Vector3 velocity = PunctureThrust.UnderWallTops(body.worldCenterOfMass, body.linearVelocity);
            if (velocity.y < body.linearVelocity.y)
                body.linearVelocity = velocity;

            if (stalled < 0)
            {
                StopShort(body, Vector3.zero);
                body.AddTorque(body.angularVelocity * -PunctureThrust.SpinDamping, ForceMode.Acceleration);
                return stalled + 1;
            }

            PunctureThrust.Flight(jet.Holes, body.transform, body.worldCenterOfMass, gauge, jet.JetKilograms,
                out Vector3 push, out Vector3 turn);
            if (body.useGravity)
            {
                turn += PunctureThrust.Tip(push, body.linearVelocity.sqrMagnitude > 0.01f ? body.linearVelocity : body.transform.right)
                    * PunctureThrust.TipShare(push, turn);
            }

            push = PunctureThrust.Limit(push, body.worldCenterOfMass, velocity, body.useGravity);
            if (push == Vector3.zero && turn == Vector3.zero)
                return 0;

            // Fast and small: it would pass through a wall between two steps.
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.maxAngularVelocity = PunctureThrust.MaxSpin;
            StopShort(body, push);
            body.AddForce(push, ForceMode.Acceleration);
            body.AddTorque(turn - (body.angularVelocity * PunctureThrust.SpinDamping), ForceMode.Acceleration);
            // Not body.linearVelocity: StopShort has just set that against the coming push, so a pinned vessel would seem to move.
            if (!PunctureThrust.IsStalled(push, velocity))
                return 0;

            if (++stalled < PunctureThrust.StallSteps)
                return stalled;

            PunctureThrust.Kick(push, out Vector3 back, out Vector3 spin);
            body.AddForce(back, ForceMode.VelocityChange);
            body.AddTorque(spin, ForceMode.VelocityChange);
            return -PunctureThrust.CoastSteps;
        }

        // At full speed a small tank covers several times its own width in a step, and continuous collision alone let it into a
        // wall, where its jet held it.
        private static void StopShort(Rigidbody body, Vector3 push)
        {
            Vector3 next = body.linearVelocity + ((body.useGravity ? push + Physics.gravity : push) * Time.fixedDeltaTime);
            float step = next.magnitude * Time.fixedDeltaTime;
            if (step <= PunctureThrust.WallGap)
                return;

            Vector3 braked = next;
            foreach (RaycastHit hit in body.SweepTestAll(next.normalized, step + PunctureThrust.WallGap, QueryTriggerInteraction.Ignore))
            {
                // What it touches already is the solver's; what can be knocked away should be hit at full speed.
                if (hit.distance > 0f && (hit.rigidbody == null || hit.rigidbody.isKinematic))
                    braked += PunctureThrust.Brake(braked, next, hit.normal, hit.distance, step);
            }

            body.linearVelocity += braked - next;
        }
    }
}
