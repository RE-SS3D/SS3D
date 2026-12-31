using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Server: how far thrown items have pushed the body this is on. A hit never stops what they are doing (combat.md §3), so a
    /// step under way, by them or on them, doesn't take the push for a step of theirs. It counts what they really moved along
    /// the push while it lasts: against a wall that is nothing. Put on a body the first time an item pushes it.
    /// </summary>
    public sealed class ThrownPush : MonoBehaviour, IPushedAbout
    {
        private Vector3 _before;
        private Transform _ground;
        private GroundedPoint _from;
        private Vector3 _way;
        private float _most;
        private float _until;

        Vector3 IPushedAbout.Pushed => _before + Moved();

        /// <summary>Server: <paramref name="body"/> has just been given <paramref name="push"/> (m/s), in place of any it had.</summary>
        public static void ServerBegin(GameObject body, Vector3 push)
        {
            if (PeerGuard.RefuseOnClient(typeof(ThrownPush))) return;
            ThrownPush counter = body.TryGetComponent(out ThrownPush before) ? before : body.AddComponent<ThrownPush>();
            counter.Begin(push);
        }

        private void Begin(Vector3 push)
        {
            End();
            float speed = push.magnitude;
            float decay = SeatedStep.ShoveDecayRate(gameObject);
            _way = push.normalized;
            _most = ThrownHitRules.PushMetres(speed, decay);
            _until = Time.time + ThrownHitRules.PushSeconds(speed, decay);
            _ground = GroundedPoint.GroundOf(gameObject);
            _from = new GroundedPoint(_ground, transform.position);
            enabled = true;
        }

        private void Update()
        {
            if (Time.time >= _until)
            {
                End();
            }
        }

        private void End()
        {
            _before += Moved();
            _most = 0f;
            enabled = false;
        }

        // From where the push found them, not frame by frame: a player's own body is drawn between its ticks and steps back and
        // forth as it goes, which would add up.
        private Vector3 Moved()
        {
            if (_most <= 0f)
            {
                return Vector3.zero;
            }

            Vector3 moved = _way * ThrownHitRules.AlongPush(transform.position - _from.World, _way, _most);
            return _ground != null ? Quaternion.Inverse(_ground.rotation) * moved : moved;
        }
    }
}
