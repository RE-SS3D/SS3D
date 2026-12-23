using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Firefighting;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Utils;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// /tg/'s spray bottle (cleaning.md §3). Held, a click squeezes a puff toward what was clicked: space cleaner cleans each
    /// floor tile the puff crosses, anything else lands on the last one. Used in the hand, the nozzle turns to a stream that
    /// reaches one tile. It is filled and emptied as any vessel is, so a click on one of those, or on a sink, doesn't spray.
    /// </summary>
    [RequireComponent(typeof(Item), typeof(SubstanceContainer))]
    public sealed class SprayBottle : InteractionTargetNetworkBehaviour, IToggleable, IInteractionSourceExtension, INotStoredByClick,
        IOpenSpaceSource, IExamineContentProvider, ITankFilled
    {
        // Over the pour amount's step, so the use key turns the nozzle, as /tg/'s attack_self does.
        private const int NozzlePriority = 50;

        // How high the nozzle is from the sprayer's feet, and a puff's flight, seconds.
        private const float NozzleHeight = 1.1f;
        private const float Flight = 0.3f;

        // Metres short of a tile's middle that something may stand and the puff still reach it: a shut door, not a wall.
        private const float OnTile = 0.15f;

        private readonly SyncVar<bool> _stream = new();
        private readonly List<Vector2Int> _tiles = new();

        private SubstanceContainer _container;
        private IInteraction[] _interactions;
        private SprayInteraction _spray;
        private float _nextSprayAt;

        public bool Stream => _stream.Value;

        public float TankFillMl => SprayBottleRules.TankFillMl;

        public bool GetState() => _stream.Value;

        protected override void OnAwake()
        {
            base.OnAwake();
            _container = GetComponent<SubstanceContainer>();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new ToggleInteraction
                {
                    OnName = "Set to stream",
                    OffName = "Set to spray",
                    Priority = NozzlePriority,
                    RangeCheck = false,
                    CanInteractCallback = InteractionFacing.ActsOnHeldItem,
                },
            };

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            foreach (IInteractionTarget target in targets)
            {
                if (TakesPour(target))
                {
                    return;
                }
            }

            interactions.Add(InteractionEntry.SourceOnly(_spray ??= new SprayInteraction(this)));
        }

        public void Toggle()
        {
            if (IsServerInitialized)
            {
                _stream.Value = !_stream.Value;
            }
        }

        /// <summary>Server: squeezes a puff from <paramref name="user"/> toward <paramref name="point"/>. False when none came.</summary>
        public bool ServerSpray(Entity user, Vector3 point)
        {
            if (!IsServerInitialized || user == null || Time.time < _nextSprayAt
                || !SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                return false;
            }

            _nextSprayAt = Time.time + SprayBottleRules.Cooldown;
            float millilitres = _container.TransferAmountMl;
            if (_container.CurrentVolumeMl < millilitres)
            {
                if (SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Narrate(ActionMessageKeys.SprayNotEnough, null, user.NetworkObject, NetworkObject, ActionVisibility.TargetOnly);
                }

                return false;
            }

            Vector3 feet = user.transform.position;
            Vector3 nozzle = feet + (Vector3.up * NozzleHeight);
            bool cleans = _container.GetVolume(CoreReagents.SpaceCleaner) >= _container.CurrentVolumeMl * SprayBottleRules.CleanShare;
            Color colour = LiquidDrops.ColourOf(FloorLiquidKinds.Current, _container.Entries);
            Vector3 end = ServerCross(liquids, nozzle, point, feet.y, cleans);
            if (cleans || !liquids.Moves.PourOut(end, _container, millilitres))
            {
                _container.RemoveVolume(cleans ? MatterAccount.Structure : MatterAccount.Space, millilitres);
            }

            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, FirefightingAudioTrackIds.Spray, nozzle, NetworkObject, false, 0.25f,
                    Random.Range(1.6f, 1.8f), 1f, 10f);
            }

            Vector3 velocity = ((end + (Vector3.up * 0.2f) - nozzle) / Flight) - (Physics.gravity * (0.5f * Flight));
            ObserversSpray(nozzle, velocity, colour, millilitres * 0.001f);
            return true;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            string line = _stream.Value
                ? ExamineText.Get(ExamineDeviceKeys.SprayStream, ExamineDeviceKeys.SprayStreamFallback)
                : ExamineText.Get(ExamineDeviceKeys.SpraySpray, ExamineDeviceKeys.SpraySprayFallback);
            sections.Add(new ExamineSection(line, ExamineBand.Close));
        }

        // The tiles the puff crosses, up to a wall or a shut door, cleaned on the way; where it stopped.
        private Vector3 ServerCross(FloorLiquidSubSystem liquids, Vector3 nozzle, Vector3 point, float floor, bool cleans)
        {
            SprayBottleRules.Tiles(new Vector2(nozzle.x, nozzle.z), new Vector2(point.x, point.z),
                _stream.Value ? SprayBottleRules.StreamRange : SprayBottleRules.SprayRange, _tiles);
            LayerMask cover = LayerMask.GetMask("Default", "Walls");
            Vector3 end = new(nozzle.x, floor, nozzle.z);
            foreach (Vector2Int tile in _tiles)
            {
                Vector3 at = new(tile.x, floor, tile.y);
                Vector3 over = at + (Vector3.up * NozzleHeight);
                if (!LineOfSight.HasLineOfSight(nozzle, over, cover, out RaycastHit hit, QueryTriggerInteraction.Ignore)
                    && hit.distance < Vector3.Distance(nozzle, over) - OnTile)
                {
                    break;
                }

                end = at;
                if (cleans)
                {
                    FloorLitter.ServerClear(at);
                    liquids.ServerMop(at, 0f, null, 0f);
                }
            }

            return end;
        }

        // A sink or a vessel that is poured by hand: a click on it fills or pours, it doesn't spray.
        private bool TakesPour(IInteractionTarget target)
        {
            if (target is not IGameObjectProvider provider || provider.GameObject == null)
            {
                return false;
            }

            if (provider.GameObject.GetComponentInParent<Sink>() != null)
            {
                return true;
            }

            PlacedTileObject placed = provider.GameObject.GetComponentInParent<PlacedTileObject>();
            SubstanceContainer other = placed != null
                ? placed.GetComponentInChildren<SubstanceContainer>()
                : provider.GameObject.GetComponent<SubstanceContainer>();
            return other != null && other != _container && other.PoursByHand && !other.Locked;
        }

        [ObserversRpc]
        private void ObserversSpray(Vector3 from, Vector3 velocity, Color colour, float litres) =>
            LiquidDrops.Splash(from, velocity, 0.7f, colour, litres, Flight);

        private sealed class SprayInteraction : IOpenSpaceInteraction
        {
            private readonly SprayBottle _bottle;

            public SprayInteraction(SprayBottle bottle) => _bottle = bottle;

            /// <summary>Over machine panels (50–99), as an extinguisher's spray: /tg/'s bottle takes the click.</summary>
            public int Priority => 95;

            public string GetName(InteractionEvent interactionEvent) => _bottle.Stream ? "Squirt" : "Spray";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

            public bool CanInteract(InteractionEvent interactionEvent) => _bottle != null && interactionEvent.HasPoint;

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                Entity user = interactionEvent.Source.GetComponentInParent<Entity>();
                if (user != null)
                {
                    _bottle.ServerSpray(user, interactionEvent.Point);
                }

                return false;
            }
        }
    }
}
