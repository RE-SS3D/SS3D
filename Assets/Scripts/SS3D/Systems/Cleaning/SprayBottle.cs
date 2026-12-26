using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat.Interactions;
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
    /// /tg/'s spray bottle (cleaning.md §3). Held, a click squeezes a puff toward what was clicked: space cleaner comes
    /// down on each floor tile up to there, cleans it and washes who and what is on it, and anything else in the bottle is
    /// shared out over them (<see cref="SprayPuff"/>). Used in the hand, the nozzle turns to a stream that
    /// reaches one tile. It is filled and emptied as any vessel is, so a click on one of those, or on a sink, doesn't spray.
    /// The right button holds it aimed (<see cref="IAimedTool"/>), as a gun is: raised, a click only sprays, whatever is under
    /// the cursor, and the throw key turns the nozzle (owner, 2026-12-23).
    /// </summary>
    [RequireComponent(typeof(Item), typeof(SubstanceContainer))]
    public sealed class SprayBottle : InteractionTargetNetworkBehaviour, IToggleable, IInteractionSourceExtension, INotStoredByClick,
        IOpenSpaceSource, IExamineContentProvider, ITankFilled, IAimedTool
    {
        // Over the pour amount's step, so the use key turns the nozzle, as /tg/'s attack_self does.
        private const int NozzlePriority = 50;

        // How high the nozzle is from the sprayer's feet.
        private const float NozzleHeight = 1.1f;

        // Metres short of a tile's middle that something may stand and the puff still reach it: a shut door, not a wall.
        private const float OnTile = 0.15f;

        private readonly SyncVar<bool> _stream = new();
        private readonly List<Vector2Int> _tiles = new();

        private SubstanceContainer _container;
        private IInteraction[] _interactions;
        private SprayInteraction _spray;
        private float _nextSprayAt;

        // The owner's aim, ahead of the stance the server goes by.
        private bool _aimed;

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
            bool aimed = _aimed || AimHold.IsRaised(context);
            foreach (IInteractionTarget target in targets)
            {
                if (!aimed && TakesPour(target))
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

        void IAimedTool.SetAimed(bool aimed) => _aimed = aimed;

        // One nozzle, nothing to mirror.
        void IAimedTool.ServerTurn(bool flip) => Toggle();

        /// <summary>Server: squeezes a puff from <paramref name="user"/> toward <paramref name="point"/>. False when none came.</summary>
        public bool ServerSpray(Entity user, Vector3 point)
        {
            if (!IsServerInitialized || user == null || Time.time < _nextSprayAt)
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
            Vector2 from = new(nozzle.x, nozzle.z);
            bool blocked = Cross(nozzle, point, out Vector3 wall);

            // It doesn't get on who squeezes it, unless they aim at the floor they stand on.
            Entity spared = blocked || _tiles[0] != SprayBottleRules.TileOf(from) ? user : null;
            Vector2Int[] tiles = _tiles.ToArray();
            if (cleans)
            {
                _container.RemoveVolume(MatterAccount.Structure, millilitres);
            }

            SprayPuff.ServerBegin(from, feet.y, tiles, spared, cleans ? null : _container, millilitres / tiles.Length);

            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, FirefightingAudioTrackIds.Spray, nozzle, NetworkObject, false, 0.25f,
                    1.7f * SoundPitch.Vary(), 1f, 10f);
            }

            ObserversSpray(nozzle, feet.y, tiles, blocked, wall, colour, cleans, spared != null ? spared.NetworkObject : null);
            return true;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            string line = _stream.Value
                ? ExamineText.Get(ExamineDeviceKeys.SprayStream, ExamineDeviceKeys.SprayStreamFallback)
                : ExamineText.Get(ExamineDeviceKeys.SpraySpray, ExamineDeviceKeys.SpraySprayFallback);
            sections.Add(new ExamineSection(line, ExamineBand.Close));
        }

        // Fills the tiles the puff comes down on, along a wall in its way, up to a shut door. True where it can't leave the
        // sprayer's own tile: it runs down onto that, which cleans the walls beside it.
        private bool Cross(Vector3 nozzle, Vector3 point, out Vector3 wall)
        {
            Vector2 from = new(nozzle.x, nozzle.z);
            Vector2Int own = SprayBottleRules.TileOf(from);
            LayerMask cover = LayerMask.GetMask("Default", "Walls");
            Vector3? first = null;
            SprayBottleRules.Tiles(from, new Vector2(point.x, point.z), _stream.Value ? SprayBottleRules.StreamRange : SprayBottleRules.SprayRange,
                _tiles, Step);
            wall = first ?? default;
            if (_tiles.Count > 0)
            {
                return false;
            }

            _tiles.Add(own);
            return true;

            SprayStep Step(Vector2Int here, Vector2Int next)
            {
                Vector3 start = here == own ? nozzle : new Vector3(here.x, nozzle.y, here.y);
                Vector3 over = new(next.x, nozzle.y, next.y);
                if (LineOfSight.HasLineOfSight(start, over, cover, out RaycastHit hit, QueryTriggerInteraction.Ignore))
                {
                    return SprayStep.Open;
                }

                first ??= hit.point;
                return hit.distance >= Vector3.Distance(start, over) - OnTile ? SprayStep.Last : SprayStep.Shut;
            }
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
        private void ObserversSpray(Vector3 nozzle, float floor, Vector2Int[] tiles, bool blocked, Vector3 wall, Color colour, bool cleans, NetworkObject spared)
        {
            // Out of the bottle as this client sees it held.
            Vector3 from = nozzle;
            if (TryGetComponent(out RangedItemExtension held))
            {
                held.GetMuzzleWorldPose(out from, out _);
            }

            SprayPuffView.Play(from, new Vector2(nozzle.x, nozzle.z), floor, tiles, blocked ? wall : null, colour, cleans,
                spared != null ? spared.GetComponent<Entity>() : null);
        }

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
