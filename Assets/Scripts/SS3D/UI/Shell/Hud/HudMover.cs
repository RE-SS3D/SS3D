#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Shell.Hud
{
    /// <summary>
    /// One element <see cref="HudLayout"/> keeps clear of the others: what it measures, which way it may move, and the move
    /// itself, eased and drawn as a translate on <see cref="Target"/>. The translate is in the target's parent's pixels,
    /// so the parent may be scaled (a storage panel inside its <see cref="HudFrame"/>). A <see cref="HudFrame"/> makes one
    /// for itself; a surface whose parts move on their own (each open storage panel) makes one per part.
    /// </summary>
    public sealed class HudMover
    {
        private const float EaseSeconds = 0.06f;

        private static int Created;
        private static int Prioritized;

        private readonly IVisualElementScheduledItem _tick;
        private Vector2 _offset;
        private bool _snap = true;

        public HudMover(VisualElement target, HudElement element, HudPush push)
        {
            Target = target;
            Element = element;
            Push = push;
            Rank = ++Created;
            _tick = target.schedule.Execute(Tick).Every(0);
            _tick.Pause();
            target.RegisterCallback<AttachToPanelEvent>(_ => Attach());
            target.RegisterCallback<DetachFromPanelEvent>(_ => Detach());
            if (target.panel != null)
            {
                Attach();
            }
        }

        /// <summary>Raised after the move drawn changes: the translate now on <see cref="Target"/>, in its parent's pixels.</summary>
        public event Action<Vector2> Moved;

        /// <summary>The element that moves.</summary>
        public VisualElement Target { get; }

        public HudElement Element { get; }

        public HudPush Push { get; }

        /// <summary>
        /// Order among movers of one <see cref="Element"/>, lowest placed first: the older one, unless one was
        /// <see cref="Prioritize"/>d since.
        /// </summary>
        internal int Rank { get; private set; }

        /// <summary>
        /// What the element covers on screen when <see cref="HudLayout"/> checks overlaps: every part of it that draws
        /// something. Null means the whole <see cref="Target"/>.
        /// </summary>
        public VisualElement Footprint { get; set; }

        /// <summary>While set the move stays as it is: a panel the player is dragging, so nothing slides under the pointer.</summary>
        public bool Held { get; set; }

        /// <summary>The move <see cref="HudLayout"/> last asked for, in panel pixels; eased toward each frame.</summary>
        internal Vector2 TargetOffset { get; set; }

        /// <summary>
        /// Where the element is placed, its move included, in panel pixels (empty while it draws nothing): what
        /// <see cref="HudLayout.TopLimit"/> keeps others clear of.
        /// </summary>
        internal Rect PlacedRect { get; set; }

        /// <summary>The element drew something at the last solve; one that appears takes its move at once.</summary>
        internal bool WasShown { get; set; }

        /// <summary>This mover has ticked since the last solve: a second tick means a new frame.</summary>
        internal bool TickedSinceSolve { get; set; }

        /// <summary>Runs first on every tick, before the layout is solved: a frame applies its scale here.</summary>
        internal Action BeforeTick { get; set; }

        internal VisualElement MeasuredRoot => Footprint ?? Target;

        /// <summary>Panel pixels per pixel of the target's parent: the parent's scale, 1 when it isn't scaled.</summary>
        internal float ParentScale
        {
            get
            {
                VisualElement parent = Target.hierarchy.parent;
                float scale = parent != null ? parent.worldTransform.lossyScale.x : 1f;
                return scale > 0.0001f && !float.IsNaN(scale) ? scale : 1f;
            }
        }

        /// <summary>Puts this mover ahead of the others of its element: they move off it from now on.</summary>
        public void Prioritize()
        {
            Rank = -++Prioritized;
            HudLayout.Reorder();
        }

        /// <summary>
        /// Drops the move drawn now and returns it, in the target's parent's pixels, for the owner to add to the target's
        /// own position: a drag starts from where the element is seen.
        /// </summary>
        public Vector2 Settle()
        {
            Vector2 local = _offset / ParentScale;
            _offset = Vector2.zero;
            TargetOffset = Vector2.zero;
            Target.style.translate = new Translate(0f, 0f);
            Moved?.Invoke(Vector2.zero);
            return local;
        }

        /// <summary>Takes the next move at once instead of easing to it.</summary>
        internal void SnapNext() => _snap = true;

        private void Attach()
        {
            HudLayout.Register(this);
            _snap = true;
            _tick.Resume();
        }

        private void Detach()
        {
            _tick.Pause();
            HudLayout.Unregister(this);
        }

        private void Tick()
        {
            BeforeTick?.Invoke();
            HudLayout.SolveThisFrame(this);
            if (Held)
            {
                return;
            }

            Vector2 target = HudSettings.Current.PushApartOverlaps ? TargetOffset : Vector2.zero;
            if (_offset == target)
            {
                return;
            }

            float t = 1f - Mathf.Exp(-Time.unscaledDeltaTime / EaseSeconds);
            _offset = _snap || (target - _offset).sqrMagnitude < 0.25f ? target : Vector2.Lerp(_offset, target, t);
            _snap = false;
            Vector2 local = _offset / ParentScale;
            Target.style.translate = new Translate(local.x, local.y);
            Moved?.Invoke(local);
        }
    }
}
