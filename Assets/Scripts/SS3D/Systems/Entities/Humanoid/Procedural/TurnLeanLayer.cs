using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Banks into turns and pitches into starts and stops (the game's <c>HumanoidTurnLean</c>, decision 45): the whole skeleton
    /// rotated about the feet after the pose. It replaces the body's own lean into acceleration and bank into turns, and its
    /// lean with speed stays off, since the moving posture leans the walk and the run.
    /// </summary>
    internal sealed class TurnLeanLayer
    {
        private readonly TurnLeanModel _model = new() { PitchPerSpeed = 0f };
        private Vector3 _lastRoot;

        /// <summary>The moving grid under the body took it along: it leans into its own moves only.</summary>
        public void Carry(in GridShift shift)
        {
            _model.Carry(shift);
            _lastRoot = shift.Point(_lastRoot);
        }

        /// <summary>Leans the posed body; one that isn't <paramref name="upright"/> (on the floor, seated) settles and nothing is applied.</summary>
        public void Apply(ProceduralFrame frame, bool upright, float dt)
        {
            Transform root = frame.Root;
            Vector3 pivot = root.position;
            if ((pivot - _lastRoot).sqrMagnitude > 1f)
            {
                // A teleport (a restart, a respawn) is no acceleration.
                _model.Reset();
            }

            _lastRoot = pivot;
            _model.MaxBrakePitch = frame.Body.LeanMaxBrakeDegrees;
            _model.PitchDamping = frame.Body.LeanPitchDamping;
            _model.RollDamping = frame.Body.LeanBankDamping;
            _model.Step(pivot, root.forward, dt);
            if (!upright)
            {
                _model.Settle();
                return;
            }

            Transform hips = frame.Rig.Hips;
            Quaternion lean = root.rotation * Quaternion.Euler(_model.Pitch, 0f, _model.Roll) * Quaternion.Inverse(root.rotation);
            hips.SetPositionAndRotation(pivot + (lean * (hips.position - pivot)), lean * hips.rotation);
        }
    }
}
