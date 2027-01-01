using System.Collections.Generic;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>
    /// One petal of the emote wheel. Only a petal: a pick goes to <see cref="EmoteMenu"/>, which sends the emote, so it never
    /// starts as an interaction and no source offers it.
    /// </summary>
    public sealed class EmoteInteraction : IInteraction, IRadialCategoryProvider
    {
        private readonly RadialCategorySegment[] _path;

        public EmoteInteraction(EmoteDefinition emote)
        {
            Emote = emote;
            _path = new[] { new RadialCategorySegment(emote.Group.ToString(), EmoteText.Group(emote.Group), IconOf(emote.Group), (int)emote.Group) };
        }

        public EmoteDefinition Emote { get; }

        public InteractionId Id => InteractionId.Of(typeof(EmoteInteraction), Emote.Word);

        public string GetName(InteractionEvent interactionEvent) => EmoteText.Petal(Emote);

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(IconOf(Emote.Group));

        public IReadOnlyList<RadialCategorySegment> GetRadialCategoryPath(InteractionEvent interactionEvent) => _path;

        public bool CanInteract(InteractionEvent interactionEvent) => false;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference) => false;

        private static string IconOf(EmoteGroup group) => group switch
        {
            EmoteGroup.Gestures => InteractionIcons.Give,
            EmoteGroup.Mood => InteractionIcons.Look,
            _ => InteractionIcons.Listen,
        };
    }
}
