using Coimbra;
using SS3D.Application;
using SS3D.Systems.Entities.Character;
using SS3D.Systems.Session;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The character a scripted player wears when it has no saved one: hair, beard and eyebrows, so automation runs bodies
    /// with style meshes under the head as real players do (a client's procedural rig once bound them and died when they were
    /// respawned, unseen by every scenario). Only while a test script runs.
    /// </summary>
    public static class AutomationCharacter
    {
        public static readonly CharacterAppearance Styled = new CharacterAppearance
        {
            Name = "Test Subject",
            Female = 0f,
            Breasts = 0f,
            Fat = 0.2f,
            Muscle = 0.3f,
            Jaw = 0.5f,
            Height = 0.5f,
            HairStyle = 1,
            BeardStyle = 1,
            HairColor = new Color32(70, 45, 30, 255),
            BeardColor = new Color32(70, 45, 30, 255),
            SkinColor = new Color32(224, 172, 135, 255),
            EyeColor = new Color32(60, 90, 140, 255),
            EyebrowColor = new Color32(60, 40, 25, 255),
            EyebrowStyle = CharacterAppearance.NormalizeEyebrowStyle(null),
        }.Sanitized();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register()
        {
            ClientSessionSubSystem.FallbackAppearanceSource = () =>
                string.IsNullOrEmpty(ScriptableSettings.GetOrFind<ApplicationSettings>()?.ActiveTestScriptPath)
                    ? null
                    : Styled;
        }
    }
}
