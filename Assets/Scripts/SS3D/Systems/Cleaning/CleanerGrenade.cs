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
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// /tg/'s cleaner grenade (cleaning.md §3): primed by Use or by throwing it, it bursts into cleaner foam
    /// (<see cref="CleanerFoam"/>) when its fuse runs out, wherever it is by then. A screwdriver sets the fuse shorter.
    /// </summary>
    [RequireComponent(typeof(Item))]
    public sealed class CleanerGrenade : InteractionTargetNetworkBehaviour, IThrowReleaseHandler, IExamineContentProvider
    {
        [SerializeField] private string _primeSound;

        private readonly SyncVar<bool> _primed = new();
        private readonly SyncVar<bool> _shortFuse = new();

        private Item _item;
        private IInteraction[] _interactions;
        private float _burstAt;
        private bool _spent;

        public bool Primed => _primed.Value;

        public float FuseSeconds => _shortFuse.Value ? CleanerFoamRules.ShortFuseSeconds : CleanerFoamRules.FuseSeconds;

        /// <summary>Lobbed, as a grenade is.</summary>
        public bool UsesGrenadeThrow => true;

        protected override void OnAwake()
        {
            base.OnAwake();
            _item = GetComponent<Item>();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[] { new PrimeInteraction(this), new FuseInteraction(this) };

        public void ServerOnThrown(string throwerCkey) => ServerPrime(null);

        public void ServerPrime(NetworkObject actor)
        {
            if (!IsServerInitialized || _primed.Value || _spent)
            {
                return;
            }

            _burstAt = Time.time + FuseSeconds;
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

        private void Update()
        {
            if (IsServerInitialized && _primed.Value && !_spent && Time.time >= _burstAt)
            {
                ServerBurst();
            }
        }

        private void ServerBurst()
        {
            _spent = true;
            // In a hand or a bag it bursts where its holder is.
            Vector3 at = transform.position;
            if (_item.Container != null)
            {
                Entity holder = _item.Container.GetComponentInParent<Entity>();
                at = holder != null ? holder.transform.position : _item.Container.transform.position;
            }

            if (CleanerFoam.ServerBurst(at, out float floor, out int mapId, out Vector2Int[] tiles, out byte[] steps, out byte[] walled))
            {
                RpcFoam(floor, mapId, tiles, steps, walled);
            }

            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, FloorLiquidAudio.Splash, at, null, false, 0.9f, 0.8f * SoundPitch.Vary(), 1f, 14f);
            }

            ItemLifecycle.ServerDelete(_item);
        }

        [ObserversRpc]
        private void RpcFoam(float floor, int mapId, Vector2Int[] tiles, byte[] steps, byte[] walled) =>
            CleanerFoamView.Play(floor, mapId, tiles, steps, walled);

        private static NetworkObject ActorOf(InteractionEvent interactionEvent)
        {
            Hand hand = interactionEvent.Source.GetRootSource() as Hand;
            Entity entity = hand != null ? hand.GetComponentInParent<Entity>() : null;
            return entity != null ? entity.NetworkObject : null;
        }

        /// <summary>Use on the grenade in hand.</summary>
        private sealed class PrimeInteraction : IInteraction
        {
            private readonly CleanerGrenade _grenade;

            public PrimeInteraction(CleanerGrenade grenade) => _grenade = grenade;

            public int Priority => 40;

            public string GetName(InteractionEvent interactionEvent) => $"Prime ({_grenade.FuseSeconds:0} seconds)";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Power;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _grenade != null && !_grenade._primed.Value && InteractionFacing.ActsOnHeldItem(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent))
                {
                    _grenade.ServerPrime(ActorOf(interactionEvent));
                }

                return false;
            }
        }

        /// <summary>A screwdriver on a grenade lying about: its fuse to three seconds, or back to five.</summary>
        private sealed class FuseInteraction : IInteraction, IToolInteraction
        {
            private readonly CleanerGrenade _grenade;

            public FuseInteraction(CleanerGrenade grenade) => _grenade = grenade;

            public int Priority => 45;

            public string GetName(InteractionEvent interactionEvent) => "Change fuse";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Power;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _grenade != null && !_grenade._primed.Value && _grenade._item.Container == null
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
