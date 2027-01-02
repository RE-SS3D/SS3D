using System;
using System.Collections.Generic;
using System.IO;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Computers;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Text from one person's device to another's (pda.md §4; /tg/ <c>messenger_program.dm</c>). A person is reached at the
    /// device that holds their card. Both ends need a card and a signal; each keeps its own copy of what was said, and one
    /// that is switched off still collects. A PDA shows all it kept to whoever carries it. A computer is everyone's, so it
    /// shows each card only that card's own; in /tg/ the messenger doesn't run on one at all.
    /// </summary>
    public sealed class MessagingApp : ComputerApp
    {
        public const string AppId = "messaging";

        /// <summary>Sends <see cref="ComputerInput.Text"/> to the person whose record is <see cref="ComputerInput.Value"/>.</summary>
        public const byte Send = 1;

        /// <summary>The conversation with that person is on the screen.</summary>
        public const byte MarkRead = 2;

        /// <summary>Forgets why the last message didn't go.</summary>
        public const byte Dismiss = 3;

        public const int MessageLength = 200;

        /// <summary>/tg/'s <c>last_text</c> cooldown.</summary>
        private const double SecondsBetween = 1d;

        private readonly List<Conversation> _conversations = new();
        private MessageRefusal _refusal;
        private double _nextSend;
        private int _shownPeople;

        public override string Id => AppId;

        public override int MaxTextLength => MessageLength;

        public override bool HasNews => _conversations.Exists(conversation => conversation.Unread && IsShown(conversation));

        /// <summary>Those the device shows now, the last written in first.</summary>
        public IReadOnlyList<Conversation> Conversations => _conversations.FindAll(IsShown);

        /// <summary>Not among the people others can write to: an operative's PDA, or a computer someone only sat down at.</summary>
        private bool IsHidden => Device.Unlisted || Device.CardIsWorn;

        private CrewRecordId Owner => Device.Card != null ? Device.Card.BoundRecordId : default;

        public override void Write(BinaryWriter data)
        {
            MessagingReport report = new() { Refusal = _refusal };

            // Without a card nobody can read what is on it.
            if (!Owner.IsNone)
            {
                report.Conversations.AddRange(Conversations);
                AddPeople(report.People);
            }

            report.Write(data);
        }

        public override void Input(in ComputerInput input)
        {
            CrewRecordId with = new(unchecked((uint)input.Value));
            if (Owner.IsNone || with.IsNone)
            {
                return;
            }

            switch (input.Action)
            {
                case Send:
                {
                    _refusal = TrySend(with, input.Text);
                    Changed();
                    break;
                }

                case MarkRead when Find(with) is { Unread: true } conversation:
                {
                    conversation.Unread = false;
                    Changed();
                    break;
                }

                case Dismiss when _refusal != MessageRefusal.None:
                {
                    _refusal = MessageRefusal.None;
                    Changed();
                    break;
                }
            }
        }

        public override void OnClosed() => _refusal = MessageRefusal.None;

        /// <summary>While it is open, the list of people follows the cards going in and out of other devices.</summary>
        public override void Run(float seconds)
        {
            if (!IsOpen)
            {
                return;
            }

            List<(CrewRecordId Id, string Name, string Job)> people = new();
            AddPeople(people);
            HashCode hash = default;
            foreach ((CrewRecordId id, string name, string job) in people)
            {
                hash.Add(id);
                hash.Add(name);
                hash.Add(job);
            }

            int now = hash.ToHashCode();
            if (now != _shownPeople)
            {
                _shownPeople = now;
                Changed();
            }
        }

        protected override void OnInstalled() => SceneRegistry<MessagingApp>.Register(this);

        protected override void OnRemoved() => SceneRegistry<MessagingApp>.Unregister(this);

        private MessageRefusal TrySend(CrewRecordId to, string text)
        {
            if (!CommsSubSystem.TryNormalizeText(text, out string words))
            {
                return MessageRefusal.None;
            }

            if (!Device.HasSignal)
            {
                return MessageRefusal.NoSignal;
            }

            double now = Time.unscaledTimeAsDouble;
            if (now < _nextSend)
            {
                return MessageRefusal.TooSoon;
            }

            List<MessagingApp> devices = DevicesOf(to);
            if (devices.Count == 0)
            {
                return MessageRefusal.NotReached;
            }

            ComputerDevice other = devices[0].Device;

            _nextSend = now + SecondsBetween;
            string time = StationTime;
            Keep(to, true, time, words, other).Unread = false;
            foreach (MessagingApp device in devices)
            {
                device.Receive(this, time, words);
            }

            Report($"[PDA] [{NameOf(Device)}] to [{NameOf(other)}] {words}");
            return MessageRefusal.None;
        }

        private void Receive(MessagingApp from, string time, string words)
        {
            Keep(from.Owner, false, time, words, from.Device).Unread = true;
            Device.ServerChanged();
            Device.ServerAlert();
            if (Device.TryGetHolder(out HumanInventory holder) && SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.SendPrivateFeed(holder.Owner, "PDA: " + NameOf(from.Device), words);
            }
        }

        private Conversation Keep(CrewRecordId with, bool mine, string time, string words, ComputerDevice other)
        {
            Conversation conversation = Find(with) ?? new Conversation(with, string.Empty, string.Empty) { Of = Owner };
            _conversations.Remove(conversation);
            _conversations.Insert(0, conversation);
            conversation.Add(mine, time, words, other.Card.OwnerName ?? string.Empty, other.Card.RoleName ?? string.Empty);
            return conversation;
        }

        private bool IsShown(Conversation conversation) => Device.Kind != ComputerKinds.Computer || conversation.Of == Owner;

        private Conversation Find(CrewRecordId with) => _conversations.Find(conversation => conversation.With == with && IsShown(conversation));

        /// <summary>
        /// The devices that go by this person's card and have a signal: their PDA, and the computer they are at. Someone
        /// with only hidden ones is found by those they wrote to first, so trying record numbers finds nobody.
        /// </summary>
        private List<MessagingApp> DevicesOf(CrewRecordId person)
        {
            List<MessagingApp> devices = new();
            foreach (MessagingApp app in SceneRegistry<MessagingApp>.All)
            {
                if (app != this && app.Owner == person && app.Device.HasSignal)
                {
                    devices.Add(app);
                }
            }

            if (Find(person) == null && devices.TrueForAll(app => app.IsHidden))
            {
                devices.Clear();
            }

            return devices;
        }

        private void AddPeople(List<(CrewRecordId Id, string Name, string Job)> people)
        {
            foreach (MessagingApp app in SceneRegistry<MessagingApp>.All)
            {
                CrewRecordId person = app.Owner;
                if (app != this && !app.IsHidden && !person.IsNone && person != Owner && !people.Exists(known => known.Id == person))
                {
                    people.Add((person, app.Device.Card.OwnerName ?? string.Empty, app.Device.Card.RoleName ?? string.Empty));
                }
            }

            people.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        }

        private static string NameOf(ComputerDevice device) => $"{device.Card.OwnerName} ({device.Card.RoleName})";

        private static void Report(string line)
        {
            if (SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.ServerKeepOnRecord(line);
            }
        }
    }
}
