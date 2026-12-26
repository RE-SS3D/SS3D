using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// /tg/'s light replacer (cleaning.md §3). Used on a fixture, or on the floor under some, it puts a new light in each
    /// that has none, one of its own for each. A whole light fed to it is one more, four broken ones or shards of glass make
    /// one, and a sheet of glass, one off a stack, makes five; a box of these can be fed to it at once. The server holds the counts.
    /// It reaches as far as a hand does. Held aimed (<see cref="IAimedTool"/>) as the pipe dispenser is, the light pointed at
    /// shows green where a click would work and red where not.
    /// </summary>
    [RequireComponent(typeof(Item))]
    public sealed class LightReplacer : InteractionTargetNetworkBehaviour, IInteractionSourceExtension, INotStoredByClick,
        IExamineContentProvider, IAimedTool, IAimMarker
    {
        private const float SoundVolume = 0.4f;

        /// <summary>/tg/ <c>machines/click.ogg</c>, one for each light put in.</summary>
        private const string FitClip = "d33a6569f4704e6c8a05c4f7162a315f";

        /// <summary>/tg/ <c>machines/ding.ogg</c>, a new light made of broken ones.</summary>
        private const string MadeClip = "5e92cf58687046a9b151688bcdd417ff";

        [SerializeField] private ObjectAssetReference _glassSheet;
        [SerializeField] private ObjectAssetReference _glassShard;

        private readonly SyncVar<int> _lights = new(LightReplacerRules.StartingLights);
        private readonly SyncVar<int> _fragments = new();

        private int _lastMadeFrame;
        private Item _item;
        private IInteraction[] _interactions;

        // The owner's aim, ahead of the stance the server goes by.
        private bool _aimed;

        public int Lights => _lights.Value;

        public int Fragments => _fragments.Value;

        private string Status => $"{_lights.Value} lights, {_fragments.Value}/{LightReplacerRules.FragmentsPerLight} fragments";

        protected override void OnAwake()
        {
            base.OnAwake();
            _item = GetComponent<Item>();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[] { new CheckInteraction(this), new FeedInteraction(this) };

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            interactions.Add(InteractionEntry.SourceOnly(new FloorInteraction(this)));
            foreach (IInteractionTarget target in targets)
            {
                if (target is LightFixtureBulb)
                {
                    interactions.Add(new InteractionEntry(target, new FixtureInteraction(this)));
                }
                else if (target is Item item && item != _item)
                {
                    interactions.Add(new InteractionEntry(target, new LoadInteraction(this)));
                }
            }
        }

        void IAimedTool.SetAimed(bool aimed) => _aimed = aimed;

        // Nothing to turn: it has no setting.
        void IAimedTool.ServerTurn(bool flip)
        {
        }

        bool IAimMarker.TryMark(GameObject hovered, out bool ready)
        {
            ready = false;
            LightFixtureBulb fixture = _aimed && hovered != null ? hovered.GetComponentInParent<LightFixtureBulb>() : null;
            if (fixture == null)
            {
                return false;
            }

            // Aimed, so it is in this owner's own selected hand.
            InteractionController holder = InteractionController.Local;
            Hands hands = holder != null ? holder.GetComponent<Hands>() : null;
            ready = !fixture.IsIntact && _lights.Value > 0 && hands != null
                && hands.SelectedHand != null
                && InteractionExtensions.RangeCheck(new InteractionEvent(hands.SelectedHand.GetActiveTool(), fixture));
            return true;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections) =>
            sections.Add(new ExamineSection(
                ExamineText.GetAmount(ExamineDeviceKeys.LightReplacer, ExamineDeviceKeys.LightReplacerFallback, _lights.Value <= 0, _lights.Value,
                    _fragments.Value, LightReplacerRules.FragmentsPerLight), ExamineBand.Close));

        /// <summary>Server: puts a light in <paramref name="fixture"/> if it has none and there is one to give.</summary>
        public bool ServerReplace(LightFixtureBulb fixture, NetworkObject actor)
        {
            if (!IsServerInitialized || fixture == null)
            {
                return false;
            }

            if (fixture.IsIntact)
            {
                Tell(ActionMessageKeys.LightAlreadyInstalled, actor);
                return false;
            }

            if (_lights.Value <= 0)
            {
                Tell(ActionMessageKeys.LightReplacerEmpty, actor);
                return false;
            }

            // What was broken in the socket goes in as a fragment.
            bool wasBroken = fixture.State == LightBulbState.Broken;
            if (!fixture.ServerFit())
            {
                return false;
            }

            _lights.Value--;
            if (wasBroken)
            {
                AddFragment();
            }

            Play(FitClip, Random.Range(0.92f, 1.08f));
            return true;
        }

        /// <summary>
        /// Server: takes in <paramref name="item"/>, a light, a sheet or shard of glass, or a container of them. Whatever
        /// is used up is gone; the rest of a stack of glass stays. False when nothing was taken.
        /// </summary>
        public bool ServerLoad(Item item, NetworkObject actor)
        {
            if (!IsServerInitialized || item == null || item == _item)
            {
                return false;
            }

            if (_lights.Value >= LightReplacerRules.MaxLights)
            {
                Tell(ActionMessageKeys.LightReplacerFull, actor);
                return false;
            }

            bool took = false;
            if (IsFeed(item))
            {
                took = ServerUseUp(item);
            }
            else
            {
                foreach (Item stored in Contents(item))
                {
                    if (_lights.Value >= LightReplacerRules.MaxLights)
                    {
                        break;
                    }

                    took |= IsFeed(stored) && ServerUseUp(stored);
                }
            }

            if (!took)
            {
                Tell(ActionMessageKeys.LightReplacerNothing, actor);
                return false;
            }

            Play(StorageAudio.Rustle[Random.Range(0, StorageAudio.Rustle.Length)]);
            Report(actor);
            return true;
        }

        private bool IsFeed(Item item) =>
            item != null && (item.TryGetComponent(out LightBulbItem _) || Is(item, _glassSheet) || Is(item, _glassShard));

        private static bool Is(Item item, ObjectAssetReference kind) =>
            kind != null && item.Asset != null && item.Asset.Id == kind.Id;

        private static IEnumerable<Item> Contents(Item container)
        {
            AttachedContainer storage = container.GetComponentsInChildren<AttachedContainer>(true).FirstOrDefault(c => c.HasUi);
            return storage != null ? storage.Items.ToList() : Enumerable.Empty<Item>();
        }

        private bool ServerUseUp(Item item)
        {
            if (Is(item, _glassSheet))
            {
                // One sheet off the stack, as /tg/'s use(LIGHTBULB_COST).
                if (!item.TryConsume(1))
                {
                    return false;
                }

                _lights.Value = LightReplacerRules.Add(_lights.Value, LightReplacerRules.LightsPerSheet);
                return true;
            }

            if (item.TryGetComponent(out LightBulbItem bulb) && !bulb.IsBroken)
            {
                _lights.Value = LightReplacerRules.Add(_lights.Value, 1);
            }
            else
            {
                AddFragment();
            }

            item.Delete();
            return true;
        }

        private void AddFragment()
        {
            int lights = _lights.Value;
            int fragments = _fragments.Value;
            bool made = LightReplacerRules.AddFragment(ref lights, ref fragments);
            _lights.Value = lights;
            _fragments.Value = fragments;

            // Once for a whole box of them.
            if (made && _lastMadeFrame != Time.frameCount)
            {
                _lastMadeFrame = Time.frameCount;
                Play(MadeClip);
            }
        }

        /// <summary>The fixtures with no whole light that light the floor tile under <paramref name="point"/>.</summary>
        private static IEnumerable<LightFixtureBulb> DarkOn(Vector3 point)
        {
            Vector2Int tile = PushBroomRules.TileOf(point);
            return LightFixtureBulb.All.Where(fixture => !fixture.IsIntact && PushBroomRules.TileOf(fixture.FrontPoint) == tile
                && Mathf.Abs(fixture.FrontPoint.y - point.y) < 3f);
        }

        private bool ServerReplaceOn(Vector3 point, NetworkObject actor)
        {
            bool replaced = false;
            foreach (LightFixtureBulb fixture in DarkOn(point).ToList())
            {
                replaced |= ServerReplace(fixture, actor);
            }

            return replaced;
        }

        private void Report(NetworkObject actor)
        {
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Tell(ActionMessageKeys.LightReplacerStatus, actor, Status);
            }
        }

        private void Tell(string key, NetworkObject actor)
        {
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, null, actor, NetworkObject, ActionVisibility.TargetOnly);
            }
        }

        private void Play(string clip, float pitch = 1f)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, clip, transform.position, NetworkObject, false, SoundVolume, pitch, 1f, 8f);
            }
        }

        /// <summary>Its holder aims it: the owner's own aim, or on the server the raised stance the owner asked for.</summary>
        private bool IsAimedBy(InteractionEvent interactionEvent) => _aimed || AimHold.IsRaised(interactionEvent);

        private bool IsHeldBy(IInteractionSource source) => HeldItems.IsItemInActorHands(source, _item);

        private static NetworkObject ActorOf(InteractionEvent interactionEvent)
        {
            Hand hand = interactionEvent.Source.GetRootSource() as Hand;
            Entity entity = hand != null ? hand.GetComponentInParent<Entity>() : null;
            return entity != null ? entity.NetworkObject : null;
        }

        /// <summary>Held replacer on a fixture in reach, aimed or not: puts a light in, or says why it can't.</summary>
        private sealed class FixtureInteraction : IInteraction
        {
            private readonly LightReplacer _replacer;

            public FixtureInteraction(LightReplacer replacer) => _replacer = replacer;

            public int Priority => 45;

            public string GetName(InteractionEvent interactionEvent) => "Replace light";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Power;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _replacer != null && interactionEvent.Target is LightFixtureBulb && _replacer.IsHeldBy(interactionEvent.Source)
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && interactionEvent.Target is LightFixtureBulb fixture)
                {
                    _replacer.ServerReplace(fixture, ActorOf(interactionEvent));
                }

                return false;
            }
        }

        /// <summary>
        /// Replacer used on the floor in reach: every dead fixture that lights that tile. Aimed, it is offered with none there
        /// too, so a click that misses a light doesn't put the replacer down.
        /// </summary>
        private sealed class FloorInteraction : IInteraction
        {
            private readonly LightReplacer _replacer;

            public FloorInteraction(LightReplacer replacer) => _replacer = replacer;

            public int Priority => 25;

            public string GetName(InteractionEvent interactionEvent) => "Replace lights here";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Power;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _replacer != null && interactionEvent.HasPoint && _replacer.IsHeldBy(interactionEvent.Source)
                && Liquids.FloorLiquidGround.IsFloorAt(interactionEvent.Point, interactionEvent.Normal)
                && (_replacer.IsAimedBy(interactionEvent) || DarkOn(interactionEvent.Point).Any())
                && InteractionExtensions.RangeCheck(interactionEvent, true);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    _replacer.ServerReplaceOn(interactionEvent.Point, ActorOf(interactionEvent));
                }

                return false;
            }
        }

        /// <summary>
        /// Held replacer on a loose light, glass or box of them. /tg/ only has the thing used on the replacer
        /// (<see cref="FeedInteraction"/>); here what's in the other hand can't be clicked, so it takes them this way too.
        /// </summary>
        private sealed class LoadInteraction : IInteraction
        {
            private readonly LightReplacer _replacer;

            public LoadInteraction(LightReplacer replacer) => _replacer = replacer;

            public int Priority => 35;

            public string GetName(InteractionEvent interactionEvent) => "Load into replacer";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _replacer != null && interactionEvent.Target is Item item && item.Container == null
                && (_replacer.IsFeed(item) || Contents(item).Any(_replacer.IsFeed))
                && _replacer.IsHeldBy(interactionEvent.Source) && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && interactionEvent.Target is Item item)
                {
                    _replacer.ServerLoad(item, ActorOf(interactionEvent));
                }

                return false;
            }
        }

        /// <summary>A held light, glass or box of them used on the replacer (/tg/ <c>item_interaction</c>).</summary>
        private sealed class FeedInteraction : IInteraction, IClientInteractionSource
        {
            private readonly LightReplacer _replacer;

            public FeedInteraction(LightReplacer replacer) => _replacer = replacer;

            public int Priority => 50;

            public string GetName(InteractionEvent interactionEvent) => "Load into replacer";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _replacer != null && interactionEvent.Source is Item held && held != _replacer._item
                && (_replacer.IsFeed(held) || Contents(held).Any(_replacer.IsFeed))
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && interactionEvent.Source is Item held)
                {
                    _replacer.ServerLoad(held, ActorOf(interactionEvent));
                }

                return false;
            }
        }

        /// <summary>Use in hand: /tg/ refits the lights over one's own tile, or else says what is left.</summary>
        private sealed class CheckInteraction : IUseInteraction
        {
            private readonly LightReplacer _replacer;

            public CheckInteraction(LightReplacer replacer) => _replacer = replacer;

            public int Priority => 20;

            public string GetName(InteractionEvent interactionEvent) => "Check lights";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Power;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _replacer != null && InteractionFacing.ActsOnHeldItem(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!CanInteract(interactionEvent) || !_replacer.IsServerInitialized)
                {
                    return false;
                }

                NetworkObject actor = ActorOf(interactionEvent);
                if (actor == null || !_replacer.ServerReplaceOn(actor.transform.position, actor))
                {
                    _replacer.Report(actor);
                }

                return false;
            }
        }
    }
}
