using System.Collections.Generic;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat;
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

        /// <summary>
        /// By what was picked, not how many that is: the stack may have changed by the time the server hears of it. Half has its own
        /// entry even when it is one of the amounts, so the server's list always has the one picked while the stack is big enough.
        /// </summary>
        public InteractionId Id => InteractionId.Of(GetType(), _isHalf ? "SplitHalf" : "Split" + _amount);

        /// <summary>A reach for a stack lying about. One in a hand, a pocket or a bag's panel is right there.</summary>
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

            foreach (int amount in StackSplitRules.AmountsFor(stack.StackCount))
            {
                yield return new SplitStackInteraction(stack, amount, false);
            }

            yield return new SplitStackInteraction(stack, StackSplitRules.Half(stack.StackCount), true);
        }

        public string GetName(InteractionEvent interactionEvent) => _isHalf ? $"Take half ({_amount})" : $"Take {_amount}";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public IReadOnlyList<RadialCategorySegment> GetRadialCategoryPath(InteractionEvent interactionEvent) => Path;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            Hand into = IntoHand(interactionEvent);
            return _stack != null && StackSplitRules.CanTake(_stack.StackCount, _amount)
                && into != null && into.CanUseHand && into.IsEmpty() && into.Container.CanContainItem(_stack)
                && HeldBy.CanGetAt(interactionEvent, _stack) && (_stack.Container == null || _stack.Container.CanRemoveItem(_stack));
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (CanInteract(interactionEvent))
            {
                ServerSplit(_stack, _amount, IntoHand(interactionEvent));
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
            StorageAudio.ServerPlayRustle(stack.Container, into.Container);
            return taken;
        }

        /// <summary>The hand it goes into: the acting one, or the other when the acting one holds the stack.</summary>
        private Hand IntoHand(InteractionEvent interactionEvent)
        {
            Hand hand = HeldItems.GetActingHand(interactionEvent);
            return hand != null && hand.ItemInHand == _stack ? TwoHandedWeaponRules.FindOtherHand(hand.GetComponentInParent<Hands>(), hand) : hand;
        }
    }
}
