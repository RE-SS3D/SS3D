using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Construction;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// construction.md §2: the welder works only while lit, at every job. <see cref="WelderInteraction"/> holds that rule for
    /// the jobs outside the assembly graph, so a job that asks for a welder itself would work unlit.
    /// </summary>
    public sealed class WelderInteractionTests
    {
        [Test]
        public void AWelderJob_IsAWelderInteraction()
        {
            string systems = Path.Combine(Application.dataPath, "Scripts", "SS3D", "Systems");
            List<string> own = Directory.EnumerateFiles(systems, "*.cs", SearchOption.AllDirectories)
                .Select(path => path.Substring(systems.Length + 1).Replace('\\', '/'))
                .Where(file => !file.StartsWith("Construction/") && !file.Split('/').Contains("Editor"))
                .Where(file => File.ReadAllText(Path.Combine(systems, file)).Contains(nameof(ConstructionToolKind) + "." + nameof(ConstructionToolKind.Welder)))
                .ToList();

            Assert.That(own, Is.Empty, "These look for a welder themselves, so they'd work with its flame out. Derive the job from "
                + nameof(WelderInteraction) + ":\n  " + string.Join("\n  ", own));
        }
    }
}
