using FishNet.Component.Transforming;
using NUnit.Framework;
using SS3D.Systems.Bots;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Npc;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace EditorTests.Npc
{
    /// <summary>A player's way and bite in a creature, and the names bodies go by (observer.md §5, admin-tools.md §5).</summary>
    public class CreatureControlTests
    {
        private static readonly (string Id, string Name)[] Kinds = { ("human", "Human"), ("carp", "Space Carp"), ("rat", "Rat") };

        [Test]
        public void AWay_IsAtMostOneLong_AndNoneWhenItIsNoNumber()
        {
            Assert.AreEqual(1f, CreatureSteering.Bound(new Vector2(30f, 40f)).magnitude, 0.0001f);
            Assert.AreEqual(new Vector2(0.3f, 0.4f), CreatureSteering.Bound(new Vector2(0.3f, 0.4f)));
            Assert.AreEqual(Vector2.zero, CreatureSteering.Bound(new Vector2(float.NaN, 1f)));
            Assert.AreEqual(Vector2.zero, CreatureSteering.Bound(new Vector2(0f, float.PositiveInfinity)));
        }

        [Test]
        public void AWay_IsSentWhenItChanges_AndAStopAlwaysIs()
        {
            Assert.IsFalse(CreatureSteering.Differs(Vector2.up, Vector2.up));
            Assert.IsFalse(CreatureSteering.Differs(new Vector2(0.005f, 1f), Vector2.up));
            Assert.IsTrue(CreatureSteering.Differs(Vector2.right, Vector2.up));
            Assert.IsTrue(CreatureSteering.Differs(Vector2.zero, new Vector2(0.01f, 0f)));
            Assert.IsFalse(CreatureSteering.Differs(Vector2.zero, Vector2.zero));
        }

        [Test]
        public void ABite_TakesWhoeverIsNearestTheWayClicked()
        {
            List<NpcSeenTarget> near = new()
            {
                new NpcSeenTarget(1, new Vector3(1f, 0f, 0.6f)),
                new NpcSeenTarget(2, new Vector3(1f, 0f, 0f)),
                new NpcSeenTarget(3, new Vector3(-1f, 0f, 0f)),
            };

            Assert.AreEqual(2, CreatureSteering.PickBitten(Vector3.zero, Vector2.right, near));
            Assert.AreEqual(3, CreatureSteering.PickBitten(Vector3.zero, Vector2.left, near));
            Assert.AreEqual(-1, CreatureSteering.PickBitten(Vector3.zero, Vector2.down, near), "Nobody stands that way");
            Assert.AreEqual(-1, CreatureSteering.PickBitten(Vector3.zero, Vector2.down, new List<NpcSeenTarget>()));
        }

        [TestCase("carp", "carp")]
        [TestCase("Space Carp", "carp")]
        [TestCase("SPACECARP", "carp")]
        [TestCase("human", "human")]
        public void ABody_GoesByItsIdOrItsName(string typed, string expected)
        {
            Assert.IsTrue(EntityKinds.TryFind(typed, Kinds, out string id));
            Assert.AreEqual(expected, id);
        }

        [TestCase("carpet")]
        [TestCase("")]
        [TestCase(" ")]
        [TestCase(null)]
        public void AnUnknownBody_IsNone(string typed) => Assert.IsFalse(EntityKinds.TryFind(typed, Kinds, out _));

        [Test]
        public void EveryCreatureInTheCatalog_CanHoldAPlayer()
        {
            foreach (NpcCatalog.Entry entry in NpcCatalog.Instance.Entries)
            {
                AssertHoldsAPlayer(entry.Prefab);
                foreach (NpcActor variant in entry.Variants)
                {
                    AssertHoldsAPlayer(variant);
                }
            }
        }

        [Test]
        public void TheBorg_IsAServerMovedBody_OfItsOwnKind()
        {
            Assert.IsTrue(EntityKinds.TryFind("borg", out string id), "borg is a kind");
            Assert.IsTrue(NpcCatalog.Instance.TryGet(id, out NpcActor prefab));
            Assert.IsTrue(prefab.TryGetComponent(out BorgMind mind), "a borg's shell runs it with nobody in it");
            Assert.IsTrue(prefab.TryGetComponent(out BorgLook _));
            Assert.IsFalse(prefab.TryGetComponent(out CharacterController _), "no mover of its own on the client");
            Assert.IsFalse(new SerializedObject(prefab.GetComponent<NetworkTransform>()).FindProperty("_clientAuthoritative").boolValue,
                "the server moves it");
            Assert.IsNotNull(new SerializedObject(mind).FindProperty("_arm").objectReferenceValue, "it breaks into robot arms");

            Animator animator = prefab.GetComponentInChildren<Animator>();
            Assert.AreNotSame(prefab.gameObject, animator.gameObject, "the model and its Animator sit under the root, to glide");
            AnimatorController controller = (AnimatorController)animator.runtimeAnimatorController;
            Assert.IsNotNull(controller, "its Animator has its controller");
            string[] parameters = controller.parameters.Select(parameter => parameter.name).ToArray();
            CollectionAssert.IsSubsetOf(new[] { "Speed", "Power", "Dead", "Bite", "Hit" }, parameters);
            string[] states = controller.layers[0].stateMachine.states.Select(child => child.state.name).ToArray();
            CollectionAssert.AreEquivalent(new[] { "Off", "Idle", "Walk" }, states);
            Assert.IsTrue(controller.layers[0].stateMachine.states.All(child => child.state.motion != null), "every state plays a clip");
        }

        [Test]
        public void ASmallBodysBurst_IsSmaller_ButNeverNothing()
        {
            Assert.AreEqual(1f, GibRemains.Spread(1f), 0.0001f, "a person's burst is a person's");
            Assert.AreEqual(0.5f, GibRemains.Spread(0.25f), 0.0001f);
            Assert.AreEqual(1f, GibRemains.Spread(4f), 0.0001f, "nothing bursts bigger than a person");
            Assert.AreEqual(44, GibRemains.Scaled(44, 1f));
            Assert.AreEqual(5, GibRemains.Scaled(44, 0.1f));
            Assert.AreEqual(1, GibRemains.Scaled(44, 0.001f), "a mouse still throws something");
            Assert.AreEqual(0, GibRemains.Scaled(0, 1f));
        }

        private static void AssertHoldsAPlayer(NpcActor prefab)
        {
            Assert.IsTrue(prefab.TryGetComponent(out CreatureBody body), $"{prefab.name} has a CreatureBody (SS3D > NPC > Run All NPC Prefab Recipes)");
            Assert.IsNotNull(body.ViewPoint, $"{prefab.name} has an eye to hear and look from");
            CollectionAssert.Contains(prefab.NetworkObject.NetworkBehaviours, body, $"{prefab.name}'s NetworkObject lists it");
        }
    }
}
