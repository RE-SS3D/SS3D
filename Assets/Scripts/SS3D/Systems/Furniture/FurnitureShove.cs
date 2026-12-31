using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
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

        /// <summary>How fast a thrown piece slows in space, per second: it ends up some fifty metres off.</summary>
        private const float SpaceDecay = 0.2f;

        /// <summary>A piece a belt can't move on for this long, with nothing to wait for, is wedged among others.</summary>
        private const float WedgedSeconds = 1f;

        /// <summary>Then it goes through them for this long.</summary>
        private const float ThroughSeconds = 1.5f;

        private readonly Draggable _draggable;
        private readonly DeckSweep _sweep = new();
        private Vector3 _velocity;
        /// <summary>A push from a hit (a chair bumped by another), sliding on its own at <see cref="_glideDecay"/>: wheels glide on.</summary>
        private Vector3 _glide;
        private float _glideDecay = ShoveRules.DecayRate;
        private Vector3 _jet;
        private Vector3 _jetTarget;
        private float _jetLeft;
        private float _jetGrip = JetAcceleration;
        private bool _flung;
        private Vector3 _carriedFrom;
        private float _carriedAt = float.NegativeInfinity;
        private float _heldFor;
        private float _throughUntil;

        public FurnitureShove(Draggable draggable)
        {
            _draggable = draggable;
        }

        public Transform Root => _draggable != null ? _draggable.transform : null;

        public bool IsSliding => _velocity != Vector3.zero || _glide != Vector3.zero || _jet != Vector3.zero;

        /// <summary>It slides, or something pushing it hasn't run out yet: <see cref="Tick"/> has work to do.</summary>
        public bool NeedsTick => IsSliding || _jetTarget != Vector3.zero || _jetLeft > 0f;

        /// <summary>Server: passing through other loose furniture to clear a wedge (not a throw).</summary>
        public bool IsPassingLoose => Time.time < _throughUntil;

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

            Unrail();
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

            _draggable.ServerWake();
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

            Unrail();
            velocity.y = 0f;
            _glide = Vector3.ClampMagnitude(_glide + velocity, cap);
            _glideDecay = decayRate;
            _draggable.ServerWake();
        }

        /// <summary>
        /// Server: a mass driver throws it at <paramref name="velocity"/>, past walls beside its line and whatever else is
        /// thrown. Over a floor it slows at <paramref name="decayRate"/> per second; in space it hardly does.
        /// </summary>
        public void ServerFling(Vector3 velocity, float decayRate)
        {
            Stop();
            _sweep.Capture(_draggable.transform);
            _sweep.OnRails = _sweep.PassesLoose = _flung = true;
            velocity.y = 0f;
            _glide = velocity;
            _glideDecay = decayRate;
            _draggable.ServerWake();
        }

        private void Unrail() => _sweep.OnRails = _sweep.PassesLoose = _flung = false;

        /// <summary>Server: gas jetting from its holes slides it at <paramref name="velocity"/> until the next call or <see cref="JetSeconds"/>. Not while it is thrown or a belt has it.</summary>
        public void ServerSetJet(Vector3 velocity)
        {
            if ((_flung && _glide != Vector3.zero) || (_sweep.OnRails && _jetLeft > 0f))
            {
                return;
            }

            SetJet(velocity, JetSeconds, JetAcceleration);
            Unrail();
        }

        /// <summary>
        /// Server: a belt carries it at <paramref name="velocity"/>, taking hold at <paramref name="grip"/> (m/s²), until the next
        /// call or <paramref name="seconds"/> pass. One that gets nowhere though the <paramref name="wayIsClear"/>, two lockers side
        /// by side before a doorway, goes through the others.
        /// </summary>
        public void ServerCarryAlong(Vector3 velocity, float seconds, float grip, bool wayIsClear = false)
        {
            NoteHeld(velocity, wayIsClear);
            SetJet(velocity, seconds, grip);
            if (_glide == Vector3.zero)
            {
                Unrail();
            }

            _sweep.OnRails = true;
            _sweep.PassesLoose |= wayIsClear && Time.time < _throughUntil;
        }

        private void NoteHeld(Vector3 velocity, bool wayIsClear)
        {
            Vector3 at = _draggable.transform.position;
            float since = Time.time - _carriedAt;
            float went = (at - _carriedFrom).magnitude;
            _carriedAt = Time.time;
            _carriedFrom = at;
            if (!wayIsClear)
            {
                _heldFor = 0f;
                _throughUntil = 0f;
                return;
            }

            if (since > JetSeconds || went > velocity.magnitude * since * 0.3f)
            {
                _heldFor = 0f;
                return;
            }

            _heldFor += since;
            if (_heldFor >= WedgedSeconds && !AnotherPassingNear(_draggable))
            {
                _heldFor = 0f;
                _throughUntil = Time.time + ThroughSeconds;
            }
        }

        // One crate at a time slips through a wedge: if two got PassesLoose together, they would slide side by side
        // into the same spot and arrive at the end of the line overlapping.
        private static bool AnotherPassingNear(Draggable self)
        {
            Vector3 at = self.FootprintPosition;
            IReadOnlyList<Draggable> all = SceneRegistry<Draggable>.All;
            for (int i = 0; i < all.Count; i++)
            {
                Draggable other = all[i];
                if (other != null && other != self && other.ServerPassingLoose
                    && (other.FootprintPosition - at).sqrMagnitude < 4f)
                {
                    return true;
                }
            }

            return false;
        }

        private void SetJet(Vector3 velocity, float seconds, float grip)
        {
            velocity.y = 0f;
            if (velocity != Vector3.zero && (!_sweep.HasBox || (!IsSliding && _jetTarget == Vector3.zero)))
            {
                _sweep.Capture(_draggable.transform);
            }

            _jetTarget = velocity;
            _jetLeft = seconds;
            _jetGrip = grip;
            _draggable.ServerWake();
        }

        /// <summary>Server, every frame it isn't dragged while it <see cref="NeedsTick"/>: one step of the slide, until it stops or hits something.</summary>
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

            Vector3 step = ShoveRules.SlideStep(ref _velocity, seconds) + ShoveRules.SlideStep(ref _glide, seconds, GlideDecay);
            step.y = 0f;
            if (step.sqrMagnitude >= 0.000001f && _sweep.Move(_draggable.transform, step))
            {
                _velocity = _glide = Vector3.zero;
            }
        }

        // Thrown off the station, it is gone for good and doesn't stand in the way of the next. Over a deck without gravity it isn't.
        private float GlideDecay =>
            _flung && HumanoidSpaceSupport.GetDeckAt(_draggable.transform.position) == HumanoidSupportState.Unsupported ? SpaceDecay : _glideDecay;

        /// <summary>Ends a slide (a drag took the furniture), and a belt's hold on it.</summary>
        public void Stop()
        {
            _velocity = _glide = _jet = _jetTarget = Vector3.zero;
            _jetLeft = 0f;
            Unrail();
        }

        // Along a wall it scrapes by; held up altogether it is at rest until there is a way on.
        private void TickJet(float seconds)
        {
            _jetLeft -= seconds;
            if (_jetLeft <= 0f)
            {
                _jetTarget = Vector3.zero;
            }

            _jet = Vector3.MoveTowards(_jet, _jetTarget, _jetGrip * seconds);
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
