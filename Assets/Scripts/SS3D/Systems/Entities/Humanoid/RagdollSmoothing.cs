using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Draws a ragdoll the server simulates between its last two physics steps, so it doesn't stand still every other frame on a
    /// host, nor judder beside a dragger that moves every frame (physics steps 50 times a second, the screen more often). Unity's rigidbody
    /// interpolation won't do here: <see cref="Ragdoll"/> moves the root under the bones every frame, which would send an
    /// interpolated body back to where it was drawn each step. The network sends what is drawn, which also keeps the other
    /// peers' copy even: 30 ticks fall unevenly across 50 steps. <see cref="BodyDraggable"/> runs it while the server
    /// simulates the ragdoll: <see cref="BeforeStep"/> ahead of each step's drag forces, <see cref="Draw"/> ahead of each
    /// network tick and of each frame's updates. A bone moved by anyone else since this last put it somewhere (a rescue, a
    /// test laying the body down, the root moved under it) ends the drawing until the next step, so physics takes the move.
    /// </summary>
    internal sealed class RagdollSmoothing
    {
        /// <summary>A bone further than this from where this put it was moved by someone else (squared metres, degrees).</summary>
        private const float MovedSqrMetres = 1e-6f;
        private const float MovedDegrees = 0.1f;

        private readonly Rigidbody[] _bones;
        private readonly Vector3[] _positions;
        private readonly Quaternion[] _rotations;
        private readonly Vector3[] _shownPositions;
        private readonly Quaternion[] _shownRotations;
        private bool _drawing;
        private bool _carrying;

        /// <summary><paramref name="bones"/> in hierarchy order, each parent before its children.</summary>
        public RagdollSmoothing(Rigidbody[] bones)
        {
            _bones = bones;
            _positions = new Vector3[bones.Length];
            _rotations = new Quaternion[bones.Length];
            _shownPositions = new Vector3[bones.Length];
            _shownRotations = new Quaternion[bones.Length];
        }

        /// <summary>
        /// At the start of a physics step: puts the bones back where the simulation has them, so neither the forces nor the
        /// step see where they were drawn, and remembers that as where the step starts from.
        /// </summary>
        public void BeforeStep()
        {
            Stop();
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i] != null)
                {
                    _positions[i] = _bones[i].position;
                    _rotations[i] = _bones[i].rotation;
                    _shownPositions[i] = _bones[i].transform.position;
                    _shownRotations[i] = _bones[i].transform.rotation;
                }
            }

            _drawing = true;
        }

        /// <summary>Shows every bone the share of the way from the last step's start to its end that time has passed.</summary>
        public void Draw()
        {
            if (!_drawing || MovedElsewhere())
            {
                return;
            }

            float share = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            for (int i = 0; i < _bones.Length; i++)
            {
                Rigidbody bone = _bones[i];
                if (bone != null && !bone.isKinematic)
                {
                    bone.transform.SetPositionAndRotation(Vector3.Lerp(_positions[i], bone.position, share),
                        Quaternion.Slerp(_rotations[i], bone.rotation, share));
                    bone.transform.GetPositionAndRotation(out _shownPositions[i], out _shownRotations[i]);
                }
            }
        }

        /// <summary>Puts the bones back where the physics has them, and draws nothing more until the next step.</summary>
        public void Stop()
        {
            if (!_drawing || MovedElsewhere())
            {
                return;
            }

            _drawing = false;
            foreach (Rigidbody bone in _bones)
            {
                if (bone != null && !bone.isKinematic)
                {
                    bone.transform.SetPositionAndRotation(bone.position, bone.rotation);
                }
            }
        }

        /// <summary>
        /// Before a moving grid takes the body along: puts the bones back where the physics has them. The physics takes the pose
        /// it is moved from, and one drawn behind it would pull at every joint each frame, so the body never came to rest.
        /// </summary>
        public void BeforeCarry()
        {
            _carrying = _drawing && !MovedElsewhere();
            Stop();
        }

        /// <summary>The body went with its grid: so does where the step started, and the drawing goes on.</summary>
        public void AfterCarry(in GridShift shift)
        {
            if (!_carrying)
            {
                return;
            }

            (_carrying, _drawing) = (false, true);
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i] != null)
                {
                    _positions[i] = shift.Point(_positions[i]);
                    _rotations[i] = shift.Rotation(_rotations[i]);
                    _bones[i].transform.GetPositionAndRotation(out _shownPositions[i], out _shownRotations[i]);
                }
            }
        }

        /// <summary>
        /// True, and the drawing over, when a bone is neither where this last put it nor where the physics step left it (which
        /// writes the transforms after each step): someone else moved the body.
        /// </summary>
        private bool MovedElsewhere()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                Rigidbody bone = _bones[i];
                if (bone != null && !bone.isKinematic
                    && !Near(bone.transform, _shownPositions[i], _shownRotations[i]) && !Near(bone.transform, bone.position, bone.rotation))
                {
                    _drawing = false;
                    return true;
                }
            }

            return false;
        }

        private static bool Near(Transform bone, Vector3 position, Quaternion rotation) =>
            (bone.position - position).sqrMagnitude <= MovedSqrMetres && Quaternion.Angle(bone.rotation, rotation) <= MovedDegrees;
    }
}
