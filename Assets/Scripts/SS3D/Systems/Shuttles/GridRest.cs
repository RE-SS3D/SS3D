using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// Keeps loose bodies on a moving deck behaving as on a still one. Being moved wakes a body, so aboard a grid in flight
    /// none would ever fall asleep: this says when one has lain still long enough, and puts it back to sleep after each move.
    /// Whatever touches it still wakes it. What does move keeps its way against the deck.
    /// </summary>
    public sealed class GridRest
    {
        /// <summary>Slower than this against the deck is still (m/s, rad/s), and this long of it is asleep (seconds).</summary>
        private const float StillSpeed = 0.05f;
        private const float StillSpin = 0.1f;
        private const float StillSeconds = 0.5f;

        private readonly Dictionary<Rigidbody, float> _still = new();
        private readonly List<Rigidbody> _asleep = new();

        /// <summary>With each move of the grid, before the physics scene hears of it.</summary>
        public void Carry(IReadOnlyList<Rigidbody> bodies, in GridShift shift)
        {
            _asleep.Clear();
            for (int i = 0; i < bodies.Count; i++)
            {
                Rigidbody body = bodies[i];
                if (body == null || body.isKinematic)
                {
                    continue;
                }

                if (body.IsSleeping())
                {
                    _still[body] = StillSeconds;
                    _asleep.Add(body);
                    continue;
                }

                bool still = body.linearVelocity.sqrMagnitude < StillSpeed * StillSpeed && body.angularVelocity.sqrMagnitude < StillSpin * StillSpin;
                float seconds = still ? _still.GetValueOrDefault(body) + Time.deltaTime : 0f;
                _still[body] = seconds;
                if (seconds >= StillSeconds)
                {
                    _asleep.Add(body);
                    continue;
                }

                body.linearVelocity = shift.Direction(body.linearVelocity);
                body.angularVelocity = shift.Direction(body.angularVelocity);
            }
        }

        /// <summary>
        /// After <see cref="Carry"/> and the physics scene's sync, which woke them. The deck's own move may wake one again: it
        /// has been still long enough already, and goes back to sleep with the next unless something set it moving.
        /// </summary>
        public void Rest()
        {
            foreach (Rigidbody body in _asleep)
            {
                body.Sleep();
            }
        }

        public void Forget(Rigidbody body) => _still.Remove(body);

        public void Clear()
        {
            _still.Clear();
            _asleep.Clear();
        }
    }
}
