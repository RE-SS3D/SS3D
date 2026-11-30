using System;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// The click with a stamp: brings it straight down on the sheet (<see cref="NetworkedCanvas.ServerQuickStamp"/>),
    /// with no page window. The stamp lands anywhere on the front, or in a form's stamp box. To place a stamp by hand,
    /// use "Place stamp" from the radial menu, which opens the page window.
    /// </summary>
    public sealed class QuickStampInteraction : IInteraction, IHeldItemInteraction
    {
        private readonly Func<Paper> _sheet;
        private readonly Item _holder;

        /// <param name="sheet">The sheet that gets stamped (a lone sheet, or a bundle's top sheet).</param>
        /// <param name="holder">The item clicked on, never taken for the stamp itself.</param>
        public QuickStampInteraction(Func<Paper> sheet, Item holder)
        {
            _sheet = sheet;
            _holder = holder;
        }

        /// <summary>Above Read/Write (5), so a click with a stamp stamps; well below pickup and the stack verbs.</summary>
        public int Priority => 6;

        public string GetGenericName() => "PaperQuickStamp";

        public string GetName(InteractionEvent interactionEvent) => "Stamp";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Type);

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            Paper sheet = _sheet();
            WritingUtensil stamp = StampFor(interactionEvent);
            return sheet != null && sheet.IsFlat && stamp != null
                && interactionEvent.Source?.GetRootSource() is Hand
                && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Paper sheet = _sheet();
            if (!CanInteract(interactionEvent) || !sheet.Canvas.IsServer)
            {
                return false;
            }

            sheet.Canvas.ServerQuickStamp(interactionEvent.Source.GetRootSource() as Hand, StampFor(interactionEvent), out _);
            return false;
        }

        /// <summary>The utensil in play, if it's one that stamps.</summary>
        private WritingUtensil StampFor(InteractionEvent interactionEvent)
        {
            WritingUtensil utensil = Paper.UtensilFor(interactionEvent, _holder);
            return utensil != null && (utensil.Spec.Modes & WritingModes.Stamp) != 0 ? utensil : null;
        }
    }
}
