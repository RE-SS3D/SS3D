using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Computers
{
    /// <summary>Every app there is: the <see cref="ComputerAppDefinition"/> assets in any <c>Resources/ComputerApps</c> folder.</summary>
    public static class ComputerAppCatalog
    {
        public const string ResourcesFolder = "ComputerApps";

        private static readonly Lazy<ComputerAppDefinition[]> AllApps = new(Load);

        /// <summary>In a fixed order, by id.</summary>
        public static IReadOnlyList<ComputerAppDefinition> All => AllApps.Value;

        public static bool TryGet(string id, out ComputerAppDefinition app)
        {
            foreach (ComputerAppDefinition candidate in All)
            {
                if (candidate.Id == id)
                {
                    app = candidate;
                    return true;
                }
            }

            app = null;
            return false;
        }

        /// <summary>The apps a new device of this kind has (<see cref="ComputerAppDefinition.ComesWith"/>).</summary>
        public static IEnumerable<ComputerAppDefinition> ComingWith(ComputerKinds kind)
        {
            foreach (ComputerAppDefinition app in All)
            {
                if ((app.ComesWith & kind) != 0)
                {
                    yield return app;
                }
            }
        }

        private static ComputerAppDefinition[] Load()
        {
            ComputerAppDefinition[] apps = Resources.LoadAll<ComputerAppDefinition>(ResourcesFolder);
            Array.Sort(apps, (a, b) => string.CompareOrdinal(a.Id, b.Id));
            return apps;
        }
    }
}
