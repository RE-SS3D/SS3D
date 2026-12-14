using System.Collections.Generic;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Construction;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Timed (or instant, when <see cref="AssemblyStepRule.Seconds"/> is 0) assembly step offered by an
    /// <see cref="IAssemblyHost"/>. Implements <see cref="IHeldItemInteraction"/> so hover outlines stay green
    /// under a held construction tool or material stack, and redeclares <see cref="IInteraction"/> so
    /// <see cref="Priority"/> reaches interface dispatch.
    /// </summary>
    public sealed class AssemblyStepInteraction : DelayedInteraction, IInteraction, IToolInteraction, IHeldItemInteraction
    {
        /// <summary>Above pickup/stack (30) and construction steps (35), below wrench/panel (45).</summary>
        public const int StepPriority = 36;

        private readonly IAssemblyHost _host;
        private readonly AssemblyStepRule _step;

        public AssemblyStepInteraction(IAssemblyHost host, AssemblyStepRule step)
        {
            _host = host;
            _step = step;
            Delay = step.Seconds;
            CheckInterval = 0.2f;
        }

        public AssemblyStepRule Step => _step;

        public int Priority => StepPriority;

        public override string GetName(InteractionEvent interactionEvent)
        {
            if (_step.Requirement == AssemblyRequirementKind.BoardPart)
            {
                Item held = AssemblyToolCheck.GetHeldItem(interactionEvent);
                string assetName = AssemblyToolCheck.ResolveAssetName(held);
                if (!string.IsNullOrEmpty(assetName))
                {
                    return $"Install {AssemblyNames.DisplayName(assetName)}";
                }
            }

            return _step.Verb;
        }

        public override string GetGenericName() => _step.GenericName;

        public override Sprite GetIcon(InteractionEvent interactionEvent) =>
            _step.Requirement == AssemblyRequirementKind.Tool
                ? InteractionIconLookup.Wrench
                : InteractionIconLookup.Take;

        public override bool CanInteract(InteractionEvent interactionEvent)
        {
            if (_host == null || _step == null)
            {
                return false;
            }

            Item held = AssemblyToolCheck.GetHeldItem(interactionEvent);
            if (held == null || (_host.HostItem != null && held == _host.HostItem))
            {
                return false;
            }

            AssemblyInputInfo info = AssemblyToolCheck.Describe(held);
            if (!AssemblyEngine.CanRun(_host, _step, info, out _))
            {
                return false;
            }

            return InReach(interactionEvent);
        }

        protected override DelayedCancelReason ResolveCannotInteractReason(InteractionEvent interactionEvent)
        {
            Item held = AssemblyToolCheck.GetHeldItem(interactionEvent);
            if (held == null)
            {
                return DelayedCancelReason.MissingMaterials;
            }

            AssemblyInputInfo info = AssemblyToolCheck.Describe(held);
            if (!AssemblyEngine.CanRun(_host, _step, info, out _))
            {
                return _step.Requirement == AssemblyRequirementKind.Tool
                    ? DelayedCancelReason.Interrupted
                    : DelayedCancelReason.MissingMaterials;
            }

            return DelayedCancelReason.Interrupted;
        }

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (_step.Seconds <= 0f)
            {
                Complete(interactionEvent);
                return false;
            }

            PlayStartCue();
            return base.Start(interactionEvent, reference);
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Complete(interactionEvent);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }

        private bool InReach(InteractionEvent interactionEvent) =>
            _host.IsInHandsOf(interactionEvent?.Source) || InteractionExtensions.RangeCheck(interactionEvent);

        private void Complete(InteractionEvent interactionEvent)
        {
            Item held = AssemblyToolCheck.GetHeldItem(interactionEvent);
            if (held == null || (_host.HostItem != null && held == _host.HostItem))
            {
                return;
            }

            Vector3 cuePosition = _host.Position;
            ItemAssemblyInput input = new(held);
            if (AssemblyEngine.TryExecute(_host, _step, input))
            {
                PlayCompleteCue(cuePosition);
            }
        }

        private void PlayStartCue()
        {
            Vector3 position = _host.Position;
            switch (_step.Tool)
            {
                case AssemblyToolKind.Crowbar:
                    ConstructionToolAudio.ServerPlayCrowbar(position);
                    return;
                case AssemblyToolKind.Wirecutters:
                    ConstructionToolAudio.ServerPlayWirecutters(position);
                    return;
                case AssemblyToolKind.Screwdriver:
                    ConstructionToolAudio.ServerPlayScrewdriver(position);
                    return;
            }

            // /tg/ constructable_frame.dm plays deconstruct.ogg when wiring starts; boards, parts and rod wrap rustle as they're fitted.
            if (string.Equals(_step.GenericName, "AssemblyWireFrame", System.StringComparison.Ordinal))
            {
                ConstructionToolAudio.ServerPlaySecured(position);
            }
            else
            {
                PlayRustle(position);
            }
        }

        private void PlayCompleteCue(Vector3 position)
        {
            switch (_step.Tool)
            {
                case AssemblyToolKind.Wirecutters:
                    ConstructionToolAudio.ServerPlayWirecutters(position);
                    break;
                case AssemblyToolKind.Crowbar:
                    if (_step.Outcome == AssemblyOutcomeKind.TeardownToWiredFrame)
                    {
                        ConstructionToolAudio.ServerPlaySecured(position);
                    }
                    else
                    {
                        ConstructionToolAudio.ServerPlayCrowbar(position);
                    }

                    break;
                default:
                    ConstructionToolAudio.ServerPlaySecured(position);
                    break;
            }
        }

        private static void PlayRustle(Vector3 position)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                string clip = StorageAudio.Rustle[Random.Range(0, StorageAudio.Rustle.Length)];
                audio.PlayAudioSource(AudioType.Sfx, clip, position, null, false, 0.5f, Random.Range(0.9f, 1.1f), 1f, 10f);
            }
        }

        /// <summary>Builds the interactions leaving <paramref name="host"/>'s current node.</summary>
        public static IInteraction[] CreateForHost(IAssemblyHost host, List<AssemblyStepRule> scratch)
        {
            if (host == null)
            {
                return System.Array.Empty<IInteraction>();
            }

            AssemblyRecipes.StepsFrom(host.Node, scratch);
            if (scratch.Count == 0)
            {
                return System.Array.Empty<IInteraction>();
            }

            IInteraction[] result = new IInteraction[scratch.Count];
            for (int i = 0; i < scratch.Count; i++)
            {
                result[i] = new AssemblyStepInteraction(host, scratch[i]);
            }

            return result;
        }

        private sealed class ItemAssemblyInput : IAssemblyInput
        {
            private readonly Item _item;

            public ItemAssemblyInput(Item item)
            {
                _item = item;
            }

            public AssemblyInputInfo Info => AssemblyToolCheck.Describe(_item);

            public Item HeldItem => _item;

            public bool CanSpend(int count) =>
                _item != null && count > 0 && (_item.IsStackable ? _item.StackCount >= count : count == 1);

            public bool TrySpend(int count)
            {
                if (!CanSpend(count))
                {
                    return false;
                }

                if (_item.IsStackable)
                {
                    return _item.TryConsume(count);
                }

                _item.Delete();
                return true;
            }
        }
    }
}
