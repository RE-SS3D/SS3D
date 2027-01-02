using System;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Server: the AI that lives in an <see cref="AiCore"/>, for whoever deals with the core and not with the AI: hands at the
    /// core, and events that hit it. What can fail returns why it did, or null.
    /// </summary>
    public interface IAiCoreResident
    {
        /// <summary>It hears, thinks and speaks now.</summary>
        bool IsAnswering { get; }

        /// <summary>Its laws are the ones it starts a round with.</summary>
        bool HasStandardLaws { get; }

        /// <summary>A harmless, silly law, which it follows until its laws are reset.</summary>
        string GiveOddLaw(Random random);

        /// <summary>Turns it against one of the crew, until its laws are reset.</summary>
        string Malfunction();

        /// <summary>It can't speak or act for this long.</summary>
        string CutOff(float seconds);

        /// <summary>Someone began to reset its laws.</summary>
        void NoticeReset();

        void ResetLaws();
    }
}
