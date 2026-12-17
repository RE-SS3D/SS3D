using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// A body shut inside something (a disposal unit, and the pipes behind it), the way <see cref="ISeat"/> is what a body
    /// sits on: every peer finds it in <see cref="StowRegistry"/>. A stowed body is hidden and can't be touched, has no hands
    /// and doesn't walk; its movement step puts it where the holder is (<see cref="Humanoid.StowedStep"/>).
    /// </summary>
    public interface IBodyStow
    {
        /// <summary>
        /// Travelling: the air and fire of the tiles it passes don't reach it. A blast on its tile still does (/tg/).
        /// </summary>
        bool InPipe { get; }

        /// <summary>Where the holder has the body now: the root a standing body's step takes.</summary>
        Vector3 Position { get; }

        /// <summary>The owner, stowed: whether it is trying to move, and whether it holds the run key, this frame.</summary>
        void OwnerInput(bool moving, bool runHeld, float deltaTime);
    }
}
