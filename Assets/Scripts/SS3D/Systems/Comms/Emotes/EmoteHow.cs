using System;

namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>What the server decided about an emote as it goes out to everyone.</summary>
    [Flags]
    public enum EmoteHow : byte
    {
        None = 0,

        /// <summary>The body plays the emote's gesture; without it only the line goes out.</summary>
        Posed = 1,

        /// <summary>The left arm does it, for a gesture of one arm.</summary>
        LeftArm = 2,

        /// <summary>It can be heard. A choked body acts its emote out in silence.</summary>
        Voiced = 4,

        /// <summary>A gesture of the shoulders and both arms leaves the arms as they are: one is hurt or something has it.</summary>
        ShouldersOnly = 8,
    }
}
