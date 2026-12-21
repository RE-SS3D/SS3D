using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>A verb with only a generic name, for the cursor's rules, which read what a verb is and never run it.</summary>
    internal class CursorTestInteraction : IInteraction
    {
        private readonly string _genericName;

        public CursorTestInteraction(string genericName) => _genericName = genericName;

        public string GetName(InteractionEvent interactionEvent) => _genericName;

        public InteractionId Id => InteractionId.Of(GetType(), _genericName);

        public Sprite GetIcon(InteractionEvent interactionEvent) => null;

        public bool CanInteract(InteractionEvent interactionEvent) => true;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference) => false;
    }

    /// <summary>A verb that operates its target: the cursor's pressing finger.</summary>
    internal sealed class CursorTestUseInteraction : CursorTestInteraction, IUseInteraction
    {
        public CursorTestUseInteraction(string genericName)
            : base(genericName)
        {
        }
    }

    /// <summary>Work with the held tool: the cursor's wrench.</summary>
    internal sealed class CursorTestToolInteraction : CursorTestInteraction, IToolInteraction
    {
        public CursorTestToolInteraction(string genericName)
            : base(genericName)
        {
        }
    }

    /// <summary>A verb that takes something into a hand: the cursor's closed hand.</summary>
    internal sealed class CursorTestGrabInteraction : CursorTestInteraction, IGrabInteraction
    {
        public CursorTestGrabInteraction(string genericName)
            : base(genericName)
        {
        }
    }

    /// <summary>A verb that puts the held item somewhere: the cursor's placing cross.</summary>
    internal sealed class CursorTestPlaceInteraction : CursorTestInteraction, IPlaceInteraction
    {
        public CursorTestPlaceInteraction(string genericName)
            : base(genericName)
        {
        }
    }
}
