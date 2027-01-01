using System.Linq;
using NUnit.Framework;
using SS3D.Hacks;
using SS3D.Systems.Inventory.Containers;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Guards TECH_DEBT.md §1.1 "enforcement is convention only" — catches drift that hand-editing
    /// Human.prefab's YAML would otherwise let through silently. See
    /// Documents/architecture/systems/entities-prefab-recipes.md § Tests.
    /// </summary>
    public class HumanPrefabIntegrityTests
    {
        private const string HumanPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const string TestHumanPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/TestHuman.prefab";

        [TestCase(HumanPrefabPath)]
        [TestCase(TestHumanPrefabPath)]
        public void Prefab_HasNoMissingScripts(string prefabPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.IsNotNull(prefab, $"Could not load prefab at {prefabPath}");

            // A missing-script component surfaces as a Unity "fake null" MonoBehaviour reference.
            int missingCount = prefab.GetComponentsInChildren<MonoBehaviour>(true).Count(behaviour => behaviour == null);

            Assert.AreEqual(0, missingCount, $"{prefabPath} has {missingCount} component(s) with a missing script.");
        }

        [Test]
        public void HumanPrefab_HasNoDevOnlyHackComponents()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.IsNotNull(prefab, $"Could not load prefab at {HumanPrefabPath}");

            int hacks = prefab.GetComponentsInChildren<MonoBehaviour>(true).Count(b => b != null && b.GetType().Assembly.GetName().Name == "SS3D.Hacks");

            Assert.AreEqual(0, hacks, "Human.prefab must not ship SS3D.Hacks debug components to players.");
        }

        [Test]
        public void HumanPrefab_HasRagdollPresentationAuthority()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.IsNotNull(prefab, $"Could not load prefab at {HumanPrefabPath}");

            Assert.IsTrue(
                prefab.TryGetComponent(out SS3D.Systems.Entities.Humanoid.Ragdoll _),
                "Human.prefab must keep Ragdoll as the body presentation authority.");
        }

        [TestCase("Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanBodyParts/HumanHead.prefab")]
        [TestCase("Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanBodyParts/HumanTorso.prefab")]
        public void BodyPart_HasNoRootContainerInteractive(string prefabPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.IsNotNull(prefab, $"Could not load prefab at {prefabPath}");

            Assert.IsFalse(
                prefab.TryGetComponent(out ContainerInteractive _),
                $"{prefabPath} root must not expose a world ContainerInteractive (combat/examine targeting clarity).");
        }

        /// <summary>Hair saved with its Hat and Mask shapes on sits squashed on a bare head. BuiltInHairPrefabSetup turns them off.</summary>
        [TestCase(HumanPrefabPath)]
        [TestCase(TestHumanPrefabPath)]
        public void Prefab_BuiltInHairHasEveryShapeOff(string prefabPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            SkinnedMeshRenderer[] styles = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(renderer => renderer.transform.parent != null && renderer.transform.parent.name == "03 Hair").ToArray();
            Assert.That(styles.Select(style => style.name), Does.Contain("Hair"));

            foreach (SkinnedMeshRenderer style in styles)
            {
                for (int i = 0; i < style.sharedMesh.blendShapeCount; i++)
                {
                    Assert.AreEqual(0f, style.GetBlendShapeWeight(i), $"{style.name}: {style.sharedMesh.GetBlendShapeName(i)}");
                }
            }
        }

        [Test]
        public void HumanPrefab_HandsAreWiredLeftThenRight()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.IsNotNull(prefab, $"Could not load prefab at {HumanPrefabPath}");

            Assert.IsTrue(prefab.TryGetComponent(out Hands hands), "Human.prefab must have a Hands component.");
            Assert.IsNotNull(hands.PlayerHands, "Hands.PlayerHands must not be null.");
            Assert.AreEqual(2, hands.PlayerHands.Count, "Hands.PlayerHands must reference exactly one Left and one Right hand.");
            Assert.IsNotNull(hands.PlayerHands[0], "Hands.PlayerHands[0] must not be a dangling reference.");
            Assert.IsNotNull(hands.PlayerHands[1], "Hands.PlayerHands[1] must not be a dangling reference.");

            // Hands.OnStartServer selects PlayerHands.FirstOrDefault() as the initial active hand —
            // order matters, not just membership. See HandsPrefabSetup remarks.
            Assert.AreEqual(HandSide.Left, hands.PlayerHands[0].Side, "Hands.PlayerHands[0] must be the Left hand (initial active hand).");
            Assert.AreEqual(HandSide.Right, hands.PlayerHands[1].Side, "Hands.PlayerHands[1] must be the Right hand.");
        }

        [Test]
        public void HumanPrefab_IdSlotHangsFromADanglingHold()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.IsNotNull(prefab, $"Could not load prefab at {HumanPrefabPath}");

            ContainerItemDisplay slot = prefab.GetComponentsInChildren<ContainerItemDisplay>(true).Single(d => d.ItemPoint == "WornPoint");
            Transform hold = slot.attachedContainer.Displays[0];
            Assert.AreEqual("IDHold", hold.name, "The ID slot shows its item on the right hip's IDHold.");
            Assert.IsNotNull(hold.GetComponent<DanglingHold>(), "IDHold must swing its PDA or card (Run All Human Prefab Recipes).");
        }

        [Test]
        public void HumanPrefab_HasCombatInteractionNetworkBesideController()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.IsNotNull(prefab, $"Could not load prefab at {HumanPrefabPath}");

            Assert.IsTrue(
                prefab.TryGetComponent(out SS3D.Systems.Interactions.InteractionController _),
                "Human.prefab must keep InteractionController.");
            Assert.IsTrue(
                prefab.TryGetComponent(out SS3D.Systems.Combat.CombatInteractionNetwork _),
                "Human.prefab must have CombatInteractionNetwork (Harm primary RPCs).");
        }

        // A rebake of the body part items switches the body's meshes off in the part prefabs and puts their look back.
        [TestCase(HumanPrefabPath)]
        [TestCase(TestHumanPrefabPath)]
        public void Prefab_DrawsItsOwnBodyParts(string prefabPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.IsNotNull(prefab, $"Could not load prefab at {prefabPath}");

            Assert.IsEmpty(prefab.GetComponentsInChildren<SS3D.Systems.Health.BodyPartLook>(true),
                $"{prefabPath}: only a loose part carries BodyPartLook (Run All Human Prefab Recipes).");
            string[] hidden = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(skin => !skin.enabled && AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(skin))
                    .Contains("/HumanBodyParts/"))
                .Select(skin => skin.name).ToArray();
            Assert.IsEmpty(hidden, $"{prefabPath} must draw its own body parts (Run All Human Prefab Recipes).");
        }

        // M15: bodies are dragged through BodyDraggable on the root, added by BodyDraggablePrefabSetup (never a hand edit)
        [Test]
        public void HumanPrefab_CanBeDragged_AndItsNetworkObjectListsTheDrag()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.IsNotNull(prefab, $"Could not load prefab at {HumanPrefabPath}");

            Assert.IsTrue(prefab.TryGetComponent(out SS3D.Systems.Entities.Humanoid.BodyDraggable drag),
                "Human.prefab must have BodyDraggable on its root (Run All Human Prefab Recipes).");
            // FishNet 4 lists a NetworkObject's behaviours at runtime: those on its own object always count.
            Assert.AreSame(prefab.GetComponent<FishNet.Object.NetworkObject>(), drag.GetComponentInParent<FishNet.Object.NetworkObject>(true),
                "BodyDraggable must sit on the root NetworkObject.");
        }

        [Test]
        public void HumanPrefab_CanFallByChoice_AndItsNetworkObjectListsTheAction()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.IsNotNull(prefab, $"Could not load prefab at {HumanPrefabPath}");

            Assert.IsTrue(prefab.TryGetComponent(out SS3D.Systems.Entities.Humanoid.FallDownAction action),
                "Human.prefab must have FallDownAction on its root (Run All Human Prefab Recipes).");
            CollectionAssert.Contains(prefab.GetComponent<FishNet.Object.NetworkObject>().NetworkBehaviours, action,
                "The root NetworkObject must list FallDownAction (FallDownActionPrefabSetup).");
        }

        [Test]
        public void HumanPrefab_CanBeHandcuffed_AndItsNetworkObjectListsTheRestraint()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.IsNotNull(prefab, $"Could not load prefab at {HumanPrefabPath}");

            Assert.IsTrue(prefab.TryGetComponent(out SS3D.Systems.Inventory.Restraints.BodyRestraint restraint),
                "Human.prefab must have BodyRestraint on its root (Run All Human Prefab Recipes).");
            CollectionAssert.Contains(prefab.GetComponent<FishNet.Object.NetworkObject>().NetworkBehaviours, restraint,
                "The root NetworkObject must list BodyRestraint (BodyRestraintPrefabSetup).");
            SerializedObject look = new(restraint);
            foreach (string field in new[] { "_leftCuff", "_rightCuff", "_cuffMaterial" })
            {
                Assert.IsNotNull(look.FindProperty(field).objectReferenceValue, $"BodyRestraint.{field}");
            }
        }

        [Test]
        public void HumanPrefab_HasOneInteractionTarget()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.AreEqual(1, prefab.GetComponents<SS3D.Interactions.Interfaces.IInteractionTarget>().Length,
                "A hand's and a tool's verbs are offered once per target, so a second one doubles Search, Hug and every treatment. "
                + "Offer the new verbs through BodyDraggable.CreateTargetInteractions, as BodyRestraint does.");
        }
    }
}
