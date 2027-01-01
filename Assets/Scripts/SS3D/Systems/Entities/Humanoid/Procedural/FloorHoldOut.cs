using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What is held out to someone on the floor (<see cref="ProceduralGameBody"/>): the bend is <see cref="HumanoidReachIk"/>'s, as for
    /// picking something up there. This has the body step in to them, the hand stop short by what it holds and stay with them, and says
    /// where an injector's needle points.
    /// </summary>
    internal sealed class FloorHoldOut
    {
        /// <summary>
        /// How much further than for a pickup the hips give: a picked up item flies the last bit, but this has to get there, so the
        /// body crouches.
        /// </summary>
        private const float Give = 4f;

        /// <summary>The hand comes down at a slant: this far toward the body for every metre up.</summary>
        private const float Slant = 0.35f;

        /// <summary>The needle stays in this long, seconds.</summary>
        private const float NeedleSeconds = 0.3f;

        /// <summary>The room a foot takes, and how high it is felt for: the step in stops where a foot would go into them, metres.</summary>
        private const float FootRadius = 0.12f;
        private const float FootHeight = 0.15f;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        private readonly HumanoidReachIk _reach;
        private readonly Transform _root;
        private bool _active;
        /// <summary>Which reach this guides (<see cref="HumanoidReachIk.Started"/>): another one, into a crate say, goes its own way.</summary>
        private int _guides;
        private bool _arrived;
        private Vector3 _point;
        /// <summary>Whose mouth the held food goes to; null for a needle.</summary>
        private HumanoidRigReferences _fed;
        private float _standoff;
        private float _room;
        private float _leavesAt;
        /// <summary>From the fist to the wrist as last posed: the reach puts the wrist on its point.</summary>
        private Vector3 _wrist;

        internal FloorHoldOut(HumanoidReachIk reach, Transform root)
        {
            _reach = reach;
            _root = root;
        }

        /// <summary>Where the held needle points now; null when none is held to someone on the floor.</summary>
        internal Vector3? Needle => IsGuiding && _fed == null ? _point : null;

        private bool IsGuiding => _active && _reach.Started == _guides && _reach.IsReaching;

        /// <summary>
        /// The hand goes to <paramref name="point"/>, or to the mouth of <paramref name="fed"/>, with the reach about to start, stopping
        /// <paramref name="standoff"/> metres short.
        /// </summary>
        internal void Begin(Vector3 point, HumanoidRigReferences fed, float standoff)
        {
            _active = true;
            _guides = _reach.Started + 1;
            _arrived = false;
            _wrist = Vector3.zero;
            _point = point;
            _fed = fed;
            _standoff = standoff;
            _room = Room(Vector3.ProjectOnPlane(point - _root.position, Vector3.up));
            _leavesAt = Time.time + InteractionAnimation.ContactSeconds(InteractionAnimation.JabOnFloor) + NeedleSeconds;
        }

        internal void End() => _active = false;

        /// <summary>Every frame, before the body is posed. <paramref name="feeding"/>: the hand is still giving them something.</summary>
        internal void Fill(ref ProceduralCombatState state, bool feeding)
        {
            _active = IsGuiding;
            if (!_active)
            {
                return;
            }

            Vector3 spot = _fed != null ? Mouth.Of(_fed) : _point;
            Vector3 aside = Vector3.ProjectOnPlane(_root.position - spot, Vector3.up).normalized * Slant;
            _reach.Guide(spot + ((Vector3.up + aside).normalized * _standoff) + _wrist, _fed != null ? feeding : Time.time < _leavesAt, Give);
            _arrived |= _reach.Weight > 0.99f;
            state.BendsTo = !_arrived || _reach.Weight > 0.9f;
            state.BendPoint = spot;
            state.BendRoom = _room;
        }

        /// <summary>The reach posed the arm this frame.</summary>
        internal void Posed(Vector3 fist, Vector3 wrist) => _wrist = wrist - fist;

        /// <summary>How far the body can step along <paramref name="way"/> before its feet meet someone.</summary>
        private float Room(Vector3 way)
        {
            float room = way.magnitude;
            int count = Physics.SphereCastNonAlloc(_root.position + (Vector3.up * FootHeight), FootRadius, way.normalized, Hits, room,
                LayerMask.GetMask("Characters", "BodyParts"), QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (!Hits[i].transform.IsChildOf(_root))
                {
                    room = Mathf.Min(room, Hits[i].distance);
                }
            }

            return room;
        }
    }
}
