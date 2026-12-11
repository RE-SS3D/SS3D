using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The body follows the mouse (the owner, 2026-12-05: "make your head follow the mouse, if the user holds RMB, on help",
    /// then "can we make the torso rotate a bit, and if you rotate too much the whole body rotates too"): out of combat,
    /// while the owner holds the look button, the head turns toward the spot under the cursor
    /// (<see cref="ProceduralCombatState.LookPoint"/>), within the aim's yaw and pitch limits, and the torso turns a share of
    /// the way with it, the head leading and the torso a little behind. It eases in and out and gives way to a combat aim
    /// (whose own torso and head take over), to a whole-body action and to a body that is not standing. A bearing past what
    /// the torso and head do is the whole body's: the owner's controller turns it
    /// (<c>HumanoidController.FaceLook</c>), and every client sees that as the root turning.
    /// <para>
    /// The turn is smoothed as angles, not as the spot: a cursor that goes round behind the body would swing a smoothed spot
    /// through the body and flip the head from one limit to the other (the owner, same day: "too fast when it goes past the
    /// limit and has to snap to the other end"). The head keeps its side while the spot is behind
    /// (<see cref="HeadLookRules.KeepSideBehind"/>) and its angles follow at a capped speed
    /// (<see cref="HeadLookRules.Follow"/>).
    /// </para>
    /// <para>
    /// Two steps, around the head's stabilising: <see cref="Track"/> follows the spot and twists the torso, so the stabilised
    /// head rides the twist level; <see cref="TurnHead"/> then turns the head to the spot.
    /// </para>
    /// </summary>
    internal sealed class LookLayer
    {
        private float _blend;
        private float _weight;
        private float _yaw;
        private float _pitch;
        private float _twist;
        private float _side;
        private bool _hasAngles;

        /// <summary>
        /// Eases the look in or out, follows the spot and turns the torso toward it. <paramref name="aimBlend"/> is how far
        /// into a combat aim the body is and <paramref name="wholeBodyWeight"/> how much of the body an action or loop holds;
        /// each keeps its own torso and head.
        /// </summary>
        public void Track(ProceduralFrame frame, float aimBlend, float wholeBodyWeight, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            ProceduralCombatState state = frame.Combat;
            Transform head = frame.Rig.Head;
            bool looking = state.HasLookPoint && frame.Standing && head != null;
            _blend = Mathf.MoveTowards(_blend, looking ? 1f : 0f, dt * body.LookPointBlendRate);
            if (looking)
            {
                FollowSpot(frame, head, state.LookPoint, dt);
            }
            else if (_blend <= 0.001f)
            {
                _hasAngles = false;
                _side = 0f;
                _twist = 0f;
                _weight = 0f;
                return;
            }

            _weight = _blend * (1f - Mathf.Clamp01(aimBlend)) * (1f - Mathf.Clamp01(wholeBodyWeight));
            if (_weight <= 0.001f || !_hasAngles || frame.Rig.Spine == null || frame.Rig.Chest == null)
            {
                return;
            }

            // The spine and the chest share the twist as they share an aim's turn.
            frame.TurnForAim(frame.Rig.Spine, body.AimSpineShare, _twist * _weight, 0f);
            frame.TurnForAim(frame.Rig.Chest, 1f - body.AimSpineShare, _twist * _weight, 0f);
        }

        /// <summary>Turns the head, stabilised on the twisted torso, to the spot: the angles <see cref="Track"/> followed.</summary>
        public void TurnHead(ProceduralFrame frame)
        {
            Transform head = frame.Rig.Head;
            if (_weight <= 0.001f || head == null || !_hasAngles)
            {
                return;
            }

            Quaternion level = frame.Root.rotation * frame.Measure.HeadRootRotation;
            Quaternion target = Quaternion.AngleAxis(_yaw, Vector3.up) * Quaternion.AngleAxis(-_pitch, frame.Root.right) * level;
            head.rotation = Quaternion.Slerp(head.rotation, target, frame.Body.LookPointWeight * _weight);
        }

        /// <summary>
        /// Where the head and the torso should turn for the spot, from the eyes: the head's yaw and pitch, and the torso's
        /// share of the yaw, each followed at a capped speed. The head's reach is the torso's twist and the head's own turn on
        /// top of it, so a spot the torso has taken a share of is as far as the head alone could look.
        /// </summary>
        private void FollowSpot(ProceduralFrame frame, Transform head, Vector3 spot, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            // The head is where the eyes are; a spot beside or behind it eases (AimDirection).
            Vector3 look = frame.AimDirection(head.position, spot);
            float rawYaw = Vector3.SignedAngle(frame.Root.forward, Flatten(look), Vector3.up);
            float reach = body.MaxHeadLookYaw + Mathf.Max(0f, body.MaxLookTorsoTwist);
            float wantYaw = Mathf.Clamp(HeadLookRules.KeepSideBehind(rawYaw, ref _side), -reach, reach);
            float wantPitch = Mathf.Clamp(Elevation(look), -body.MaxHeadLookPitch, body.MaxHeadLookPitch);
            float wantTwist = HeadLookRules.TorsoTwist(wantYaw, body.LookTorsoShare, body.MaxLookTorsoTwist);
            if (!_hasAngles)
            {
                _yaw = wantYaw;
                _pitch = wantPitch;
                _twist = wantTwist;
                _hasAngles = true;
                return;
            }

            _yaw = HeadLookRules.Follow(_yaw, wantYaw, body.LookPointSmoothing, body.LookPointTurnRate, dt);
            _pitch = HeadLookRules.Follow(_pitch, wantPitch, body.LookPointSmoothing, body.LookPointTurnRate, dt);
            _twist = HeadLookRules.Follow(_twist, wantTwist, body.LookTorsoSmoothing, body.LookTorsoTurnRate, dt);
        }

        private static Vector3 Flatten(Vector3 direction)
        {
            direction.y = 0f;
            return direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
        }

        private static float Elevation(Vector3 direction)
        {
            return Mathf.Asin(Mathf.Clamp(direction.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
        }
    }
}
