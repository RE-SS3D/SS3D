using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The edited arm's motion in the view: the wrist's path over the clip and a cross at each key. A key's cross is dragged
    /// straight in the view (the wrist moves in the plane facing the camera, the arm solved onto it), which also holds the
    /// timeline on that key and picks the hand; a press on the path between keys holds the timeline at that moment. The cross
    /// under the pointer is drawn large. A press holds on the key; the wrist moves only once the pointer has gone
    /// <see cref="ViewerGizmo.DragPixels"/>. Each drag is one undo step.
    /// </summary>
    internal sealed class ViewerClipPath
    {
        private const int Samples = 48;
        private const float KeyPickPixels = 11f;
        private const float PathPickPixels = 7f;

        private static readonly Color PathColor = new(1f, 0.74f, 0.25f);
        private static readonly Color KeyColor = new(1f, 0.9f, 0.4f);
        private static readonly Color SelectedColor = new(1f, 1f, 1f);
        private static readonly Color HoverColor = new(1f, 1f, 0.75f);

        private readonly ViewerClipEditor _editor;
        private readonly Vector3[] _points = new Vector3[Samples + 1];
        private readonly float[] _times = new float[Samples + 1];
        private int _hover = -1;
        private int _dragged = -1;
        private bool _moved;
        private Vector2 _pressScreen;
        private Plane _plane;
        private Vector3 _grab;

        internal ViewerClipPath(ViewerClipEditor editor)
        {
            _editor = editor;
        }

        internal bool Dragging => _dragged >= 0;

        /// <summary>A key's wrist has been moved by the drag in hand.</summary>
        internal bool Moved => _dragged >= 0 && _moved;

        /// <summary>
        /// Every frame the gizmo did not take the pointer: drags a key's cross, or starts a drag or a hold on a press. True when it
        /// took the pointer (nothing under it should act on the press).
        /// </summary>
        internal bool Tick(Camera camera, ViewerGizmo.Pointer pointer)
        {
            ActionClip clip = _editor.Clip;
            if (clip == null || _editor.PlaysMirrored() || !TryFrame(out Transform anchor, out float scale))
            {
                Cancel();
                return false;
            }

            List<ActionClipKey> keys = _editor.EditArm.Keys;
            if (_dragged >= 0)
            {
                if (!pointer.Held || _dragged >= keys.Count)
                {
                    if (!_moved)
                    {
                        _editor.DropUndo();
                    }

                    _dragged = -1;
                    return true;
                }

                if (!_moved && Vector2.Distance(pointer.Screen, _pressScreen) < ViewerGizmo.DragPixels)
                {
                    // A click holds on the key and moves nothing.
                    return true;
                }

                Ray ray = camera.ScreenPointToRay(pointer.Screen);
                if (_plane.Raycast(ray, out float distance))
                {
                    Vector3 world = ray.GetPoint(distance) + _grab;
                    keys[_dragged].Hand = Quaternion.Inverse(anchor.rotation) * (world - anchor.position) / scale;
                    clip.Touch();
                    _editor.Edited();
                    _moved = true;
                }

                return true;
            }

            _hover = pointer.Blocked ? -1 : KeyUnder(camera, keys, anchor, scale, pointer.Screen);
            if (!pointer.Down || pointer.Blocked)
            {
                return false;
            }

            if (_hover >= 0)
            {
                // Holds on the key and grabs its wrist where it was pressed.
                ActionClipKey key = keys[_hover];
                Vector3 point = Point(anchor, scale, key.Hand);
                _editor.Stage.Hold(key.Time);
                _editor.Select(ViewerClipPart.Hand);
                _editor.PushUndo();
                _dragged = _hover;
                _moved = false;
                _pressScreen = pointer.Screen;
                _plane = new Plane(-camera.transform.forward, point);
                Ray ray = camera.ScreenPointToRay(pointer.Screen);
                _grab = _plane.Raycast(ray, out float distance) ? point - ray.GetPoint(distance) : Vector3.zero;
                return true;
            }

            if (TryPathTime(camera, anchor, scale, pointer.Screen, out float time))
            {
                _editor.Stage.Hold(time);
                return true;
            }

            return false;
        }

        internal void Cancel()
        {
            if (_dragged >= 0 && !_moved)
            {
                _editor.DropUndo();
            }

            _dragged = -1;
            _hover = -1;
        }

        /// <summary>The wrist's path, a cross at each key: the selected one white, the hovered or dragged one large.</summary>
        internal void Draw(Camera camera)
        {
            if (_editor.Clip == null || _editor.PlaysMirrored() || !TryFrame(out Transform anchor, out float scale) || !Sample(anchor, scale))
            {
                return;
            }

            for (int i = 1; i <= Samples; i++)
            {
                ProceduralDebugLines.Add(_points[i - 1], _points[i], PathColor);
            }

            List<ActionClipKey> keys = _editor.EditArm.Keys;
            int selected = _editor.SelectedKey;
            for (int k = 0; k < keys.Count; k++)
            {
                Vector3 point = Point(anchor, scale, keys[k].Hand);
                bool hot = k == _hover || k == _dragged;
                bool ranged = _editor.Timing.InRange(keys[k].Time);
                float pixels = hot ? 12f : k == selected ? 9f : ranged ? 8f : 6f;
                Color color = k == selected ? SelectedColor : hot ? HoverColor : ranged ? ViewerClipTiming.RangeColor : KeyColor;
                ProceduralDebugLines.Cross(point, ProceduralDebugLines.WorldPerPixel(camera, point) * pixels, color);
            }
        }

        private bool TryFrame(out Transform anchor, out float scale)
        {
            scale = 1f;
            if (!_editor.TryGetSide(out _, out _, out anchor) || anchor == null)
            {
                return false;
            }

            scale = Mathf.Max(0.01f, _editor.Body.Rig.BodyScale);
            return true;
        }

        private static Vector3 Point(Transform anchor, float scale, Vector3 local) => anchor.position + (anchor.rotation * (local * scale));

        /// <summary>The wrist along the clip, <see cref="Samples"/> steps between its first and last key.</summary>
        private bool Sample(Transform anchor, float scale)
        {
            List<ActionClipKey> keys = _editor.EditArm.Keys;
            if (keys.Count < 2 || !_editor.TryPath(out PreparedClip path))
            {
                return false;
            }

            float start = keys[0].Time;
            float end = keys[keys.Count - 1].Time;
            for (int i = 0; i <= Samples; i++)
            {
                _times[i] = Mathf.Lerp(start, end, i / (float)Samples);
                path.Sample(_editor.ArmIndex, _times[i], out Vector3 hand, out _);
                _points[i] = Point(anchor, scale, hand);
            }

            return true;
        }

        private static int KeyUnder(Camera camera, List<ActionClipKey> keys, Transform anchor, float scale, Vector2 screen)
        {
            int best = -1;
            float bestPixels = KeyPickPixels;
            for (int k = 0; k < keys.Count; k++)
            {
                Vector3 world = Point(anchor, scale, keys[k].Hand);
                if (Vector3.Dot(world - camera.transform.position, camera.transform.forward) <= 0f)
                {
                    continue;
                }

                float pixels = Vector2.Distance(screen, ViewerGizmo.ToScreen(camera, world));
                if (pixels < bestPixels)
                {
                    best = k;
                    bestPixels = pixels;
                }
            }

            return best;
        }

        /// <summary>The moment on the path nearest <paramref name="screen"/>, when the path passes within a few pixels.</summary>
        private bool TryPathTime(Camera camera, Transform anchor, float scale, Vector2 screen, out float time)
        {
            time = 0f;
            if (!Sample(anchor, scale))
            {
                return false;
            }

            float best = PathPickPixels;
            bool found = false;
            for (int i = 1; i <= Samples; i++)
            {
                Vector2 a = ViewerGizmo.ToScreen(camera, _points[i - 1]);
                Vector2 b = ViewerGizmo.ToScreen(camera, _points[i]);
                Vector2 ab = b - a;
                float share = ab.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector2.Dot(screen - a, ab) / ab.sqrMagnitude) : 0f;
                float pixels = Vector2.Distance(screen, a + (ab * share));
                if (pixels < best)
                {
                    best = pixels;
                    time = Mathf.Lerp(_times[i - 1], _times[i], share);
                    found = true;
                }
            }

            if (found)
            {
                time = Mathf.Round(time / ViewerActionStage.FrameSeconds) * ViewerActionStage.FrameSeconds;
            }

            return found;
        }
    }
}
