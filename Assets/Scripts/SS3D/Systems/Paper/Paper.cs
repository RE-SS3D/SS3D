using System.Collections.Generic;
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
    /// A sheet of paper: a two-sided <see cref="NetworkedCanvas"/> you read, or write on with a
    /// <see cref="WritingUtensil"/>. Click it with a pen, or use it while the other hand holds one, to write;
    /// use it with nothing to write with to read it. A flat sheet can be crumpled or folded into a plane
    /// (<see cref="PaperForm"/>), and two flat sheets put together make a bundle (<see cref="PaperStack"/>).
    /// </summary>
    [RequireComponent(typeof(NetworkedCanvas))]
    public sealed class Paper : InteractionTargetBehaviour, IExamineContentProvider, IExamineNameProvider, IUseTarget
    {
        [Tooltip("What two sheets put together become.")]
        [SerializeField]
        private GameObject _bundlePrefab;

        private NetworkedCanvas _canvas;
        private PaperForm _form;

#if UNITY_EDITOR
        /// <summary>Editor recipes.</summary>
        public void EditorSetBundle(GameObject bundlePrefab) => _bundlePrefab = bundlePrefab;
#endif

        public NetworkedCanvas Canvas => _canvas != null ? _canvas : _canvas = GetComponent<NetworkedCanvas>();

        /// <summary>The sheet's shape, if it can change shape.</summary>
        public PaperForm Form => _form != null ? _form : _form = GetComponent<PaperForm>();

        /// <summary>Only a flat sheet can be read, written on or put in a bundle.</summary>
        public bool IsFlat => Form == null || Form.IsFlat;

        /// <summary>Stuck on a door or a crate (<see cref="PaperMount"/>): it can only be read or taken off.</summary>
        public bool IsStuckOn => PaperMount.IsStuckOn(this);

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => new IInteraction[]
        {
            new OpenPaperInteraction(this),
            new QuickStampInteraction(() => this),
            new ShapeInteraction(this, PaperShape.Crumpled),
            new ShapeInteraction(this, PaperShape.Plane),
            new ShapeInteraction(this, PaperShape.Flat),
            new BundleInteraction(this),
        };

        string IExamineNameProvider.ExamineName(string name) => string.IsNullOrEmpty(Canvas.Title) ? name : Canvas.Title;

        /// <summary>What it's stamped, and up close by whom. A crumpled sheet or a plane hides its page.</summary>
        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (IsFlat)
            {
                StampExamine.Append(Canvas, sections);
            }
        }

        /// <summary>"Write", "Read", or for a stamp "Place stamp" (the window, where you place it by hand), with an optional suffix.</summary>
        public static string NameFor(WritingUtensil utensil, string suffix)
        {
            string verb = utensil == null ? "Read" : utensil.Spec.Modes == WritingModes.Stamp ? "Place stamp" : "Write";
            return string.IsNullOrEmpty(suffix) ? verb : verb + " " + suffix;
        }

        /// <summary>
        /// The utensil an interaction writes with: the item clicked with, else whatever the other hand holds. None for
        /// a sheet stuck on a door or a crate, which only opens to read.
        /// </summary>
        public static WritingUtensil UtensilFor(InteractionEvent interactionEvent, Item paper)
        {
            if (PaperMount.IsStuckOn(paper))
            {
                return null;
            }

            if (interactionEvent.Source is Component source && source.TryGetComponent(out WritingUtensil held))
            {
                return held;
            }

            Hand hand = interactionEvent.Source?.GetRootSource() as Hand;
            if (hand == null || hand.HandsController == null)
            {
                return null;
            }

            foreach (Hand other in hand.HandsController.PlayerHands)
            {
                Item item = other != null ? other.ItemInHand : null;
                if (item != null && item != paper && item.TryGetComponent(out WritingUtensil utensil))
                {
                    return utensil;
                }
            }

            return null;
        }

        private sealed class OpenPaperInteraction : IUseInteraction
        {
            private readonly Paper _paper;

            public OpenPaperInteraction(Paper paper) => _paper = paper;

            /// <summary>
            /// Writing with a pen in hand beats picking up (which needs an empty hand anyway); reading stays below pickup. A
            /// stuck-on sheet can't be picked up, so a click on it reads, ahead of putting down what the hand holds.
            /// </summary>
            public int Priority => _paper != null && _paper.IsStuckOn ? 6 : 5;

            public string GetName(InteractionEvent interactionEvent) => NameFor(UtensilFor(interactionEvent, _paper.GetComponent<Item>()), string.Empty);

            public Sprite GetIcon(InteractionEvent interactionEvent) =>
                InteractionIconLookup.Get(UtensilFor(interactionEvent, _paper.GetComponent<Item>()) != null ? InteractionIcons.Type : InteractionIcons.Look);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _paper != null
                && _paper.IsFlat
                && interactionEvent.Source?.GetRootSource() is Hand
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!CanInteract(interactionEvent) || !_paper.Canvas.IsServerInitialized)
                {
                    return false;
                }

                Hand hand = interactionEvent.Source.GetRootSource() as Hand;
                _paper.Canvas.ServerOpenEditor(hand, UtensilFor(interactionEvent, _paper.GetComponent<Item>()));
                return false;
            }
        }

        /// <summary>
        /// Crumple (flat or plane into a ball), fold into a plane (flat), unfold (plane), or smooth out (ball). Radial
        /// menu only: a click reads, writes or picks up, never reshapes.
        /// </summary>
        private sealed class ShapeInteraction : IInteraction, IMenuOnlyInteraction
        {
            private readonly Paper _paper;
            private readonly PaperShape _to;

            public ShapeInteraction(Paper paper, PaperShape to)
            {
                _paper = paper;
                _to = to;
            }

            public int Priority => 4;

            public InteractionId Id => InteractionId.Of(GetType(), "PaperShape" + _to);

            public string GetName(InteractionEvent interactionEvent) => _to switch
            {
                PaperShape.Crumpled => "Crumple",
                PaperShape.Plane => "Fold into a plane",
                _ => _paper.Form != null && _paper.Form.Shape == PaperShape.Crumpled ? "Smooth out" : "Unfold",
            };

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(_to switch
            {
                PaperShape.Crumpled => InteractionIcons.Break,
                PaperShape.Plane => InteractionIcons.Crafting,
                _ => InteractionIcons.Expand,
            });

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                PaperForm form = _paper != null ? _paper.Form : null;
                if (form == null || form.Shape == _to || _paper.IsStuckOn || !(interactionEvent.Source?.GetRootSource() is Hand)
                    || !InteractionExtensions.RangeCheck(interactionEvent))
                {
                    return false;
                }

                // A plane folds from a flat sheet only; a ball can't be folded straight into a plane.
                return _to != PaperShape.Plane || form.Shape == PaperShape.Flat;
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _paper.Form.IsServerInitialized)
                {
                    _paper.Form.SetShape(_to);
                }

                return false;
            }
        }

        /// <summary>A flat sheet in hand used on another flat sheet: the two become a bundle, the held one on top.</summary>
        private sealed class BundleInteraction : IInteraction, IHeldItemInteraction
        {
            private readonly Paper _paper;

            public BundleInteraction(Paper paper) => _paper = paper;

            public int Priority => 31;

            public string GetName(InteractionEvent interactionEvent) => "Put together";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.ContainerStore);

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                Hand hand = interactionEvent.Source?.GetRootSource() as Hand;
                Item target = _paper != null ? _paper.GetComponent<Item>() : null;
                return hand != null && target != null && _paper.IsFlat && !_paper.IsStuckOn
                    && interactionEvent.Source is Item held && held == hand.ItemInHand && held != target
                    && held.TryGetComponent(out Paper heldPaper) && heldPaper.IsFlat
                    && !held.TryGetComponent(out PaperStack _)
                    && InteractionExtensions.RangeCheck(interactionEvent);
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _paper.Canvas.IsServerInitialized)
                {
                    PaperStack.Bundle(interactionEvent.Source.GetRootSource() as Hand, interactionEvent.Source as Item, _paper.GetComponent<Item>(), _paper._bundlePrefab);
                }

                return false;
            }
        }
    }
}
