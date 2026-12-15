using System.Collections.Generic;
using AssetAudit;
using NUnit.Framework;
using SS3D.Systems.Health.Interactions;
using UnityEngine;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// Every patch prefab with a <see cref="DressingItemExtension"/> heals the damage it is named for (health.md §6). A patch
    /// whose kind is missing reads Burn, so a brute patch saved wrong would heal burn. A new dressing prefab goes in the table.
    /// </summary>
    public sealed class DressingKindAuditTests
    {
        private static readonly Dictionary<string, DressingKind> Kinds = new()
        {
            { "BurnPatch", DressingKind.Burn },
            { "BrutePatch", DressingKind.Brute },
        };

        [Test]
        public void EveryDressingPrefab_HealsTheDamageItIsNamedFor()
        {
            var problems = new List<string>();
            var seen = new HashSet<string>();
            foreach (GameObject prefab in AssetAuditUtilities.AllPrefabs())
            {
                foreach (DressingItemExtension dressing in prefab.GetComponentsInChildren<DressingItemExtension>(true))
                {
                    seen.Add(prefab.name);
                    if (!Kinds.TryGetValue(prefab.name, out DressingKind kind))
                    {
                        problems.Add($"{prefab.name}: a dressing this test doesn't list; add it with the damage it heals");
                    }
                    else if (dressing.Heals != kind)
                    {
                        problems.Add($"{prefab.name}: heals {dressing.Heals}, should heal {kind}");
                    }
                }
            }

            foreach (string name in Kinds.Keys)
            {
                if (!seen.Contains(name))
                {
                    problems.Add($"{name}: no prefab of that name carries a DressingItemExtension");
                }
            }

            Assert.IsEmpty(problems, string.Join("\n", problems));
        }
    }
}
