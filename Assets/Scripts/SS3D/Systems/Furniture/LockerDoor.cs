using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A locker's door as a physical thing: it flies open and wiggles, slams and bounces, and a body walking into its
    /// outside pushes it shut. Every peer swings its own door from the replicated <see cref="Locker.IsOpen"/> and the
    /// bodies it sees, so nothing extra is sent; only the server decides that a push shut it. The whole locker rocks a
    /// little with the door (its children only, never the networked root).
    /// </summary>
    [RequireComponent(typeof(Locker))]
    public sealed class LockerDoor : MonoBehaviour
    {
        /// <summary>After opening, bodies only push the door once it has had this long to swing out, seconds.</summary>
        private const float PushDelay = 0.45f;

        /// <summary>An opened door waits no longer than this for what lies inside (<see cref="Hold"/>), seconds.</summary>
        private const float LongestHold = 1f;
        [SerializeField] private float _doorLength = 0.5f;
        private const float BodyReach = 1.2f;
        private const float BodyHeight = 1.5f;
        private const float DefaultBodyRadius = 0.25f;
        private const float MaxFrame = 0.05f;

        private const float RockStiffness = 30f;
        private const float RockDamping = 0.16f;
        private const float MaxRock = 1.4f;

        [SerializeField]
        private Transform _leaf;

        private readonly Dictionary<HumanHealthController, bool> _outside = new();
        private readonly List<HumanHealthController> _left = new();

        private Locker _locker;
        private Quaternion _leafRest;
        private Transform[] _parts;
        private Pose[] _partsAtRest;

        private bool _open;
        private float _angle;
        private float _speed;
        private float _openFor;
        private float _holdFor;
        private Vector2 _rock;
        private Vector2 _rockSpeed;

        /// <summary>The door has closed on its frame: nothing inside can be seen any more.</summary>
        public event Action Shut;

        /// <summary>How far open the door is on this peer, degrees.</summary>
        public float Angle => _angle;

        public bool IsShut { get; private set; } = true;

        private void Awake()
        {
            _locker = GetComponent<Locker>();
            _parts = new Transform[transform.childCount];
            _partsAtRest = new Pose[_parts.Length];
            for (int i = 0; i < _parts.Length; i++)
            {
                _parts[i] = transform.GetChild(i);
                _partsAtRest[i] = new Pose(_parts[i].localPosition, _parts[i].localRotation);
            }

            _leafRest = _leaf != null ? _leaf.localRotation : Quaternion.identity;
            enabled = false;
        }

        /// <summary>Swings the door open or shut; <paramref name="instantly"/> puts it there, for a locker that just appeared.</summary>
        public void SetOpen(bool open, bool instantly)
        {
            if (_open == open && !instantly)
            {
                return;
            }

            if (_holdFor > 0f && !open)
            {
                // Shut again before it left its frame: the push it was opened with is not to swing it now.
                _speed = 0f;
            }

            _open = open;
            _openFor = 0f;
            _holdFor = 0f;
            _outside.Clear();
            if (instantly)
            {
                _angle = open ? LockerDoorRules.OpenAngle : 0f;
                _speed = 0f;
                _openFor = PushDelay;
            }
            else if (open)
            {
                _speed = Mathf.Max(_speed, LockerDoorRules.OpeningSpeed);
                Rock(new Vector2(16f, 10f));
            }

            if (open)
            {
                IsShut = false;
            }

            Show();
            if (instantly && !open)
            {
                CloseOnFrame();
            }

            enabled = open || !instantly;
        }

        /// <summary>
        /// Keeps a door that was just opened on its frame until <see cref="LetGo"/>: what lies inside isn't worked out yet, and
        /// would pop in behind a door already swinging. The locker rocks from the pull meanwhile. One that has already left
        /// its frame swings on.
        /// </summary>
        public void Hold()
        {
            if (_open && _angle <= 0f)
            {
                _holdFor = LongestHold;
            }
        }

        /// <summary>Keeps a door that is to shut where it is for <paramref name="seconds"/> more: someone is still on their way in.</summary>
        public void WaitToShut(float seconds)
        {
            if (!_open)
            {
                _holdFor = seconds;
            }
        }

        /// <summary>What lies inside is there: the door swings.</summary>
        public void LetGo() => _holdFor = 0f;

        /// <summary>Rocks the locker: degrees per second forward (x) and sideways (y).</summary>
        public void Rock(Vector2 speed)
        {
            _rockSpeed += speed;
            enabled = true;
        }

        private void Update()
        {
            float seconds = Mathf.Min(Time.deltaTime, MaxFrame);
            if (seconds <= 0f)
            {
                return;
            }

            bool held = _holdFor > 0f;
            _holdFor = Mathf.Max(0f, _holdFor - seconds);
            float slam = held ? 0f : LockerDoorRules.Swing(_open, ref _angle, ref _speed, seconds);
            if (slam > 0f)
            {
                Rock(new Vector2(-Mathf.Min(slam, 600f) * 0.06f, 0f));
                CloseOnFrame();
            }

            bool pushed = false;
            if (_open && !held)
            {
                _openFor += seconds;
                pushed = _openFor >= PushDelay && PushByBodies(seconds);
            }

            SwingRock(seconds);
            Show();

            // An open door keeps listening for bodies; a shut one sleeps until it opens again.
            if (!_open && !pushed && LockerDoorRules.IsSettled(false, _angle, _speed) && _rock == Vector2.zero)
            {
                _angle = 0f;
                _speed = 0f;
                CloseOnFrame();
                Show();
                enabled = false;
            }
        }

        private void CloseOnFrame()
        {
            if (_open || IsShut)
            {
                return;
            }

            IsShut = true;
            Shut?.Invoke();
        }

        /// <summary>
        /// Keeps the door out of the bodies around it. Which side of the door a body is on is fixed when it comes near, so it
        /// can't slip through: from outside it pushes the door shut, from inside it pushes it further open.
        /// </summary>
        private bool PushByBodies(float seconds)
        {
            if (_leaf == null)
            {
                return false;
            }

            Vector3 hinge = _leaf.localPosition;
            float before = _angle;
            _left.Clear();
            _left.AddRange(_outside.Keys);

            // Not SceneRegistry<Entity>, which lists the bodies a client sees: on a dedicated server, which decides the push, it is empty.
            IReadOnlyList<HumanHealthController> bodies = SceneRegistry<HumanHealthController>.All;
            for (int i = 0; i < bodies.Count; i++)
            {
                HumanHealthController body = bodies[i];
                if (body == null || !CanPush(body, hinge, out Vector3 fromHinge, out float radius))
                {
                    continue;
                }

                _left.Remove(body);
                float bearing = LockerDoorRules.Bearing(fromHinge);
                if (!_outside.TryGetValue(body, out bool outside))
                {
                    outside = bearing > _angle;
                    _outside.Add(body, outside);
                }

                if (!LockerDoorRules.TryGetClearance(fromHinge.magnitude, radius, _doorLength, out float clearance))
                {
                    // Out of the door's way, it may come back on the other side.
                    _outside[body] = bearing > _angle;
                    continue;
                }

                _angle = outside
                    ? Mathf.Min(_angle, Mathf.Max(0f, bearing - clearance))
                    : Mathf.Max(_angle, Mathf.Min(LockerDoorRules.MaxAngle, bearing + clearance));
            }

            foreach (HumanHealthController gone in _left)
            {
                _outside.Remove(gone);
            }

            if (Mathf.Approximately(before, _angle))
            {
                return false;
            }

            // The door leaves the body with the speed it was pushed at, so a run flings it.
            float push = (_angle - before) / seconds;
            _speed = push < 0f ? Mathf.Min(_speed, Mathf.Max(push, -900f)) : Mathf.Max(_speed, Mathf.Min(push, 900f));
            if (_angle < LockerDoorRules.PushedShutAngle)
            {
                _locker.ServerSetOpen(false);
            }

            return true;
        }

        private bool CanPush(HumanHealthController body, Vector3 hinge, out Vector3 fromHinge, out float radius)
        {
            radius = DefaultBodyRadius;
            fromHinge = transform.InverseTransformPoint(body.transform.position) - hinge;
            float height = fromHinge.y + hinge.y;
            fromHinge.y = 0f;
            if (Mathf.Abs(height) > BodyHeight || fromHinge.sqrMagnitude > BodyReach * BodyReach
                || !body.TryGetComponent(out HumanoidLivingController _)
                || (body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.Presentation != BodyPresentationState.Locomotion))
            {
                return false;
            }

            if (body.TryGetComponent(out CharacterController controller))
            {
                radius = controller.radius;
            }

            return true;
        }

        private void SwingRock(float seconds)
        {
            _rockSpeed -= ((RockStiffness * RockStiffness * _rock) + (2f * RockDamping * RockStiffness * _rockSpeed)) * seconds;
            _rock = Vector2.ClampMagnitude(_rock + (_rockSpeed * seconds), MaxRock);
            if (_rock.sqrMagnitude < 0.0004f && _rockSpeed.sqrMagnitude < 0.25f)
            {
                _rock = Vector2.zero;
                _rockSpeed = Vector2.zero;
            }
        }

        private void Show()
        {
            Quaternion rock = Quaternion.Euler(_rock.x, 0f, _rock.y);
            for (int i = 0; i < _parts.Length; i++)
            {
                Transform part = _parts[i];
                if (part == null)
                {
                    continue;
                }

                Quaternion rest = part == _leaf ? _leafRest * Quaternion.Euler(0f, _angle, 0f) : _partsAtRest[i].rotation;
                part.SetLocalPositionAndRotation(rock * _partsAtRest[i].position, rock * rest);
            }
        }

#if UNITY_EDITOR
        private void Reset() => _leaf = transform.Find("Door");
#endif
    }
}
