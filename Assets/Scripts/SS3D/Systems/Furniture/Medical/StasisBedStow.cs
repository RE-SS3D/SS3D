using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Furniture.Medical
{
    /// <summary>One peer's hold on a stasis bed's patient (<see cref="IBodyStow"/>): in the open, on the mattress.</summary>
    internal sealed class StasisBedStow : IBodyStow
    {
        private readonly StasisBed _bed;
        private float _runHeldFor;
        private bool _asked;
        /// <summary>The frame the keys were last read: a living body asks from its frame and from its tick.</summary>
        private int _readFrame = -1;

        public StasisBedStow(StasisBed bed)
        {
            _bed = bed;
        }

        public bool InPipe => false;

        public bool InTheOpen => true;

        public bool Stasis => _bed.StasisActive;

        /// <summary>Under the shut cover nothing outside is in reach, and stasis stills the rest; on the open bed they're free.</summary>
        public bool UnderCover => !_bed.IsOpen;

        public Vector3 Position => _bed.HoldPosition;

        /// <summary>
        /// Holding the run key does the next step out, as out of a chair (<see cref="SeatRules.HoldToStandSeconds"/>): open
        /// the cover, or, let go and held again, get up.
        /// </summary>
        public void OwnerInput(bool moving, bool runHeld, float deltaTime)
        {
            if (_readFrame == Time.frameCount)
            {
                return;
            }

            _readFrame = Time.frameCount;
            _runHeldFor = runHeld ? _runHeldFor + deltaTime : 0f;
            if (!runHeld)
            {
                _asked = false;
            }
            else if (!_asked && _runHeldFor >= SeatRules.HoldToStandSeconds)
            {
                _asked = true;
                _bed.RequestGetUp();
            }
        }
    }
}
