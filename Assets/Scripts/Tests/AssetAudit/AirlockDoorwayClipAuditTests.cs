using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Furniture.Editor;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// Every sliding airlock draws its leaves only inside its doorway (systems/furniture.md, Doorway clip): a
    /// <c>DoorwayClip</c> listing every leaf renderer, the leaves on the <c>*Doorway</c> materials, and a box that holds
    /// the shut leaves, so a closed door is never cut. Fix drift with SS3D → Rendering → Run Content Prefab Recipes.
    /// </summary>
    public sealed class AirlockDoorwayClipAuditTests
    {
        [Test]
        public void SlidingAirlocks_ClipTheirLeavesAtTheDoorway()
        {
            List<string> drift = AirlockDoorwayClipRecipe.Drift();
            Assert.IsEmpty(drift, "Run SS3D → Rendering → Run Content Prefab Recipes:\n" + string.Join("\n", drift));
        }
    }
}
