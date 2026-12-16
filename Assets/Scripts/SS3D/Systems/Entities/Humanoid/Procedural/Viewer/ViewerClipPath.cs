using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The edited arm's motion in the view, as its keys put it (<see cref="ViewerClipArmPoints"/>): the wrist's path over the clip and
    /// a cross at each PATH key, or with the elbow picked the elbow's path and a cross at each ELBOW key (the wrist's path faint).
    /// Pressing a cross picks that key on the timeline (<see cref="ViewerKeySelection"/>; Shift adds it), holds the timeline on it
    /// and picks the hand (or the elbow), the toolbar's MOVE or TURN kept: the gizmo then sits on the cross. Dragging a cross moves
    /// its point in the plane facing the camera, the arm solved onto it (an elbow's swings round toward it). Pressing the path
    /// between keys holds the timeline there; dragging from it adds a key at that moment, picks it and moves it. A point moves only
    /// once the pointer has gone <see cref="ViewerGizmo.DragPixels"/>, and from then the drag is one edit
    /// (<see cref="ViewerClipEdits.Begin"/>), one undo step. Del deletes the picked keys (<see cref="ViewerClipEditor.DeleteKey"/>).
    /// The cross under the pointer is drawn large, picked ones cyan.
    /// </summary>
    internal sealed class ViewerClipPath
    {
        private const int Samples = 48;
        private const float KeyPickPixels = 11f;
        private const float PathPickPixels = 7f;

        private static readonly Color PathColor = new(1f, 0.74f, 0.25f);
        private static readonly Color FaintPathColor = new(1f, 0.74f, 0.25f, 0.35f);
        private static readonly Color KeyColor = new(1f, 0.9f, 0.4f);
        private static readonly Color SelectedColor = new(1f, 1f, 1f);
        private static readonly Color HoverColor = new(1f, 1f, 0.75f);
        private static readonly Color PickedColor = new(0.45f, 0.9f, 1f);

        private readonly ViewerClipEditor _editor;
        private readonly Vector3[] _points = new Vector3[Samples + 1];
        private readonly Vector3[] _wrists = new Vector3[Samples + 1];
        private readonly float[] _times = new float[Samples + 1];
        private int _hover = -1;
        // A press is held (on a cross, or on the path between keys), the dragged key's id (0: a press on the path, no key yet),
        // and the drag's edit once it has moved the wrist.
        private bool _pressed;
        private int _dragged;
        private int _edit;
        private bool _moved;
        private Vector2 _pressScreen;
        private Plane _plane;
        private Vector3 _grab;

        internal ViewerClipPath(ViewerClipEditor editor)
        {
            _editor = editor;
        }

        internal bool Dragging => _pressed;

        /// <summary>The elbow is picked: its keys' crosses are shown, else the wrist's.</summary>
        private bool OnElbow => _editor.Part == ViewerClipPart.Elbow;

        private ActionClipTrack PathTrack => _editor.EditArm?.Track(OnElbow ? ActionClipChannel.Elbow : ActionClipChannel.Path);

        /// <summary>A key's cross is under <paramref name="screen"/>.</summary>
        internal bool Over(Camera camera, Vector2 screen)
        {
            ActionClipTrack track = PathTrack;
            return _editor.Clip != null && track != null && !_editor.PlaysMirrored() && TryFrame(out Transform anchor, out float scale)
                && KeyUnder(camera, track.Keys, anchor, scale, screen) >= 0;
        }

        /// <summary>
        /// Every frame the gizmo did not take the pointer: drags a key's cross, or starts a drag or a hold on a press. True when it
        /// took the pointer (nothing under it should act on the press).
        /// </summary>
        internal bool Tick(Camera camera, ViewerGizmo.Pointer pointer)
        {
            ActionClip clip = _editor.Clip;
            ActionClipTrack track = PathTrack;
            if (clip == null || track == null || _editor.PlaysMirrored() || !TryFrame(out Transform anchor, out float scale))
            {
                Cancel();
                return false;
            }

            List<ActionClipKey> keys = track.Keys;
            if (_pressed)
            {
                int index = _dragged != 0 ? track.IndexOfKey(_dragged) : -1;
                if (!pointer.Held || (_dragged != 0 && index < 0) || (_moved && !_editor.Edits.Owns(_edit)))
                {
                    // Let go, the key gone, or the drag cancelled (Esc): the drag ends, its edit closed if it is still open.
                    Cancel();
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
                    if (!_moved)
                    {
                        _edit = _editor.Edits.Begin(_dragged != 0 ? "a key's move" : "a path key");
                        _moved = true;
                        index = _dragged != 0 ? index : AddKey(track);
                        if (index < 0)
                        {
                            _editor.Edits.Cancel();
                            Cancel();
                            return true;
                        }
                    }

                    Vector3 world = ray.GetPoint(distance) + _grab;
                    keys[index].Point = Quaternion.Inverse(anchor.rotation) * (world - anchor.position) / scale;
                    clip.Touch();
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
                // Holds on the key and grabs its point where it was pressed.
                ActionClipKey key = keys[_hover];
                Press(camera, pointer, KeyPoint(anchor, scale, key), key.Time, key.Id);
                return true;
            }

            if (TryPathTime(camera, anchor, scale, pointer.Screen, out float time) && TryPointAt(time, out Vector3 point))
            {
                // Holds there; a drag from here keys the path at that moment.
                Press(camera, pointer, point, time, 0);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Holds the timeline at <paramref name="time"/>, picks the hand or the elbow (the toolbar's MOVE or TURN kept) and the key
        /// (Shift adds it to the picked ones), and grabs the point at <paramref name="point"/>.
        /// </summary>
        private void Press(Camera camera, ViewerGizmo.Pointer pointer, Vector3 point, float time, int keyId)
        {
            _editor.Stage.Hold(time);
            _editor.Select(OnElbow ? ViewerClipPart.Elbow : ViewerClipPart.Hand);
            if (keyId != 0)
            {
                Keyboard keyboard = Keyboard.current;
                _editor.Selection.Pick(keyId, keyboard != null && keyboard.shiftKey.isPressed);
            }

            _pressed = true;
            _dragged = keyId;
            _edit = 0;
            _moved = false;
            _pressScreen = pointer.Screen;
            _plane = new Plane(-camera.transform.forward, point);
            Ray ray = camera.ScreenPointToRay(pointer.Screen);
            _grab = _plane.Raycast(ray, out float distance) ? point - ray.GetPoint(distance) : Vector3.zero;
        }

        /// <summary>A PATH key at the held moment, where the wrist is now (the drag then moves it); its index, or -1.</summary>
        private int AddKey(ActionClipTrack track)
        {
            ViewerClipPose pose = _editor.Pose;
            ActionClipKey key = pose?.KeyFor(track);
            _dragged = key != null ? key.Id : 0;
            if (key != null)
            {
                _editor.Selection.Pick(key.Id, false);
            }

            return key != null ? track.IndexOfKey(key.Id) : -1;
        }

        /// <summary>Drops the drag: what it moved stays, one undo step (Esc cancels the edit first, which puts it back).</summary>
        internal void Cancel()
        {
            if (_moved && _editor.Edits.Owns(_edit))
            {
                _editor.Edits.End();
            }

            _pressed = false;
            _dragged = 0;
            _edit = 0;
            _moved = false;
            _hover = -1;
        }

        /// <summary>
        /// The path, a cross at each of its track's keys: the one at the held playhead white, picked ones cyan, the hovered or dragged
        /// one large; the elbow's in its track's colour, over the wrist's faint.
        /// </summary>
        internal void Draw(Camera camera)
        {
            ActionClipTrack track = PathTrack;
            if (_editor.Clip == null || track == null || _editor.PlaysMirrored() || !TryFrame(out Transform anchor, out float scale)
                || !Sample(anchor, scale))
            {
                return;
            }

            Color pathColor = OnElbow ? ViewerActionKeyRows.TrackColor(ActionClipChannel.Elbow) : PathColor;
            for (int i = 1; i <= Samples; i++)
            {
                ProceduralDebugLines.Add(_points[i - 1], _points[i], pathColor);
                if (OnElbow)
                {
                    ProceduralDebugLines.Add(_wrists[i - 1], _wrists[i], FaintPathColor);
                }
            }

            List<ActionClipKey> keys = track.Keys;
            int selected = _editor.Stage.Playing ? -1 : track.KeyAt(_editor.Stage.Time, ViewerClipEditor.KeyTolerance);
            for (int k = 0; k < keys.Count; k++)
            {
                Vector3 point = KeyPoint(anchor, scale, keys[k]);
                bool hot = k == _hover || (_dragged != 0 && keys[k].Id == _dragged);
                bool picked = _editor.Selection.Contains(keys[k].Id);
                float pixels = hot ? 12f : k == selected ? 9f : picked ? 8f : 6f;
                Color color = k == selected ? SelectedColor : hot ? HoverColor : picked ? PickedColor : OnElbow ? pathColor : KeyColor;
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

        /// <summary>A key's cross: a PATH key's wrist, or the elbow an ELBOW key puts at its moment.</summary>
        private Vector3 KeyPoint(Transform anchor, float scale, ActionClipKey key)
        {
            if (!OnElbow)
            {
                return ViewerClipArmPoints.World(anchor, scale, key.Point);
            }

            return _editor.Points.TryAt(key.Time, out _, out Vector3 elbow, out _) ? elbow : ViewerClipArmPoints.World(anchor, scale, key.Point);
        }

        /// <summary>The path's point at <paramref name="time"/>: the wrist, or the elbow.</summary>
        private bool TryPointAt(float time, out Vector3 point)
        {
            bool found = _editor.Points.TryAt(time, out _, out Vector3 elbow, out Vector3 wrist);
            point = OnElbow ? elbow : wrist;
            return found;
        }

        /// <summary>The path along the clip (and the wrist's), <see cref="Samples"/> steps between its first and last key on any track.</summary>
        private bool Sample(Transform anchor, float scale)
        {
            List<float> times = _editor.EditArm.KeyTimes(ViewerClipEditor.KeyTolerance);
            if (times.Count < 2 || !_editor.TryPath(out PreparedClip path))
            {
                return false;
            }

            float start = times[0];
            float end = times[times.Count - 1];
            for (int i = 0; i <= Samples; i++)
            {
                _times[i] = Mathf.Lerp(start, end, i / (float)Samples);
                path.Sample(_editor.ArmIndex, _times[i], out Vector3 hand, out Vector3 pole);
                _wrists[i] = ViewerClipArmPoints.World(anchor, scale, hand);
                _points[i] = OnElbow && _editor.Points.TryArm(hand, pole, out _, out Vector3 elbow, out _) ? elbow : _wrists[i];
            }

            return true;
        }

        private int KeyUnder(Camera camera, List<ActionClipKey> keys, Transform anchor, float scale, Vector2 screen)
        {
            int best = -1;
            float bestPixels = KeyPickPixels;
            for (int k = 0; k < keys.Count; k++)
            {
                Vector3 world = KeyPoint(anchor, scale, keys[k]);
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
