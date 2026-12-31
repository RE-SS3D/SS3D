using System.Collections.Generic;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Interactions
{
    /// <summary>
    /// Takes some of a stack into an empty hand and leaves the rest (inventory-storage.md §5; /tg/ <c>stack.dm</c>
    /// <c>split_stack</c>): the selected hand, or the other one when the selected hand holds the stack. One of these for each
    /// amount in the Split list, in the menu only: a plain click still takes the whole stack.
    /// </summary>
    public sealed class SplitStackInteraction : IGrabInteraction, IMenuOnlyInteraction, IRadialCategoryProvider
    {
        private static readonly IReadOnlyList<RadialCategorySegment> Path = new[]
        {
            new RadialCategorySegment("split-stack", "Split", InteractionIcons.Take, order: 20),
        };

        private readonly Item _stack;
        private readonly int _amount;
        private readonly bool _isHalf;

        private SplitStackInteraction(Item stack, int amount, bool isHalf)
        {
            _stack = stack;
            _amount = amount;
            _isHalf = isHalf;
        }

        public int Priority => 2;

        /// <summary>By what was picked, not how many that is: the stack may have changed by the time the server hears of it.</summary>
        public InteractionId Id => InteractionId.Of(GetType(), _isHalf ? "SplitHalf" : "Split" + _amount);

        /// <summary>A reach for a stack lying about. One already in a hand is right there.</summary>
        public InteractionClip Clip => _stack != null && OpenStorage.IsStored(_stack) && !OpenStorage.TryGet(_stack, out _)
            ? InteractionClip.None
            : InteractionClip.PickUp;

        /// <summary>The Split list of <paramref name="stack"/>; nothing for a single item.</summary>
        public static IEnumerable<IInteraction> For(Item stack)
        {
            if (!stack.IsStackable || stack.StackCount < 2)
            {
                yield break;
            }

            int half = StackSplitRules.Half(stack.StackCount);
            foreach (int amount in StackSplitRules.AmountsFor(stack.StackCount))
            {
                yield return new SplitStackInteraction(stack, amount, amount == half);
            }
        }

        public string GetName(InteractionEvent interactionEvent) => _isHalf ? $"Take half ({_amount})" : $"Take {_amount}";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public IReadOnlyList<RadialCategorySegment> GetRadialCategoryPath(InteractionEvent interactionEvent) => Path;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _stack != null && StackSplitRules.CanTake(_stack.StackCount, _amount) && TryGetHands(interactionEvent, out Hand into, out bool isHeld)
            && into.CanUseHand && into.IsEmpty() && into.Container.CanContainItem(_stack)
            && (isHeld || (OpenStorage.IsFreeToTake(_stack, into) && InteractionExtensions.RangeCheck(interactionEvent)));

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (CanInteract(interactionEvent) && TryGetHands(interactionEvent, out Hand into, out _))
            {
                ServerSplit(_stack, _amount, into);
            }

            return false;
        }

        /// <summary>Server: <paramref name="amount"/> of <paramref name="stack"/> goes into <paramref name="into"/>'s empty hand.</summary>
        public static Item ServerSplit(Item stack, int amount, Hand into)
        {
            if (!StackSplitRules.CanTake(stack.StackCount, amount) || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return null;
            }

            Item taken = items.SpawnItemInContainer(stack.Asset.Id, into.Container);
            if (taken == null)
            {
                return null;
            }

            taken.SetStackCount(amount);
            taken.GiveOwnership(into.Owner);
            stack.TryConsume(amount);
            return taken;
        }

        /// <summary>The hand it goes into, and whether the body holds the stack itself.</summary>
        private bool TryGetHands(InteractionEvent interactionEvent, out Hand into, out bool isHeld)
        {
            into = HeldItems.GetActingHand(interactionEvent);
            isHeld = false;
            Hands hands = interactionEvent.Source.GetActorComponent<Hands>();
            if (into == null || hands == null)
            {
                return false;
            }

            foreach (Hand hand in hands.PlayerHands)
            {
                isHeld |= hand != null && hand.ItemInHand == _stack;
            }

            if (into.ItemInHand != _stack)
            {
                return true;
            }

            foreach (Hand other in hands.PlayerHands)
            {
                if (other != null && other != into)
                {
                    into = other;
                    return true;
                }
            }

            return false;
        }
    }
}
