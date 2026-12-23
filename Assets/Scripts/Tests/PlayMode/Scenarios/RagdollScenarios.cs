using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Shoving;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a shove into a wall floors a standing body with its arms bracing the fall and its head on the floor fast, and a
    // knocked-down body comes to rest (kinematic bones) and wakes when a blast pushes it (entities.md, ragdoll feel PR) ·
    // Not cheaper because: the brace, the topple and the rest only run on a spawned server ragdoll, with real joints, a real
    // wall behind the body and PhysX settling it
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class RagdollScenarios : ScenarioFixture
    {
        /// <summary>The 2.5 s posture fade, 1.5 s still, and slack for the body to stop rolling.</summary>
        private const float RestSeconds = 10f;

        [UnityTest]
        public IEnumerator ShoveIntoAWall_FloorsTheBody_BracingItsFall_HeadDownFast()
        {
            // The dummy stands on the main room's south row, its back half a metre from the wall; the host stands north of it.
            RectInt room = ScenarioAtmos.MainRoom;
            float floor = Body.transform.position.y;
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(new Vector3(0f, floor, room.yMin), Quaternion.identity);
            Teleport(Body, new Vector3(0f, floor, room.yMin + 1.5f));
            yield return Hold(0.5f);
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            Transform head = dummy.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
            Assert.IsFalse(ragdoll.IsKnockedDown, "The dummy stands before the shove");

            new BodyShove(dummy.GetComponent<BodyDraggable>()).ServerShove(Body.transform, Vector3.back);

            Assert.IsTrue(ragdoll.IsKnockedDown, "A shove with the wall right behind floors the body");
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(ragdoll.IsBracing, "A conscious, standing body shoved over braces its fall with its arms");
            yield return WaitFor(() => head.position.y - floor < 0.5f, "the shoved body's head reaches the floor", 1.2f);
        }

        [UnityTest]
        public IEnumerator KnockedDownBody_ComesToRest_ThenABlastWakesIt()
        {
            RectInt room = ScenarioAtmos.MainRoom;
            float floor = Body.transform.position.y;
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(new Vector3(0f, floor, room.yMin + 1f), Quaternion.identity);
            Teleport(Body, new Vector3(room.xMax - 1f, floor, room.yMax - 1f));
            yield return Hold(0.5f);
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();

            ragdoll.ServerKnockdownAtLeast(RestSeconds + 10f);
            Assert.IsTrue(ragdoll.IsKnockedDown);
            Assert.IsFalse(ragdoll.IsBracing, "Only a shove braces; a plain knockdown falls limp");
            yield return WaitFor(() => ragdoll.IsResting, "the fallen body comes to rest", RestSeconds);

            Rigidbody hips = dummy.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Hips).GetComponent<Rigidbody>();
            Assert.IsTrue(hips.isKinematic, "A resting body's bones are kinematic");
            Vector3 before = hips.position;

            ragdoll.ServerApplyBlast(Vector3.right * 4f, false);
            Assert.IsFalse(ragdoll.IsResting, "A blast wakes the resting body");
            Assert.IsFalse(hips.isKinematic, "A woken body's bones are simulated again");
            yield return Hold(0.5f);
            Assert.Greater(Vector3.Distance(before, hips.position), 0.2f, "The blast moved the woken body");
        }

        [UnityTest]
        public IEnumerator RestingBodyThatDies_StaysAtRest_AndABlastStillWakesIt()
        {
            RectInt room = ScenarioAtmos.MainRoom;
            float floor = Body.transform.position.y;
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(new Vector3(0f, floor, room.yMin + 1f), Quaternion.identity);
            Teleport(Body, new Vector3(room.xMax - 1f, floor, room.yMax - 1f));
            yield return Hold(0.5f);
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            Rigidbody hips = dummy.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Hips).GetComponent<Rigidbody>();
            ragdoll.ServerKnockdownAtLeast(RestSeconds + 10f);
            yield return WaitFor(() => ragdoll.IsResting, "the fallen body comes to rest", RestSeconds);

            ragdoll.ServerSetPresentation(BodyPresentationState.Dead);
            yield return Hold(0.3f);
            Assert.AreEqual(ragdoll.IsResting, hips.isKinematic, "A body that says it rests is not simulated");
            yield return WaitFor(() => ragdoll.IsResting && hips.isKinematic, "the dead body lies at rest", RestSeconds);

            ragdoll.ServerApplyBlast(Vector3.right * 4f, false);
            Assert.IsFalse(ragdoll.IsResting, "A blast wakes the dead body");
            Assert.IsFalse(hips.isKinematic, "Its bones are simulated again");
        }
    }
}
