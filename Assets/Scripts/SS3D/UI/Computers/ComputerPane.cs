using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// A part of a page that is filled again only when what it shows has changed, so the rest of the page stays as it is: a list
    /// where it was pulled to, a field with what is being typed. For a program whose <see cref="ComputerAppView.Refresh"/> keeps
    /// its page instead of drawing it again.
    /// </summary>
    public sealed class ComputerPane : VisualElement
    {
        private object _shown;

        public ComputerPane(params string[] classNames)
        {
            foreach (string className in classNames)
            {
                AddToClassList(className);
            }
        }

        /// <summary>
        /// Empties it and has it filled again, unless it was last filled for the same. <paramref name="what"/> is all that
        /// <paramref name="fill"/> goes by, compared by value: a tuple, or words.
        /// </summary>
        public void Show(object what, Action<ComputerPane> fill)
        {
            if (what.Equals(_shown))
            {
                return;
            }

            _shown = what;
            List<float> offsets = this.Query<PullList>().ToList().ConvertAll(list => list.Offset);
            Clear();
            fill(this);
            foreach ((PullList list, float offset) in this.Query<PullList>().ToList().Zip(offsets, (list, offset) => (list, offset)))
            {
                list.Offset = offset;
            }
        }
    }
}
