using System;
using System.Collections.Generic;
using SS3D.Systems.Computers;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>The home page: an icon for each app, four across. Some keep a place of their own; the rest fill what is free.</summary>
    internal sealed class ComputerHome : PullList
    {
        private const int Across = 4;
        private const float CellHeight = 142f;

        public ComputerHome(IEnumerable<ComputerAppDefinition> apps, Func<string, bool> hasNews, Action<string> open)
            : base("pda-home")
        {
            VisualElement grid = ComputerParts.Box("pda-home__grid");
            int rows = 0;
            foreach ((ComputerAppDefinition app, Vector2Int at) in Places(apps))
            {
                ComputerTap icon = new(() => open(app.Id), "pda-app");
                icon.style.left = Length.Percent(100f * at.x / Across);
                icon.style.width = Length.Percent(100f / Across);
                icon.style.top = at.y * CellHeight;
                VisualElement picture = ComputerParts.Box("pda-app__picture");
                picture.Add(ComputerParts.Icon(app.Icon, "pda-app__glow"));
                picture.Add(ComputerParts.Icon(app.Icon, "pda-app__icon"));
                if (hasNews(app.Id))
                {
                    picture.Add(ComputerParts.Box("pda-app__news"));
                }

                icon.Add(picture);
                icon.Add(ComputerParts.Text(app.HomeName, "pda-app__name"));
                grid.Add(icon);
                rows = Mathf.Max(rows, at.y + 1);
            }

            grid.style.height = rows * CellHeight;
            Add(grid);
        }

        /// <summary>Where each app goes: first the places apps keep, then the first free ones, along each row.</summary>
        internal static List<(ComputerAppDefinition App, Vector2Int At)> Places(IEnumerable<ComputerAppDefinition> apps)
        {
            List<(ComputerAppDefinition, Vector2Int)> placed = new();
            List<ComputerAppDefinition> rest = new();
            HashSet<Vector2Int> taken = new();
            foreach (ComputerAppDefinition app in apps)
            {
                if (app.HomePlace is { } own && own.x < Across && taken.Add(own))
                {
                    placed.Add((app, own));
                }
                else
                {
                    rest.Add(app);
                }
            }

            int next = 0;
            foreach (ComputerAppDefinition app in rest)
            {
                Vector2Int at;
                do
                {
                    at = new Vector2Int(next % Across, next / Across);
                    next++;
                }
                while (!taken.Add(at));
                placed.Add((app, at));
            }

            return placed;
        }
    }
}
