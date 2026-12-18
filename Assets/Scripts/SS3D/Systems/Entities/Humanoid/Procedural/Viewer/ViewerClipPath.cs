using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The edited arm's motion in the view, as its keys put it (<see cref="ViewerClipArmPoints"/>): the wrist's path over the clip and
    /// a cross at each PATH key, or with the elbow picked the elbow's path and a cross at each ELBOW key (the wrist's path faint).
    /// A click on a cross picks its key (<see cref="ViewerKeySelection"/>; Shift adds it) and the hand (or the elbow), edits nothing
    /// and holds the timeline at it, so the gizmo comes up on the cross. While the playhead is on a picked key the gizmo's MOVE moves
    /// all the picked keys; an elbow moved off its swing takes the wrist with it, keying PATH at the key's moment.
    /// Picked crosses are white and ringed, the one under the pointer large, and a ring in the playhead's colour marks where the
    /// playhead is on the path.
    /// </summary>
    internal sealed class ViewerClipPath
    {
        private const int Samples = 48;
        private const float KeyPickPixels = 11f;

        private static readonly Color PathColor = new(1f, 0.74f, 0.25f);
        private static readonly Color FaintPathColor = new(1f, 0.74f, 0.25f, 0.35f);
        private static readonly Color KeyColor = new(1f, 0.9f, 0.4f);
        private static readonly Color HoverColor = new(1f, 1f, 0.75f);
        private static readonly Color PickedColor = new(1f, 1f, 1f);
        private static readonly Color NowColor = new(1f, 0.5f, 0.12f);

        private readonly ViewerClipEditor _editor;
        private readonly Vector3[] _points = new Vector3[Samples + 1];
        private readonly Vector3[] _wrists = new Vector3[Samples + 1];
        private readonly List<int> _picked = new();
        // The crosses a MOVE drag is moving: each key's id, where it was (an elbow's: where its elbow was) and its wrist then.
        private readonly List<(int Id, Vector3 Point, Vector3 Wrist)> _moved = new();
        private int _hover = -1;

        internal ViewerClipPath(ViewerClipEditor editor)
        {
            _editor = editor;
        }

        /// <summary>The track whose crosses are shown: ELBOW with the elbow picked, else PATH.</summary>
        internal ActionClipTrack Track => _editor.EditArm?.Track(OnElbow ? ActionClipChannel.Elbow : ActionClipChannel.Path);

        /// <summary>The elbow is picked: its keys' crosses are shown, else the wrist's.</summary>
        private bool OnElbow => _editor.Part == ViewerClipPart.Elbow;

        /// <summary>A MOVE drag is moving the picked crosses (<see cref="BeginMove"/>).</summary>
        internal bool Moving => _moved.Count > 0;

        /// <summary>Every frame the gizmo did not take the pointer: the cross under it, and a press on it. True when one took the press.</summary>
        internal bool Tick(Camera camera, ViewerGizmo.Pointer pointer)
        {
            ActionClipTrack track = Track;
            _hover = !pointer.Blocked && Shown(track) && TryFrame(out Transform anchor, out float scale)
                ? KeyUnder(camera, track.Keys, anchor, scale, pointer.Screen)
                : -1;
            return pointer.Down && _hover >= 0 && Press(camera, pointer.Screen);
        }

        /// <summary>
        /// A click at <paramref name="screen"/>: the cross there picks its key (SHIFT adds or drops it) and holds the timeline at it,
        /// so the gizmo comes up on it. False off the crosses.
        /// </summary>
        internal bool Press(Camera camera, Vector2 screen)
        {
            ActionClipTrack track = Track;
            if (!Shown(track) || !TryFrame(out Transform anchor, out float scale))
            {
                return false;
            }

            int under = KeyUnder(camera, track.Keys, anchor, scale, screen);
            if (under < 0)
            {
                return false;
            }

            ActionClipKey key = track.Keys[under];
            _editor.Select(OnElbow ? ViewerClipPart.Elbow : ViewerClipPart.Hand);
            // A cross is a place: MOVE's arrows come up on it.
            _editor.Setup.Gizmos.Tool = ViewerGizmo.Tool.Move;
            Keyboard keyboard = Keyboard.current;
            _editor.Selection.Pick(key.Id, keyboard != null && keyboard.shiftKey.isPressed);
            if (_editor.Selection.Contains(key.Id))
            {
                _editor.Stage.Hold(key.Time);
            }

            return true;
        }

        /// <summary>Forgets the cross under the pointer, and what a drag was moving.</summary>
        internal void Cancel()
        {
            _hover = -1;
            _moved.Clear();
        }

        /// <summary>A MOVE drag starts on the picked crosses: where each is now.</summary>
        internal void BeginMove()
        {
            _moved.Clear();
            ActionClipTrack track = Track;
            if (track == null || !TryFrame(out Transform anchor, out float scale))
            {
                return;
            }

            foreach (int k in PickedKeys())
            {
                ActionClipKey key = track.Keys[k];
                if (!OnElbow)
                {
                    _moved.Add((key.Id, key.Point, Vector3.zero));
                }
                else if (_editor.Points.TryAt(key.Time, out _, out Vector3 elbow, out Vector3 wrist))
                {
                    _moved.Add((key.Id, ViewerClipArmPoints.Local(anchor, scale, elbow), ViewerClipArmPoints.Local(anchor, scale, wrist)));
                }
            }
        }

        /// <summary>
        /// Puts each moved key <paramref name="local"/> (the anchor's frame at rest size) from where it was: a wrist there, or an elbow
        /// toward there (<see cref="ViewerClipArmPoints.TryReach"/>).
        /// </summary>
        internal void MoveBy(Vector3 local)
        {
            ActionClipTrack track = Track;
            if (track == null)
            {
                return;
            }

            foreach ((int id, Vector3 point, Vector3 wrist) in _moved)
            {
                int index = track.IndexOfKey(id);
                if (index < 0)
                {
                    continue;
                }

                ActionClipKey key = track.Keys[index];
                if (!OnElbow)
                {
                    key.Point = point + local;
                }
                else if (_editor.Points.TryReach(point + local, wrist, out Vector3 elbow, out Vector3 reach))
                {
                    // The wrist first: the elbow's side is off its line.
                    KeyWrist(key.Time, reach);
                    ActionClipArm arm = _editor.EditArm;
                    if (ActionClipElbow.TrySide(elbow, reach, arm.Pivot, arm.Reach, out Vector3 side))
                    {
                        key.Point = side;
                        _editor.Clip.Touch();
                    }
                }
            }

            _editor.Clip.Touch();
        }

        internal void EndMove() => _moved.Clear();

        /// <summary>The wrist at <paramref name="time"/> becomes <paramref name="wrist"/>: PATH is keyed there unless it is there already.</summary>
        private void KeyWrist(float time, Vector3 wrist)
        {
            if (!_editor.TryPath(out PreparedClip path))
            {
                return;
            }

            ViewerClipPose pose = new(_editor.Clip, _editor.ArmIndex, path, time, ViewerClipEditor.KeyTolerance);
            if ((pose.Hand - wrist).sqrMagnitude > 1e-6f)
            {
                pose.Hand = wrist;
            }
        }

        /// <summary>The picked keys of <see cref="Track"/>: their indices, in time order (the list is reused).</summary>
        internal List<int> PickedKeys()
        {
            _picked.Clear();
            ActionClipTrack track = Track;
            if (track == null)
            {
                return _picked;
            }

            for (int k = 0; k < track.Keys.Count; k++)
            {
                if (_editor.Selection.Contains(track.Keys[k].Id))
                {
                    _picked.Add(k);
                }
            }

            return _picked;
        }

        /// <summary>A picked key of <see cref="Track"/> is at <paramref name="time"/>.</summary>
        internal bool PickedAt(float time)
        {
            foreach (int k in PickedKeys())
            {
                if (Mathf.Abs(Track.Keys[k].Time - time) <= ViewerClipEditor.KeyTolerance)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>A key's cross: a PATH key's wrist, or the elbow an ELBOW key puts at its moment.</summary>
        internal Vector3 KeyPoint(Transform anchor, float scale, ActionClipKey key)
        {
            if (!OnElbow)
            {
                return ViewerClipArmPoints.World(anchor, scale, key.Point);
            }

            return _editor.Points.TryAt(key.Time, out _, out Vector3 elbow, out _) ? elbow : anchor.position;
        }

        /// <summary>
        /// The path and a cross at each of its track's keys: picked ones white and ringed, the hovered one large, and the playhead's
        /// place on the path ringed in the playhead's colour; the elbow's in its track's colour, over the wrist's faint.
        /// </summary>
        internal void Draw(Camera camera)
        {
            ActionClipTrack track = Track;
            if (!Shown(track) || !TryFrame(out Transform anchor, out float scale) || !Sample(anchor, scale))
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

            Vector3 facing = camera.transform.forward;
            List<ActionClipKey> keys = track.Keys;
            for (int k = 0; k < keys.Count; k++)
            {
                Vector3 point = KeyPoint(anchor, scale, keys[k]);
                float pixel = ProceduralDebugLines.WorldPerPixel(camera, point);
                bool picked = _editor.Selection.Contains(keys[k].Id);
                float pixels = (picked ? 8f : 5f) + (k == _hover ? 4f : 0f);
                Color color = picked ? PickedColor : k == _hover ? HoverColor : OnElbow ? pathColor : KeyColor;
                ProceduralDebugLines.Cross(point, pixel * pixels, color);
                if (picked)
                {
                    ProceduralDebugLines.Circle(point, facing, pixel * 12f, PickedColor, 20);
                }
            }

            if (_editor.Points.TryNow(out _, out Vector3 elbow, out Vector3 wrist))
            {
                Vector3 now = OnElbow ? elbow : wrist;
                float pixel = ProceduralDebugLines.WorldPerPixel(camera, now);
                ProceduralDebugLines.Circle(now, facing, pixel * 5f, NowColor, 16);
                ProceduralDebugLines.Circle(now, facing, pixel * 6.5f, NowColor, 16);
            }
        }

        private bool Shown(ActionClipTrack track) => _editor.Clip != null && track != null && !_editor.PlaysMirrored();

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
                path.Sample(_editor.ArmIndex, Mathf.Lerp(start, end, i / (float)Samples), out Vector3 hand, out Vector3 pole);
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
    }
}
