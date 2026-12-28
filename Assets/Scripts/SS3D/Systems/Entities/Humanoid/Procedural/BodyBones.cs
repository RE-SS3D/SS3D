using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The bones the layers write as a set (the upper body, and every bone below the hips), and the whole pose the body last
    /// showed: held between full poses, blended from by a whole-body action or a floor blend, and predicted over.
    /// </summary>
    internal sealed class BodyBones
    {
        /// <summary>The bones an upper-body action takes over (<see cref="ProceduralRig.UpperBodyBones"/>); null until <see cref="Ensure"/>.</summary>
        public Transform[] Upper { get; private set; }

        /// <summary>Every bone below the hips (<see cref="ProceduralRig.WholeBodyBones"/>); null until <see cref="Ensure"/>.</summary>
        public Transform[] Whole { get; private set; }

        /// <summary>The local rotation each of the <see cref="Whole"/> bones last showed.</summary>
        public Quaternion[] FinalPose { get; private set; }

        /// <summary>The hips as last shown, in root space.</summary>
        public Vector3 FinalHipsPosition { get; private set; }

        public Quaternion FinalHipsRotation { get; private set; } = Quaternion.identity;

        /// <summary>
        /// The hips as last shown, in world space: a body that turns to its target as an action starts (the facing hold snaps
        /// the root) turns over the blend rather than in one frame.
        /// </summary>
        public Vector3 FinalHipsWorldPosition { get; private set; }

        public Quaternion FinalHipsWorldRotation { get; private set; } = Quaternion.identity;

        /// <summary>A pose has been shown.</summary>
        public bool HasFinalPose { get; private set; }

        /// <summary>Finds the bones, once.</summary>
        public void Ensure(ProceduralRig rig)
        {
            if (Upper != null)
            {
                return;
            }

            Upper = rig.UpperBodyBones();
            Whole = rig.WholeBodyBones();
            FinalPose = new Quaternion[Whole.Length];
        }

        /// <summary>At the end of the frame: keeps the whole pose the body shows.</summary>
        public void Record(ProceduralRig rig)
        {
            Ensure(rig);
            for (int b = 0; b < Whole.Length; b++)
            {
                FinalPose[b] = Whole[b].localRotation;
            }

            FinalHipsPosition = rig.ToRootSpace(rig.Hips.position);
            FinalHipsRotation = rig.ToRootSpace(rig.Hips.rotation);
            FinalHipsWorldPosition = rig.Hips.position;
            FinalHipsWorldRotation = rig.Hips.rotation;
            HasFinalPose = true;
        }

        /// <summary>The moving grid under the body took the pose it last showed along.</summary>
        public void Carry(in GridShift shift)
        {
            FinalHipsWorldPosition = shift.Point(FinalHipsWorldPosition);
            FinalHipsWorldRotation = shift.Rotation(FinalHipsWorldRotation);
        }

        /// <summary>Writes the last pose again, carried by <paramref name="root"/> as it is now.</summary>
        public void Hold(Transform root, ProceduralRig rig)
        {
            for (int b = 0; b < Whole.Length; b++)
            {
                Whole[b].localRotation = FinalPose[b];
            }

            PlaceHips(root, rig);
        }

        /// <summary>Writes the last pose again with the hips at a world pose.</summary>
        public void Show(ProceduralRig rig, Vector3 hipsPosition, Quaternion hipsRotation)
        {
            for (int b = 0; b < Whole.Length; b++)
            {
                Whole[b].localRotation = FinalPose[b];
            }

            rig.Hips.SetPositionAndRotation(hipsPosition, hipsRotation);
        }

        /// <summary>
        /// Puts the hips back where the body last showed them, for a prediction over the body's own hips: preparing a mirrored
        /// action poses the rig (its keys are mirrored on it) and leaves the hips at the last key's.
        /// </summary>
        public void RestoreHips(Transform root, ProceduralRig rig)
        {
            if (HasFinalPose)
            {
                PlaceHips(root, rig);
            }
        }

        private void PlaceHips(Transform root, ProceduralRig rig)
        {
            rig.Hips.SetPositionAndRotation(root.position + (root.rotation * FinalHipsPosition), root.rotation * FinalHipsRotation);
        }
    }
}
