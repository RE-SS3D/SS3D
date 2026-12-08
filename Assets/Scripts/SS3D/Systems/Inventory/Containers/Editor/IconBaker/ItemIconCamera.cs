#if UNITY_EDITOR
using System;
using SS3D.Systems.Inventory.Items;
using SS3D.Utils;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>A starting view for an icon: which side of the item, as it rests on the floor, faces the camera.</summary>
    public enum ItemIconView
    {
        Front,
        Right,
        Left,
        Back,
    }

    /// <summary>
    /// The Item Icon Baker's per-item camera, in the icon camera's terms. The game's icon camera is fixed
    /// (<see cref="RuntimePreviewGenerator.CameraRotation"/>, looking down at the item from above one corner), so
    /// orbiting and tilting it turn the item's <c>Icon</c> pose about the camera's axes instead (<see cref="ItemPoseEdit"/>,
    /// saved in the prefab). Zoom, offset and lens are the prefab's <see cref="IconFraming"/>, added only when they leave
    /// their defaults. The game's HUD icons follow both.
    /// </summary>
    public static class ItemIconCamera
    {
        /// <summary>Steps per doubling of the zoom: each is about 6 % (800 % → 848 % → 898 % → 951 % → 1008 %).</summary>
        public const int StepsPerDoubling = 12;

        /// <summary>Snapped zoom levels, evenly spaced on a log scale from the smallest zoom to the largest.</summary>
        public static readonly float[] ZoomSteps = BuildZoomSteps();

        /// <summary>The lenses on offer: 0 orthographic (the default icons), then perspective fields of view in degrees.</summary>
        public static readonly float[] Lenses = { 0f, 20f, 35f, 50f };

        /// <summary>One click of the move buttons, in icon widths; dragging the preview snaps to <see cref="DragStep"/>.</summary>
        public const float NudgeStep = 0.025f;
        public const float DragStep = 0.01f;

        /// <summary>From the item toward the camera, along the floor.</summary>
        public static Vector3 TowardCamera
        {
            get
            {
                Vector3 back = -(RuntimePreviewGenerator.CameraRotation * Vector3.forward);
                back.y = 0f;
                return back.sqrMagnitude > 1e-6f ? back.normalized : Vector3.back;
            }
        }

        /// <summary>The camera's right, along the floor: the axis a tilt turns about.</summary>
        public static Vector3 CameraRight => RuntimePreviewGenerator.CameraRotation * Vector3.right;

        /// <summary>The camera's view direction: the axis a roll turns about.</summary>
        public static Vector3 CameraForward => RuntimePreviewGenerator.CameraRotation * Vector3.forward;

        /// <summary>
        /// The rest pose turned about world up until the chosen side (world +Z front, +X right, -X left, -Z back, of the
        /// item as it lies) faces the camera, still seen from the camera's height.
        /// </summary>
        public static Quaternion ViewRotation(Quaternion rest, ItemIconView view)
        {
            Vector3 side = view switch
            {
                ItemIconView.Front => Vector3.forward,
                ItemIconView.Right => Vector3.right,
                ItemIconView.Left => Vector3.left,
                ItemIconView.Back => Vector3.back,
                _ => throw new ArgumentOutOfRangeException(nameof(view)),
            };
            float yaw = Vector3.SignedAngle(side, TowardCamera, Vector3.up);
            return Quaternion.AngleAxis(yaw, Vector3.up) * rest;
        }

        /// <summary>Sets the Icon pose to a view of the rest pose (turns the icon override on).</summary>
        public static void ApplyView(Item item, ItemIconView view)
        {
            Vector3 euler = ItemPoseEdit.CleanEuler(ViewRotation(item.WorldRestRotation, view));
            ItemPoseEdit.Restore(item, new ItemPoseEdit.Snapshot(ItemPose.Icon, euler, true));
        }

        /// <summary>Orbit the camera around the item: positive moves it to its right (the item's near side slides left).</summary>
        public static void Orbit(Item item, float degrees) => ItemPoseEdit.Turn(item, ItemPose.Icon, Vector3.up, degrees);

        /// <summary>Tilt the camera: positive raises it, so more of the item's top shows.</summary>
        public static void Tilt(Item item, float degrees) => ItemPoseEdit.Turn(item, ItemPose.Icon, CameraRight, -degrees);

        /// <summary>Roll the picture: positive turns the item clockwise on screen.</summary>
        public static void Roll(Item item, float degrees) => ItemPoseEdit.Turn(item, ItemPose.Icon, CameraForward, -degrees);

        /// <summary>
        /// The zoom <paramref name="steps"/> snapped steps above (<paramref name="direction"/> 1) or below (-1)
        /// <paramref name="zoom"/>; a zoom between steps first snaps to the next one that way.
        /// </summary>
        public static float StepZoom(float zoom, int direction, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                zoom = StepZoom(zoom, direction);
            }

            return zoom;
        }

        /// <summary>The next zoom step above (<paramref name="direction"/> 1) or below (-1) <paramref name="zoom"/>.</summary>
        public static float StepZoom(float zoom, int direction)
        {
            if (direction > 0)
            {
                foreach (float step in ZoomSteps)
                {
                    if (step > zoom + 0.001f)
                    {
                        return step;
                    }
                }

                return ZoomSteps[^1];
            }

            for (int i = ZoomSteps.Length - 1; i >= 0; i--)
            {
                if (ZoomSteps[i] < zoom - 0.001f)
                {
                    return ZoomSteps[i];
                }
            }

            return ZoomSteps[0];
        }

        /// <summary>
        /// <paramref name="frame"/> zoomed to <paramref name="zoom"/> about <paramref name="anchor"/> (a point of the icon,
        /// in icon widths from its centre: +X right, +Y up): what shows there before shows there after. Zooming about the
        /// framing's own centre instead would slide any item whose silhouette sits away from its bounds' centre.
        /// </summary>
        public static IconFrame ZoomAbout(IconFrame frame, float zoom, Vector2 anchor)
        {
            float scale = zoom / frame.Zoom;
            return new IconFrame(zoom, anchor - (scale * (anchor - frame.Offset)), frame.FieldOfView);
        }

        private static float[] BuildZoomSteps()
        {
            int below = Mathf.RoundToInt(Mathf.Log(1f / IconFraming.MinZoom, 2f) * StepsPerDoubling);
            int above = Mathf.RoundToInt(Mathf.Log(IconFraming.MaxZoom, 2f) * StepsPerDoubling);
            float[] steps = new float[below + above + 1];
            for (int i = 0; i < steps.Length; i++)
            {
                steps[i] = Mathf.Pow(2f, (i - below) / (float)StepsPerDoubling);
            }

            return steps;
        }

                /// <summary>Rounds <paramref name="offset"/> to the drag grid.</summary>
        public static Vector2 SnapOffset(Vector2 offset) =>
            new(Mathf.Round(offset.x / DragStep) * DragStep, Mathf.Round(offset.y / DragStep) * DragStep);

        /// <summary>The item's framing: its <see cref="IconFraming"/>'s, or the default fit without one.</summary>
        public static IconFrame Framing(Item item) =>
            item.TryGetComponent(out IconFraming framing) ? framing.Frame : IconFrame.Default;

        /// <summary>What the framing was before an edit, so the edit can be undone exactly.</summary>
        public readonly struct FramingSnapshot
        {
            public readonly bool HadComponent;
            public readonly IconFrame Frame;

            public FramingSnapshot(bool hadComponent, IconFrame frame)
            {
                HadComponent = hadComponent;
                Frame = frame;
            }
        }

        public static FramingSnapshot CaptureFraming(Item item) =>
            item.TryGetComponent(out IconFraming framing)
                ? new FramingSnapshot(true, framing.Frame)
                : new FramingSnapshot(false, IconFrame.Default);

        /// <summary>
        /// Writes the framing on an in-memory item (prefab contents or a test object): adds an <see cref="IconFraming"/>
        /// when it leaves the defaults, removes the prefab's own one when it returns to them (an inherited one, on a
        /// variant, is reset instead: a variant can't remove its base's component).
        /// </summary>
        public static void SetFraming(Item item, IconFrame frame)
        {
            IconFraming framing = item.GetComponent<IconFraming>();
            if (frame.IsDefault)
            {
                if (framing == null)
                {
                    return;
                }

                if (PrefabUtility.GetCorrespondingObjectFromSource(framing) == null)
                {
                    Object.DestroyImmediate(framing);
                }
                else
                {
                    framing.Set(IconFrame.Default);
                }

                return;
            }

            if (framing == null)
            {
                framing = item.gameObject.AddComponent<IconFraming>();
            }

            framing.Set(frame);
        }

        public static void RestoreFraming(Item item, FramingSnapshot snapshot)
        {
            if (snapshot.HadComponent)
            {
                IconFraming framing = item.GetComponent<IconFraming>();
                if (framing == null)
                {
                    framing = item.gameObject.AddComponent<IconFraming>();
                }

                framing.Set(snapshot.Frame);
                return;
            }

            SetFraming(item, IconFrame.Default);
        }
    }
}
#endif
