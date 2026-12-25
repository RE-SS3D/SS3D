using SS3D.Systems.Entities.Humanoid.Procedural;

namespace SS3D.Tests
{
    /// <summary>
    /// Counts the frames a procedural body has posed since this was made. That it is on
    /// (<see cref="ProceduralGameBody.HidesAnimatorPose"/>) does not say it draws anything.
    /// </summary>
    internal sealed class PosedFrames
    {
        /// <summary>Frames that show the body is being drawn, not just that one pose got through.</summary>
        public const int Drawn = 3;

        public PosedFrames(ProceduralGameBody body)
        {
            body.Procedural.OnPosed += () => Count++;
        }

        public int Count { get; private set; }
    }
}
