using System.Collections.Generic;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Core;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Timed (or instant, when <see cref="AssemblyStepRule.Seconds"/> is 0) assembly step offered by an
    /// <see cref="IAssemblyHost"/>. Implements <see cref="IHeldItemInteraction"/> so hover outlines stay green
    /// under a held construction tool or material stack, and redeclares <see cref="IInteraction"/> so
    /// <see cref="Priority"/> reaches interface dispatch.
    /// </summary>
    public class AssemblyStepInteraction : DelayedInteraction, IInteraction, IToolInteraction, IHeldItemInteraction, IRadialCategoryProvider
    {
        /// <summary>Above pickup/stack (30) and construction steps (35), below wrench/panel (45).</summary>
        public const int StepPriority = 36;

        [RoundScoped]
        private static readonly List<Item> PartsScratch = new(4);

        private readonly IAssemblyHost _host;
        private readonly AssemblyStepRule _step;
        private int _cueId;

        public AssemblyStepInteraction(IAssemblyHost host, AssemblyStepRule step)
        {
            _host = host;
            _step = step;
            Delay = step.Seconds;
            CheckInterval = 0.2f;
        }

        public AssemblyStepRule Step => _step;

        public int Priority => _step.Priority;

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

        public override InteractionId Id => InteractionId.Of(GetType(), _step.GenericName);

        public override InteractionClip Clip => _step.Clip;

        public IReadOnlyList<RadialCategorySegment> GetRadialCategoryPath(InteractionEvent interactionEvent) =>
            _step.CategoryPath;

        public bool UsesPreviewIcon => _step.CategoryPath != null
            && _step.CategoryPath.Count > 0
            && !string.IsNullOrEmpty(PreviewAssetName)
            && AssemblyItemIconCache.GetOrCreate(PreviewAssetName) != null;

        private string PreviewAssetName => !string.IsNullOrEmpty(_step.PreviewIconAssetName)
            ? _step.PreviewIconAssetName
            : _step.ResultAssetName;

        public override Sprite GetIcon(InteractionEvent interactionEvent)
        {
            if (_step.CategoryPath != null && _step.CategoryPath.Count > 0 && !string.IsNullOrEmpty(PreviewAssetName))
            {
                Sprite preview = AssemblyItemIconCache.GetOrCreate(PreviewAssetName);
                if (preview != null)
                {
                    return preview;
                }
            }

            return _step.Requirement == AssemblyRequirementKind.Tool
                ? InteractionIconLookup.Wrench
                : InteractionIconLookup.Construct;
        }

        public override bool CanInteract(InteractionEvent interactionEvent)
        {
            if (_host == null || _step == null)
            {
                return false;
            }

            if (_step.Requirement == AssemblyRequirementKind.Nearby)
            {
                return AssemblyEngine.CanRun(_host, _step, AssemblyInputInfo.Empty, out _)
                    && InReach(interactionEvent) && HasPartsToHand(interactionEvent);
            }

            Item held = AssemblyToolCheck.GetHeldItem(interactionEvent);
            if (_step.AllowSelfTarget)
            {
                if (held == null || _host.HostItem == null || held != _host.HostItem
                    || !_host.IsInHandsOf(interactionEvent?.Source))
                {
                    return false;
                }
            }
            else if (held == null || (_host.HostItem != null && held == _host.HostItem))
            {
                return false;
            }

            AssemblyInputInfo info = AssemblyToolCheck.Describe(held);
            if (!AssemblyEngine.CanRun(_host, _step, info, out _) && AssemblyEngine.BlockedWarning(_host, _step, info) == null)
            {
                return false;
            }

            return InReach(interactionEvent);
        }

        /// <summary>A step that is only offered to say why it can't go also stops once under way: the welder was put out.</summary>
        protected override bool CanContinue(InteractionEvent interactionEvent) =>
            CanInteract(interactionEvent) && HasExtras(interactionEvent)
            && !AssemblyToolCheck.Describe(AssemblyToolCheck.GetHeldItem(interactionEvent)).SwitchedOff;

        protected override DelayedCancelReason ResolveCannotInteractReason(InteractionEvent interactionEvent)
        {
            if (_step.Requirement == AssemblyRequirementKind.Nearby)
            {
                return HasPartsToHand(interactionEvent) ? DelayedCancelReason.Interrupted : DelayedCancelReason.MissingMaterials;
            }

            Item held = AssemblyToolCheck.GetHeldItem(interactionEvent);
            if (held == null)
            {
                return DelayedCancelReason.MissingMaterials;
            }

            AssemblyInputInfo info = AssemblyToolCheck.Describe(held);
            if (!HasExtras(interactionEvent))
            {
                return DelayedCancelReason.MissingMaterials;
            }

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
            // Offered only to say why it can't go yet (AssemblyEngine.BlockedWarning).
            string warning = AssemblyEngine.BlockedWarning(_host, _step, AssemblyToolCheck.Describe(AssemblyToolCheck.GetHeldItem(interactionEvent)));
            if (warning != null)
            {
                Warn(interactionEvent, warning);
                return false;
            }

            if (!HasExtras(interactionEvent))
            {
                AssemblyPartRequirement needed = _step.NearbyItems[0];
                Warn(interactionEvent, ActionMessageKeys.AssemblyAlsoNeeds, AssemblyNames.FormatCount(needed.AssetName, needed.Count));
                return false;
            }

            if (_step.Seconds <= 0f)
            {
                Complete(interactionEvent);
                return false;
            }

            bool started = base.Start(interactionEvent, reference);
            if (started)
            {
                Item held = AssemblyToolCheck.GetHeldItem(interactionEvent);
                Vector3 point = ResolveWorkPoint(interactionEvent);
                Vector3 worker = ResolveWorkerPosition(interactionEvent, point);
                AssemblyToolKind cueTool = _step.UsesWorkCue ? _step.Tool : AssemblyToolKind.None;
                AssemblyWorkVfxKind vfx = ResolveVfx(interactionEvent, held);
                NetworkObject hiddenItem = AssemblyWorkCueClassifier.ShouldHideHeldItem(_step) && held != null
                    ? held.NetworkObject
                    : null;
                _cueId = AssemblyToolAudio.ServerBeginWorkCue(point, worker, cueTool, vfx, hiddenItem, _step.Seconds);
                if (!_step.UsesWorkCue)
                {
                    PlayStartCue();
                }
            }

            return started;
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            EndCue();
            Complete(interactionEvent);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference) => EndCue();

        private void EndCue()
        {
            if (_cueId > 0)
            {
                AssemblyToolAudio.ServerEndWorkCue(_cueId);
                _cueId = 0;
            }
        }

        private bool InReach(InteractionEvent interactionEvent) =>
            _host.IsInHandsOf(interactionEvent?.Source) || InteractionExtensions.RangeCheck(interactionEvent);

        private static void Warn(InteractionEvent interactionEvent, string key, string word = null)
        {
            NetworkObject actor = InteractionNarration.ActorOf(interactionEvent);
            if (actor != null && actor.IsServerInitialized && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(key, actor, word);
            }
        }

        /// <summary>Whether what a held-material step needs besides it is to hand; true for a step that needs nothing more.</summary>
        private bool HasExtras(InteractionEvent interactionEvent) =>
            _step.Requirement != AssemblyRequirementKind.Item || _step.NearbyItems == null || HasPartsToHand(interactionEvent);

        private bool HasPartsToHand(InteractionEvent interactionEvent) =>
            AssemblyNearby.TryGather(interactionEvent?.Source, _host.HostItem, _step.NearbyItems, PartsScratch);

        private void CompleteNearby(InteractionEvent interactionEvent)
        {
            // The parts are looked for again: they may have been taken or carried off while the timer ran.
            if (!HasPartsToHand(interactionEvent))
            {
                return;
            }

            Vector3 cuePosition = _host.Position;
            Vector3 burstPoint = ResolveWorkPoint(interactionEvent);
            Vector3 worker = ResolveWorkerPosition(interactionEvent, burstPoint);
            Hand hand = AssemblyToolCheck.GetActingHand(interactionEvent);
            if (AssemblyEngine.TryExecute(_host, _step, new AssemblyNearby.Input(new List<Item>(PartsScratch), _step.NearbyItems), hand))
            {
                PlayCompleteCue(cuePosition);
                AssemblyToolAudio.ServerPlayCompleteBurst(burstPoint, worker, AssemblyWorkVfxKind.Machinery);
            }
        }

        private void Complete(InteractionEvent interactionEvent)
        {
            if (_step.Requirement == AssemblyRequirementKind.Nearby)
            {
                CompleteNearby(interactionEvent);
                return;
            }

            if (!HasExtras(interactionEvent))
            {
                return;
            }

            Item held = AssemblyToolCheck.GetHeldItem(interactionEvent);
            if (_step.AllowSelfTarget)
            {
                if (held == null || _host.HostItem == null || held != _host.HostItem)
                {
                    return;
                }
            }
            else if (held == null || (_host.HostItem != null && held == _host.HostItem))
            {
                return;
            }

            Vector3 cuePosition = _host.Position;
            Vector3 burstPoint = ResolveWorkPoint(interactionEvent);
            Vector3 worker = ResolveWorkerPosition(interactionEvent, burstPoint);
            AssemblyWorkVfxKind vfx = ResolveVfx(interactionEvent, held);
            Hand hand = AssemblyToolCheck.GetActingHand(interactionEvent);
            ItemAssemblyInput input = new(held);
            AssemblyNearby.Input extras = _step.NearbyItems != null ? new(new List<Item>(PartsScratch), _step.NearbyItems) : null;
            if (AssemblyEngine.TryExecute(_host, _step, input, hand))
            {
                extras?.TrySpend(1);
                PlayCompleteCue(cuePosition);
                AssemblyToolAudio.ServerPlayCompleteBurst(burstPoint, worker, vfx);
            }
        }

        private Vector3 ResolveWorkPoint(InteractionEvent interactionEvent)
        {
            if (interactionEvent != null && interactionEvent.HasPoint)
            {
                return interactionEvent.Point;
            }

            return _host.HostItem != null ? _host.Position : _host.Position + (Vector3.up * 0.6f);
        }

        private static Vector3 ResolveWorkerPosition(InteractionEvent interactionEvent, Vector3 fallback) =>
            interactionEvent?.Source?.GetRootSource() is IGameObjectProvider root && root.GameObject != null
                ? root.GameObject.transform.position
                : fallback;

        private AssemblyWorkVfxKind ResolveVfx(InteractionEvent interactionEvent, Item held)
        {
            string heldName = AssemblyToolCheck.ResolveAssetName(held);
            string targetName = (interactionEvent?.Target as PlacedTileObject)?.tileObjectSO?.NameString;
            return AssemblyWorkCueClassifier.ClassifyVfx(_step, heldName, targetName, _host.HasMechanism);
        }

        private void PlayStartCue()
        {
            Vector3 position = _host.Position;
            switch (_step.Tool)
            {
                case AssemblyToolKind.Crowbar:
                    AssemblyToolAudio.ServerPlayCrowbar(position);
                    return;
                case AssemblyToolKind.Wirecutters:
                    AssemblyToolAudio.ServerPlayWirecutters(position);
                    return;
                case AssemblyToolKind.Screwdriver:
                    AssemblyToolAudio.ServerPlayScrewdriver(position);
                    return;
                case AssemblyToolKind.Wrench:
                    AssemblyToolAudio.ServerPlayWrench(position);
                    return;
                case AssemblyToolKind.Hatchet:
                    AssemblyToolAudio.ServerPlayRustle(position);
                    return;
            }

            // /tg/ constructable_frame.dm plays deconstruct.ogg when wiring or building a frame starts; boards, parts and rod wrap rustle.
            if (string.Equals(_step.GenericName, "AssemblyWireFrame", System.StringComparison.Ordinal)
                || string.Equals(_step.GenericName, "ConstructionBuildMachineFrame", System.StringComparison.Ordinal))
            {
                AssemblyToolAudio.ServerPlaySecured(position);
            }
            else if (!_step.ActsOnCell && _step.Outcome is not (AssemblyOutcomeKind.PlaceTile or AssemblyOutcomeKind.ReplaceTile))
            {
                AssemblyToolAudio.ServerPlayRustle(position);
            }
        }

        private void PlayCompleteCue(Vector3 position)
        {
            if (_step.UsesWorkCue)
            {
                return;
            }

            switch (_step.Tool)
            {
                case AssemblyToolKind.Wirecutters:
                    AssemblyToolAudio.ServerPlayWirecutters(position);
                    break;
                case AssemblyToolKind.Crowbar:
                    if (_step.Outcome == AssemblyOutcomeKind.TeardownToWiredFrame)
                    {
                        AssemblyToolAudio.ServerPlaySecured(position);
                    }
                    else
                    {
                        AssemblyToolAudio.ServerPlayCrowbar(position);
                    }

                    break;
                default:
                    AssemblyToolAudio.ServerPlaySecured(position);
                    break;
            }
        }

        /// <summary>Creates the appropriate interaction instance (menu-only when <see cref="AssemblyStepRule.MenuOnly"/> is set).</summary>
        public static AssemblyStepInteraction Create(IAssemblyHost host, AssemblyStepRule step) =>
            step != null && step.MenuOnly
                ? new MenuOnlyAssemblyStepInteraction(host, step)
                : new AssemblyStepInteraction(host, step);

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
                result[i] = Create(host, scratch[i]);
            }

            return result;
        }

        private sealed class MenuOnlyAssemblyStepInteraction : AssemblyStepInteraction, IMenuOnlyInteraction
        {
            public MenuOnlyAssemblyStepInteraction(IAssemblyHost host, AssemblyStepRule step)
                : base(host, step)
            {
            }
        }

        public sealed class ItemAssemblyInput : IAssemblyInput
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

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            PartsScratch.Clear();
            return 0;
        }
    }
}
