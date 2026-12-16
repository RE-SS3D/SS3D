using FishNet.Object;
using NUnit.Framework;
using SS3D.Systems.Entities.Character;
using SS3D.Systems.Health;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The offline copy of the human (lobby preview, animation viewer) must lose every networked part. A component that
    /// requires a NetworkBehaviour and is left out of the strip order keeps it on the copy, which then runs without a
    /// network object; Unity logs the refused removal as an error, which fails this test too.
    /// </summary>
    public class OfflineHumanoidTests
    {
        private const string HumanPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        [Test]
        public void Instantiate_HumanPrefab_LeavesNoNetworkedPart()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath);
            GameObject parent = new("OfflineHumanoidTest");

            try
            {
                GameObject copy = OfflineHumanoid.Instantiate(prefab, parent.transform, "Copy");

                Assert.That(copy.GetComponentsInChildren<NetworkBehaviour>(true), Is.Empty);
                Assert.That(copy.GetComponentsInChildren<EvaGearAbilities>(true), Is.Empty);
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }
    }
}
