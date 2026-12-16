using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The bones the clip editor can pick on the edited arm's side: the torso (spine, chest), the arm (shoulder, elbow, hand) and
    /// three joints of each finger. Each has a dot in the view, coloured as the hold editor's hand parts (the arm white, the torso
    /// amber, a hue per finger); a click on a dot picks it. A bone the clip's keys do not hold has no dot.
    /// </summary>
    internal sealed class ViewerClipParts
    {
        private const float PickPixels = 12f;

        private static readonly Color TorsoColor = new(1f, 0.74f, 0.25f);
        private static readonly Color ArmColor = new(0.92f, 0.92f, 0.9f);

        private static readonly Color[] FingerColors =
        {
            new(0.87f, 0.61f, 0.38f), new(0.44f, 0.63f, 1f), new(0.41f, 0.88f, 0.53f), new(1f, 0.41f, 0.53f), new(0.75f, 0.49f, 1f),
        };

        private static readonly ViewerClipPart[] BodyParts =
        {
            ViewerClipPart.Spine, ViewerClipPart.Chest, ViewerClipPart.Shoulder, ViewerClipPart.Elbow, ViewerClipPart.Hand,
        };

        private readonly ViewerClipEditor _editor;

        internal ViewerClipParts(ViewerClipEditor editor)
        {
            _editor = editor;
        }

        /// <summary>The fingers, thumb to pinky (<see cref="ViewerHandPose.Fingers"/>).</summary>
        internal static int FingerCount => ViewerHandPose.Fingers.Length;

        /// <summary>The bone of a part on the edited arm's side, or null.</summary>
        internal Transform BoneOf(ViewerClipPart part, int finger, int joint)
        {
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            if (rig == null || !_editor.TryGetSide(out TwoBoneChain arm, out Transform shoulder, out _))
            {
                return null;
            }

            return part switch
            {
                ViewerClipPart.Hand => arm.End,
                ViewerClipPart.Elbow => arm.Lower,
                ViewerClipPart.Shoulder => shoulder,
                ViewerClipPart.Spine => rig.Spine,
                ViewerClipPart.Chest => rig.Chest,
                _ => rig.FindBone(HumanoidBoneNames.FingerJoint(ViewerHandPose.Fingers[Mathf.Clamp(finger, 0, FingerCount - 1)],
                    Mathf.Clamp(joint, 1, 3), _editor.EditArm.Left)),
            };
        }

        /// <summary>The part can be edited: the hand and elbow always (their places are the key's), any other bone the keys hold.</summary>
        internal bool Available(ViewerClipPart part, int finger = 0, int joint = 1)
        {
            ActionClipArm arm = _editor.EditArm;
            if (arm == null)
            {
                return false;
            }

            if (part is ViewerClipPart.Hand or ViewerClipPart.Elbow)
            {
                return true;
            }

            Transform bone = BoneOf(part, finger, joint);
            return bone != null && arm.IndexOf(bone.name) >= 0;
        }

        /// <summary>A dot on every bone that can be picked, the picked one larger and ringed in white.</summary>
        internal void Draw(Camera camera)
        {
            foreach (ViewerClipPart part in BodyParts)
            {
                Dot(camera, part, 0, 1, part is ViewerClipPart.Spine or ViewerClipPart.Chest ? TorsoColor : ArmColor);
            }

            for (int f = 0; f < FingerCount; f++)
            {
                for (int j = 1; j <= 3; j++)
                {
                    Dot(camera, ViewerClipPart.Finger, f, j, FingerColors[f]);
                }
            }
        }

        /// <summary>Picks the bone whose dot is under <paramref name="screen"/>; false when none is.</summary>
        internal bool Pick(Camera camera, Vector2 screen)
        {
            float best = PickPixels;
            ViewerClipPart bestPart = default;
            int bestFinger = -1;
            int bestJoint = 1;
            bool found = false;
            void Try(ViewerClipPart part, int finger, int joint)
            {
                Transform bone = BoneOf(part, finger, joint);
                if (bone == null || !Available(part, finger, joint))
                {
                    return;
                }

                float pixels = Vector2.Distance(screen, ViewerGizmo.ToScreen(camera, bone.position));
                if (pixels < best)
                {
                    best = pixels;
                    bestPart = part;
                    bestFinger = finger;
                    bestJoint = joint;
                    found = true;
                }
            }

            foreach (ViewerClipPart part in BodyParts)
            {
                Try(part, 0, 1);
            }

            for (int f = 0; f < FingerCount; f++)
            {
                for (int j = 1; j <= 3; j++)
                {
                    Try(ViewerClipPart.Finger, f, j);
                }
            }

            if (found)
            {
                _editor.Select(bestPart, bestFinger, bestJoint);
            }

            return found;
        }

        private void Dot(Camera camera, ViewerClipPart part, int finger, int joint, Color color)
        {
            Transform bone = BoneOf(part, finger, joint);
            if (bone == null || !Available(part, finger, joint))
            {
                return;
            }

            bool selected = _editor.IsSelected(part, finger, joint);
            Vector3 world = bone.position;
            float wpp = ProceduralDebugLines.WorldPerPixel(camera, world);
            float size = (selected ? 7f : 4f) * wpp;
            Vector3 right = camera.transform.right * size;
            Vector3 up = camera.transform.up * size;
            if (selected)
            {
                float outer = size + (2f * wpp);
                ProceduralDebugLines.Quad(world - (camera.transform.up * outer), world + (camera.transform.right * outer),
                    world + (camera.transform.up * outer), world - (camera.transform.right * outer), Color.white);
            }

            ProceduralDebugLines.Quad(world - up, world + right, world + up, world - right, color);
        }
    }
}
