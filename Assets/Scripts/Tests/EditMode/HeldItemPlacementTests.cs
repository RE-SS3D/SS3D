using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// A held item's grip point (its <c>AttachmentPoint</c>, the hold gizmo in Prefab mode) lands exactly on the
    /// hand's grip socket, position and axes, as an item's hold empty meets the hold bone in Eiko's Modeler's Kit
    /// (<see cref="ContainerItemDisplay.PlaceAtDisplay"/>). The left hand uses <c>AttachmentPointAlt</c> when set,
    /// else the <c>AttachmentPoint</c> mirrored across the item's X.
    /// </summary>
    public class HeldItemPlacementTests
    {
        private const string ItemsFolder = "Assets/Content/WorldObjects/Items";

        private static IEnumerable<GameObject> ItemPrefabs() => AssetDatabase.FindAssets("t:Prefab", new[] { ItemsFolder })
            .Select(guid => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(prefab => prefab != null && prefab.GetComponent<Item>() != null && prefab.GetComponent<Item>().AttachmentPoint != null);

        [TestCase(false)]
        [TestCase(true)]
        public void EveryItem_GripPointLandsOnTheSocket(bool leftHand)
        {
            GameObject hand = new("hand") { hideFlags = HideFlags.DontSave };
            try
            {
                hand.transform.SetPositionAndRotation(new Vector3(0.4f, 1.1f, -0.2f), Quaternion.Euler(35f, -120f, 70f));
                Transform socket = new GameObject("hold").transform;
                socket.SetParent(hand.transform, false);
                socket.SetLocalPositionAndRotation(new Vector3(0.006f, 0.083f, -0.015f), Quaternion.Euler(-80f, 15f, 95f));

                int checkedItems = 0;
                foreach (GameObject prefab in ItemPrefabs())
                {
                    Item item = Object.Instantiate(prefab).GetComponent<Item>();
                    item.gameObject.hideFlags = HideFlags.DontSave;
                    try
                    {
                        bool ownLeftGrip = item.AttachmentPointAlt != null && item.AttachmentPointAlt != item.AttachmentPoint;
                        Transform grip = leftHand && ownLeftGrip ? item.AttachmentPointAlt : item.AttachmentPoint;
                        Transform root = item.transform;
                        Vector3 point = root.InverseTransformPoint(grip.position);
                        Quaternion axes = Quaternion.Inverse(root.rotation) * grip.rotation;
                        if (leftHand && !ownLeftGrip)
                        {
                            // The right grip mirrored across the item's X.
                            point.x = -point.x;
                            axes = new Quaternion(axes.x, -axes.y, -axes.z, axes.w);
                            if (item.MirrorGripAcrossZ)
                            {
                                // Across Z instead: the same, turned half round the item's up.
                                Quaternion half = Quaternion.AngleAxis(180f, Vector3.up);
                                point = half * point;
                                axes = half * axes;
                            }
                        }

                        ContainerItemDisplay.PlaceAtDisplay(item, socket, leftHand);
                        Assert.Less((root.TransformPoint(point) - socket.position).magnitude, 1e-4f, prefab.name + ": grip point on the socket");
                        Assert.Less(Quaternion.Angle(root.rotation * axes, socket.rotation), 0.05f, prefab.name + ": grip axes on the socket's");
                        checkedItems++;
                    }
                    finally
                    {
                        Transform pivot = item.transform.parent;
                        Object.DestroyImmediate(item.gameObject);
                        if (pivot != null && pivot != socket)
                        {
                            Object.DestroyImmediate(pivot.gameObject);
                        }
                    }
                }

                Assert.Greater(checkedItems, 50, "item prefabs with a grip point were checked");
            }
            finally
            {
                Object.DestroyImmediate(hand);
            }
        }

        [TestCase("M4")]
        [TestCase("M16A1")]
        [TestCase("C20R")]
        [TestCase("DoubleBarrelShotgun")]
        [TestCase("LaserRifle")]
        [TestCase("IonRifle")]
        [TestCase("Flamethrower")]
        [TestCase("SecurityPistol")]
        [TestCase("Stechkin")]
        [TestCase("Taser")]
        public void Gun_BarrelFollowsTheGrip(string name) =>
            AssertBarrelFollowsTheGrip(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Items/Weapons/" + name + ".prefab"));

        /// <summary>
        /// The ID slot isn't a hand: it hangs each item by its <c>WornPoint</c>, so a card or PDA hangs on the right
        /// hip with its face away from the body (the slot's +X) and its top up (+Y), whatever its hand grip. A PDA's
        /// face and top are its +Z and +Y, a card's +Y and +Z.
        /// </summary>
        [TestCase("Identification/IDCard", false)]
        [TestCase("Identification/SecurityIDCard", false)]
        [TestCase("Identification/PDA", true)]
        [TestCase("Identification/SecurityPDA", true)]
        [TestCase("Identification/CaptainPDA", true)]
        [TestCase("Identification/ClownPDA", true)]
        [TestCase("Identification/LibrarianPDA", true)]
        [TestCase("Identification/ClearPDA", true)]
        public void IdSlotItem_HangsByItsWornPoint(string name, bool isPda)
        {
            GameObject torso = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanBodyParts/HumanTorso.prefab");
            ContainerItemDisplay slot = torso.GetComponentsInChildren<ContainerItemDisplay>(true).Single();
            Assert.AreEqual("WornPoint", slot.ItemPoint, "the ID slot hangs items by their WornPoint");
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Items/Functional/Generic/" + name + ".prefab");
            Transform point = prefab.transform.Find(slot.ItemPoint);
            Assert.IsNotNull(point, prefab.name + " has a WornPoint");
            Quaternion inSlot = Quaternion.Inverse(Quaternion.Inverse(prefab.transform.rotation) * point.rotation);
            Vector3 face = isPda ? Vector3.forward : Vector3.up;
            Vector3 top = isPda ? Vector3.up : Vector3.forward;
            Assert.Less(Vector3.Angle(inSlot * face, Vector3.right), 15f, prefab.name + " faces away from the body");
            Assert.Less(Vector3.Angle(inSlot * top, Vector3.up), 15f, prefab.name + " hangs with its top up");
        }

        /// <summary>
        /// A gun in the hand: its barrel runs out the knuckles (the hold gizmo's F, toward the trigger), tilted toward
        /// the thumb by no more than its grip's slant and at most a few degrees sideways, and its top is toward the thumb (U).
        /// The grips saved by hand in the Item holds mode (owner, 2026-12-05) sit up to about 3 degrees off square, so the
        /// side turn and the roll may be up to <see cref="HandTunedTurn"/>.
        /// </summary>
        internal static void AssertBarrelFollowsTheGrip(GameObject prefab)
        {
            Item item = prefab.GetComponent<Item>();
            Transform muzzle = prefab.GetComponent<SS3D.Systems.Combat.Interactions.RangedWeaponItemExtension>().Muzzle;
            Quaternion barrel = Quaternion.Inverse(item.AttachmentPoint.rotation) * muzzle.rotation;
            Vector3 forward = barrel * Vector3.forward;
            Vector3 up = barrel * Vector3.up;
            Assert.Less(Vector3.Angle(forward, Vector3.left), 25f, prefab.name + ": the barrel runs out the knuckles (F)");
            Assert.Less(Mathf.Abs(forward.y), HandTunedTurn, prefab.name + ": the barrel is not turned to the side");
            Assert.Greater(forward.z, -0.01f, prefab.name + ": a slanted grip tilts the barrel toward the thumb, not away");
            Assert.Less(Vector3.Angle(up, Vector3.forward), 25f, prefab.name + ": the gun's top is toward the thumb (U)");
            Assert.Less(Mathf.Abs(up.y), HandTunedTurn, prefab.name + ": the gun is not rolled in the hand");
        }

        /// <summary>About 6 degrees, as a sine: a hand-tuned grip's side turn or roll.</summary>
        private const float HandTunedTurn = 0.1f;
    }
}
