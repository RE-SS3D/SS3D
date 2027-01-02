using System;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>What a shop on a computer is made of, which the Supply and the Department orders programs share: one line for each
    /// pack, that opens to show what is in it.</summary>
    internal static class ShopParts
    {
        /// <summary>A pack's line: its name, which opens and closes it, what it costs, and its button.</summary>
        /// <param name="more">Fills what is under the line; null while it is closed.</param>
        public static VisualElement Pack(string name, VisualElement cost, VisualElement button, Action toggled, Action<VisualElement> more)
        {
            VisualElement pack = ComputerParts.Box("pda-pack");
            pack.EnableInClassList("is-open", more != null);
            VisualElement line = ComputerParts.Box("pda-pack__line");
            pack.Add(line);
            ComputerTap head = new(toggled, "pda-pack__head");
            head.Add(ComputerParts.Icon(more != null ? "down" : "chevron", "pda-pack__icon"));
            head.Add(ComputerParts.Text(name, "pda-pack__name"));
            line.Add(head);
            cost.AddToClassList("pda-pack__cost");
            line.Add(cost);
            button.AddToClassList("pda-pack__button");
            line.Add(button);
            if (more != null)
            {
                VisualElement under = ComputerParts.Box("pda-pack__more");
                pack.Add(under);
                more(under);
            }

            return pack;
        }

        /// <summary>What a pack is for, and each thing in it in a frame of its own.</summary>
        /// <param name="contents">As <see cref="SS3D.Systems.Cargo.SupplyManifest"/> lists them.</param>
        public static void AddContents(VisualElement into, string description, string contents)
        {
            into.Add(ComputerParts.Text(description, "pda-pack__text"));
            VisualElement things = ComputerParts.Box("pda-pack__things");
            into.Add(things);
            foreach (string thing in contents.Split(", ", StringSplitOptions.RemoveEmptyEntries))
            {
                things.Add(ComputerParts.Text(thing, "pda-pack__thing"));
            }
        }

        /// <summary>The name of a column, with something at its end.</summary>
        public static VisualElement ColumnHead(string name, VisualElement end = null)
        {
            VisualElement head = ComputerParts.Box("pda-side__head");
            head.Add(ComputerParts.Text(name));
            if (end != null)
            {
                head.Add(end);
            }

            return head;
        }

        /// <summary>A name, and what it comes to at the other end of the line.</summary>
        public static VisualElement Sum(string name, string value, bool isDanger = false)
        {
            VisualElement sum = ComputerParts.Box("pda-side__sum");
            sum.Add(ComputerParts.Text(name, "pda-side__dim"));
            sum.Add(ComputerParts.Text(value, isDanger ? "is-danger" : "pda-side__value"));
            return sum;
        }

        /// <summary>A few words where there is nothing to list yet.</summary>
        public static VisualElement Empty(string words) => ComputerParts.Text(words, "pda-side__empty");

        public static string Credits(int amount) => amount.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture) + " cr";
    }
}
