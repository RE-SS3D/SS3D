using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Shoving;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Unbolted furniture's side of the shove (<see cref="ShoveRules"/>), owned by <see cref="Draggable"/>: the server slides
    /// it about a tile away from the shover, slowing as a shoved body does, along the deck through the same sweep as a drag
    /// (<see cref="DeckSweep"/>), so it stops short of a wall, a window or a closed door. Bolted furniture and furniture on a
    /// rope are not shoved. The move reaches clients through the furniture's <c>NetworkTransform</c>, as a drag's does.
    /// </summary>
    public sealed class FurnitureShove : IShoveTarget
    {
        /// <summary>A jet's push lasts this long past the last word of it: an atmos tick comes five times a second.</summary>
        private const float JetSeconds = 0.5f;

        /// <summary>How fast the furniture takes up a jet's speed, and loses it (m/s²).</summary>
        private const float JetAcceleration = 3f;

        private readonly Draggable _draggable;
        private readonly DeckSweep _sweep = new();
        private Vector3 _velocity;
        /// <summary>A push from a hit (a chair bumped by another), sliding on its own at <see cref="_glideDecay"/>: wheels glide on.</summary>
        private Vector3 _glide;
        private float _glideDecay = ShoveRules.DecayRate;
        private Vector3 _jet;
        private Vector3 _jetTarget;
        private float _jetLeft;

        public FurnitureShove(Draggable draggable)
        {
            _draggable = draggable;
        }

        public Transform Root => _draggable != null ? _draggable.transform : null;

        public bool IsSliding => _velocity != Vector3.zero || _glide != Vector3.zero || _jet != Vector3.zero;

        /// <summary>Unbolted furniture on no one's rope; an occupied seat goes out from under its sitter, who falls.</summary>
        public bool CanBeShovedBy(Transform shover) =>
            _draggable != null && shover != null && !_draggable.Dragged && !_draggable.IsLocked;

        public void ServerShove(Transform shover, Vector3 direction)
        {
            // An occupied seat is shoved out from under its sitter (owner, 2026-12-15): they fall, and it slides off empty.
            if (_draggable.TryGetComponent(out SeatAnchor occupied) && occupied.Phase != SeatPhase.Empty)
            {
                BodyShove.ServerKnockOutOfSeat(occupied.Sitter, shover);
                if (occupied.Phase != SeatPhase.Empty)
                {
                    occupied.ServerRelease();
                }
            }

            // The box is taken at rest (DeckSweep.Capture); a shove during a slide keeps the one it has.
            if (!IsSliding || !_sweep.HasBox)
            {
                _sweep.Capture(_draggable.transform);
            }

            if (_draggable.TryGetComponent(out SeatAnchor seat))
            {
                // A chair goes off slower and eases out over about the same way, on its own glide.
                _glide = direction * SeatRules.ShoveSpeed;
                _glideDecay = SeatRules.ShoveDecayRate;
                seat.ServerShoved(direction);
            }
            else
            {
                _velocity = direction * ShoveRules.Speed;
            }
        }

        /// <summary>
        /// Server: a push of <paramref name="velocity"/> from a hit, added to any it has (held to <paramref name="cap"/> m/s),
        /// slowing at <paramref name="decayRate"/> per second; the shove's own slide goes on beside it.
        /// </summary>
        public void ServerPush(Vector3 velocity, float decayRate, float cap)
        {
            if (!IsSliding || !_sweep.HasBox)
            {
                _sweep.Capture(_draggable.transform);
            }

            velocity.y = 0f;
            _glide = Vector3.ClampMagnitude(_glide + velocity, cap);
            _glideDecay = decayRate;
        }

        /// <summary>Server: gas jetting from its holes slides it at <paramref name="velocity"/> until the next call or <see cref="JetSeconds"/>.</summary>
        public void ServerSetJet(Vector3 velocity)
        {
            velocity.y = 0f;
            if (velocity != Vector3.zero && (!_sweep.HasBox || (!IsSliding && _jetTarget == Vector3.zero)))
            {
                _sweep.Capture(_draggable.transform);
            }

            _jetTarget = velocity;
            _jetLeft = JetSeconds;
        }

        /// <summary>Server, every frame the furniture isn't dragged: one step of the slide, until it stops or hits something.</summary>
        public void Tick(float seconds)
        {
            if (_draggable == null)
            {
                return;
            }

            TickJet(seconds);
            if (_velocity == Vector3.zero && _glide == Vector3.zero)
            {
                return;
            }

            Vector3 step = ShoveRules.SlideStep(ref _velocity, seconds) + ShoveRules.SlideStep(ref _glide, seconds, _glideDecay);
            step.y = 0f;
            if (step.sqrMagnitude >= 0.000001f && _sweep.Move(_draggable.transform, step))
            {
                _velocity = _glide = Vector3.zero;
            }
        }

        /// <summary>Ends a slide (a drag took the furniture).</summary>
        public void Stop() => _velocity = _glide = _jet = _jetTarget = Vector3.zero;

        // Along a wall it scrapes by; held up altogether it is at rest until there is a way on.
        private void TickJet(float seconds)
        {
            _jetLeft -= seconds;
            if (_jetLeft <= 0f)
            {
                _jetTarget = Vector3.zero;
            }

            _jet = Vector3.MoveTowards(_jet, _jetTarget, JetAcceleration * seconds);
            if (_jet == Vector3.zero)
            {
                return;
            }

            Vector3 from = _draggable.transform.position;
            Vector3 step = _jet * seconds;
            if (_sweep.Slide(_draggable.transform, step)
                && (_draggable.transform.position - from).sqrMagnitude < step.sqrMagnitude * 0.01f)
            {
                _jet = Vector3.zero;
            }
        }
    }
}
