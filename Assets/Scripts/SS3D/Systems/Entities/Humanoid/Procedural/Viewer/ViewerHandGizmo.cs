using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The wire hand drawn where a hand bone goes in Item positioning: the palm as a quad from the wrist to the knuckles,
    /// four fingers and a thumb, and a short line out of the palm. The same segments draw in the Game view (GL lines) and
    /// the Scene view (thick anti-aliased lines).
    /// </summary>
    public static class ViewerHandGizmo
    {
        /// <summary>The hand's line segments as pairs of points (start, end, start, end...).</summary>
        public static List<Vector3> Segments(Vector3 wrist, Quaternion rotation, HandAxes axes)
        {
            List<Vector3> points = new();
            if (!axes.IsValid)
            {
                points.Add(wrist - (Vector3.up * 0.03f));
                points.Add(wrist + (Vector3.up * 0.03f));
                return points;
            }

            Vector3 finger = rotation * axes.Finger;
            Vector3 palm = rotation * axes.Palm;
            Vector3 thumb = axes.ThumbSide.sqrMagnitude > 0.5f ? rotation * axes.ThumbSide : Vector3.Cross(palm, finger);
            Vector3 knuckles = wrist + (finger * 0.085f);
            Vector3 wristThumb = wrist + (thumb * 0.03f);
            Vector3 wristOuter = wrist - (thumb * 0.03f);
            Vector3 knuckleThumb = knuckles + (thumb * 0.04f);
            Vector3 knuckleOuter = knuckles - (thumb * 0.04f);
            Add(points, wristThumb, wristOuter);
            Add(points, wristOuter, knuckleOuter);
            Add(points, knuckleOuter, knuckleThumb);
            Add(points, knuckleThumb, wristThumb);

            for (int i = 0; i < 4; i++)
            {
                Vector3 baseJoint = Vector3.Lerp(knuckleThumb, knuckleOuter, (i + 0.5f) / 4f);
                Vector3 middle = baseJoint + (finger * 0.04f) + (palm * 0.01f);
                Add(points, baseJoint, middle);
                Add(points, middle, middle + (finger * 0.03f) + (palm * 0.02f));
            }

            Add(points, wristThumb, wristThumb + (finger * 0.05f) + (thumb * 0.04f) + (palm * 0.02f));
            Vector3 palmCentre = wrist + (finger * 0.045f);
            Add(points, palmCentre, palmCentre + (palm * 0.035f));
            return points;
        }

        private static void Add(List<Vector3> points, Vector3 from, Vector3 to)
        {
            points.Add(from);
            points.Add(to);
        }
    }
}
