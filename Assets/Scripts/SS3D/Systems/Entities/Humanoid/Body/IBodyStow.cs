using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// A body something holds (a disposal unit and the pipes behind it, a stasis bed), the way <see cref="ISeat"/> is what a
    /// body sits on: every peer finds it in <see cref="StowRegistry"/>. A stowed body doesn't walk; its
    /// movement step puts it where the holder is (<see cref="Humanoid.StowedStep"/>). One shut away is hidden and can't be
    /// touched; one held in the open (<see cref="InTheOpen"/>) is still drawn and can still be.
    /// </summary>
    public interface IBodyStow
    {
        /// <summary>
        /// Travelling: the air and fire of the tiles it passes don't reach it. A blast on its tile still does (/tg/).
        /// </summary>
        bool InPipe { get; }

        /// <summary>Held in sight (a bed): the body keeps its renderers, lights and colliders.</summary>
        bool InTheOpen { get; }

        /// <summary>Shut away and out of reach already, but not out of sight yet: the door is only now shutting on them.</summary>
        bool StillDrawn => false;

        /// <summary>The holder has stopped the body's functions: the server's health tick passes it by.</summary>
        bool Stasis { get; }

        /// <summary>
        /// The body is shut under a cover: its hands are no use (/tg/ <c>TRAIT_HANDS_BLOCKED</c>) and no one else's hand
        /// reaches it (<see cref="SS3D.Interactions.Interfaces.IOutOfReach"/>). It can still
        /// get itself out (<see cref="SS3D.Interactions.Interfaces.IHandsFreeInteraction"/>).
        /// </summary>
        bool UnderCover { get; }

        /// <summary>Where the holder has the body now: the root a standing body's step takes.</summary>
        Vector3 Position { get; }

        /// <summary>Which way a standing body faces while it is held; as it did (<paramref name="now"/>) if the holder doesn't say.</summary>
        Quaternion Turned(Quaternion now) => now;

        /// <summary>The owner, stowed: whether it is trying to move, and whether it holds the run key, this frame.</summary>
        void OwnerInput(bool moving, bool runHeld, float deltaTime);
    }
}
