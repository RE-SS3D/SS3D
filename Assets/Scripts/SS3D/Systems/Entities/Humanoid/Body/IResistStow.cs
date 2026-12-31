using SS3D.Interactions.Interfaces;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// A stow the resist key gets a body out of (a locker): the owner asks to be let out, or works at what keeps it shut.
    /// </summary>
    public interface IResistStow : IBodyStow
    {
        /// <summary>Something keeps it shut (a lock, wrapping paper): asking isn't enough.</summary>
        bool IsBarred { get; }

        /// <summary>The owner asks the server to be let out.</summary>
        void AskOut();

        /// <summary>
        /// The verb that forces a barred one open, offered on the body itself. A new one each time, as a timed step remembers
        /// where it began.
        /// </summary>
        IBreakOutInteraction BreakOut();
    }

    /// <summary>Breaking out of what a body is shut in (<see cref="IResistStow"/>).</summary>
    public interface IBreakOutInteraction : IInteraction
    {
    }
}
