using System.Collections.Generic;
using System.IO;
using SS3D.Systems.Cleaning;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>The Janitor's things, the nearest first, each with how far and which way it is.</summary>
    public sealed class CustodialLocatorView : ComputerAppView
    {
        private List<(string Name, string Place)> _tools = new();

        public override string Id => CustodialLocatorApp.AppId;

        protected override void Read(BinaryReader data) => _tools = CustodialLocatorApp.Read(data);

        protected override void Draw(ComputerPage page)
        {
            if (_tools.Count == 0)
            {
                page.Body.Add(ComputerParts.Prompt("Nothing found"));
                return;
            }

            foreach ((string name, string place) in _tools)
            {
                VisualElement tool = ComputerParts.Box("pda-fact");
                tool.Add(ComputerParts.Two(name, ComputerParts.Text(place, "pda-row__sub")));
                page.AddRow(tool);
            }
        }
    }
}
