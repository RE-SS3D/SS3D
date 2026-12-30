using System.Collections.Generic;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using SS3D.Systems.Interactions;
using UnityEngine;

namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>
    /// Client: the two ways a player asks for an emote (comms.md §5a), a line starting with a star and the wheel, both ending in
    /// <see cref="LocalSpeechEmitter.CmdEmote"/>. Owned by <see cref="LocalSpeechBubbleController"/>.
    /// </summary>
    internal sealed class EmoteMenu
    {
        private readonly List<IInteraction> _petals = new();
        private RadialInteractionSubSystem _wheel;
        private Entity _viewer;

        /// <summary>The wheel's owner changed its listener or went away: stops listening for picks.</summary>
        internal void Release()
        {
            if (_wheel != null)
            {
                _wheel.OnInteractionSelected -= HandlePick;
                _wheel = null;
            }
        }

        /// <summary>The emote key: opens the wheel at the pointer, or takes down whichever menu is up.</summary>
        internal void Toggle(Entity viewer)
        {
            // An armed throw or tool takes the next click, which would be the pick.
            if (SubSystems.TryGet(out ArmedInteractionSubSystem armed) && armed.IsArmed)
            {
                return;
            }

            if (TryBind() && !_wheel.TryCancel())
            {
                Open(viewer);
            }
        }

        /// <summary>A line starting with a star. One that names no emote is told to its player alone.</summary>
        internal void Submit(string text, Entity viewer)
        {
            switch (EmoteParser.Parse(text, out EmoteDefinition emote, out string word))
            {
                case EmoteDraft.Emote:
                    Send(viewer, emote);
                    break;
                case EmoteDraft.Help:
                    if (TryBind())
                    {
                        Open(viewer);
                    }

                    break;
                case EmoteDraft.UnknownWord:
                    Tell(EmoteText.Refusal(EmoteRefusal.Unknown, word));
                    break;
                case EmoteDraft.ManyWords:
                    Tell(EmoteText.Refusal(EmoteRefusal.ManyWords));
                    break;
            }
        }

        /// <summary>Says why an emote didn't go out, in the action feed.</summary>
        internal static void Tell(string message)
        {
            if (SubSystems.TryGet(out CommsFeedController feed))
            {
                feed.ShowNotice(message);
            }
        }

        private void Open(Entity viewer)
        {
            // A ghost has no voice and no body to wave.
            if (viewer == null || !viewer.TryGetComponent(out LocalSpeechEmitter _))
            {
                return;
            }

            if (_petals.Count == 0)
            {
                foreach (EmoteDefinition emote in EmoteTable.All)
                {
                    _petals.Add(new EmoteInteraction(emote));
                }
            }

            _viewer = viewer;
            Vector3 position = viewer.transform.position;
            _wheel.SetInteractions(_petals, new InteractionEvent(null, null, position, Vector3.up), position);
            _wheel.ShowInteractionsMenu();
        }

        /// <summary>One listener for as long as the owner lives. It hears every wheel's picks and acts on its own only.</summary>
        private bool TryBind()
        {
            if (_wheel == null)
            {
                if (!SubSystems.TryGet(out _wheel))
                {
                    return false;
                }

                _wheel.OnInteractionSelected += HandlePick;
            }

            return true;
        }

        private void HandlePick(IInteraction interaction)
        {
            if (interaction is EmoteInteraction pick)
            {
                Send(_viewer, pick.Emote);
            }
        }

        private static void Send(Entity viewer, EmoteDefinition emote)
        {
            if (viewer != null && viewer.TryGetComponent(out LocalSpeechEmitter emitter) && emitter.IsOwner)
            {
                emitter.CmdEmote(emote.Id);
            }
        }
    }
}
