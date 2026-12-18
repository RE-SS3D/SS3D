namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Bone names of the SS3D humanoid skeleton (<c>HumanArmature</c>), shared by the Human model and the SS3D-Art
    /// animation sources. The procedural animator binds by name, so it needs no Avatar.
    /// </summary>
    public static class HumanoidBoneNames
    {
        public const string Armature = "HumanArmature";
        public const string Hips = "hips";
        public const string Spine = "spine";
        public const string Chest = "chest";
        public const string Neck = "neck";
        public const string Head = "head";

        public const string ThighLeft = "thigh_l";
        public const string LowerLegLeft = "lower_leg_l";
        public const string FootLeft = "foot_l";
        public const string ToesLeft = "toes_l";
        public const string ThighRight = "thigh_r";
        public const string LowerLegRight = "lower_leg_r";
        public const string FootRight = "foot_r";
        public const string ToesRight = "toes_r";

        public const string ShoulderLeft = "shoulder_l";
        public const string UpperArmLeft = "upper_arm_l";
        public const string ForearmLeft = "forearm_l";
        public const string HandLeft = "hand_l";
        public const string ShoulderRight = "shoulder_r";
        public const string UpperArmRight = "upper_arm_r";
        public const string ForearmRight = "forearm_r";
        public const string HandRight = "hand_r";

        /// <summary>The hands' item displays: a held item's grip sits here (<c>HumanoidHoldPoses</c> moves it per hold).</summary>
        public const string HoldLeft = "hold.l";
        public const string HoldRight = "hold.r";

        /// <summary>The fingers the hands curl (the thumb keeps the pose's); three joints each, from the knuckle out.</summary>
        public static readonly string[] CurlingFingers = { "index", "middle", "ring" };

        /// <summary>The fingers a held-item grip shapes, thumb included (<see cref="HeldItemPoseLibrary"/> order).</summary>
        public static readonly string[] GripFingers = { "thumb", "index", "middle", "ring" };

        public const int FingerJoints = 3;

        /// <summary>What every finger joint's bone name starts with.</summary>
        public const string FingerJointPrefix = "c_";

        /// <summary>A finger joint's bone name, e.g. <c>c_index1_l</c>; <paramref name="joint"/> counts from 1 at the knuckle.</summary>
        public static string FingerJoint(string finger, int joint, bool left) => $"{FingerJointPrefix}{finger}{joint}_{(left ? "l" : "r")}";

        /// <summary><paramref name="boneName"/> is a finger joint's.</summary>
        public static bool IsFingerJoint(string boneName) => boneName != null && boneName.StartsWith(FingerJointPrefix, System.StringComparison.Ordinal);
    }
}
