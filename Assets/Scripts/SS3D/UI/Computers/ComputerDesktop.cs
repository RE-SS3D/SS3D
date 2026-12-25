using System;
using System.Collections.Generic;
using SS3D.Systems.Computers;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>A computer's home page: small icons down the left, column by column. A click picks one, a second opens it.</summary>
    internal sealed class ComputerDesktop : VisualElement
    {
        private const int Across = 6;
        private const int Down = 5;

        private DesktopIcon _picked;

        public ComputerDesktop(IEnumerable<ComputerAppDefinition> apps, Func<string, bool> hasNews, Action<string> open)
        {
            AddToClassList("pda-desktop");
            int next = 0;
            foreach (ComputerAppDefinition app in apps)
            {
                DesktopIcon icon = new(this, () => open(app.Id));
                icon.style.left = Length.Percent(100f * (next / Down) / Across);
                icon.style.top = Length.Percent(100f * (next % Down) / Down);
                VisualElement picture = ComputerParts.Box("pda-app__picture");
                picture.Add(ComputerParts.Icon(app.Icon, "pda-app__glow"));
                picture.Add(ComputerParts.Icon(app.Icon, "pda-app__icon"));
                if (hasNews(app.Id))
                {
                    picture.Add(ComputerParts.Box("pda-app__news"));
                }

                icon.Add(picture);
                icon.Add(ComputerParts.Text(app.HomeName, "pda-app__name"));
                Add(icon);
                next++;
            }

            // A click beside the icons picks none.
            RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.target == this)
                {
                    Pick(null);
                }
            });
        }

        private void Pick(DesktopIcon icon)
        {
            _picked?.RemoveFromClassList("is-on");
            _picked = icon;
            _picked?.AddToClassList("is-on");
        }

        private sealed class DesktopIcon : ComputerTap
        {
            private readonly ComputerDesktop _desktop;
            private readonly Action _open;

            public DesktopIcon(ComputerDesktop desktop, Action open)
                : base(null, "pda-app", "pda-app--small")
            {
                _desktop = desktop;
                _open = open;
            }

            public override void MouseDown(bool again)
            {
                _desktop.Pick(this);
                if (again)
                {
                    _open();
                }
            }
        }
    }
}
