using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// An open container whose contents can be poured out on the floor, and which can scoop liquid up off it: a mug, a can or
    /// a bucket, not a gas tank. A plain click on the floor puts it down, full or empty (owner, 2026-12-29: a spill is meant, never
    /// a stray click).
    /// </summary>
    [RequireComponent(typeof(SubstanceContainer))]
    public sealed class PourOutExtension : MonoBehaviour, IInteractionSourceExtension, IPutDownByClick
    {
        private static readonly PourOutInteraction Interaction = new();
        private static readonly ScoopInteraction Scoop = new();

        bool IPutDownByClick.PutDownByClick => true;

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            interactions.Add(InteractionEntry.SourceOnly(Interaction));
            interactions.Add(InteractionEntry.SourceOnly(Scoop));
        }
    }
}
