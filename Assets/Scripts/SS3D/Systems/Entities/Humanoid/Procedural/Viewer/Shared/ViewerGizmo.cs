using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// A move or rotate gizmo drawn and dragged in the Game view (the Scene view's handles are not there when the viewer
    /// is watched in the Game view). Three coloured arrows move along the frame's axes and a square moves in the screen's
    /// plane; three rings turn about them. A pick takes the arrow or ring under the pointer, a drag turns the pointer's
    /// motion into a change in world terms (<see cref="Tick"/> returns it for the caller to apply), and the gizmo keeps one
    /// size on the screen at any distance. A press only takes the handle: nothing moves until the pointer has gone
    /// <see cref="DragPixels"/> from where it went down, then the handle follows it from that press. It edits nothing itself.
    /// </summary>
    internal sealed class ViewerGizmo
    {
        internal enum Tool
        {
            Move,
            Rotate,
        }

        /// <summary>Where the gizmo sits and how its three axes point (unit vectors, world space).</summary>
        internal sealed class Frame
        {
            internal readonly Vector3[] Axes = { Vector3.right, Vector3.up, Vector3.forward };
            internal Vector3 Anchor;
            internal Tool Tool;
            /// <summary>While an arrow is dragged, the gizmo goes with the pointer (the thing it moves is not where the gizmo sits).</summary>
            internal bool FollowDrag;
        }

        /// <summary>
        /// The pointer in a frame: its place (screen pixels, origin bottom left), the button going down, held, and blocked by other
        /// UI, and the other button going down (which lets go of a drag and puts back what it moved).
        /// </summary>
        internal struct Pointer
        {
            internal Vector2 Screen;
            internal bool Down;
            internal bool Held;
            internal bool Blocked;
            internal bool Cancel;
        }

        internal const float ArrowPixels = 86f;
        internal const float RingPixels = 64f;
        internal const float PickPixels = 9f;
        internal const float FreePixels = 11f;
        internal const int FreeHandle = 3;
        /// <summary>How far the pointer goes, held, before a taken handle starts to move (a click moves nothing).</summary>
        internal const float DragPixels = 7f;
        private const int RingSegments = 48;

        private static readonly Color[] AxisColors =
        {
            new(0.95f, 0.36f, 0.33f), new(0.42f, 0.86f, 0.46f), new(0.42f, 0.62f, 1f),
        };

        private static readonly Color ActiveColor = new(1f, 0.92f, 0.35f);

        private readonly Vector3[] _frozenAxes = { Vector3.right, Vector3.up, Vector3.forward };
        private Vector3 _frozenAnchor;
        private Tool _frozenTool;
        private bool _frozenFollow;
        private int _hover = -1;
        private int _active = -1;
        private bool _live;
        private Vector2 _pressScreen;
        private Vector3 _dragged;
        private float _lastParam;
        private Vector3 _lastPoint;
        private Vector2 _lastScreen;
        private float _ringAngle;
        private Vector3 _ringU;
        private Vector3 _ringV;

        /// <summary>The handle under the pointer (0, 1, 2 the axes, <see cref="FreeHandle"/> the square), or -1.</summary>
        internal int Hover => _hover;

        /// <summary>A handle is held (taken by a press, moving or not yet).</summary>
        internal bool Dragging => _active >= 0;

        /// <summary>A held handle has gone past <see cref="DragPixels"/> and moves with the pointer.</summary>
        internal bool Moving => _active >= 0 && _live;

        /// <summary>How far an arrow has been dragged since it was grabbed, world terms.</summary>
        internal Vector3 DraggedMove => _dragged;

        /// <summary>Lets go of any handle and forgets the hover.</summary>
        internal void Cancel()
        {
            _active = -1;
            _live = false;
            _hover = -1;
            _dragged = Vector3.zero;
        }

        /// <summary>
        /// Picks under the pointer and drags. While a handle is held the change since the last call comes back as
        /// <paramref name="move"/> (arrows and the square) or <paramref name="turn"/> (rings), in world terms, and the
        /// result is true; the axes and the anchor stay as they were when the handle was taken.
        /// </summary>
        internal bool Tick(Camera camera, Frame frame, Pointer pointer, out Vector3 move, out Quaternion turn)
        {
            move = Vector3.zero;
            turn = Quaternion.identity;
            if (camera == null || frame == null)
            {
                Cancel();
                return false;
            }

            if (_active < 0)
            {
                _hover = pointer.Blocked ? -1 : Pick(camera, frame, pointer.Screen, out _);
                if (_hover >= 0 && pointer.Down)
                {
                    Begin(camera, frame, pointer.Screen, _hover);
                }

                return false;
            }

            if (!pointer.Held)
            {
                Cancel();
                return false;
            }

            if (pointer.Down)
            {
                // Pressed again while still holding a handle: its release never arrived.
                UnityEngine.Debug.LogWarning("[ViewerGizmo] A drag's release never arrived: dropped.");
                Cancel();
                return false;
            }

            _hover = _active;
            if (!_live)
            {
                if (Vector2.Distance(pointer.Screen, _pressScreen) < DragPixels)
                {
                    return false;
                }

                // Measured from the press, so the handle is still under the pointer when it starts to move.
                _live = true;
            }

            return _frozenTool == Tool.Move ? DragMove(camera, pointer.Screen, out move) : DragRotate(camera, pointer.Screen, out turn);
        }

        /// <summary>Draws the gizmo for this frame over the cameras (the lines the procedural debug drawer draws).</summary>
        internal void Draw(Camera camera, Frame frame)
        {
            if (camera == null || frame == null)
            {
                return;
            }

            bool dragging = _active >= 0;
            Vector3 anchor = dragging ? _frozenAnchor + (_frozenFollow ? _dragged : Vector3.zero) : frame.Anchor;
            Tool tool = dragging ? _frozenTool : frame.Tool;
            Vector3[] axes = dragging ? _frozenAxes : frame.Axes;
            float wpp = ProceduralDebugLines.WorldPerPixel(camera, anchor);
            if (tool == Tool.Move)
            {
                DrawArrows(camera, anchor, axes, wpp);
            }
            else
            {
                DrawRings(camera, anchor, axes, wpp);
            }
        }

        /// <summary>The handle under <paramref name="screen"/>, or -1; <paramref name="angle"/> is where on a ring the pointer is.</summary>
        internal int Pick(Camera camera, Frame frame, Vector2 screen, out float angle)
        {
            angle = 0f;
            float wpp = ProceduralDebugLines.WorldPerPixel(camera, frame.Anchor);
            Vector2 centre = ToScreen(camera, frame.Anchor);
            int best = -1;
            float bestDistance = PickPixels;
            if (frame.Tool == Tool.Move)
            {
                if (Vector2.Distance(screen, centre) <= FreePixels)
                {
                    return FreeHandle;
                }

                for (int i = 0; i < 3; i++)
                {
                    Vector2 tip = ToScreen(camera, frame.Anchor + (frame.Axes[i] * (ArrowPixels * wpp)));
                    if ((tip - centre).magnitude < 8f)
                    {
                        // An arrow pointing at the camera has no length to grab.
                        continue;
                    }

                    float distance = DistanceToSegment(screen, centre, tip);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = i;
                    }
                }

                return best;
            }

            for (int i = 0; i < 3; i++)
            {
                RingBasis(camera, frame.Axes[i], out Vector3 u, out Vector3 v);
                Vector2 previous = ToScreen(camera, frame.Anchor + (u * (RingPixels * wpp)));
                for (int s = 1; s <= RingSegments; s++)
                {
                    float a = s * Mathf.PI * 2f / RingSegments;
                    Vector2 point = ToScreen(camera, frame.Anchor + (((u * Mathf.Cos(a)) + (v * Mathf.Sin(a))) * (RingPixels * wpp)));
                    float distance = DistanceToSegment(screen, previous, point);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = i;
                        angle = a;
                    }

                    previous = point;
                }
            }

            return best;
        }

        private void Begin(Camera camera, Frame frame, Vector2 screen, int handle)
        {
            _active = handle;
            _live = false;
            _pressScreen = screen;
            _frozenAnchor = frame.Anchor;
            _frozenTool = frame.Tool;
            _frozenFollow = frame.FollowDrag;
            for (int i = 0; i < 3; i++)
            {
                _frozenAxes[i] = frame.Axes[i];
            }

            _dragged = Vector3.zero;
            _lastScreen = screen;
            Ray ray = camera.ScreenPointToRay(screen);
            if (frame.Tool == Tool.Move)
            {
                if (handle == FreeHandle)
                {
                    _lastPoint = PlanePoint(camera, ray);
                }
                else
                {
                    _lastParam = ClosestParameter(ray, _frozenAnchor, _frozenAxes[handle], out _);
                }
            }
            else
            {
                RingBasis(camera, _frozenAxes[handle], out _ringU, out _ringV);
                Pick(camera, frame, screen, out _ringAngle);
            }
        }

        private bool DragMove(Camera camera, Vector2 screen, out Vector3 move)
        {
            move = Vector3.zero;
            Ray ray = camera.ScreenPointToRay(screen);
            if (_active == FreeHandle)
            {
                Vector3 point = PlanePoint(camera, ray);
                move = point - _lastPoint;
                _lastPoint = point;
            }
            else
            {
                float parameter = ClosestParameter(ray, _frozenAnchor, _frozenAxes[_active], out bool ok);
                if (!ok)
                {
                    return false;
                }

                // The parameter is measured from where the arrow was taken; only what it changed since the last frame moves.
                float step = parameter - _lastParam;
                _lastParam = parameter;
                move = _frozenAxes[_active] * step;
            }

            _dragged += move;
            return move.sqrMagnitude > 0f;
        }

        private bool DragRotate(Camera camera, Vector2 screen, out Quaternion turn)
        {
            turn = Quaternion.identity;
            Vector2 delta = screen - _lastScreen;
            _lastScreen = screen;
            float wpp = ProceduralDebugLines.WorldPerPixel(camera, _frozenAnchor);
            float radius = RingPixels * wpp;
            Vector3 point = _frozenAnchor + (((_ringU * Mathf.Cos(_ringAngle)) + (_ringV * Mathf.Sin(_ringAngle))) * radius);
            Vector3 tangent = (_ringV * Mathf.Cos(_ringAngle)) - (_ringU * Mathf.Sin(_ringAngle));
            Vector2 along = ToScreen(camera, point + (tangent * (radius * 0.05f))) - ToScreen(camera, point);
            if (along.sqrMagnitude < 1e-6f)
            {
                return false;
            }

            // The pointer travels along the ring's tangent as the ring would turn under it: an arc of ring-radius pixels is one radian.
            float angle = Vector2.Dot(delta, along.normalized) / RingPixels;
            _ringAngle += angle;
            turn = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, _frozenAxes[_active]);
            return Mathf.Abs(angle) > 0f;
        }

        private void DrawArrows(Camera camera, Vector3 anchor, Vector3[] axes, float wpp)
        {
            for (int i = 0; i < 3; i++)
            {
                bool hot = _active == i || (_active < 0 && _hover == i);
                Color color = Tint(i, hot);
                Vector3 tip = anchor + (axes[i] * (ArrowPixels * wpp));
                Vector3 neck = anchor + (axes[i] * ((ArrowPixels - 16f) * wpp));
                ProceduralDebugLines.Thick(camera, anchor, neck, hot ? 5f : 3.5f, color);
                Vector3 side = Vector3.Cross(camera.transform.forward, axes[i]);
                if (side.sqrMagnitude > 1e-12f)
                {
                    side = side.normalized * ((hot ? 7.5f : 6.5f) * wpp);
                    ProceduralDebugLines.Triangle(tip, neck + side, neck - side, color);
                }
            }

            bool free = _active == FreeHandle || (_active < 0 && _hover == FreeHandle);
            Color square = free ? ActiveColor : new Color(1f, 1f, 1f, 0.8f);
            Vector3 right = camera.transform.right * (FreePixels * 0.55f * wpp);
            Vector3 up = camera.transform.up * (FreePixels * 0.55f * wpp);
            ProceduralDebugLines.Quad(anchor - right - up, anchor + right - up, anchor + right + up, anchor - right + up, square);
        }

        private void DrawRings(Camera camera, Vector3 anchor, Vector3[] axes, float wpp)
        {
            for (int i = 0; i < 3; i++)
            {
                bool hot = _active == i || (_active < 0 && _hover == i);
                RingBasis(camera, axes[i], out Vector3 u, out Vector3 v);
                Vector3 previous = anchor + (u * (RingPixels * wpp));
                for (int s = 1; s <= RingSegments; s++)
                {
                    float a = s * Mathf.PI * 2f / RingSegments;
                    Vector3 point = anchor + (((u * Mathf.Cos(a)) + (v * Mathf.Sin(a))) * (RingPixels * wpp));
                    // The half of the ring behind the anchor is drawn fainter, so the ring reads as round.
                    bool behind = Vector3.Dot(((previous + point) * 0.5f) - anchor, camera.transform.forward) > 0f;
                    Color color = Tint(i, hot);
                    color.a = behind ? 0.4f : 1f;
                    ProceduralDebugLines.Thick(camera, previous, point, hot ? 5f : 3.5f, color);
                    previous = point;
                }
            }
        }

        private static Color Tint(int axis, bool hot)
        {
            return hot ? ActiveColor : AxisColors[axis];
        }

        /// <summary>Two unit vectors that span the plane a ring about <paramref name="axis"/> lies in, turning counter-clockwise about it from the first to the second.</summary>
        internal static void RingBasis(Camera camera, Vector3 axis, out Vector3 u, out Vector3 v)
        {
            Vector3 reference = Mathf.Abs(Vector3.Dot(axis, camera.transform.up)) < 0.9f ? camera.transform.up : camera.transform.right;
            u = Vector3.Cross(reference, axis).normalized;
            v = Vector3.Cross(axis, u);
        }

        /// <summary>
        /// Where on the line (<paramref name="origin"/> + <paramref name="direction"/> * t) it passes closest to <paramref name="ray"/>:
        /// the t; <paramref name="ok"/> is false when the two are nearly parallel.
        /// </summary>
        internal static float ClosestParameter(Ray ray, Vector3 origin, Vector3 direction, out bool ok)
        {
            Vector3 w = origin - ray.origin;
            float b = Vector3.Dot(direction, ray.direction);
            float d = Vector3.Dot(direction, w);
            float e = Vector3.Dot(ray.direction, w);
            float denominator = 1f - (b * b);
            ok = denominator > 1e-4f;
            return ok ? ((b * e) - d) / denominator : 0f;
        }

        /// <summary>Where <paramref name="ray"/> meets the plane facing the camera through the gizmo's anchor as it is being dragged.</summary>
        private Vector3 PlanePoint(Camera camera, Ray ray)
        {
            Vector3 normal = camera.transform.forward;
            float along = Vector3.Dot(ray.direction, normal);
            if (Mathf.Abs(along) < 1e-5f)
            {
                return ray.origin;
            }

            float distance = Vector3.Dot((_frozenAnchor + _dragged) - ray.origin, normal) / along;
            return ray.origin + (ray.direction * distance);
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0018:Hang UI on the world through ScreenProjector", Justification = "Measures the pointer against the gizmo; places no UI.")]
        internal static Vector2 ToScreen(Camera camera, Vector3 world)
        {
            Vector3 point = camera.WorldToScreenPoint(world);
            return new Vector2(point.x, point.y);
        }

        private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float length = ab.sqrMagnitude;
            float t = length < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(point - a, ab) / length);
            return Vector2.Distance(point, a + (ab * t));
        }
    }
}
