using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using SS3D.Core.Behaviours;
using SS3D.Interactions.Interfaces;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SS3D.Interactions
{
    /// <summary>
    /// A base class for interaction sources which use the mirror NetworkBehaviour
    /// </summary>
    public abstract class InteractionSource : NetworkActor, IGameObjectProvider, IInteractionSource
    {
        protected bool SupportsMultipleInteractions { get; set; }
        public IInteractionSource Source { get; set; }

        // Server only
        private readonly List<InteractionInstance> _interactions = new();

        // Client only
        private readonly List<ClientInteractionInstance> _clientInteractions = new();

        public new GameObject GameObject => base.GameObject;

        /// <summary>
        /// Runs the interactions in progress. Every source calls this once a frame: a hand from its own Update, an item from
        /// the one loop over those at work (<c>ItemSubSystem</c>), which <see cref="HandleInteractionBegun"/> puts it in. This class has no Update itself, or Unity would call it on
        /// every item lying about the station.
        /// </summary>
        protected void UpdateInteractions()
        {
            // The counts first: nearly every source is idle, and asking the network object costs more.
            if (_clientInteractions.Count > 0 && IsClientInitialized)
            {
                UpdateClientInteractions();
            }
            if (_interactions.Count > 0 && IsServerInitialized)
            {
                UpdateServerInteractions();
            }
        }

        /// <summary>Whether <see cref="UpdateInteractions"/> has anything to do.</summary>
        protected bool HasInteractionsInProgress => _interactions.Count > 0 || _clientInteractions.Count > 0;

        /// <summary>An interaction was added, on the server or on the client.</summary>
        protected virtual void HandleInteractionBegun() { }

        /// <summary>
        /// Updates interactions server-side
        /// </summary>
        private void UpdateServerInteractions()
        {
            for (int index = 0; index < _interactions.Count; index++)
            {
                InteractionInstance instance = _interactions[index];
                if (instance.FirstTick)
                {
                    instance.FirstTick = false;

                    // Runs the first tick of the interaction
                    if (instance.Interaction != null)
                    {
                        bool running = ServerInteractionSteps.Wrap == null
                            ? instance.Interaction.Start(instance.Event, instance.Reference)
                            : ServerInteractionSteps.Run(instance, () => instance.Interaction.Start(instance.Event, instance.Reference));
                        InteractionNarration.TryRaise(instance.Interaction, instance.Event);
                        if (running)
                        {
                            continue;
                        }

                        // The click already put a ring up. A refused step takes it down, or it fills as if work went on.
                        if (instance.Interaction is DelayedInteraction { ClientDelay: >= 0.1f })
                        {
                            RpcCancelInteraction(instance.Reference.Id, (byte)DelayedCancelReason.Refused);
                        }
                    }
                }
                else
                {
                    // Continue running the interaction until it's done
                    if (instance.Interaction is IDelayedInteraction interaction
                        && (ServerInteractionSteps.Wrap == null
                            ? interaction.Update(instance.Event, instance.Reference)
                            : ServerInteractionSteps.Run(instance, () => interaction.Update(instance.Event, instance.Reference))))
                    {
                        continue;
                    }
                }

                _interactions.Remove(instance);
                index--;
            }
        }

        /// <summary>
        /// Updates interactions client-side
        /// </summary>
        private void UpdateClientInteractions()
        {
            for (int index = 0; index < _clientInteractions.Count; index++)
            {
                ClientInteractionInstance instance = _clientInteractions[index];
                if (instance.FirstTick)
                {
                    instance.FirstTick = false;

                    if (instance.Interaction != null && instance.Interaction.ClientStart(instance.Event))
                    {
                        continue;
                    }
                }
                else
                {
                    if (instance.Interaction != null && instance.Interaction.ClientUpdate(instance.Event))
                    {
                        continue;
                    }
                }

                _clientInteractions.RemoveAt(index);
                index--;
            }
        }

        /// <summary>
        /// Creates the interactions from the source object, and those of the <see cref="IBodySourceExtension"/>s on the
        /// sources holding it (the hand an item is in).
        /// </summary>
        public virtual void CreateSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> entries, InteractionEvent context)
        {
            foreach (IInteractionSourceExtension extension in GetComponents<IInteractionSourceExtension>())
            {
                extension.GetSourceInteractions(targets, entries, context);
            }

            // A few levels at most: an item in a hand, or one inside something held.
            IInteractionSource holder = Source;
            for (int depth = 0; depth < 4 && holder is Component component && component != null && !ReferenceEquals(holder, this); depth++)
            {
                foreach (IBodySourceExtension extension in component.GetComponents<IBodySourceExtension>())
                {
                    extension.GetSourceInteractions(targets, entries, context);
                }

                holder = holder.Source;
            }
        }

        public virtual bool CanInteractWithTarget(IInteractionTarget target)
        {
            return true;
        }

        public virtual bool CanExecuteInteraction(IInteraction interaction)
        {
            if (Source != null && !ReferenceEquals(Source, this))
            {
                return Source.CanExecuteInteraction(interaction);
            }

            return true;
        }

        public virtual bool CanContinueInteraction()
        {
            if (Source != null && !ReferenceEquals(Source, this))
            {
                return Source.CanContinueInteraction();
            }

            return true;
        }

        /// <summary>
        /// Runs the interaction
        /// </summary>
        public InteractionReference Interact(InteractionEvent interactionEvent, IInteraction interaction)
        {
            if (this.RefuseOnClient()) return null;
            InteractionReference reference = new(Random.Range(1, int.MaxValue));
            if (!SupportsMultipleInteractions)
            {
                for (int index = _interactions.Count - 1; index >= 0; index--)
                {
                    InteractionInstance instance = _interactions[index];
                    CancelInteraction(instance.Reference);
                }
            }
            _interactions.Add(new InteractionInstance(interaction, interactionEvent, reference, Owner));
            HandleInteractionBegun();

            return reference;
        }

        public InteractionInstance GetInstanceFromReference(InteractionReference reference)
        {
            return _interactions.FirstOrDefault(x => x.Reference.Equals(reference));
        }

        public bool HasInteraction(InteractionReference reference)
        {
            if (IsServerInitialized)
            {
                return GetInstanceFromReference(reference) != null;
            }

            for (int i = 0; i < _clientInteractions.Count; i++)
            {
                if (_clientInteractions[i].Reference.Id == reference.Id)
                {
                    return true;
                }
            }

            return false;
        }

        public void ClientInteract(InteractionEvent interactionEvent, IInteraction interaction, InteractionReference reference)
        {
            if (interaction is not IClientInteractionSource clientInteractionSource)
            {
                return;
            }

            IClientInteraction clientInteraction = clientInteractionSource.CreateClient(interactionEvent);

            if (clientInteraction != null)
            {
                _clientInteractions.Add(new ClientInteractionInstance(clientInteraction, interactionEvent, reference));
                HandleInteractionBegun();
            }

        }

        public void CancelInteraction(InteractionReference reference)
        {
            if (this.RefuseOnClient()) return;
            CancelInteraction(reference, DelayedCancelReason.Manual);
        }

        public void CancelInteraction(InteractionReference reference, DelayedCancelReason reason)
        {
            if (this.RefuseOnClient()) return;
            InteractionInstance instance = _interactions.FirstOrDefault(i => Equals(reference, i.Reference));
            if (instance == null || instance.Interaction is not IDelayedInteraction interaction)
            {
                return;
            }

            if (interaction is DelayedInteraction delayed)
            {
                delayed.ReleaseCancelHooks();
            }

            // Observers: only the client that started the step holds a client instance for this id.
            RpcCancelInteraction(reference.Id, (byte)reason);
            interaction.Cancel(instance.Event, reference);
            _interactions.Remove(instance);
        }

        [ObserversRpc]
        private void RpcCancelInteraction(int id, byte reason)
        {
            ClientInteractionInstance instance = _clientInteractions.FirstOrDefault(i => i.Reference.Id == id);

            if (instance == null)
            {
                return;
            }

            if ((DelayedCancelReason)reason == DelayedCancelReason.Refused)
            {
                // By the source's key: the ring from the click is up even if the client step never started.
                if (DelayedProgressFeedback.TryGetKey(instance.Event, out int key, out _))
                {
                    DelayedProgressFeedback.Clear(key);
                }
            }
            else if (instance.Interaction is IReasonedClientCancel reasoned)
            {
                reasoned.ClientCancel(instance.Event, (DelayedCancelReason)reason);
            }
            else
            {
                instance.Interaction.ClientCancel(instance.Event);
            }

            _clientInteractions.Remove(instance);
        }
    }
}