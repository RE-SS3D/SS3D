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
    /// network tick and of each frame's updates.
    /// </summary>
    internal sealed class RagdollSmoothing
    {
        private readonly Rigidbody[] _bones;
        private readonly Vector3[] _positions;
        private readonly Quaternion[] _rotations;
        private bool _drawing;

        /// <summary><paramref name="bones"/> in hierarchy order, each parent before its children.</summary>
        public RagdollSmoothing(Rigidbody[] bones)
        {
            _bones = bones;
            _positions = new Vector3[bones.Length];
            _rotations = new Quaternion[bones.Length];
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
                }
            }

            _drawing = true;
        }

        /// <summary>Shows every bone the share of the way from the last step's start to its end that time has passed.</summary>
        public void Draw()
        {
            if (!_drawing)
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
                }
            }
        }

        /// <summary>Puts the bones back where the physics has them, and draws nothing more until the next step.</summary>
        public void Stop()
        {
            if (!_drawing)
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
    }
}
