#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using System.Linq;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Shared discovery helpers for client menus/RPC revalidation — extracted from
    /// <see cref="InteractionController"/> (TECH_DEBT 1.9 / interaction-controller-decomposition).
    /// </summary>
    public static class InteractionDiscovery
    {
        /// <summary>Reused by <see cref="CollectTargetsInto"/> — main-thread only, not re-entrant.</summary>
        private static readonly List<IInteractionTarget> ComponentsScratch = new(8);

        /// <summary>How far off a click on open space aims (m): far enough for a direction, near enough to be in the station.</summary>
        private const float OpenSpaceReach = 8f;

        public static IInteractionSource GetActiveInteractionSource(Component host)
        {
            if (host == null)
            {
                return null;
            }

            IHandsController handsController = host.GetComponent<IHandsController>();
            return handsController?.GetActiveInteractionSource();
        }

        /// <summary>
        /// The source on <paramref name="sourceObject"/>: the host's active one when it is that (the held item, its hand set as
        /// its source by <see cref="Hand.GetActiveTool"/>), else the object's own. The server and the owner resolve an
        /// inventory verb from it, so a held item's own verbs see the hand that holds it.
        /// </summary>
        public static IInteractionSource SourceOn(Component host, GameObject sourceObject)
        {
            IInteractionSource active = GetActiveInteractionSource(host);
            return active != null && active.GameObject == sourceObject ? active : sourceObject.GetComponent<IInteractionSource>();
        }

        /// <summary>
        /// The event for the item in <paramref name="source"/>, a hand, as its own source, when <paramref name="target"/> is
        /// that item: as a world click has it, so its own verbs show. Null for anything else.
        /// </summary>
        public static InteractionEvent HeldItemEvent(IInteractionSource source, GameObject target)
        {
            IInteractionSource tool = source is Hand hand && hand.ItemInHand != null && hand.ItemInHand.gameObject == target ? hand.GetActiveTool() : null;
            return tool == null ? null : new InteractionEvent(tool, null, tool.GameObject.transform.position, Vector3.up);
        }

        /// <summary>
        /// The item under the cursor when it is in one of <paramref name="body"/>'s own hands: a right click on it opens the menu
        /// its hand's slot does (owner, 2026-12-25).
        /// </summary>
        public static bool TryGetOwnHeldItem(Component body, SelectionSubSystem selection, out Item item)
        {
            Selectable current = selection.GetCurrentSelectable();
            Item pointed = current != null ? current.GetComponentInParent<Item>() : null;
            item = pointed;
            return pointed != null && body.TryGetComponent(out Hands hands)
                && hands.PlayerHands.Any(hand => hand != null && hand.ItemInHand == pointed);
        }

        /// <summary>
        /// The intent an item in the hands or a slot is used with, whatever the player's: Harm is for the world, and the Use key
        /// switches a baton on in it too (/tg/ <c>attack_self</c>) instead of striking the item it is in the hand with.
        /// </summary>
        public const IntentType InHandIntent = IntentType.Help;

        /// <summary>
        /// An in-hand click's or menu's entries, always with <see cref="InHandIntent"/>: the hand's on
        /// <paramref name="target"/>, with the hand's own (source-only) verbs when <paramref name="includeSourceOnly"/>. Given <paramref name="held"/> (<see cref="HeldItemEvent"/>), the held
        /// item's own verbs take their place (a gun's grip, fire mode and reload), less those that need a spot or a target in
        /// the world (Drop, Hit), which a slot has none of.
        /// </summary>
        public static List<InteractionEntry> InHandEntries(InteractionEvent handEvent, GameObject target, InteractionEvent held, bool includeSourceOnly)
        {
            List<InteractionEntry> entries = Viable(handEvent, target);
            if (held != null || !includeSourceOnly)
            {
                entries = entries.Where(entry => entry.Target != null).ToList();
            }

            if (held != null)
            {
                entries.AddRange(Viable(held, target).Where(entry => entry.Target == null
                    && entry.Interaction is not IPlaceInteraction && entry.Interaction is not ITargetedInteraction));
            }

            return entries;
        }

        private static List<InteractionEntry> Viable(InteractionEvent interactionEvent, GameObject target) =>
            InteractionPipeline.GetViableInteractions(interactionEvent.Source, GetTargetsFromGameObject(interactionEvent.Source, target), interactionEvent, InHandIntent);

        /// <summary>
        /// The event for an armed interaction's second click on <paramref name="selectable"/>: the armed source, the hovered
        /// object's first target, and the point under the cursor (its centre if the pick has none).
        /// </summary>
        public static bool TryBuildArmedTargetEvent(Camera camera, Selectable selectable, InteractionEvent originEvent, out InteractionEvent targetEvent)
        {
            targetEvent = null;

            if (selectable == null || originEvent == null)
            {
                return false;
            }

            IInteractionSource source = originEvent.Source;
            if (!SelectionTargetUtility.TryResolveInteractionPoint(camera, selectable, out Vector3 point, out Vector3 normal))
            {
                point = selectable.transform.position;
                normal = Vector3.up;
            }

            List<IInteractionTarget> targets = GetTargetsFromGameObject(source, selectable.gameObject);
            if (targets.Count < 1)
            {
                return false;
            }

            targetEvent = new InteractionEvent(source, targets[0], point, normal);
            return true;
        }

        public static List<IInteractionTarget> GetTargetsFromGameObject(IInteractionSource source, GameObject targetGameObject)
        {
            List<IInteractionTarget> targets = new();
            CollectTargetsInto(source, targetGameObject, targets);
            return targets;
        }

        /// <summary>
        /// The targets on an object the source can use. None on an object that is gone: an RPC's target arrives null when
        /// it despawned while the message was on its way.
        /// </summary>
        public static void CollectTargetsInto(
            IInteractionSource source,
            GameObject targetGameObject,
            List<IInteractionTarget> targets)
        {
            targets.Clear();
            if (targetGameObject == null)
            {
                return;
            }

            bool covered = targetGameObject.TryGetComponent(out IObjectCover cover) && cover.Covering;

            // List overload avoids allocating a new array each GetComponents call.
            ComponentsScratch.Clear();
            targetGameObject.GetComponents(ComponentsScratch);
            for (int i = 0; i < ComponentsScratch.Count; i++)
            {
                IInteractionTarget target = ComponentsScratch[i];
                if ((target as MonoBehaviour)?.enabled == false)
                {
                    continue;
                }

                if ((covered && !cover.Keeps(target)) || !source.CanInteractWithTarget(target))
                {
                    continue;
                }

                targets.Add(target);
            }

            // Held to the next call, the scratch kept the last target's components alive past their scene.
            ComponentsScratch.Clear();
            if (targets.Count < 1)
            {
                // Rare (no IInteractionTarget on selectable). New instance — do not reuse a
                // static fallback; InteractionEntry may hold Target across frames.
                targets.Add(new InteractionTargetGameObject(targetGameObject));
            }
        }

        /// <summary>
        /// Gets all possible interactions from the shader selection pick on the client.
        /// </summary>
        public static List<InteractionEntry> GetViableInteractionsFromSelection(
            IInteractionSource source,
            Selectable current,
            Camera camera,
            IntentType intent,
            out InteractionEvent interactionEvent)
        {
            if (source == null || current == null)
            {
                return GetOpenSpaceInteractions(source, camera, intent, out interactionEvent);
            }

            bool hasPoint = SelectionTargetUtility.TryResolveInteractionPoint(camera, current, out Vector3 point, out Vector3 normal);
            if (TryToolAim(out Vector3 aimed))
            {
                point = aimed;
                hasPoint = true;
            }

            if (intent == IntentType.Help && camera != null && Mouse.current != null
                && HelpTouchInteraction.TryPointAtHead(source, current.gameObject, camera.ScreenPointToRay(Mouse.current.position.ReadValue()),
                    out Vector3 head))
            {
                point = head;
                hasPoint = true;
            }

            return GetViableInteractionsFromTarget(source, current.gameObject, hasPoint, point, normal, intent, out interactionEvent);
        }

        // A tool held aimed goes where a gun would: under the cursor, past one's own body and the tool held out before it. The
        // highlight can lag the cursor, and the nearest point on what it was on last is short of where one aims.
        private static bool TryToolAim(out Vector3 point)
        {
            point = default;
            InteractionController local = InteractionController.Local;
            return local != null && local.IsAimingTool
                && local.TryGetComponent(out HumanoidController body) && body.TryGetCombatAimRay(out _, out point);
        }

        /// <summary>
        /// With nothing under the cursor: the held item's own interactions, when it can be used on open space
        /// (<see cref="IOpenSpaceSource"/>), aimed level with it where the cursor points. The item stands in for the target.
        /// </summary>
        private static List<InteractionEntry> GetOpenSpaceInteractions(
            IInteractionSource source, Camera camera, IntentType intent, out InteractionEvent interactionEvent)
        {
            interactionEvent = null;
            if (source is not Component held || !held.TryGetComponent(out IOpenSpaceSource _) || camera == null || Mouse.current == null)
            {
                return new List<InteractionEntry>();
            }

            Ray ray = camera.ScreenPointToRay(Mouse.current.position.ReadValue());
            Vector3 from = held.transform.position;
            if (!new Plane(Vector3.up, from).Raycast(ray, out float distance))
            {
                return new List<InteractionEntry>();
            }

            Vector3 point = from + Vector3.ClampMagnitude(ray.GetPoint(distance) - from, OpenSpaceReach);
            List<InteractionEntry> entries =
                GetViableInteractionsFromTarget(source, held.gameObject, true, point, Vector3.up, intent, out interactionEvent);
            // Not Drop: its place is a surface.
            entries.RemoveAll(entry => !entry.IsSourceOnly || entry.Interaction is not IOpenSpaceInteraction);
            return entries;
        }

        /// <summary>
        /// Gets all possible interactions for a resolved target object and interaction point.
        /// </summary>
        public static List<InteractionEntry> GetViableInteractionsFromTarget(
            IInteractionSource source,
            GameObject targetGameObject,
            bool hasPoint,
            Vector3 point,
            Vector3 normal,
            IntentType intent,
            out InteractionEvent interactionEvent)
        {
            interactionEvent = null;
            if (source == null)
            {
                return new List<InteractionEntry>();
            }

            List<IInteractionTarget> targets = GetTargetsFromGameObject(source, targetGameObject);
            if (targets.Count == 0)
            {
                return new List<InteractionEntry>();
            }

            interactionEvent = hasPoint
                ? new InteractionEvent(source, targets[0], point, normal)
                : new InteractionEvent(source, targets[0]);

            return InteractionPipeline.GetViableInteractions(source, targets, interactionEvent, intent);
        }

        /// <summary>
        /// RPC path: point was chosen on the client and sent over the wire (always treated as resolved).
        /// </summary>
        public static List<InteractionEntry> GetViableInteractionsFromTarget(
            IInteractionSource source,
            GameObject targetGameObject,
            Vector3 point,
            IntentType intent,
            out InteractionEvent interactionEvent)
        {
            return GetViableInteractionsFromTarget(source, targetGameObject, hasPoint: true, point, Vector3.zero, intent, out interactionEvent);
        }
    }
}
