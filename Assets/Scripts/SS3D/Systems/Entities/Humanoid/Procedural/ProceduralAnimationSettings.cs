using Coimbra;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The procedural body in the game: the libraries it plays from, its tunables (shared by every body, so a change in the
    /// Inspector shows at once in Play Mode), and whether the server turns it on for every humanoid that spawns. It is on for
    /// everyone and replaces the Animator's body (the owner, 2026-11-30); per body, the <c>procedural</c> console command.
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

        [Tooltip("The whole-body poses on seats, by the seat's pose id (HumanSeatPoses.asset), authored in the viewer's Objects tab.")]
        public SeatPoseLibrary SeatPoses;

        [Tooltip("The server turns the procedural body on for every humanoid that spawns.")]
        public bool OnByDefault;

        [Tooltip("Where and when the feet step.")]
        public GaitSettings Gait = new();

        [Tooltip("The pelvis, spine, feet, arms, head, stances and aim.")]
        public ProceduralBodySettings Body = new();

        /// <summary>
        /// Gives a body everything it takes from here: the tunables, the pose and action libraries, and what its feet stand on. The
        /// game's bodies and the viewer's are both set up with this, so what is tuned in the viewer is what a round shows.
        /// </summary>
        public void SetUp(ProceduralHumanoidAnimator body)
        {
            body.UseSettings(Gait, Body);
            body.Configure(KeyPoses, Actions);
            body.GroundMask = ProceduralGameBody.GroundMask;
        }
    }
}
