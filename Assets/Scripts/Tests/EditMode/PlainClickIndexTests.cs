using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// <see cref="InteractionPipeline.PlainClickIndex"/> on a flashlight lying about, clicked with an empty hand. Just out
    /// of pickup reach the click does nothing rather than switch the light: before the reach was halved that click
    /// picked it up. The switch comes from <see cref="HandheldLight"/> and the pickup from <see cref="Item"/>, two
    /// targets on one object, which is what the pipeline has to look across. Built from the light's own switch entry and
    /// a bare hand, without a prefab; a C4's Arm is covered by <c>ExplosivesScenarios</c>.
    /// </summary>
    public class PlainClickIndexTests
    {
        private readonly List<GameObject> _roots = new();
        private Hand _hand;
        private HandheldLight _light;

        [SetUp]
        public void SetUp()
        {
            GameObject handsObject = Track(new GameObject("Hands"));
            Hands hands = handsObject.AddComponent<Hands>();
            GameObject handObject = new("Hand");
            handObject.transform.SetParent(handsObject.transform);
            AttachedContainer container = handObject.AddComponent<AttachedContainer>();
            container.Init(new Vector2Int(1, 1), null);
            _hand = handObject.AddComponent<Hand>();
            _hand.Container = container;
            _hand.HandsController = hands;
            hands.PlayerHands = new List<Hand> { _hand };
            // Reach is measured from the hand's origin, a serialized child on the body; the hand itself stands in here.
            typeof(Hand).GetField("_interactionOrigin", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_hand, handObject.transform);

            GameObject lightObject = Track(new GameObject("Flashlight"));
            lightObject.AddComponent<Item>();
            _light = lightObject.AddComponent<HandheldLight>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject root in _roots)
            {
                if (root != null)
                {
                    Object.DestroyImmediate(root);
                }
            }

            _roots.Clear();
        }

        [Test]
        public void FlashlightJustOutOfPickupReach_PlainClickDoesNothing()
        {
            // 1 m out: inside the hand's 1.5 m reach, outside the 0.75 m it picks things up at.
            InteractionEvent click = ClickAt(new Vector3(1f, 0f, 0f));

            Assert.AreEqual(-1, InteractionPipeline.PlainClickIndex(SwitchOnly(click), click),
                "a click just out of pickup reach does nothing rather than switch the light");
        }

        [Test]
        public void FlashlightInsidePickupReach_RuleLetsTheClickThrough()
        {
            // In the game Pick up is viable here and ranks first, so the click picks the light up. The list holds only the
            // switch, to show that the rule itself lets a click through once the item is within pickup reach.
            InteractionEvent click = ClickAt(new Vector3(0.5f, 0f, 0f));

            Assert.AreEqual(0, InteractionPipeline.PlainClickIndex(SwitchOnly(click), click));
        }

        private InteractionEvent ClickAt(Vector3 point)
        {
            _light.transform.position = point;
            // The light has no collider, so the reach check falls back to its Rigidbody's bounds, and in edit mode nothing
            // moves the Rigidbody with its transform: without this it stays at the origin, inside every reach.
            Physics.SyncTransforms();
            return new InteractionEvent(_hand, _light, point, Vector3.up);
        }

        /// <summary>The viable list a click on the light would get if only its switch were left: the light's own entry.</summary>
        private List<InteractionEntry> SwitchOnly(InteractionEvent click)
        {
            IInteraction toggle = _light.CreateTargetInteractions(click)[0];
            Assert.IsInstanceOf<ToggleInteraction>(toggle);
            Assert.Less(toggle.Priority, PickupInteraction.PickupPriority, "the light's switch ranks below picking it up");
            return new List<InteractionEntry> { new(_light, toggle) };
        }

        private GameObject Track(GameObject root)
        {
            _roots.Add(root);
            return root;
        }
    }
}
