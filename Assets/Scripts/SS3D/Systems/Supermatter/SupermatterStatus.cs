namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// The crystal's state as the monitor and alarms read it, /tg/'s <c>get_status</c> codes. The numbers
    /// match /tg/ and order by severity.
    /// </summary>
    public enum SupermatterStatus : byte
    {
        Inactive = 0,
        Normal = 1,

        /// <summary>The absorbed gas is above 80% of the temperature limit.</summary>
        Notify = 2,

        /// <summary>Damage at or above <see cref="SupermatterConstants.WarningPoint"/>.</summary>
        Warning = 3,

        /// <summary>Damage at or above <see cref="SupermatterConstants.DangerPoint"/>.</summary>
        Danger = 4,

        /// <summary>Damage at or above <see cref="SupermatterConstants.EmergencyPoint"/>.</summary>
        Emergency = 5,

        /// <summary>The final countdown is running.</summary>
        Delaminating = 6,
    }
}
