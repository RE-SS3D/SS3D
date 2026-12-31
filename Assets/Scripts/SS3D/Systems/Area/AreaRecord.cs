namespace SS3D.Systems.Area
{
    public sealed class AreaRecord
    {
        public AreaId Id;

        public string DisplayName;

        public string ParentTag;

        public IAreaApcOrigin Apc;

        /// <summary>Optional override of the department's ambience (area.md §5).</summary>
        public string AmbienceProfileId;

        /// <summary>The ambience this room asks for: its override, else its department. Empty means generic.</summary>
        public string EffectiveAmbienceProfileId => !string.IsNullOrEmpty(AmbienceProfileId)
            ? AmbienceProfileId
            : ParentTag?.ToLowerInvariant() ?? string.Empty;

        /// <summary>Optional override of the department's light profile (<see cref="LightProfiles"/>). Empty follows the department.</summary>
        public string LightProfileId;

        /// <summary>The light profile this room's fixtures use: its override, else its department's default, else neutral.</summary>
        public string EffectiveLightProfileId => !string.IsNullOrEmpty(LightProfileId)
            ? LightProfiles.Resolve(LightProfileId).Id
            : LightProfiles.DefaultIdFor(ParentTag);

        public bool HasDepartmentalLightTint;

        public UnityEngine.Color DepartmentalLightTint;

        /// <summary>
        /// Wall-switch preference: when false, area fixtures stay dark even if the lighting channel has power.
        /// </summary>
        public bool LightingSwitchOn = true;

        /// <summary>
        /// Default access requirement for doors opening into this area.
        /// </summary>
        public IdAccess.AccessMask DefaultRequiredAccess;

        /// <summary>
        /// Everything in the room runs without an APC, a cable or a cell, as a shuttle's areas do in SS13
        /// (<see cref="Electricity.UnmeteredRooms"/>). An APC standing here serves nothing.
        /// </summary>
        public bool NeedsNoPower;

        /// <summary>What the station AI may do with this room.</summary>
        public AreaAiAccess AiAccess;

        // Future: NormalFixtures[], EmergencyFixtures[]
    }
}
