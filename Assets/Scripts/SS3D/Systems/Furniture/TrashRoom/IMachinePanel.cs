using System.Collections.Generic;
using SS3D.Interactions;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>A button in a <see cref="PanelRow"/>; pressing it sends <see cref="Action"/> back.</summary>
    public readonly struct PanelButton
    {
        public readonly string Text;
        public readonly int Action;

        public PanelButton(string text, int action)
        {
            Text = text;
            Action = action;
        }
    }

    /// <summary>One line of a console's window: what it is, how it stands and the buttons that change it.</summary>
    public readonly struct PanelRow
    {
        public readonly string Label;
        public readonly string Value;
        public readonly PanelButton[] Buttons;

        public PanelRow(string label, string value, params PanelButton[] buttons)
        {
            Label = label;
            Value = value;
            Buttons = buttons;
        }
    }

    /// <summary>
    /// A machine worked through the plain console window, a status line over a list of rows
    /// (<c>MachinePanelInterfaceController</c>). Both calls are the server's.
    /// </summary>
    public interface IMachinePanel
    {
        string PanelTitle { get; }

        /// <summary>The make on the window's frame.</summary>
        string PanelModel => "NT Waste 40";

        /// <summary>What it is for, under its title and at the window's foot.</summary>
        string PanelPurpose => "Waste handling";

        /// <summary>
        /// The item that works it, for one opened by a tool verb of the machine's own (<see cref="IToolPanel"/>), not by a
        /// click: a lever's speed. Null for a console.
        /// </summary>
        string PanelTool => null;

        /// <summary>Fills <paramref name="rows"/> with what the window lists and returns its status line.</summary>
        string DescribePanel(List<PanelRow> rows);

        void ServerPanelAction(int action);
    }

    /// <summary>The window of an <see cref="IMachinePanel"/> that takes a <see cref="IMachinePanel.PanelTool"/>.</summary>
    public interface IToolPanel
    {
        /// <summary>Server: opens it for whoever used the tool.</summary>
        void ServerOpen(InteractionEvent use);
    }
}
