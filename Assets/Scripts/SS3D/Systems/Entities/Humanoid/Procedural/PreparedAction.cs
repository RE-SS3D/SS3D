using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>An action ready to play on one body: its curve and where each of its bones is (<see cref="PreparedActions"/>).</summary>
    internal sealed class PreparedAction
    {
        public HumanoidAction Source;
        public ActionCurve Curve;
        /// <summary>Per upper-body bone, its channel in <see cref="Curve"/> (-1: the action does not hold it).</summary>
        public int[] Channels;
        /// <summary>
        /// <see cref="Channels"/> for the swinging arm alone, from its shoulder to its fingers (the left one when
        /// <see cref="Mirrored"/>): a swing plays on that arm, the rest of the body keeping its own pose.
        /// </summary>
        public int[] ArmChannels;
        /// <summary>Per whole-body bone (every bone below the hips), its channel in <see cref="Curve"/>.</summary>
        public int[] WholeChannels;
        /// <summary>Each of the curve's bones on the rig (<see cref="ProceduralRig.BoneMap"/>).</summary>
        public int[] RigMap;
        /// <summary>Holds every bone and the hips (a floor bend or a loop), written over the body's whole pose.</summary>
        public bool WholeBody;
        public Quaternion[] Scratch;
        public bool Mirrored;
        /// <summary>The action has a timing mark (a swing's strike, a throw's release, an interaction's contact) at <see cref="Mark"/>, seconds.</summary>
        public bool HasMark;
        public float Mark;
    }
}
