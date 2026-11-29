using Coimbra;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The procedural body in the game (Phase 5 of the procedural humanoid animation effort): the libraries it plays from, and
    /// whether the server turns it on for every humanoid that spawns (decision 50). Off by default; per body, the
    /// <c>procedural</c> console command.
    /// </summary>
    [ProjectSettings("SS3D/Entities", "Procedural Animation")]
    public sealed class ProceduralAnimationSettings : ScriptableSettings
    {
        [Tooltip("The baked stance key poses (HumanKeyPoses.asset).")]
        public HumanoidKeyPoseLibrary KeyPoses;

        [Tooltip("The actions captured from the game's clips (HumanActions.asset).")]
        public HumanoidActionLibrary Actions;

        [Tooltip("Each held item's grip (HeldItemPoses.asset).")]
        public HeldItemPoseLibrary HeldItemPoses;

        [Tooltip("The server turns the procedural body on for every humanoid that spawns.")]
        public bool OnByDefault;
    }
}
