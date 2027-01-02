using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using UnityEngine;

namespace SS3D.Systems.Cargo.Mail
{
    /// <summary>
    /// A letter or a thick envelope from CentCom (cargo.md §6a, /tg/ <c>obj/item/mail</c>): only whoever it is for can open it,
    /// whatever ID they carry. In the colour of the department that pays them. A destination tagger works on it, and disposals
    /// route it, as a parcel.
    /// </summary>
    public sealed class MailPiece : NetworkActor, IInteractionTarget, IExamineNameProvider, IExamineContentProvider, IDisposalDelivery,
        IPersistentSetup
    {
        [SerializeField] private AttachedContainer _contents;

        [SerializeField] private MeshRenderer _paper;

        [SerializeField, Tooltip("What its name starts with: mail or envelope.")]
        private string _kind = "mail";

        [SerializeField, Tooltip("How many things are in it.")]
        private int _goodies = 1;

        [SerializeField, Tooltip("Its paper by who pays the addressee, in the order of Department; the first is for everybody else.")]
        private Material[] _colours = System.Array.Empty<Material>();

        private readonly SyncVar<string> _title = new(string.Empty);
        private readonly SyncVar<string> _addressee = new(string.Empty);
        private readonly SyncVar<byte> _colour = new();
        private readonly SyncVar<byte> _destination = new();

        /// <summary>Server: whose it is; null for junk mail, and once they have left for good, when anybody may open it.</summary>
        private Mind _mind;

        private bool _isJunk = true;
        private IInteraction[] _interactions;

        public AttachedContainer Contents => _contents;

        /// <summary>"mail for Ada Vance (Doctor)"; empty for one nobody wrote.</summary>
        public string Title => _title.Value;

        public DisposalDestination Destination => (DisposalDestination)_destination.Value;

        public void ServerSetDestination(DisposalDestination destination)
        {
            if (this.RefuseOnClient()) return;
            _destination.Value = (byte)destination;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _colour.OnChange += (_, _, _) => ApplyColour();
        }

        /// <summary>Server: writes the name on it and puts in what they get.</summary>
        public void ServerAddress(MailAddressee to)
        {
            if (this.RefuseOnClient()) return;
            _mind = to.Mind;
            _isJunk = false;
            _addressee.Value = to.Name;
            _title.Value = $"{_kind} for {to.Name} ({to.Job})";
            _colour.Value = (byte)to.PayDepartment;
            ApplyColour();
            for (int i = 0; i < _goodies; i++)
            {
                Item goody = ServerPut(MailGoodies.Draw(to.Job, most => Random.Range(0, most)));
                if (goody != null && goody.TryGetComponent(out SpaceCash cash))
                {
                    cash.ServerSetCredits(MailGoodies.DrawBill(most => Random.Range(0, most)));
                }
            }
        }

        /// <summary>Server: makes it junk, for anybody.</summary>
        public void ServerMakeJunk()
        {
            if (this.RefuseOnClient()) return;
            (string title, string letter) = JunkMail.Write(_kind, most => Random.Range(0, most));
            _title.Value = title;
            Item inside = ServerPut(letter == null ? Items.AshPile : Items.Paper);
            if (letter != null && inside != null && inside.TryGetComponent(out NetworkedCanvas sheet))
            {
                sheet.ServerPrint(0, JunkMail.Print(letter, PaperSettings.Get().PrintFont));
                sheet.ServerSetTitle("important document");
            }
        }

        /// <summary>Server: whether it is theirs to open. Anybody's when it is for nobody, or for somebody who is gone.</summary>
        public bool ServerMayOpen(Mind opener)
        {
            if (this.RefuseOnClient()) return false;
            return _mind == null || _mind == opener;
        }

        /// <summary>Server: what is in it goes to the hand that held it, or at the feet of <paramref name="actor"/>, and the paper is gone.</summary>
        public void ServerOpen(NetworkObject actor)
        {
            if (this.RefuseOnClient()) return;
            if (!TryGetComponent(out Item letter) || letter.Deleting)
            {
                return;
            }

            AttachedContainer hand = letter.Container;
            Vector3 at = actor != null ? actor.transform.position : transform.position;
            Item[] inside = _contents.Items.Where(item => item != null).ToArray();
            foreach (Item item in inside)
            {
                _contents.RemoveItem(item);
            }

            DisposalEffects.Play(DisposalAudioTrackIds.UnwrapRip, at);
            if (!_isJunk && SubSystems.TryGet(out CargoShuttleSubSystem shuttle))
            {
                shuttle.ServerMail.CountOpened();
            }

            letter.Delete();
            foreach (Item item in inside)
            {
                if (hand == null || !hand.AddItem(item))
                {
                    ItemLifecycle.ServerReleaseToWorld(item, at, Quaternion.identity, onSurface: true);
                }
            }
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[] { new DisposalTagInteraction(this), new OpenInteraction(this) };

        string IExamineNameProvider.ExamineName(string name) => string.IsNullOrEmpty(Title) ? name : Title;

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (!string.IsNullOrEmpty(_addressee.Value))
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.Mail, ExamineCargoKeys.MailFallback, _addressee.Value), ExamineBand.Close));
            }

            if (Destination != DisposalDestination.None)
            {
                sections.Add(new ExamineSection(ExamineText.Get(DisposalExamineKeys.Tag, DisposalExamineKeys.TagFallback,
                    DisposalDestinations.NameOf(Destination)), ExamineBand.Close));
            }
        }

        string IPersistentSetup.SetupKey => "mail.address";

        string IPersistentSetup.CaptureSetup() => Title.Length == 0 && Destination == DisposalDestination.None ? null
            : JsonUtility.ToJson(new AddressSetup { title = Title, addressee = _addressee.Value, colour = _colour.Value, destination = _destination.Value });

        /// <summary>What is written on it. Whoever it was for isn't in this round, so anybody may open it, and it counts for nothing.</summary>
        void IPersistentSetup.RestoreSetup(string json)
        {
            if (this.RefuseOnClient()) return;
            AddressSetup saved = string.IsNullOrEmpty(json) ? new AddressSetup() : JsonUtility.FromJson<AddressSetup>(json);
            _title.Value = saved.title;
            _addressee.Value = saved.addressee;
            _colour.Value = saved.colour;
            _destination.Value = saved.destination;
            ApplyColour();
        }

        private Item ServerPut(string id)
        {
            if (this.RefuseOnClient()) return null;
            return SubSystems.TryGet(out ItemSubSystem items) ? items.SpawnItemInContainer(id, _contents) : null;
        }

        private void ApplyColour()
        {
            if (_paper != null && _colours.Length > 0)
            {
                _paper.sharedMaterial = _colours[_colour.Value < _colours.Length ? _colour.Value : 0];
            }
        }

        [System.Serializable]
        private sealed class AddressSetup
        {
            public string title = string.Empty;
            public string addressee = string.Empty;
            public byte colour;
            public byte destination;
        }

        /// <summary>Held, it is opened by using it (/tg/ <c>mail/attack_self</c>). Whose it is only the server knows, so that waits for Start.</summary>
        private sealed class OpenInteraction : DelayedInteraction, IInteraction
        {
            private const float Seconds = 1.5f;

            private readonly MailPiece _mail;

            public OpenInteraction(MailPiece mail)
            {
                _mail = mail;
                Delay = Seconds;
            }

            public int Priority => 5;

            public override string GetName(InteractionEvent interactionEvent) => "Open mail";

            public override Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Open);

            public override bool CanInteract(InteractionEvent interactionEvent) =>
                _mail != null && _mail.TryGetComponent(out Item letter) && HeldItems.IsItemInActorHands(interactionEvent?.Source, letter);

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                NetworkObject actor = InteractionActor.Of(interactionEvent);
                Mind opener = actor != null && actor.TryGetComponent(out Entity entity) ? entity.Mind : null;
                if (_mail.ServerMayOpen(opener))
                {
                    return base.Start(interactionEvent, reference);
                }

                if (SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Warn(ActionMessageKeys.MailNotYours, actor);
                }

                return false;
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    _mail.ServerOpen(InteractionActor.Of(interactionEvent));
                }
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference) => ReleaseCancelHooks();
        }
    }
}
