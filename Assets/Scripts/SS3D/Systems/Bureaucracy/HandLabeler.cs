using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Bureaucracy
{
    /// <summary>
    /// The hand labeler (cargo.md §7, /tg/ <c>obj/item/hand_labeler</c>): it sticks a label on whatever it is used on, whose name
    /// then ends in it ("crate (guns)"), through <see cref="NameLabelSubSystem"/>. Used in the hand it turns on, asking what to
    /// write, and off; off, it takes labels off again. Thirty labels, and a new roll fills it.
    /// Held aimed (<see cref="IAimedTool"/>) as the universal scanner is, it works on what is clicked and the throw key turns it
    /// on and off. Not aimed, a click does what it would without it, and labelling is in the menu.
    /// </summary>
    public sealed class HandLabeler : InteractionTargetNetworkBehaviour, IInteractionSourceExtension, IExamineContentProvider,
        IAimedTool, IAimMarker
    {
        /// <summary>/tg/ <c>labels_left</c>, which a refill puts back.</summary>
        public const int FullRoll = 30;

        /// <summary>/tg/ <c>MAX_NAME_LEN</c>: the longest text it takes.</summary>
        public const int MaxTextLength = 42;

        /// <summary>The longest a thing's name and its label may be together.</summary>
        public const int MaxNameLength = 64;

        /// <summary>Aimed, a click labels, over opening, storing and machine screens; not aimed it comes after them all.</summary>
        private const int AimedPriority = 94;
        private const int CarriedPriority = 1;

        private const string FeedHeader = "Hand Labeler";

        /// <summary>/tg/ <c>component_pickup.ogg</c> and <c>poster_ripped.ogg</c>.</summary>
        private const string StickSound = "9e6edb26ef2f449bbdb27a73b28f2089";
        private const string PeelSound = "20cecae856f044d5910ea3176b102a56";

        private readonly SyncVar<bool> _on = new();
        private readonly SyncVar<string> _text = new(string.Empty);
        private readonly SyncVar<int> _labels = new(FullRoll);

        private IInteraction[] _verbs;
        private Item _item;

        // The owner's aim, ahead of the stance the server goes by.
        private bool _aimed;

        /// <summary>Server: whoever turned it on is to be asked what the labels say; the window answers with <see cref="ServerSetText"/>.</summary>
        public event Action<InteractionEvent> TextAsked;

        /// <summary>It sticks labels on; otherwise it takes them off.</summary>
        public bool IsOn => _on.Value;

        public string Text => _text.Value;

        public int LabelsLeft => _labels.Value;

        private Item Item => _item != null ? _item : _item = GetComponent<Item>();

        /// <summary>The text its labels can carry, trimmed; false for an empty one and for /tg/'s refused characters (<c>reject_bad_text</c>).</summary>
        public static bool TryReadText(string raw, out string text)
        {
            text = (raw ?? string.Empty).Trim();
            if (text.Length == 0 || text.Length > MaxTextLength)
            {
                return false;
            }

            foreach (char letter in text)
            {
                if (char.IsControl(letter) || letter is '<' or '>' or '\\' or '/')
                {
                    return false;
                }
            }

            return true;
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _verbs ??= new IInteraction[]
            {
                new MachineUseVerb("mode", 20, InteractionIconLookup.Get(InteractionIcons.Configure), () => IsOn ? "Turn off" : "Turn on",
                    e => ServerTurnOn(!IsOn, e), InHand),
                new MachineMenuVerb("text", 19, InteractionIconLookup.Get(InteractionIcons.Type), () => "Set the label text",
                    e => TextAsked?.Invoke(e), InHand),
                new MachineVerb("refill", 63, InteractionIconLookup.Get(InteractionIcons.ContainerStore), () => "Put in the roll",
                    e => ServerRefill(RollIn(e), BodyOf(e)), e => RollIn(e) != null),
            };

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            bool aimed = _aimed || AimHold.IsRaised(context);
            NetworkObject offered = null;
            foreach (IInteractionTarget target in targets)
            {
                NetworkObject thing = LabelableOf(target as Component);
                if (thing == null || thing == NetworkObject || thing == offered)
                {
                    continue;
                }

                MachineVerb verb = VerbFor(thing, aimed ? AimedPriority : CarriedPriority);
                if (verb.CanInteract(context.WithTarget(target)))
                {
                    offered = thing; // once for each object, however many of its parts can be used
                    interactions.Add(new InteractionEntry(target, verb));
                }
            }

            if (aimed && offered == null)
            {
                interactions.Add(InteractionEntry.SourceOnly(new MissVerb(this)));
            }
        }

        void IAimedTool.SetAimed(bool aimed) => _aimed = aimed;

        void IAimedTool.ServerTurn(bool flip) => ServerTurnOn(!IsOn, null);

        bool IAimMarker.TryMark(GameObject hovered, out bool ready)
        {
            ready = false;
            NetworkObject thing = _aimed && hovered != null ? LabelableOf(hovered.transform) : null;
            if (thing == null || thing == NetworkObject)
            {
                return false;
            }

            // Aimed, so it is in this owner's own selected hand.
            InteractionController holder = InteractionController.Local;
            Hand hand = holder != null && holder.TryGetComponent(out Hands hands) ? hands.SelectedHand : null;
            IInteractionTarget target = thing.GetComponentInChildren<IInteractionTarget>();
            ready = hand != null && target != null
                && InteractionExtensions.RangeCheck(new InteractionEvent(hand.GetActiveTool(), target))
                && (IsOn ? Refusal(thing) == null : NameLabelSubSystem.LabelOf(thing, IsCovered(thing)) != null);
            return true;
        }

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections?.Add(new ExamineSection(LabelsLeft > 0
                ? ExamineText.Get(ExamineCargoKeys.LabelerLeft, ExamineCargoKeys.LabelerLeftFallback, LabelsLeft)
                : ExamineText.Get(ExamineCargoKeys.LabelerEmpty, ExamineCargoKeys.LabelerEmptyFallback), ExamineBand.Close));
            sections?.Add(new ExamineSection(!IsOn
                ? ExamineText.Get(ExamineCargoKeys.LabelerOff, ExamineCargoKeys.LabelerOffFallback)
                : string.IsNullOrEmpty(Text)
                    ? ExamineText.Get(ExamineCargoKeys.LabelerNoText, ExamineCargoKeys.LabelerNoTextFallback)
                    : ExamineText.Get(ExamineCargoKeys.LabelerText, ExamineCargoKeys.LabelerTextFallback, Text), ExamineBand.Close));
        }

        /// <summary>Server: turns it on or off; <paramref name="by"/> is asked for the text when it goes on.</summary>
        public void ServerTurnOn(bool on, InteractionEvent by)
        {
            if (this.RefuseOnClient()) return;
            _on.Value = on;
            Tell(GetComponentInParent<HumanInventory>(), on ? "You turn on the hand labeler." : "You turn off the hand labeler.");
            if (on && by != null)
            {
                TextAsked?.Invoke(by);
            }
        }

        /// <summary>Server: what its labels say from now on. False, changing nothing, for a text it can't print.</summary>
        public bool ServerSetText(string raw, HumanInventory user)
        {
            if (this.RefuseOnClient()) return false;
            if (!TryReadText(raw, out string text))
            {
                Tell(user, "Invalid text!");
                return false;
            }

            _text.Value = text;
            Tell(user, $"You set the text to '{text}'.");
            return true;
        }

        /// <summary>Server: sticks a label on <paramref name="thing"/>, or writes its text over the one it has.</summary>
        public bool ServerLabel(NetworkObject thing, HumanInventory user)
        {
            if (this.RefuseOnClient()) return false;
            string refusal = Refusal(thing);
            if (refusal != null || !SubSystems.TryGet(out NameLabelSubSystem labels))
            {
                Tell(user, refusal);
                return false;
            }

            bool covered = IsCovered(thing);
            bool renamed = NameLabelSubSystem.LabelOf(thing, covered) != null;
            string name = NameOf(thing);
            labels.ServerSet(thing, Text, covered);
            if (!renamed)
            {
                _labels.Value--;
            }

            DisposalEffects.Play(StickSound, thing.transform.position);
            Tell(user, renamed ? $"You change the label on the {name} to \"{Text}\"." : $"You label the {name} with \"{Text}\".");
            return true;
        }

        /// <summary>Server: peels the label off <paramref name="thing"/>.</summary>
        public bool ServerPeel(NetworkObject thing, HumanInventory user)
        {
            if (this.RefuseOnClient()) return false;
            bool covered = IsCovered(thing);
            if (NameLabelSubSystem.LabelOf(thing, covered) == null || !SubSystems.TryGet(out NameLabelSubSystem labels))
            {
                return false;
            }

            labels.ServerSet(thing, null, covered);
            DisposalEffects.Play(PeelSound, thing.transform.position);
            Tell(user, $"You remove the label from the {NameOf(thing)}.");
            return true;
        }

        private void ServerRefill(Item roll, HumanInventory user)
        {
            _labels.Value = FullRoll;
            ItemLifecycle.ServerDelete(roll);
            Tell(user, "You put in a new roll of labels.");
        }

        /// <summary>Why it can't label <paramref name="thing"/>, or null when it can; /tg/'s order.</summary>
        private string Refusal(NetworkObject thing)
        {
            string label = NameLabelSubSystem.LabelOf(thing, IsCovered(thing));
            return !IsLabelable(thing) ? "Can't label that!"
                : label == null && LabelsLeft <= 0 ? "No labels left!"
                : string.IsNullOrEmpty(Text) ? "No text set!"
                : label == Text ? "Already labelled!"
                : NameOf(thing).Length + Text.Length > MaxNameLength ? "Label too long!"
                : null;
        }

        private MachineVerb VerbFor(NetworkObject thing, int priority)
        {
            Sprite icon = InteractionIconLookup.Get(InteractionIcons.Type);
            return IsOn
                ? new MachineVerb("label", priority, icon, () => "Label", e => ServerLabel(thing, BodyOf(e)), _ => thing != null)
                : new MachineVerb("peel", priority, icon, () => "Remove label", e => ServerPeel(thing, BodyOf(e)),
                    _ => thing != null && NameLabelSubSystem.LabelOf(thing, IsCovered(thing)) != null);
        }

        /// <summary>What a label can go on: an item, or any other object that can be looked at. Never a body.</summary>
        private static NetworkObject LabelableOf(Component part)
        {
            if (part == null)
            {
                return null;
            }

            Item item = part.GetComponentInParent<Item>();
            NetworkObject thing = item != null ? item.NetworkObject : part.GetComponentInParent<NetworkObject>();
            return IsLabelable(thing) ? thing : null;
        }

        private static bool IsLabelable(NetworkObject thing) => thing != null && thing.IsSpawned
            && thing.GetComponentInChildren<IExaminable>() != null && !thing.TryGetComponent(out Entity _)
            && !thing.TryGetComponent(out ICreatureTraits _);

        private static bool IsCovered(NetworkObject thing) => thing.TryGetComponent(out IObjectCover cover) && cover.Covering;

        /// <summary>Its name without the label, in lower case for a line.</summary>
        private static string NameOf(NetworkObject thing)
        {
            string name = thing.TryGetComponent(out Item item)
                ? item.PlainName
                : new ExamineContentResolver().PlainName(thing.GetComponentInChildren<IExaminable>());
            return string.IsNullOrEmpty(name) ? "thing" : name.ToLowerInvariant();
        }

        private bool InHand(InteractionEvent interactionEvent) => HeldItems.IsItemInActorHands(interactionEvent?.Source, Item);

        private static Item RollIn(InteractionEvent interactionEvent)
        {
            Item held = HeldItems.GetHeldItem(interactionEvent);
            return held != null && held.TryGetComponent(out HandLabelerRefill _) ? held : null;
        }

        private static HumanInventory BodyOf(InteractionEvent interactionEvent) => interactionEvent.Source.GetActorComponent<HumanInventory>();

        private static void Tell(HumanInventory user, string text)
        {
            NetworkConnection connection = user != null ? user.Owner : null;
            SubSystems.GetOrNull<CommsSubSystem>()?.SendPrivateFeed(connection, FeedHeader, text);
        }

        /// <summary>An aimed click on nothing it can label: it doesn't put the labeler down.</summary>
        private sealed class MissVerb : IInteraction
        {
            private readonly HandLabeler _labeler;

            public MissVerb(HandLabeler labeler) => _labeler = labeler;

            public InteractionId Id => InteractionId.Of(GetType());

            public int Priority => AimedPriority;

            public string GetName(InteractionEvent interactionEvent) => _labeler.IsOn ? "Nothing to label" : "No label to remove";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Type);

            public bool CanInteract(InteractionEvent interactionEvent) => _labeler.InHand(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference) => false;
        }
    }
}
