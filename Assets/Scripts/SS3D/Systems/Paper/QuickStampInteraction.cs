using System;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// The click with a stamp in the active hand: brings it straight down on the sheet (<see cref="NetworkedCanvas.ServerQuickStamp"/>),
    /// with no page window. The stamp lands anywhere on the front, or in a form's stamp box. To place a stamp by hand,
    /// use "Place stamp" from the radial menu, which opens the page window.
    /// </summary>
    public sealed class QuickStampInteraction : IInteraction, IHeldItemInteraction
    {
        private readonly Func<Paper> _sheet;

        /// <param name="sheet">The sheet that gets stamped (a lone sheet, or a bundle's top sheet).</param>
        public QuickStampInteraction(Func<Paper> sheet) => _sheet = sheet;

        /// <summary>Above Read/Write (5), so a click with a stamp stamps; well below pickup and the stack verbs.</summary>
        public int Priority => 6;

        public string GetGenericName() => "PaperQuickStamp";

        public string GetName(InteractionEvent interactionEvent) => "Stamp";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Type);

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            Paper sheet = _sheet();
            WritingUtensil stamp = StampFor(interactionEvent);
            return sheet != null && sheet.IsFlat && !sheet.IsStuckOn && stamp != null
                && interactionEvent.Source?.GetRootSource() is Hand
                && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Paper sheet = _sheet();
            if (!CanInteract(interactionEvent) || !sheet.Canvas.IsServerInitialized)
            {
                return false;
            }

            sheet.Canvas.ServerQuickStamp(interactionEvent.Source.GetRootSource() as Hand, StampFor(interactionEvent), out _);
            return false;
        }

        /// <summary>
        /// The stamp you're clicking with: only the item in the active hand. A stamp in the other hand doesn't count
        /// (unlike <see cref="Paper.UtensilFor"/>), so clicking held paper with the paper's own hand reads it.
        /// </summary>
        public static WritingUtensil StampFor(InteractionEvent interactionEvent)
        {
            return interactionEvent.Source is Component source && source.TryGetComponent(out WritingUtensil utensil)
                && (utensil.Spec.Modes & WritingModes.Stamp) != 0
                ? utensil
                : null;
        }
    }
}
