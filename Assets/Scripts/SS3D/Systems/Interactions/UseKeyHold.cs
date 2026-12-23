using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// The use key on a held item, pressed or held. An item with a verb that repeats (<see cref="IHoldRepeatInteraction"/>)
    /// runs it over and over while the key is down; a short press is the plain use, as on every other item.
    /// </summary>
    internal static class UseKeyHold
    {
        // Longer than a tap, shorter than a wait.
        private const float HoldSeconds = 0.3f;

        public static async UniTaskVoid Run(InteractionController controller, InputAction key)
        {
            if (!TryFind(controller, out InteractionEntry entry, out _, out _, out bool isPlainUse))
            {
                controller.UseHeldItem();
                return;
            }

            float repeatSeconds = ((IHoldRepeatInteraction)entry.Interaction).RepeatSeconds;
            CancellationToken gone = controller.GetCancellationTokenOnDestroy();
            if (isPlainUse)
            {
                // An opened can: the press itself is the first gulp.
                controller.UseHeldItem();
                if (await Released(key, repeatSeconds, gone))
                {
                    return;
                }
            }
            else if (await Released(key, HoldSeconds, gone))
            {
                if (!gone.IsCancellationRequested)
                {
                    controller.UseHeldItem();
                }

                return;
            }

            while (TryRunAgain(controller))
            {
                if (await Released(key, repeatSeconds, gone))
                {
                    return;
                }
            }
        }

        // False when the hand no longer offers it: the glass is empty or gone.
        private static bool TryRunAgain(InteractionController controller) =>
            TryFind(controller, out InteractionEntry entry, out InteractionEvent interactionEvent, out GameObject item, out _)
            && controller.RunInHandInteraction(entry, interactionEvent, item);

        // The selected hand's repeating verb, and whether a plain press would run it too.
        private static bool TryFind(InteractionController controller, out InteractionEntry entry, out InteractionEvent interactionEvent,
            out GameObject item, out bool isPlainUse)
        {
            entry = default;
            interactionEvent = null;
            item = null;
            isPlainUse = false;
            Hand hand = controller.TryGetComponent(out Hands hands) ? hands.SelectedHand : null;
            if (!controller.IsOwner || hand == null || hand.ItemInHand == null || !hand.TryGetComponent(out IInteractionSource source))
            {
                return false;
            }

            item = hand.ItemInHand.gameObject;
            interactionEvent = new InteractionEvent(source, null, source.GameObject.transform.position, Vector3.up);
            List<InteractionEntry> entries = InteractionDiscovery.InHandEntries(interactionEvent, item, null, false, controller.CurrentIntent);
            int index = entries.FindIndex(found => found.Interaction is IHoldRepeatInteraction);
            if (index < 0)
            {
                return false;
            }

            entry = entries[index];
            isPlainUse = InteractionPipeline.DefaultIndex(entries) == index;
            return true;
        }

        // True once the key is let go within the time, or the body is gone.
        private static async UniTask<bool> Released(InputAction key, float seconds, CancellationToken gone)
        {
            float until = Time.time + seconds;
            while (Time.time < until)
            {
                if (await UniTask.Yield(PlayerLoopTiming.Update, gone).SuppressCancellationThrow() || !key.IsPressed())
                {
                    return true;
                }
            }

            return false;
        }
    }
}
