#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Attributes;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Server: a seat running into another (owner, 2026-12-15: "if you hit a chair with another chair they have physics
    /// applied to them"). Each seat measures how fast it moves (shoved, glided, or rolled by its sitter); moving, it looks for
    /// another seat touching it, and the two trade momentum along the line between them (<see cref="SeatRules.Bump"/>): the one hit slides and spins off, the one that hit it is stopped short and turns. An empty
    /// seat slides as furniture (<c>Draggable.ServerPushSlide</c>), an occupied rolling one through its sitter's glide and
    /// spin; an occupied fixed seat doesn't move. Not physical rigid bodies: the slides and spins the seats already have.
    /// </summary>
    internal sealed class SeatBump
    {
        /// <summary>Slower than this toward each other, m/s, seats touch without a bump.</summary>
        public const float MinClosingSpeed = 0.35f;

        /// <summary>How far past its own colliders a seat looks for another, metres.</summary>
        private const float Margin = 0.06f;

        /// <summary>A pair that just bumped doesn't again this soon, seconds.</summary>
        private const float Cooldown = 0.3f;

        /// <summary>Faster than this, m/s, the seat was placed, not moved (a teleport, a respawn).</summary>
        private const float MaxSpeed = 12f;

        /// <summary>Slower than this, m/s, the seat stands still.</summary>
        private const float RestSpeed = 0.01f;

        /// <summary>How quickly the measured speed follows the seat's moves, per second.</summary>
        private const float Smoothing = 20f;

        [RoundScoped]
        private static readonly Collider[] Hits = new Collider[16];

        private static int Mask = -1;

        private readonly SeatAnchor _seat;
        private bool _hasShape;
        private Vector3 _centre;
        private float _radius;
        private bool _hasLast;
        private Vector3 _last;
        private SeatAnchor _partner;
        private float _bumpedAt = float.NegativeInfinity;

        public SeatBump(SeatAnchor seat)
        {
            _seat = seat;
        }

        /// <summary>How fast the seat moves on the deck, m/s, as measured (smoothed). A flying shuttle's seats stand still on theirs.</summary>
        public Vector3 Velocity { get; private set; }

        /// <summary>It stands still, so <see cref="Step"/> can wait until it is moved.</summary>
        public bool AtRest => _hasLast && Velocity.sqrMagnitude < RestSpeed * RestSpeed;

        /// <summary>Once a frame, after the seat has moved.</summary>
        public void Step(float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            // Measured on its own deck, not in the world: between two moves nothing measures it, and a shuttle may fly meanwhile.
            Vector3 place = _seat.Turns.position;
            MapFrame deck = TileMaps.FrameHolding(_seat.Turns);
            Vector3 onDeck = deck.ToMap(place);
            if (!_hasLast)
            {
                _hasLast = true;
                _last = onDeck;
                return;
            }

            Vector3 moved = deck.Matrix.MultiplyVector(onDeck - _last);
            moved.y = 0f;
            _last = onDeck;
            Vector3 velocity = moved / deltaTime;
            if (velocity.sqrMagnitude > MaxSpeed * MaxSpeed)
            {
                velocity = Vector3.zero;
            }

            Velocity = Vector3.Lerp(Velocity, velocity, 1f - Mathf.Exp(-Smoothing * deltaTime));
            if (Velocity.sqrMagnitude < MinClosingSpeed * MinClosingSpeed || !EnsureShape())
            {
                return;
            }

            if (Mask == -1)
            {
                Mask = LayerMask.GetMask("Default");
            }

            int count = Physics.OverlapSphereNonAlloc(place + _centre, _radius + Margin, Hits, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                SeatAnchor other = Hits[i] != null ? Hits[i].GetComponentInParent<SeatAnchor>() : null;
                if (other != null && other != _seat && other.Movable)
                {
                    TryBump(other);
                }
            }
        }

        private void TryBump(SeatAnchor other)
        {
            SeatBump theirs = other.Bump;
            if (Recent(other) || theirs.Recent(_seat))
            {
                return;
            }

            Vector3 normal = other.Turns.position - _seat.Turns.position;
            normal.y = 0f;
            if (normal.sqrMagnitude < 1e-6f)
            {
                return;
            }

            normal.Normalize();
            Vector3 relative = Velocity - theirs.Velocity;
            float closing = Vector3.Dot(relative, normal);
            if (closing < MinClosingSpeed)
            {
                return;
            }

            Vector3 tangent = relative - (normal * closing);
            (Vector3 kick, float spin) = SeatRules.Bump(normal, closing, tangent.magnitude);

            // Chaos: the kick a little off line and of a varied strength, the spins varied and now and then the other way.
            kick = Quaternion.AngleAxis(Random.Range(-SeatRules.BumpScatterDegrees, SeatRules.BumpScatterDegrees), Vector3.up) * kick
                * Random.Range(SeatRules.BumpKickMin, SeatRules.BumpKickMax);
            float theirSpin = Scatter(spin) * SeatRules.SpinFromPush(other.SitTransform.forward, kick + tangent);
            float ourSpin = 0.5f * Scatter(spin) * SeatRules.SpinFromPush(_seat.SitTransform.forward, -kick - tangent);
            other.ServerKick(kick, theirSpin, theirs.Velocity);
            _seat.ServerKick(-kick, ourSpin, Velocity);

            // The measured speeds take the kick at once, so the pair doesn't bump again before the moves show it.
            Velocity -= kick;
            theirs.Velocity += kick;
            _partner = other;
            _bumpedAt = Time.time;
            theirs._partner = _seat;
            theirs._bumpedAt = Time.time;
        }

        private static float Scatter(float spin) =>
            spin * Random.Range(SeatRules.BumpSpinMin, SeatRules.BumpSpinMax) * (Random.value < 0.25f ? -1f : 1f);

        private bool Recent(SeatAnchor other) => _partner == other && Time.time - _bumpedAt < Cooldown;

        /// <summary>The seat's solid colliders as a circle on the deck, from the colliders' bounds the first time it is needed.</summary>
        private bool EnsureShape()
        {
            if (_hasShape)
            {
                return true;
            }

            Transform turns = _seat.Turns;
            bool any = false;
            Bounds bounds = default;
            foreach (Collider collider in turns.GetComponentsInChildren<Collider>())
            {
                if (collider.isTrigger || !collider.enabled)
                {
                    continue;
                }

                if (!any)
                {
                    bounds = collider.bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }

            if (!any)
            {
                return false;
            }

            // The box's corner, not its side: a shove's slide stops the box 2 cm short of what it meets (DeckSweep), and at an
            // angle that is its corner, further out than the legs reach.
            _centre = bounds.center - turns.position;
            _radius = new Vector2(bounds.extents.x, bounds.extents.z).magnitude;
            _hasShape = true;
            return true;
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            System.Array.Clear(Hits, 0, Hits.Length);
            return 0;
        }
    }
}
