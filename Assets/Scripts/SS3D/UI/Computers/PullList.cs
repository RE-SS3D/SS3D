using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// A list with no scrollbar, pulled by the finger (<see cref="ComputerTouch"/>): let go, it glides on, and past an end it
    /// gives a little and springs back. On a computer it has a scrollbar instead (<see cref="ComputerMouse"/>).
    /// </summary>
    public class PullList : VisualElement
    {
        private const float FrameMs = 16f;
        private const float WheelStep = 26f;

        private readonly VisualElement _content = new() { name = "pull-content" };
        private readonly VisualElement _bar = ComputerParts.Box("pda-scroll");
        private readonly VisualElement _thumb = ComputerParts.Box("pda-scroll__thumb");
        private readonly IVisualElementScheduledItem _glide;
        private float _at;
        private float _heldFrom;
        private float _speed;
        private bool _held;

        public PullList(params string[] classNames)
        {
            AddToClassList("pda-list");
            foreach (string className in classNames)
            {
                AddToClassList(className);
            }

            _content.AddToClassList("pda-list__content");
            hierarchy.Add(_content);
            _bar.Add(_thumb);
            hierarchy.Add(_bar);
            _glide = schedule.Execute(Glide).Every((long)FrameMs);
            _glide.Pause();
            RegisterCallback<WheelEvent>(HandleWheel);
            RegisterCallback<GeometryChangedEvent>(_ => Settle());
            _content.RegisterCallback<GeometryChangedEvent>(_ => Settle());
        }

        public override VisualElement contentContainer => _content;

        /// <summary>How far down it is, in its own pixels.</summary>
        public float Offset
        {
            get => _at;
            set => MoveTo(value);
        }

        /// <summary>Still gliding fast enough that a touch stops it instead of pressing something.</summary>
        public bool IsRunning => _speed is > 0.1f or < -0.1f;

        private float Most => Mathf.Max(0f, _content.layout.height - contentRect.height);

        private float Within => Mathf.Clamp(_at, 0f, Most);

        public void Grab()
        {
            _glide.Pause();
            _speed = 0f;
            _held = true;
            _heldFrom = Within;
            MoveTo(_heldFrom);
        }

        /// <summary>The finger is <paramref name="moved"/> px above where it grabbed the list, going at <paramref name="speed"/> px a ms.</summary>
        public void Pull(float moved, float speed)
        {
            if (Most <= 0f)
            {
                return;
            }

            _speed = (0.6f * speed) + (0.4f * _speed);
            _at = _heldFrom + moved;
            float over = _at - Within;
            MoveTo(Within + (over / (2f + (Mathf.Abs(over) / 110f))));
        }

        public void LetGo(bool still)
        {
            _held = false;
            if (still)
            {
                _speed = 0f;
            }

            _glide.Resume();
        }

        /// <summary>Whether <paramref name="under"/> is its scrollbar.</summary>
        public bool IsBar(VisualElement under) => under == _bar || under == _thumb;

        /// <summary>The cursor grabbed the scrollbar at <paramref name="at"/>; off the thumb, the thumb comes to it.</summary>
        public void GrabBar(Vector2 at)
        {
            if (!_thumb.worldBound.Contains(at))
            {
                MoveTo(Mathf.Clamp(((_bar.WorldToLocal(at).y / _bar.layout.height) * _content.layout.height) - (contentRect.height / 2f), 0f, Most));
            }

            Grab();
        }

        /// <summary>The thumb is <paramref name="moved"/> px below where it was grabbed.</summary>
        public void DragBar(float moved) =>
            MoveTo(Mathf.Clamp(_heldFrom + (moved * _content.layout.height / _bar.layout.height), 0f, Most));

        /// <summary>Moves just enough to show from <paramref name="top"/> to <paramref name="bottom"/> of the content.</summary>
        public void Reveal(float top, float bottom)
        {
            float height = contentRect.height;
            if (top < _at)
            {
                MoveTo(Mathf.Max(0f, top));
            }
            else if (bottom > _at + height)
            {
                MoveTo(Mathf.Min(Most, bottom - height));
            }
        }

        /// <summary>Goes straight to the last of the content.</summary>
        public void ShowEnd() => MoveTo(Most);

        private void Glide()
        {
            _at += _speed * FrameMs;
            _speed *= 0.95f;
            if (!Mathf.Approximately(_at, Within))
            {
                _speed *= 0.6f;
                _at += (Within - _at) * 0.18f;
            }

            if (Mathf.Abs(_speed) < 0.02f && Mathf.Abs(_at - Within) < 0.5f)
            {
                _glide.Pause();
                _speed = 0f;
                _at = Within;
            }

            MoveTo(_at);
        }

        private void HandleWheel(WheelEvent evt)
        {
            _speed = 0f;
            _at += evt.delta.y * WheelStep;
            MoveTo(Within);
            evt.StopPropagation();
        }

        private void Settle()
        {
            if (!_held && !_glide.isActive)
            {
                MoveTo(Within);
            }
        }

        private void MoveTo(float at)
        {
            _at = at;
            _content.style.translate = new Translate(0f, -at);
            float all = _content.layout.height;
            EnableInClassList("is-long", Most > 0f);
            if (Most > 0f)
            {
                _thumb.style.top = Length.Percent(100f * Within / all);
                _thumb.style.height = Length.Percent(100f * contentRect.height / all);
            }
        }
    }
}
