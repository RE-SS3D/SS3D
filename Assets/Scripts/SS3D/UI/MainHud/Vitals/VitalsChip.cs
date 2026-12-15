using System;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Vitals
{
    /// <summary>
    /// One icon of the vitals column (main-hud.md §5): a 96 px box on the world with no panel, its face laid out at 64 px
    /// and scaled half again (Vitals.uss), and a name plate to its left while pointed at.
    /// </summary>
    public abstract class VitalsChip : VisualElement
    {
        private readonly Label _name;

        protected VitalsChip(string kind, string name)
        {
            AddToClassList("vitals__chip");
            AddToClassList($"vitals__chip--{kind}");

            Face = new VisualElement { pickingMode = PickingMode.Ignore };
            Face.AddToClassList("vitals__face");
            Add(Face);

            VisualElement nameHost = new() { pickingMode = PickingMode.Ignore };
            nameHost.AddToClassList("vitals__name-host");
            _name = new Label(name) { pickingMode = PickingMode.Ignore };
            _name.AddToClassList("vitals__name");
            nameHost.Add(_name);
            Add(nameHost);

            RegisterCallback<ClickEvent>(_ => Clicked?.Invoke());
        }

        public event Action Clicked;

        /// <summary>What the icon draws, in the bible's 64 px face.</summary>
        protected VisualElement Face { get; }

        /// <summary>Moves what animates (the sweep, a blink, a pulse) to <paramref name="now"/>, in seconds.</summary>
        public abstract void Tick(float now);

        protected void SetName(string name)
        {
            if (_name.text != name)
            {
                _name.text = name;
            }
        }

        protected static VisualElement Part(VisualElement parent, params string[] classNames)
        {
            VisualElement part = new() { pickingMode = PickingMode.Ignore };
            foreach (string className in classNames)
            {
                part.AddToClassList(className);
            }

            parent.Add(part);
            return part;
        }
    }
}
