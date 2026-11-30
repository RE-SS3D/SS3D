using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>A stance pose's measurements in root space; blended while the stance changes.</summary>
    internal struct StanceMeasure
    {
        public FootGeometry Left;
        public FootGeometry Right;
        public Vector3 HipsPosition;
        public Quaternion HipsRotation;
        public Quaternion HeadRootRotation;
        public float PelvisYaw;
        public float ShoulderYaw;
        public float ArmHangLeft;
        public float ArmHangRight;

        public static StanceMeasure Lerp(StanceMeasure a, StanceMeasure b, float t)
        {
            return new StanceMeasure
            {
                Left = FootGeometry.Lerp(a.Left, b.Left, t),
                Right = FootGeometry.Lerp(a.Right, b.Right, t),
                HipsPosition = Vector3.Lerp(a.HipsPosition, b.HipsPosition, t),
                HipsRotation = Quaternion.Slerp(a.HipsRotation, b.HipsRotation, t),
                HeadRootRotation = Quaternion.Slerp(a.HeadRootRotation, b.HeadRootRotation, t),
                PelvisYaw = Mathf.LerpAngle(a.PelvisYaw, b.PelvisYaw, t),
                ShoulderYaw = Mathf.LerpAngle(a.ShoulderYaw, b.ShoulderYaw, t),
                ArmHangLeft = Mathf.LerpAngle(a.ArmHangLeft, b.ArmHangLeft, t),
                ArmHangRight = Mathf.LerpAngle(a.ArmHangRight, b.ArmHangRight, t),
            };
        }
    }
}
