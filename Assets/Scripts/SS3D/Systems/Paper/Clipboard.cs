using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// A clipboard (paper.md §11, /tg/ <c>/obj/item/clipboard</c>): papers clipped on top of each other, which its
    /// <see cref="PaperStack"/> keeps, and a pen of its own. A pen clicked on it goes in the clip, or writes on the top sheet when
    /// there is one there already. An empty hand takes the pen first and then the top sheet. Turning a page brings another sheet to
    /// the top, in place of /tg/'s list.
    /// </summary>
    [RequireComponent(typeof(PaperStack))]
    public sealed class Clipboard : InteractionTargetNetworkBehaviour, IItemPresenter, IExamineContentProvider
    {
        [SerializeField]
        [Tooltip("The 1x1 slot at the clip that shows the pen in it.")]
        private AttachedContainer _penSlot;

        private PaperStack _papers;

        private PaperStack Papers => _papers != null ? _papers : _papers = GetComponent<PaperStack>();

        /// <summary>The pen in the clip, or null.</summary>
        public WritingUtensil Pen => SingleSlotOps.ItemIn<WritingUtensil>(_penSlot);

        /// <summary>A pen and not a stamp, while the clip has none.</summary>
        public bool TakesPen(Item item) =>
            item != null && Pen == null && item.TryGetComponent(out WritingUtensil pen) && pen.Modes != WritingModes.Stamp;

        public bool ServerAddPen(Item pen) => !this.RefuseOnClient() && TakesPen(pen) && SingleSlotOps.Insert(_penSlot, pen);

        public bool ServerTakePen(Hand hand) => !this.RefuseOnClient() && SingleSlotOps.TakeInto(Pen, hand);

        protected override void OnAwake()
        {
            base.OnAwake();
            if (_penSlot != null)
            {
                _penSlot.SetPresenter(this);
            }
        }

        // The attachment offset sets only the position, so a pen from a hand would keep its tilt.
        public void Present(Item item, AttachedContainer from)
        {
            ItemPlacementApplier.PlaceAtOffset(_penSlot, item);
            item.transform.localRotation = Quaternion.identity;
        }

        public void Release(Item item, AttachedContainer to)
        {
        }

        public bool Shows(Item item) => false;

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (Pen is { } pen && pen.TryGetComponent(out Item item))
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineDeviceKeys.PenIn, ExamineDeviceKeys.PenInFallback, item.Name)));
            }
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            new TakePenInteraction(this),
            new AddPenInteraction(this),
            new TurnInteraction(this),
        };

        private static Hand HandOf(InteractionEvent interactionEvent) => interactionEvent.Source?.GetRootSource() as Hand;

        /// <summary>Before the top sheet, as /tg/'s right click. On a clipboard lying about, picking it up wins.</summary>
        private sealed class TakePenInteraction : IInteraction
        {
            private readonly Clipboard _clipboard;

            public TakePenInteraction(Clipboard clipboard) => _clipboard = clipboard;

            public int Priority => 25;

            public string GetName(InteractionEvent interactionEvent) => "Take pen";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                Hand hand = HandOf(interactionEvent);
                return _clipboard != null && hand != null && hand.IsEmpty() && _clipboard.Pen != null
                    && InteractionExtensions.RangeCheck(interactionEvent);
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _clipboard.IsServerInitialized)
                {
                    _clipboard.ServerTakePen(HandOf(interactionEvent));
                }

                return false;
            }
        }

        private sealed class AddPenInteraction : IInteraction, IHeldItemInteraction
        {
            private readonly Clipboard _clipboard;

            public AddPenInteraction(Clipboard clipboard) => _clipboard = clipboard;

            public int Priority => 32;

            public string GetName(InteractionEvent interactionEvent) => "Clip pen on";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.ContainerStore);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _clipboard != null && _clipboard.TakesPen(HeldItems.GetHeldItem(interactionEvent))
                && HeldBy.CanReach(interactionEvent, _clipboard.GetComponent<Item>());

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _clipboard.IsServerInitialized)
                {
                    _clipboard.ServerAddPen(HeldItems.GetHeldItem(interactionEvent));
                }

                return false;
            }
        }

        private sealed class TurnInteraction : IInteraction, IMenuOnlyInteraction
        {
            private readonly Clipboard _clipboard;

            public TurnInteraction(Clipboard clipboard) => _clipboard = clipboard;

            public int Priority => 4;

            public string GetName(InteractionEvent interactionEvent) => "Turn page";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Look);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _clipboard != null && _clipboard.Papers.Count > 1 && HandOf(interactionEvent) != null
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _clipboard.IsServerInitialized)
                {
                    _clipboard.Papers.Turn();
                }

                return false;
            }
        }
    }
}
