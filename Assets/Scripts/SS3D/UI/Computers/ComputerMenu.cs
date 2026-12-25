using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>A menu of a program's menu bar. Its lines are made each time it opens; a click anywhere else closes it.</summary>
    public sealed class ComputerMenu : VisualElement
    {
        private readonly VisualElement _list = ComputerParts.Box("pda-menu__list");
        private readonly Func<IEnumerable<VisualElement>> _lines;
        private VisualElement _watched;

        public ComputerMenu(string name, Func<IEnumerable<VisualElement>> lines)
        {
            _lines = lines;
            AddToClassList("pda-menu");
            ComputerTap button = new(() => Open(_watched == null), "pda-menu__name");
            button.Add(ComputerParts.Text(name));
            Add(button);
            RegisterCallback<DetachFromPanelEvent>(_ => Open(false));
        }

        /// <summary>A line of a menu, with a tick before it when <paramref name="ticked"/>.</summary>
        public ComputerTap Line(string text, Action run, bool ticked = false)
        {
            ComputerTap line = ComputerProgramParts.Item(false, () => RunAndClose(run), ComputerParts.Icon("check", "pda-menu__tick"), ComputerParts.Text(text));
            line.EnableInClassList("is-ticked", ticked);
            return line;
        }

        /// <summary>A line that asks first.</summary>
        public ComputerTap AskingLine(string text, string question, Action run)
        {
            Label name = ComputerParts.Text(text);
            return ComputerProgramParts.Item(false, () => RunAndClose(run), ComputerParts.Icon("check", "pda-menu__tick"), name).AskFirst(name, question);
        }

        public static VisualElement Rule() => ComputerParts.Box("pda-menu__rule");

        private void RunAndClose(Action run)
        {
            Open(false);
            run();
        }

        private void Open(bool open)
        {
            EnableInClassList("is-open", open);
            _list.Clear();
            _list.RemoveFromHierarchy();
            _watched?.UnregisterCallback<PointerDownEvent>(HandleDown, TrickleDown.TrickleDown);
            _watched = null;
            if (!open)
            {
                return;
            }

            foreach (VisualElement line in _lines())
            {
                _list.Add(line);
            }

            Add(_list);
            _watched = panel.visualTree;
            _watched.RegisterCallback<PointerDownEvent>(HandleDown, TrickleDown.TrickleDown);
        }

        private void HandleDown(PointerDownEvent evt)
        {
            if (evt.target is not VisualElement under || !Contains(under))
            {
                Open(false);
            }
        }
    }
}
