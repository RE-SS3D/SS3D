#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Interactions;
using SS3D.Systems.Interactions.UI;
using SS3D.Systems.Inventory.Items;
using SS3D.Tests.Recording;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SS3D.Tests.Recordings
{
    /// <summary>Taking some of a stack from its right-click menu (inventory-storage.md §5).</summary>
    public sealed class SplitStackRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2.
        private static readonly Vector3 Mark = new(8f, 0f, -7f);
        private static readonly Shot[] Angles = { Shot.GameView, new("Side", 75f, 22f, 2.6f, 0.4f), new("Front", 35f, 24f, 2.7f, 0.4f) };

        private Item _stack;

        protected override void Script()
        {
            Scene("Half a stack off the floor", Mark, OnTheFloor, () => Take("Take half", "Half goes to your hand, half stays"), Angles);
            Scene("Five from the stack in hand", Mark, InHand, () => Take("Take 5", "Five go to your other hand"), Angles);
        }

        private IEnumerator OnTheFloor()
        {
            yield return SetIntent(IntentType.Help);
            UseRightHand();
            _stack = OnFloor(Items.SteelSheet, 0.75f);
            _stack.SetStackCount(20);
        }

        private IEnumerator InHand()
        {
            yield return SetIntent(IntentType.Help);
            _stack = Give(Items.SteelSheet);
            _stack.SetStackCount(20);
        }

        private IEnumerator Take(string amount, string result)
        {
            Player.Aim = () => _stack.transform.position;
            yield return Hold(0.5f);
            Say("Hold right-click on a stack of 20 and let go on Split");
            Player.HoldRightButton(true);
            RadialInteractionSubSystem menu = SubSystems.Get<RadialInteractionSubSystem>();
            yield return WaitFor(() => menu.IsOpen, "the menu opens", 2f);
            Vector2 opened = Mouse.current.position.ReadValue();
            yield return Hold(0.4f);
            PointAt(menu, opened, "Split");
            yield return Hold(0.5f);
            Player.HoldRightButton(false);
            yield return WaitFor(() => menu.NavigationDepth > 0, "the Split list opens", 2f);
            // Only for the second wheel: on the first, a move sent by hand can lose the drag that picks as the button lets go.
            int picked = PointAt(menu, opened, amount);
            LightUp(opened, menu, picked);
            Say("Pick how many");
            yield return Hold(0.8f);
            Say(result, replay: true);
            // A click on the wheel needs the window's focus, which a recording doesn't have.
            menu.TrySelectPetalForTesting(picked);
            yield return Hold(2f);
        }

        /// <summary>Moves the cursor onto the verb whose name starts with <paramref name="label"/>, and returns its place.</summary>
        private int PointAt(RadialInteractionSubSystem menu, Vector2 opened, string label)
        {
            string[] verbs = menu.CurrentNodes.Select(node => node.Label).ToArray();
            int index = Array.FindIndex(verbs, verb => verb.StartsWith(label, StringComparison.Ordinal));
            if (index < 0)
            {
                throw new InvalidOperationException($"No {label} in the menu: {string.Join(", ", verbs)}");
            }

            Vector2 petal = RadialWheelRules.PetalOffset(index, verbs.Length);
            Vector2 cursor = new(opened.x + petal.x, opened.y - petal.y);
            Player.Aim = () => Camera.main.ScreenToWorldPoint(new Vector3(cursor.x, cursor.y, 3f));
            return index;
        }

        /// <summary>Tells the wheel where the cursor is, for its lit wedge: the pointer's own events need the window's focus too.</summary>
        private static void LightUp(Vector2 opened, RadialInteractionSubSystem menu, int petalIndex)
        {
            Vector2 petal = RadialWheelRules.PetalOffset(petalIndex, menu.CurrentNodes.Count());
            Vector2 cursor = new(opened.x + petal.x, opened.y - petal.y);
            if (!SubSystems.Get<UiShellSubSystem>().TryGetLayer(UiLayer.Overlay, out VisualElement overlay))
            {
                return;
            }

            VisualElement wheel = overlay.Q("radial-interaction-menu-surface");
            Event moved = new()
            {
                type = EventType.MouseMove,
                mousePosition = RuntimePanelUtils.ScreenToPanel(wheel.panel, new Vector2(cursor.x, Screen.height - cursor.y)),
            };
            using EventBase move = PointerMoveEvent.GetPooled(moved);
            move.target = wheel;
            wheel.SendEvent(move);
        }
    }
}
#endif
