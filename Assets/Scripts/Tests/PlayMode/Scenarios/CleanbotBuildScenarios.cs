using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Assembly;
using SS3D.Systems.Bots;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>
    /// Building the Cleanbot (bots.md §4): right-click an empty bucket with a proximity sensor and a robot arm in a hand,
    /// carried or lying within reach, and nothing else to craft first.
    /// </summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Assembly)]
    public sealed class CleanbotBuildScenarios : ScenarioFixture
    {
        private const string Build = "AssemblyBuildCleanbot";

        private static readonly Vector3 BuildCell = new(0f, 0f, -2f);
        private static readonly Vector3 StandCell = new(0f, 0f, -1f);

        private static ItemSubSystem ItemSystem => SubSystems.Get<ItemSubSystem>();

        // Guards: bucket + sensor in hand + arm on the floor within reach -> one Cleanbot that patrols, all three parts used up;
        // a missing or far-off part is refused with nothing spent
        [UnityTest]
        public IEnumerator Cleanbot_IsBuiltFromAnEmptyBucket_WithTheSensorInHandAndTheArmLyingNear()
        {
            ChangesRoom = true;
            yield return StandAt();

            Item bucket = ItemSystem.SpawnItemAtRest(Items.Bucket, BuildCell + (Vector3.up * 0.1f));
            Assert.IsNotNull(bucket);
            Hands hands = Body.GetComponent<Hands>();
            EmptyHands(Body);
            Item sensor = AssemblyItemSpawner.SpawnDropped(AssemblyNames.ProximitySensor, 1, Body.transform.position, 0f);
            Assert.IsNotNull(sensor);
            Assert.IsTrue(hands.SelectedHand.Container.AddItem(sensor), "the sensor fits in the selected hand");
            yield return Hold(0.3f);

            Assert.IsNotNull(TryRunStep(bucket), "no robot arm anywhere: refused");

            Item far = AssemblyItemSpawner.SpawnDropped(AssemblyNames.RobotArm, 1, BuildCell + (Vector3.right * 6f), 0f);
            Assert.IsNotNull(far);
            yield return Hold(0.3f);
            Assert.IsNotNull(TryRunStep(bucket), "a robot arm six metres off is out of reach: refused");
            Assert.IsTrue(sensor != null && bucket != null && far != null, "a refused build spends nothing");
            far.Delete();

            Item arm = AssemblyItemSpawner.SpawnDropped(AssemblyNames.RobotArm, 1, StandCell + (Vector3.left * 0.8f), 0f);
            Assert.IsNotNull(arm);
            yield return Hold(0.3f);

            Assert.IsNull(TryRunStep(bucket), "an arm to hand and a sensor in hand: the build starts");
            yield return WaitFor(() => BotsNear(BuildCell).Any(), "the Cleanbot stands where the bucket was", 10f);

            BotControls bot = BotsNear(BuildCell).First();
            Assert.IsTrue(bot.Patrols, "a built bot walks its round until someone switches Patrol off");
            yield return WaitFor(() => bucket == null && sensor == null && arm == null,
                "the bucket, sensor and arm are used up", 3f);
        }

        private IEnumerator StandAt()
        {
            Teleport(Body, new Vector3(StandCell.x, Body.transform.position.y, StandCell.z));
            Body.transform.rotation = Quaternion.LookRotation(BuildCell - StandCell);
            yield return Hold(0.4f);
            Physics.SyncTransforms();
        }

        private string TryRunStep(Item target)
        {
            InteractionController interactions = Body.GetComponent<InteractionController>();
            return interactions.RunInteractionForTesting(target.gameObject, target.transform.position + (Vector3.up * 0.25f), Build,
                IntentType.Help);
        }

        private static BotControls[] BotsNear(Vector3 point) =>
            Object.FindObjectsByType<BotControls>(FindObjectsSortMode.None)
                .Where(bot => (bot.transform.position - point).sqrMagnitude < 2.25f).ToArray();
    }
}
