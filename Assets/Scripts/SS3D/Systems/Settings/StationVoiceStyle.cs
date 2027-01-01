namespace SS3D.Systems.Settings
{
    /// <summary>How this player hears the station's voice (owner, 2027-01-01). One voice and one model: only the last step differs. Saved by number.</summary>
    public enum StationVoiceStyle
    {
        /// <summary>A calm person.</summary>
        Natural = 0,

        /// <summary>On one note, with a metal ring.</summary>
        Metallic = 1,

        /// <summary>The words shaped out of a machine's buzz.</summary>
        Robotic = 2,

        /// <summary>Half that buzz, half the voice on one note: easier to follow.</summary>
        HalfRobotic = 3,
    }
}
