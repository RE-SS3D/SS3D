using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The angles a rotation's number boxes show: the ones last typed or scrubbed, for as long as the rotation is still the one they
    /// make, else Unity's reading of it. Unity reads X back in -90..90 (120° on X reads back as 60, 180, 180), so boxes that read the
    /// angles back after every edit turned a scrub past 90 back the other way and made the other two boxes jump by 180.
    /// </summary>
    internal sealed class ViewerEulerReadout
    {
        /// <summary>Under this many degrees apart, the remembered angles still describe the rotation (below what the boxes show).</summary>
        internal const float SameDegrees = 0.05f;

        private Vector3 _angles;
        private bool _remembered;

        /// <summary>The angles to show for <paramref name="rotation"/>: the remembered ones while they still make it, else Unity's, each in -180..180.</summary>
        internal Vector3 Read(Quaternion rotation)
        {
            if (_remembered && Degrees(Quaternion.Euler(_angles), rotation) < SameDegrees)
            {
                return _angles;
            }

            _remembered = false;
            return Wrapped(rotation);
        }

        /// <summary>Keeps the angles a rotation was just set from, so the boxes go on from them.</summary>
        internal void Remember(Vector3 angles)
        {
            _angles = angles;
            _remembered = true;
        }

        /// <summary>Unity's angles for a rotation, each in -180..180.</summary>
        internal static Vector3 Wrapped(Quaternion rotation)
        {
            Vector3 euler = rotation.eulerAngles;
            return new Vector3(Mathf.DeltaAngle(0f, euler.x), Mathf.DeltaAngle(0f, euler.y), Mathf.DeltaAngle(0f, euler.z));
        }

        /// <summary>The angle between two rotations, degrees, exact for small angles (<see cref="Quaternion.Angle"/> rounds anything under about 0.1° to 0).</summary>
        internal static float Degrees(Quaternion a, Quaternion b)
        {
            Quaternion difference = Quaternion.Inverse(a) * b;
            float sine = new Vector3(difference.x, difference.y, difference.z).magnitude;
            return 2f * Mathf.Atan2(sine, Mathf.Abs(difference.w)) * Mathf.Rad2Deg;
        }
    }
}
