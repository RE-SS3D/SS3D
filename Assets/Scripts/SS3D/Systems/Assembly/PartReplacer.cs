using System.Collections.Generic;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// The Rapid Part Exchange Device (/tg/ <c>/obj/item/storage/part_replacer</c>, construction.md §9a): a bag of machine
    /// parts. Used on a machine with its panel open it swaps every part for the best better one it carries, keeping the old;
    /// with the panel shut it lists the machine's parts. Used on a boarded frame it fills the empty part slots. Its
    /// container's filter takes only stock parts and cells.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PartReplacer : MonoBehaviour, IInteractionSourceExtension, IAimedTool
    {
        private static readonly ExchangePartsInteraction Interaction = new();
        private static readonly StorePartInteraction Store = new();

        [SerializeField]
        [Tooltip("What it carries.")]
        private AttachedContainer _storage;

        public AttachedContainer Storage => _storage;

        /// <summary>
        /// Held aimed (the right button held), it is raised at the cursor as a rifle is, from its <c>RangedItemExtension</c>
        /// (rifle hold, muzzle at the arms' tips; the other hand can go on it), and a left click runs what it does to the
        /// machine, frame or part under it; a plain click does the same without the raised pose.
        /// </summary>
        void IAimedTool.SetAimed(bool aimed)
        {
        }

        // Nothing to turn: the RPED has no setting.
        void IAimedTool.ServerTurn(bool flip)
        {
        }

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            foreach (IInteractionTarget target in targets)
            {
                InteractionEvent withTarget = context.WithTarget(target);
                if ((target is MachineTeardown || target is FrameAssembly) && Interaction.CanInteract(withTarget))
                {
                    interactions.Add(new InteractionEntry(target, Interaction));
                }
                else if (target is Item && Store.CanInteract(withTarget))
                {
                    interactions.Add(new InteractionEntry(target, Store));
                }
            }
        }
    }

    /// <summary>
    /// The RPED used on a loose part or cell: it goes straight into the RPED, as /tg/'s storage takes what it is clicked on,
    /// so the hand holding it doesn't have to put it down first.
    /// </summary>
    public sealed class StorePartInteraction : IInteraction, IClientInteractionSource
    {
        public int Priority => 62;

        public string GetName(InteractionEvent interactionEvent) => "Store in RPED";

        public string GetGenericName() => "AssemblyStoreInReplacer";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            interactionEvent?.Source is Item held
            && held.TryGetComponent(out PartReplacer replacer)
            && replacer.Storage != null
            && interactionEvent.Target is Item part
            && part != held
            && OpenStorage.IsFreeToTake(part, held)
            && replacer.Storage.CanContainItem(part)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (InstanceFinder.IsServerStarted && CanInteract(interactionEvent)
                && ((Item)interactionEvent.Source).GetComponent<PartReplacer>().Storage.AddItem((Item)interactionEvent.Target))
            {
                AssemblyToolAudio.ServerPlayRped(((Item)interactionEvent.Target).transform.position);
            }

            return false;
        }
    }

    /// <summary>The RPED used on a machine or a boarded frame (/tg/ <c>exchange_parts</c>, <c>display_parts</c>).</summary>
    public sealed class ExchangePartsInteraction : IInteraction, IClientInteractionSource
    {
        public int Priority => 62;

        public string GetName(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Target is FrameAssembly)
            {
                return "Install parts";
            }

            MachineComponentParts parts = PartsOf(interactionEvent?.Target);
            return parts != null && parts.PanelOpen ? "Exchange parts" : "List parts";
        }

        public string GetGenericName() => "AssemblyExchangeParts";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Source is not Item held || !held.TryGetComponent(out PartReplacer replacer) || replacer.Storage == null)
            {
                return false;
            }

            bool targetFits = interactionEvent.Target switch
            {
                FrameAssembly frame => string.Equals(frame.Node, AssemblyNodes.FrameBoarded, System.StringComparison.Ordinal),
                MachineTeardown => PartsOf(interactionEvent.Target) != null,
                _ => false,
            };

            return targetFits && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (!InstanceFinder.IsServerStarted || interactionEvent?.Source is not Item held
                || !held.TryGetComponent(out PartReplacer replacer) || !CanInteract(interactionEvent))
            {
                return false;
            }

            NetworkObject actor = InteractionNarration.ActorOf(interactionEvent);
            SubSystems.TryGet(out ActionMessageSubSystem messages);
            Vector3 position = ((Component)interactionEvent.Target).transform.position;

            if (interactionEvent.Target is FrameAssembly frame)
            {
                int installed = frame.ServerFillFromReplacer(replacer.Storage);
                Report(messages, actor, installed, ActionMessageKeys.AssemblyPartsInstalled, ActionMessageKeys.AssemblyNoPartsToInstall);
                if (installed > 0)
                {
                    AssemblyToolAudio.ServerPlayRped(position);
                }

                return false;
            }

            MachineComponentParts parts = PartsOf(interactionEvent.Target);
            if (parts == null)
            {
                return false;
            }

            // /tg/: without an open panel (and a bluespace RPED) it only shows the parts.
            if (!parts.PanelOpen)
            {
                if (messages != null && actor != null)
                {
                    messages.Tell(ActionMessageKeys.AssemblyPartsListed, actor, MachineComponentParts.DescribeParts(parts.PartNames));
                }

                return false;
            }

            int swapped = parts.ServerExchange(replacer.Storage);
            Report(messages, actor, swapped, ActionMessageKeys.AssemblyPartsReplaced, ActionMessageKeys.AssemblyNoBetterParts);
            if (swapped > 0)
            {
                AssemblyToolAudio.ServerPlayRped(position);
            }

            return false;
        }

        private static void Report(ActionMessageSubSystem messages, NetworkObject actor, int count, string doneKey, string noneKey)
        {
            if (messages == null || actor == null)
            {
                return;
            }

            if (count > 0)
            {
                messages.Tell(doneKey, actor, count.ToString());
            }
            else
            {
                messages.Warn(noneKey, actor);
            }
        }

        private static MachineComponentParts PartsOf(IInteractionTarget target) =>
            target is Component component ? component.GetComponentInChildren<MachineComponentParts>(true) : null;
    }
}
