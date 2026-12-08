using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Furniture.Editor;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// Every airlock draws its leaves only inside its doorway (systems/furniture.md, DoorwayClip): the sliding ones, the
    /// external airlock that sinks into the floor and the secure airlocks that fold into their frame. Every door prefab
    /// has a <c>DoorwayClip</c> listing its leaf renderers, the leaves on the <c>*Doorway</c> materials (a secure airlock's
    /// frame on the plain ones, from its split mesh), and a box that holds the shut leaves, so a closed door is never
    /// cut, and that on a sliding door stays within its tiles, so an open one never shows over the wall. Fix drift with
    /// SS3D → Rendering → Run Content Prefab Recipes (a new skinned door first needs its clip by hand).
    /// </summary>
    public sealed class AirlockDoorwayClipAuditTests
    {
        [Test]
        public void Airlocks_ClipTheirLeavesAtTheDoorway()
        {
            List<string> drift = AirlockDoorwayClipRecipe.Drift();
            Assert.IsEmpty(drift, "Run SS3D → Rendering → Run Content Prefab Recipes:\n" + string.Join("\n", drift));
        }
    }
}
