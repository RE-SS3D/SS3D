using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>Where one rider is, replicated to every peer by <see cref="DisposalSubSystem"/>.</summary>
    public struct DisposalRide
    {
        public Vector3 Position;

        /// <summary>In the pipes rather than inside a unit.</summary>
        public bool InPipe;
    }

    /// <summary>One peer's hold on a rider (<see cref="IBodyStow"/>): what the seats' <c>SeatAnchor</c> is to a sitter.</summary>
    public sealed class DisposalStow : IBodyStow
    {
        /// <summary>The owner asks again at most this often while it keeps trying.</summary>
        private const float AskEverySeconds = 0.5f;

        private readonly DisposalSubSystem _disposal;
        private readonly FishNet.Object.NetworkObject _body;
        private float _runHeldFor;
        private float _askedAt = float.NegativeInfinity;

        public DisposalStow(DisposalSubSystem disposal, FishNet.Object.NetworkObject body)
        {
            _disposal = disposal;
            _body = body;
        }

        public bool InPipe { get; set; }

        public bool InTheOpen => false;

        public bool Stasis => false;

        public bool UnderCover => false;

        public Vector3 Position { get; set; }

        public void OwnerInput(bool moving, bool runHeld, float deltaTime)
        {
            _runHeldFor = runHeld ? _runHeldFor + deltaTime : 0f;
            if ((moving || _runHeldFor >= SeatRules.HoldToStandSeconds) && Time.unscaledTime >= _askedAt + AskEverySeconds)
            {
                _askedAt = Time.unscaledTime;
                _disposal.RequestRiderOut(_body);
            }
        }
    }
}
