using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Assembly;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Gamemodes;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// A grenade as /tg/ has them (<c>_grenade.dm</c>): primed by Use or by throwing it, it goes off when its fuse runs out,
    /// wherever it is by then, a hand or a bag included. A screwdriver sets the fuse shorter. What it does then is the
    /// subclass's (<see cref="ServerGoOff"/>).
    /// </summary>
    [RequireComponent(typeof(Item))]
    public abstract class Grenade : InteractionTargetNetworkBehaviour, IThrowReleaseHandler, IExamineContentProvider
    {
        /// <summary>/tg/ <c>det_time</c>.</summary>
        public const float LongFuseSeconds = 5f;

        /// <summary>What a screwdriver sets the fuse to, and back.</summary>
        public const float ShortFuseSeconds = 3f;

        [SerializeField] private string _primeSound;

        private readonly SyncVar<bool> _primed = new();
        private readonly SyncVar<bool> _shortFuse = new();

        private IInteraction[] _interactions;
        private float _goesOffAt;
        private bool _spent;

        public bool Primed => _primed.Value;

        public float FuseSeconds => _shortFuse.Value ? ShortFuseSeconds : LongFuseSeconds;

        /// <summary>Lobbed, as a grenade is.</summary>
        public bool UsesGrenadeThrow => true;

        protected Item Item { get; private set; }

        /// <summary>Server: the ckey of whoever primed it, for the log; null if nobody did.</summary>
        protected string PrimedBy { get; private set; }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[] { new PrimeInteraction(this), new FuseInteraction(this) };

        public void ServerOnThrown(string throwerCkey) => ServerPrime(null, throwerCkey);

        public void ServerPrime(NetworkObject actor, string ckey = null)
        {
            if (!IsServerInitialized || _primed.Value || _spent)
            {
                return;
            }

            PrimedBy = ckey;
            _goesOffAt = Time.time + FuseSeconds;
            _primed.Value = true;
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, _primeSound, transform.position, NetworkObject, false, 0.6f, 1.15f * SoundPitch.Vary(), 1f, 10f);
            }

            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.PrimeGrenade, actor, null, NetworkObject, ActionVisibility.Public);
            }
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections.Add(new ExamineSection(
                ExamineText.Get(ExamineDeviceKeys.GrenadeFuse, ExamineDeviceKeys.GrenadeFuseFallback, FuseSeconds),
                ExamineBand.Close));
            if (_primed.Value)
            {
                sections.Add(new ExamineSection(
                    ExamineText.Get(ExamineDeviceKeys.GrenadePrimed, ExamineDeviceKeys.GrenadePrimedFallback)));
            }
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            Item = GetComponent<Item>();
        }

        /// <summary>
        /// Server: the fuse has run out at <paramref name="at"/>, with <paramref name="holder"/> if somebody has it in a hand or a
        /// bag. The grenade is gone right after.
        /// </summary>
        protected abstract void ServerGoOff(Vector3 at, Entity holder);

        private void Update()
        {
            if (!IsServerInitialized || !_primed.Value || _spent || Time.time < _goesOffAt)
            {
                return;
            }

            _spent = true;
            // In a hand or a bag it goes off where its holder is.
            Entity holder = Item.Container != null ? Item.Container.GetComponentInParent<Entity>() : null;
            Vector3 at = holder != null ? holder.transform.position
                : Item.Container != null ? Item.Container.transform.position : transform.position;
            ServerGoOff(at, holder);
            ItemLifecycle.ServerDelete(Item);
        }

        private static NetworkObject ActorOf(InteractionEvent interactionEvent)
        {
            Hand hand = interactionEvent.Source.GetRootSource() as Hand;
            Entity entity = hand != null ? hand.GetComponentInParent<Entity>() : null;
            return entity != null ? entity.NetworkObject : null;
        }

        /// <summary>Use on the grenade in hand.</summary>
        private sealed class PrimeInteraction : IInteraction
        {
            private readonly Grenade _grenade;

            public PrimeInteraction(Grenade grenade) => _grenade = grenade;

            public int Priority => 40;

            public string GetName(InteractionEvent interactionEvent) => $"Prime ({_grenade.FuseSeconds:0} seconds)";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Power;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _grenade != null && !_grenade._primed.Value && InteractionFacing.ActsOnHeldItem(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    NetworkObject actor = ActorOf(interactionEvent);
                    _grenade.ServerPrime(actor, GamemodeEventLog.CkeyOf(actor));
                }

                return false;
            }
        }

        /// <summary>A screwdriver on a grenade lying about: its fuse to three seconds, or back to five.</summary>
        private sealed class FuseInteraction : IInteraction, IToolInteraction
        {
            private readonly Grenade _grenade;

            public FuseInteraction(Grenade grenade) => _grenade = grenade;

            public int Priority => 45;

            public string GetName(InteractionEvent interactionEvent) => "Change fuse";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Power;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _grenade != null && !_grenade._primed.Value && _grenade.Item.Container == null
                && AssemblyToolCheck.MatchesTool(AssemblyToolCheck.GetHeldItem(interactionEvent), AssemblyToolKind.Screwdriver)
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!CanInteract(interactionEvent) || !_grenade.IsServerInitialized)
                {
                    return false;
                }

                _grenade._shortFuse.Value = !_grenade._shortFuse.Value;
                AssemblyToolAudio.ServerPlayScrewdriver(_grenade.transform.position);
                NetworkObject actor = ActorOf(interactionEvent);
                if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Tell(ActionMessageKeys.GrenadeFuseSet, actor, _grenade.FuseSeconds.ToString("0"));
                }

                return false;
            }
        }
    }
}
