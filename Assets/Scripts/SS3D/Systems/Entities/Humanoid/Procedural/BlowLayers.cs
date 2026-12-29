using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What a blow does to the body that swings it, as one: its weight behind the swing (<see cref="SwingWeight"/>), the kick back
    /// once it lands (<see cref="StrikeKickback"/>), and the arm settling after it (<see cref="ArmSettle"/>).
    /// </summary>
    internal sealed class BlowLayers
    {
        private readonly StrikeKickback _kickback = new();
        private readonly SwingWeight _weight = new();
        private readonly ArmSettle _settle = new();
        /// <summary>The time the pose just made took, until the arms have settled over it.</summary>
        private float _toSettle;
        /// <summary>The hold poses go over this body and settle its arms after them.</summary>
        private bool _settlesOverHolds;

        /// <summary>How far these moved the hips this frame, world; the camera does not follow it.</summary>
        public Vector3 HipShift => _weight.HipShift + _kickback.HipShift;

        /// <summary>How far a landed blow has thrown the torso back, as a share of a plain weapon's peak on a wall.</summary>
        public float Kick => _kickback.Value;

        /// <summary>How far the body's weight is into its swing: 1 for a plain blow, more when it carries past, below 0 drawn back.</summary>
        public float Drive => _weight.Value;

        /// <summary>After the actions. <paramref name="pullOff"/>: the viewer's clip editing, which shows none of it.</summary>
        public void Update(ProceduralFrame frame, ActionPlayer actions, bool pullOff, float dt)
        {
            _kickback.Update(frame, actions, pullOff, dt);
            _weight.Update(frame, actions, pullOff, dt);
        }

        /// <summary>Before the legs, which then bend to the feet.</summary>
        public void ShiftPelvis(ProceduralFrame frame)
        {
            _kickback.ShiftPelvis(frame);
            _weight.ShiftPelvis(frame);
        }

        /// <summary>The torso goes in with the swing: over the aim, before the arm is pulled onto its target.</summary>
        public void LeanIn(ProceduralFrame frame) => _weight.Apply(frame);

        /// <summary>The blow comes back up the arm: over the head's look, so nothing corrects it away.</summary>
        public void ThrowBack(ProceduralFrame frame) => _kickback.Apply(frame);

        /// <summary>The body is posed: its arms settle now, or once the hold poses are over it.</summary>
        public void Posed(ProceduralFrame frame, ActionPlayer actions, float dt)
        {
            _toSettle = dt;
            if (!_settlesOverHolds)
            {
                Settle(frame, actions);
            }
        }

        /// <summary>
        /// The hold poses are over the body, absolute as they are, so the arms settle over them: once for each pose, and never over a
        /// ragdoll's bones. True when that moved an arm.
        /// </summary>
        public bool SettleOverHolds(ProceduralFrame frame, ActionPlayer actions)
        {
            _settlesOverHolds = true;
            return Settle(frame, actions);
        }

        /// <summary>
        /// The body is a ragdoll, or no longer posed: what is left of a blow is gone. Kept, the camera would leave out a shift of the
        /// hips that is not there (<see cref="HipShift"/>), and the body would get up still thrown back.
        /// </summary>
        public void Forget()
        {
            _kickback.Forget();
            _weight.Forget();
            _settle.Forget();
            _toSettle = 0f;
        }

        private bool Settle(ProceduralFrame frame, ActionPlayer actions)
        {
            float dt = _toSettle;
            _toSettle = 0f;
            return dt > 0f && _settle.Apply(frame, actions, dt);
        }
    }
}
