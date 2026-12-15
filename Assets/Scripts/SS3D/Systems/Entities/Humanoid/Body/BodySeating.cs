using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// A body's sitting (catalog U23), owned by its <see cref="HumanoidBodyStateMachine"/>. The server runs the sequence: sitting
    /// down puts the body's root on the seat's spot at once and the seat counts the sit-down's time (<see cref="SeatPhase"/>);
    /// getting up puts the root where it steps off and counts the get-up's. Every peer's procedural body animates from the pose
    /// it showed into the new one over the same time (<c>SeatLayer</c>), so the root's jump never shows. On the owner it reads
    /// the seated controls: a held move key turns the seat, holding the run key stands up (owner, 2026-12-15).
    /// </summary>
    internal sealed class BodySeating
    {
        private const float CapsuleRadius = 0.25f;

        private readonly HumanoidBodyStateMachine _body;
        private ISeat _seat;
        private float _phaseTimer;
        private float _floorY;

        // The owner's controls.
        private float _runHeldFor;
        private bool _standSent;
        private float _turnSent = float.NaN;
        /// <summary>The frame the controls were last read: a living body asks from its frame and from its tick.</summary>
        private int _readFrame = -1;

        public BodySeating(HumanoidBodyStateMachine body)
        {
            _body = body;
        }

        /// <summary>The seat this body sits in, or gets in or out of; null when it doesn't.</summary>
        public ISeat Seat => _seat;

        /// <summary>Server: sits down on <paramref name="seat"/> when the rules let it; false otherwise.</summary>
        public bool ServerTrySit(ISeat seat, BodyState state)
        {
            Transform root = _body.transform;
            if (seat == null || !seat.Exists || _seat != null || !SeatRules.MaySit(state, seat.Phase, root.position, seat.SitTransform.position))
            {
                return false;
            }

            _seat = seat;
            _phaseTimer = 0f;
            _floorY = root.position.y;
            seat.ServerOccupy(_body.NetworkObject);
            BodyMover.ServerTeleport(_body.gameObject, OnFloor(seat.SitTransform.position), seat.Facing);
            return true;
        }

        /// <summary>Server: starts getting up, when seated; false otherwise.</summary>
        public bool ServerTryStand()
        {
            if (_seat == null || !_seat.Exists || !SeatRules.MayStand(_seat.Phase))
            {
                return false;
            }

            Vector3 spot = OnFloor(_seat.SitTransform.position);
            Vector3 exit = FindExit(spot);
            _phaseTimer = 0f;
            _seat.ServerSetPhase(SeatPhase.GettingUp);
            BodyMover.ServerTeleport(_body.gameObject, exit, _seat.Facing);
            return true;
        }

        /// <summary>Server: a move key turns the seat to the step nearest <paramref name="yaw"/> degrees, the sitter with it.</summary>
        public void ServerTurn(float yaw)
        {
            if (_seat == null || !_seat.Exists || !SeatRules.MayTurn(_seat.Phase))
            {
                return;
            }

            yaw = Mathf.Repeat(Mathf.Round(yaw / SeatRules.TurnStepDegrees) * SeatRules.TurnStepDegrees, 360f);
            if (Mathf.Abs(Mathf.DeltaAngle(_seat.Turns.eulerAngles.y, yaw)) < 1f)
            {
                return;
            }

            Vector3 spot = OnFloor(_seat.SpotAtYaw(yaw));
            _seat.ServerTurnTo(yaw);
            BodyMover.ServerTeleport(_body.gameObject, spot, Quaternion.Euler(0f, yaw, 0f));
        }

        /// <summary>
        /// Server, each frame while it sits: the sit-down and get-up end on time. Returns true when the body has left the seat
        /// (got up, or the seat went), so the state machine stands it.
        /// </summary>
        public bool ServerTick(float deltaTime)
        {
            if (_seat == null)
            {
                return false;
            }

            if (!_seat.Exists)
            {
                // The seat was destroyed under us (a broken chair): the body gets up where it is.
                _seat = null;
                return true;
            }

            _phaseTimer += deltaTime;
            switch (_seat.Phase)
            {
                case SeatPhase.SittingDown when _phaseTimer >= SeatRules.SitDownSeconds:
                    _seat.ServerSetPhase(SeatPhase.Seated);
                    return false;
                case SeatPhase.GettingUp when _phaseTimer >= SeatRules.GetUpSeconds:
                    ServerLeave();
                    return true;
                case SeatPhase.Empty:
                    // The seat let go of us (it was despawned and respawned, an admin reset): stand.
                    _seat = null;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Server: leaves the seat at once (knocked down, Downed, dead: the body falls out of the chair, owner 2026-12-15).</summary>
        public void ServerLeave()
        {
            if (_seat != null && _seat.Exists && _seat.Sitter == _body.gameObject)
            {
                _seat.ServerRelease();
            }

            _seat = null;
        }

        /// <summary>
        /// The owner, while its body can't move: a move key turns the seat (sent when the step it points to changes), and the
        /// run key held for <see cref="SeatRules.HoldToStandSeconds"/> stands up (sent once per hold).
        /// </summary>
        public void OwnerInput(Vector3 worldMove, bool runHeld, float deltaTime)
        {
            if (_readFrame == Time.frameCount)
            {
                return;
            }

            _readFrame = Time.frameCount;
            if (!SeatRegistry.TryGetSeatOf(_body.gameObject, out ISeat seat) || seat.Phase != SeatPhase.Seated)
            {
                _runHeldFor = 0f;
                _standSent = false;
                _turnSent = float.NaN;
                return;
            }

            _runHeldFor = runHeld ? _runHeldFor + deltaTime : 0f;
            if (!runHeld)
            {
                _standSent = false;
            }
            else if (!_standSent && _runHeldFor >= SeatRules.HoldToStandSeconds)
            {
                _standSent = true;
                _body.RequestStand();
            }

            worldMove.y = 0f;
            if (worldMove.sqrMagnitude < 0.04f)
            {
                _turnSent = float.NaN;
                return;
            }

            float yaw = SeatRules.StepYaw(worldMove);
            if (yaw.Equals(_turnSent) || Mathf.Abs(Mathf.DeltaAngle(seat.Turns.eulerAngles.y, yaw)) < 1f)
            {
                return;
            }

            _turnSent = yaw;
            _body.RequestTurnSeat(yaw);
        }

        private Vector3 OnFloor(Vector3 point) => new(point.x, _floorY, point.z);

        /// <summary>The first spot round the seat with room to stand, not counting the seat itself or this body; the seat's spot when none.</summary>
        private Vector3 FindExit(Vector3 spot)
        {
            Transform seat = _seat.Turns;
            int mask = StationBounds.WithoutCeiling(~0);
            foreach (Vector3 candidate in SeatRules.ExitSpots(spot, _seat.SitTransform.forward, _seat.SitTransform.right))
            {
                Vector3 bottom = candidate + (Vector3.up * (CapsuleRadius + 0.05f));
                Vector3 top = candidate + (Vector3.up * 1.6f);
                bool blocked = false;
                foreach (Collider hit in Physics.OverlapCapsule(bottom, top, CapsuleRadius, mask, QueryTriggerInteraction.Ignore))
                {
                    if (!hit.transform.IsChildOf(seat) && !hit.transform.IsChildOf(_body.transform))
                    {
                        blocked = true;
                        break;
                    }
                }

                if (!blocked)
                {
                    return candidate;
                }
            }

            return spot;
        }
    }
}
