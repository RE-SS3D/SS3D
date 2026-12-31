using FishNet.Object;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Furniture.LockerHiding
{
    /// <summary>One peer's hold on somebody in a locker (<see cref="IBodyStow"/>): unseen, out of reach, and where the locker goes.</summary>
    internal sealed class LockerStow : IResistStow
    {
        /// <summary>The owner asks again at most this often while it keeps trying.</summary>
        private const float AskEverySeconds = 0.5f;

        private readonly LockerOccupants _people;
        private readonly NetworkObject _body;
        private readonly LockerWayIn _wayIn;
        private readonly LockerHoist _hoist;
        private readonly float _since = float.NegativeInfinity;
        private float _runHeldFor;
        private float _askedAt = float.NegativeInfinity;

        /// <summary>The frame the keys were last read: a living body asks from its frame and from its tick.</summary>
        private int _readFrame = -1;

        /// <param name="goesIn">They are seen to go in, from where they are now; else they are in it at once.</param>
        public LockerStow(LockerOccupants people, NetworkObject body, bool goesIn)
        {
            _people = people;
            _body = body;
            if (!goesIn)
            {
                return;
            }

            Transform locker = people.transform;
            Vector3 from = body.TryGetComponent(out BodyDraggable lying) ? lying.BodyPosition : body.transform.position;
            _wayIn = new LockerWayIn(locker.InverseTransformPoint(from), Mathf.DeltaAngle(locker.eulerAngles.y, body.transform.eulerAngles.y));
            _hoist = LockerHoist.Of(body.gameObject, locker);
            _since = Time.time;
        }

        /// <summary>What is left of their way in, seconds.</summary>
        public float SecondsLeft => Mathf.Max(0f, _since + _wayIn.Seconds - Time.time);

        private bool GoesIn => _since > 0f;

        private float Share => Mathf.Clamp01((Time.time - _since) / _wayIn.Seconds);

        /// <summary>Server: when they were last told that the door won't budge.</summary>
        public float RefusedAt { get; set; } = float.NegativeInfinity;

        public bool InPipe => _people.Bar == LockerBar.InPipe;

        public bool InTheOpen => false;

        /// <summary>They are on their way in, or the door is only now swinging shut on them.</summary>
        public bool StillDrawn => _people.ShowsInside;

        public bool Stasis => false;

        public bool UnderCover => true;

        /// <summary>Read from the locker each time, so a dragged one takes them along on every peer.</summary>
        public Vector3 Position => SecondsLeft > 0f ? _people.transform.TransformPoint(_wayIn.At(Share)) : _people.Inside;

        /// <summary>Out through the door, once in.</summary>
        public Quaternion Turned(Quaternion now) => GoesIn ? _people.transform.rotation * Quaternion.Euler(0f, _wayIn.YawAt(Share), 0f) : now;

        /// <summary>Server, each frame of the way in: moves a body whose own step doesn't, as one lying knocked down.</summary>
        public void ServerCarry()
        {
            if (_hoist != null)
            {
                _hoist.Carry(Position, Share, _people.transform);
            }
            else
            {
                StowRegistry.Carry(_body.gameObject, Position);
            }
        }

        /// <summary>Server: one tipped upright on the way in lies again, as it falls out lying.</summary>
        public void ServerLayDown() => _hoist?.LayDown();

        public bool IsBarred => _people.Bar != LockerBar.None;

        public void AskOut() => _people.RequestOut(_body);

        public IBreakOutInteraction BreakOut() => new LockerBreakOutInteraction(_people, _body);

        /// <summary>Moving gets them out (/tg/ <c>relaymove</c>), and so does holding the run key, as out of a chair.</summary>
        public void OwnerInput(bool moving, bool runHeld, float deltaTime)
        {
            if (_readFrame == Time.frameCount)
            {
                return;
            }

            _readFrame = Time.frameCount;
            _runHeldFor = runHeld ? _runHeldFor + deltaTime : 0f;
            if ((moving || _runHeldFor >= SeatRules.HoldToStandSeconds) && Time.unscaledTime >= _askedAt + AskEverySeconds)
            {
                _askedAt = Time.unscaledTime;
                AskOut();
            }
        }
    }
}
