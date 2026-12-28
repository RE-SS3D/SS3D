using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Electricity;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Screens;
using SS3D.Systems.Selection;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using MouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;

namespace SS3D.Tests
{
    // Guards: a ballistic round through a fixture's bulb breaks it and kills the light, and the bulb can be taken out and replaced by hand · Not cheaper because: the shot runs the server fire path against the live fixture's glass, and the light's lit mode comes from the room's APC and area lighting
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class LightBulbScenarios : ScenarioFixture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private Vector2 _cursorAt;

        [UnityTest]
        public IEnumerator ShotBulb_GoesDark_ThenIsReplacedByHand()
        {
            LightFixtureBulb bulb = Object.FindObjectsByType<LightFixtureBulb>(FindObjectsSortMode.None).FirstOrDefault();
            Assert.IsNotNull(bulb, "The test room has a light fixture");
            LightPower power = bulb.GetComponent<LightPower>();
            ChangesRoom = true;
            yield return WaitFor(() => power.Visual != LightPower.FixtureVisual.Off, "the room's APC lights the fixture", 10f);

            Assert.IsTrue(bulb.TryGetGlassBounds(out Bounds glass));
            Vector3 facing = bulb.transform.forward;
            Vector3 stand = bulb.transform.position + (facing * 2.5f);
            Teleport(Body, new Vector3(stand.x, Body.transform.position.y, stand.z));
            Body.transform.rotation = Quaternion.LookRotation(-facing);
            yield return Hold(0.4f);
            Physics.SyncTransforms();

            EmptyHands(Body);
            Hands hands = Body.GetComponent<Hands>();
            Hand hand = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            hands.ServerSelectHand(hand);
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Assert.IsTrue(hand.Container.AddItem(items.SpawnItem(Items.M4, Body.transform.position, Quaternion.identity)), "The rifle goes in the hand");
            // The accuracy cone is random; a couple of rounds at two metres are plenty to hit 15 cm of glass.
            for (int shot = 0; shot < 3 && bulb.State == LightBulbState.Intact; shot++)
            {
                yield return Fire(glass.center);
            }

            Assert.AreEqual(LightBulbState.Broken, bulb.State, "The round breaks the bulb");
            yield return WaitFor(() => power.Visual == LightPower.FixtureVisual.Off, "a broken bulb gives no light");
            Assert.IsFalse(bulb.TryGetGlassBounds(out _), "Broken glass can't be shot again");

            EmptyHands(Body);
            yield return Hold(0.2f);
            Teleport(Body, new Vector3(bulb.transform.position.x + (facing.x * 0.8f), Body.transform.position.y,
                bulb.transform.position.z + (facing.z * 0.8f)));
            yield return Hold(0.4f);
            Physics.SyncTransforms();

            RemoveLightBulbInteraction remove = new();
            InteractionEvent take = new(hand, bulb);
            Assert.IsTrue(remove.CanInteract(take), "An empty hand can take the broken bulb out");
            remove.Start(take, null);
            Assert.AreEqual(LightBulbState.Empty, bulb.State);
            Assert.IsTrue(hand.ItemInHand != null && hand.ItemInHand.GetComponent<LightBulbItem>().IsBroken,
                "The broken bulb comes out into the hand");

            // Let the hand's add reach the client before the item goes; despawning in the same tick sends it as a prefab.
            yield return Hold(0.2f);
            EmptyHands(Body);
            yield return Hold(0.2f);
            Item spare = items.SpawnItem(SpareFor(bulb), Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(spare), "A spare goes in the hand");
            yield return Hold(0.2f);
            IInteractionSource tool = hand.GetActiveTool();
            InsertLightBulbInteraction insert = new();
            InteractionEvent fit = new(tool, bulb);
            Assert.IsTrue(insert.CanInteract(fit), "A spare of the right kind fits the empty socket");
            insert.Start(fit, null);
            Assert.AreEqual(LightBulbState.Intact, bulb.State);
            yield return WaitFor(() => power.Visual != LightPower.FixtureVisual.Off, "the new bulb lights");
            yield return WaitFor(() => hand.IsEmpty(), "the spare is used up");

            // Shot again and replaced straight away: the broken glass drops out onto the floor.
            Assert.IsTrue(bulb.ServerBreak());
            int brokenOnFloor = CountLooseBroken();
            spare = items.SpawnItem(SpareFor(bulb), Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(spare));
            yield return Hold(0.2f);
            fit = new InteractionEvent(hand.GetActiveTool(), bulb);
            Assert.AreEqual(bulb.Kind == LightBulbKind.Tube ? "Replace light tube" : "Replace light bulb", insert.GetName(fit));
            insert.Start(fit, null);
            Assert.AreEqual(LightBulbState.Intact, bulb.State);
            yield return WaitFor(() => CountLooseBroken() == brokenOnFloor + 1, "the swapped-out broken bulb drops");
        }

        [UnityTest]
        public IEnumerator LightReplacer_UpClose_PutsALightIn()
        {
            ChangesRoom = true;
            yield return WithMouse(ReplaceUpClose);
        }

        [UnityTest]
        public IEnumerator LightReplacer_ClickedWithALightBox_IsRefilled()
        {
            ChangesRoom = true;
            yield return WithMouse(Refill);
        }

        [UnityTest]
        public IEnumerator LightReplacer_FedAStackOfGlass_TakesOneSheet()
        {
            ChangesRoom = true;
            LightReplacer replacer = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.LightReplacer,
                Body.transform.position + (Body.transform.forward * 0.8f) + (Vector3.up * 0.3f), Quaternion.identity).GetComponent<LightReplacer>();
            Item glass = PutInHand(Items.GlassSheet);
            glass.SetStackCount(2);
            yield return Hold(0.2f);

            Assert.IsTrue(replacer.ServerLoad(glass, null));
            Assert.AreEqual(LightReplacerRules.StartingLights + LightReplacerRules.LightsPerSheet, replacer.Lights, "One sheet makes five lights");
            yield return Hold(0.3f);
            Assert.IsTrue(glass != null && Body.GetComponent<Hands>().SelectedHand.ItemInHand == glass, "The rest of the stack stays in the hand");
            Assert.AreEqual(1, glass.StackCount);

            Assert.IsTrue(replacer.ServerLoad(glass, null));
            Assert.AreEqual(LightReplacerRules.MaxLights, replacer.Lights);
            yield return WaitFor(() => glass == null || !glass.IsSpawned, "the last sheet is used up", 3f);
        }

        private IEnumerator ReplaceUpClose(Mouse cursor)
        {
            Camera camera = SubSystems.Get<CameraSubSystem>().PlayerCamera.GetComponent<Camera>();
            LightFixtureBulb bulb = Object.FindObjectsByType<LightFixtureBulb>(FindObjectsSortMode.None)
                .OrderBy(fixture => Vector3.Dot(fixture.transform.forward, camera.transform.forward)).First();
            Vector3 stand = bulb.transform.position + (bulb.transform.forward * 4f);
            Teleport(Body, new Vector3(stand.x, Body.transform.position.y, stand.z));
            LightReplacer replacer = PutInHand(Items.LightReplacer).GetComponent<LightReplacer>();
            Assert.IsTrue(bulb.ServerBreak());
            yield return Hold(0.5f);

            // Across the room, neither a click nor an aimed one does anything.
            yield return Point(cursor, camera, bulb, false);
            yield return Click(cursor, _cursorAt, false);
            yield return Hold(0.4f);
            Assert.AreEqual(LightBulbState.Broken, bulb.State, "It reaches no further than a hand");
            yield return Point(cursor, camera, bulb, true);
            InteractionController controller = Body.GetComponent<InteractionController>();
            yield return WaitFor(() => controller.IsAimingTool, "holding the right button aims it", 3f);
            yield return PointUntil(cursor, camera, bulb, InteractionOutlineView.OutlineState.AimRefused, "one out of reach shows red");
            yield return Click(cursor, _cursorAt, true);
            yield return Hold(0.4f);
            Assert.AreEqual(LightBulbState.Broken, bulb.State, "nor aimed");
            SendMouse(cursor, _cursorAt, false, false);

            // Up close, a plain click does it.
            stand = bulb.transform.position + (bulb.transform.forward * 0.9f) + (bulb.transform.right * 0.6f);
            Teleport(Body, new Vector3(stand.x, Body.transform.position.y, stand.z));
            yield return Hold(0.8f);
            yield return Point(cursor, camera, bulb, false);
            yield return Click(cursor, _cursorAt, false);
            yield return WaitFor(() => bulb.IsIntact, "a click up close puts a light in", 3f);
            Assert.AreEqual(1, replacer.Fragments, "the broken one goes in as a fragment");

            Assert.IsTrue(bulb.ServerBreak());
            yield return Point(cursor, camera, bulb, true);
            yield return PointUntil(cursor, camera, bulb, InteractionOutlineView.OutlineState.AimReady, "a broken light shows green");
            yield return Point(cursor, camera, bulb, true);
            int lights = replacer.Lights;
            yield return Click(cursor, _cursorAt, true);
            yield return WaitFor(() => bulb.IsIntact, "an aimed click does too", 3f);
            Assert.AreEqual(lights - 1, replacer.Lights);

            yield return PointUntil(cursor, camera, bulb, InteractionOutlineView.OutlineState.AimRefused, "a whole light shows red");
            yield return Point(cursor, camera, bulb, true);
            yield return Click(cursor, _cursorAt, true);
            yield return Hold(0.4f);
            Assert.AreEqual(lights - 1, replacer.Lights, "a whole light takes no other");
            SendMouse(cursor, _cursorAt, false, false);
            yield return WaitFor(() => OutlineOf(bulb) != InteractionOutlineView.OutlineState.AimRefused, "lowered, it marks nothing", 3f);

            // Two broken ones are in it by now: two more make a light.
            for (int broken = 0; broken < 2; broken++)
            {
                Assert.IsTrue(bulb.ServerBreak());
                Assert.IsTrue(replacer.ServerReplace(bulb, null));
            }

            Assert.AreEqual(0, replacer.Fragments);
            Assert.AreEqual(lights - 2, replacer.Lights, "three given, one made of the four broken");
        }

        private IEnumerator Refill(Mouse cursor)
        {
            Camera camera = SubSystems.Get<CameraSubSystem>().PlayerCamera.GetComponent<Camera>();
            // Far enough out for the camera, behind and above, to see it over the body's head.
            LightReplacer replacer = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.LightReplacer,
                Body.transform.position + (Body.transform.forward * 1.1f) + (Vector3.up * 0.3f), Quaternion.identity).GetComponent<LightReplacer>();
            Item box = PutInHand(Items.LightBoxMixed);
            AttachedContainer inside = box.GetComponentsInChildren<AttachedContainer>(true).First(container => container.HasUi);
            yield return Hold(1f);
            int packed = inside.Items.Count();
            yield return Point(cursor, camera, replacer, false);
            yield return Click(cursor, _cursorAt, false);
            yield return WaitFor(() => replacer.Lights == LightReplacerRules.MaxLights, "the box's lights fill it", 3f);
            Assert.IsTrue(box != null && Body.GetComponent<Hands>().SelectedHand.ItemInHand == box, "The box stays in the hand");
            yield return WaitFor(() => inside.Items.Count() == packed - (LightReplacerRules.MaxLights - LightReplacerRules.StartingLights),
                "the lights that didn't fit stay in the box", 3f);
        }

        private Item PutInHand(string id)
        {
            EmptyHands(Body);
            Hands hands = Body.GetComponent<Hands>();
            Hand hand = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            hands.ServerSelectHand(hand);
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(id, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(item), id + " goes in the hand");
            return item;
        }

        private static InteractionOutlineView.OutlineState OutlineOf(LightFixtureBulb bulb)
        {
            InteractionOutlineView view = bulb.GetComponentInChildren<InteractionOutlineView>();
            return view == null ? InteractionOutlineView.OutlineState.Hidden
                : (InteractionOutlineView.OutlineState)typeof(InteractionOutlineView).GetField("_currentState", Private).GetValue(view);
        }

        /// <summary>
        /// Moves the cursor over what shows of <paramref name="target"/>, a spot at a time, until the pick, which trails it by
        /// a few frames, is on it. The spot is kept in <see cref="_cursorAt"/>.
        /// </summary>
        private IEnumerator Point(Mouse cursor, Camera camera, Component target, bool aim)
        {
            SelectionSubSystem selection = SubSystems.Get<SelectionSubSystem>();
            Selectable hovered = null;
            for (int spot = 0; spot < 25; spot++)
            {
                Bounds bounds = target.GetComponentsInChildren<MeshRenderer>().First(mesh => mesh.enabled).bounds;
                Vector3 across = Vector3.ProjectOnPlane(bounds.size, camera.transform.forward) * 0.4f;
                // From the middle outwards.
                float step = ((spot + 1) / 2) / 12f * (spot % 2 == 0 ? 1f : -1f);
                _cursorAt = camera.WorldToScreenPoint(bounds.center + (across * step));
                for (int frame = 0; frame < 8; frame++)
                {
                    SendMouse(cursor, _cursorAt, false, aim);
                    yield return null;
                    hovered = selection.GetCurrentSelectable();
                    if (hovered != null && (hovered.transform.IsChildOf(target.transform) || target.transform.IsChildOf(hovered.transform)))
                    {
                        yield break;
                    }
                }
            }

            Assert.Fail($"The cursor never got on {target.name}: last at {_cursorAt}, over {(hovered != null ? hovered.name : "nothing")}; it is at "
                + $"{target.transform.position}, the body {Body.transform.position}, the camera {camera.transform.position} {camera.pixelRect}");
        }

        /// <summary>Keeps an aimed cursor on <paramref name="bulb"/>, as the camera moves with the aim, until its outline is <paramref name="state"/>.</summary>
        private IEnumerator PointUntil(Mouse cursor, Camera camera, LightFixtureBulb bulb, InteractionOutlineView.OutlineState state, string what)
        {
            float until = Time.realtimeSinceStartup + 4f;
            while (OutlineOf(bulb) != state)
            {
                Vector3 shoulder = Body.GetComponent<Hands>().SelectedHand.ReachOrigin;
                Assert.Less(Time.realtimeSinceStartup, until, $"{what}: outlined {OutlineOf(bulb)}, hints {HoverHints.Enabled}, bulb {bulb.State}, aiming "
                    + $"{Body.GetComponent<InteractionController>().IsAimingTool}, {Vector3.Distance(shoulder, bulb.FrontPoint)} m off, clear "
                    + SS3D.Interactions.Extensions.InteractionExtensions.IsReachUnobstructed(shoulder, bulb.FrontPoint, bulb));
                yield return Point(cursor, camera, bulb, true);
                yield return null;
            }
        }

        private static IEnumerator Click(Mouse cursor, Vector2 at, bool aim)
        {
            SendMouse(cursor, at, true, aim);
            yield return null;
            SendMouse(cursor, at, false, aim);
        }

        private static void SendMouse(Mouse device, Vector2 at, bool left, bool right)
        {
            MouseState state = new() { position = at };
            state = left ? state.WithButton(MouseButton.Left) : state;
            InputSystem.QueueStateEvent(device, right ? state.WithButton(MouseButton.Right) : state);
            InputSystem.Update();
            device.MakeCurrent();
        }

        /// <summary>
        /// Runs <paramref name="scenario"/> with a mouse of its own; its clicks go through the real pick, a render pass. The pick
        /// skips the world under the HUD, whose message column covers the middle of CI's 640x480 view, so the HUD is hidden.
        /// </summary>
        private static IEnumerator WithMouse(System.Func<Mouse, IEnumerator> scenario)
        {
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Mouse cursor = InputSystem.AddDevice<Mouse>("LightBulbScenarioMouse");
            System.IDisposable rendering = BatchModeCameraDriver.Render();
            VisualElement hud = SubSystems.TryGet(out UiShellSubSystem shell) && shell.TryGetLayer(UiLayer.Hud, out VisualElement layer) ? layer : null;
            StyleEnum<DisplayStyle> hudDisplay = hud?.style.display ?? default;
            try
            {
                if (hud != null)
                {
                    hud.style.display = DisplayStyle.None;
                }

                yield return scenario(cursor);
            }
            finally
            {
                if (hud != null)
                {
                    hud.style.display = hudDisplay;
                }

                rendering.Dispose();
                InputSystem.RemoveDevice(cursor);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
        }

        private static string SpareFor(LightFixtureBulb bulb) =>
            ((SS3D.Data.AssetDatabases.ObjectAssetReference)typeof(LightFixtureBulb).GetField("_intactItem", Private).GetValue(bulb)).Id;

        private static int CountLooseBroken() => Object.FindObjectsByType<LightBulbItem>(FindObjectsSortMode.None)
            .Count(item => item.IsBroken && !item.GetComponent<Item>().IsInContainer());

        /// <summary>
        /// Harm intent with the gun aimed (Ranged: an unaimed gun swings), an aim point at <paramref name="target"/> (the server fires
        /// from the eye), and the server fire path the trigger reaches.
        /// </summary>
        private IEnumerator Fire(Vector3 target)
        {
            InteractionController controller = Body.GetComponent<InteractionController>();
            if (controller.CurrentIntent != IntentType.Harm)
            {
                controller.RequestToggleIntent();
            }
            Body.GetComponent<HumanoidBodyStateMachine>().CmdSetCombatMode(HumanoidCombatMode.Ranged);

            CombatInteractionNetwork combat = Body.GetComponent<CombatInteractionNetwork>();
            typeof(CombatInteractionNetwork).GetField("_meleeAimPoint", Private).SetValue(combat, SS3D.Systems.Shuttles.GridPoint.At(target));
            typeof(CombatInteractionNetwork).GetField("_hasMeleeAimRay", Private).SetValue(combat, true);
            typeof(CombatInteractionNetwork).GetMethod("CmdRunRangedFire", Private).Invoke(combat, null);
            yield return Hold(0.6f);
        }
    }
}
