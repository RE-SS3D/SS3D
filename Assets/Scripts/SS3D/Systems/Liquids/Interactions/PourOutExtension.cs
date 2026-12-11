using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>An open container whose contents can be poured out on the floor: a mug or a can, not a gas tank.</summary>
    [RequireComponent(typeof(SubstanceContainer))]
    public sealed class PourOutExtension : MonoBehaviour, IInteractionSourceExtension
    {
        private static readonly PourOutInteraction Interaction = new();

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            interactions.Add(InteractionEntry.SourceOnly(Interaction));
        }
    }
}
