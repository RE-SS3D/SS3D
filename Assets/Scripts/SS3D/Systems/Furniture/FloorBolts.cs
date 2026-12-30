using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Construction;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Secures furniture where it stands with a wrench (/tg/'s <c>default_unfasten_wrench</c>). Bolted, it can't be dragged or
    /// carried; loose, it can (<see cref="Draggable"/>, or a tabletop machine's <see cref="CarriedMachine"/>), and it is off the power grid. Bolting it down registers it on the tile it stands on
    /// (<see cref="TileRelocation"/>). Documents/design/construction.md, Securing furniture.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject))]
    public sealed class FloorBolts : InteractionTargetNetworkBehaviour, IDragLock, IFloorAnchor, IEditableSetup
    {
        /// <summary>/tg/'s 2 seconds.</summary>
        public const float WrenchSeconds = 2f;

        [SerializeField] private bool _boltedByDefault = true;

        [SerializeField, Tooltip("How long the wrench takes, for what /tg/ makes slower than furniture.")]
        private float _wrenchSeconds = WrenchSeconds;

        public float Seconds => _wrenchSeconds;

        // Off the prefab's default rather than the state itself, so it reads right before the network starts.
        private readonly SyncVar<bool> _changed = new();

        public bool Anchored => _boltedByDefault != _changed.Value;

        public bool DragLocked => Anchored;

        public string SetupKey => "floorBolts";

        private TileMap Map => TileMaps.MapUnder(GetComponent<PlacedTileObject>());

        /// <summary>Running machines stay put, as /tg/'s generator does.</summary>
        private bool IsRunning => TryGetComponent(out GenericToggleInteractionTarget toggle) && toggle.GetState();

        public bool CanUnbolt => Anchored && !IsRunning && !(TryGetComponent(out IBoltLock bolted) && bolted.BoltLocked);

        public bool CanBoltDown(TileMap map) =>
            !Anchored && !(TryGetComponent(out Draggable draggable) && draggable.Dragged)
            && !(TryGetComponent(out CarriedMachine machine) && machine.IsCarried)
            && TileRelocation.CanStandOn(map, GetComponent<PlacedTileObject>(), TileRelocation.CellAt(map, transform.position));

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new WrenchInteraction(this) };

        /// <summary>Server: undoes the bolts, or secures it on the tile it stands on. False when it can't.</summary>
        public bool ServerSetBolted(TileMap map, bool bolted)
        {
            if ((NetworkObject != null && NetworkObject.IsSpawned && !IsServerInitialized) || bolted == Anchored)
            {
                return false;
            }

            if (bolted && !CanBoltDown(map))
            {
                return false;
            }

            if (bolted)
            {
                // A belt it was carried by lets go of it.
                if (TryGetComponent(out Draggable draggable))
                {
                    draggable.ServerStopSlide();
                }

                TileRelocation.TryMove(map, GetComponent<PlacedTileObject>(), TileRelocation.CellAt(map, transform.position));
            }

            _changed.Value = bolted != _boltedByDefault;
            UpdatePower(bolted);
            return true;
        }

        /// <summary>Server: the table on <paramref name="tile"/> was destroyed, so the machine that stood on it is on the floor with its bolts torn out.</summary>
        public static void ServerShakeLoose(TileCoord tile)
        {
            TileMap map = TileMaps.MapWithId(tile.MapId);
            if (FurnitureStacking.TryGetTabletop(map, new Vector3(tile.Grid.x, 0f, tile.Grid.y), out PlacedTileObject machine) && machine.TryGetComponent(out FloorBolts bolts))
            {
                bolts.ServerSetBolted(map, false);
            }
        }

        public string CaptureSetup() => _changed.Value ? JsonUtility.ToJson(new BoltSetup { bolted = Anchored }) : null;

        public void RestoreSetup(string json)
        {
            if (this.RefuseOnClient()) return;
            BoltSetup setup = new() { bolted = _boltedByDefault };
            if (!string.IsNullOrEmpty(json))
            {
                JsonUtility.FromJsonOverwrite(json, setup);
            }

            ServerSetBolted(Map, setup.bolted);
        }

        private void UpdatePower(bool bolted)
        {
            if (!TryGetComponent(out IElectricDevice device))
            {
                return;
            }

            if (SubSystems.TryGet(out ElectricitySubSystem electricity) && electricity.IsServerInitialized)
            {
                if (bolted)
                {
                    electricity.AddElectricalElement(device);
                }
                else
                {
                    electricity.DisconnectElectricalElement(device);
                }
            }
        }

        [System.Serializable]
        private sealed class BoltSetup
        {
            [SetupField("Bolted down")]
            public bool bolted;
        }

        public string SetupTitle => "Floor bolts";

        public object DescribeSetup() => new BoltSetup { bolted = Anchored };

        public bool ShowsSetupField(string field) => true;

        public void ApplyEditedSetup(object setup) => RestoreSetup(JsonUtility.ToJson(setup));

        private sealed class WrenchInteraction : DelayedInteraction, IInteraction, IToolInteraction, IHeldItemInteraction, INarratedInteraction
        {
            private readonly FloorBolts _bolts;
            private bool _securing;

            public WrenchInteraction(FloorBolts bolts)
            {
                _bolts = bolts;
                Delay = bolts.Seconds;
                CheckInterval = 0.1f;
            }

            // Over a machine's own panel, level with the maintenance panel's screws: with a wrench in hand, this is the thing to do.
            public int Priority => 45;

            public override string GetName(InteractionEvent interactionEvent) => _bolts.Anchored ? "Unbolt" : "Bolt down";

            public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Wrench;

            public override bool CanInteract(InteractionEvent interactionEvent)
            {
                if (_bolts == null || !MaintenancePanel.IsHolding(interactionEvent, Items.Wrench)
                    || !InteractionExtensions.RangeCheck(interactionEvent))
                {
                    return false;
                }

                // Someone else finished first: don't undo their work.
                if (HasStarted && _securing == _bolts.Anchored)
                {
                    return false;
                }

                return _bolts.Anchored ? _bolts.CanUnbolt : _bolts.CanBoltDown(_bolts.Map);
            }

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                _securing = !_bolts.Anchored;
                ConstructionToolAudio.ServerPlayWrench(_bolts.transform.position);
                return base.Start(interactionEvent, reference);
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
            }

            public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
            {
                narration = new InteractionNarration(_bolts.Anchored ? ActionMessageKeys.Unbolt : ActionMessageKeys.BoltDown,
                    (byte)ActionVisibility.Public, InteractionNarration.ActorOf(interactionEvent),
                    InteractionNarration.TargetOf(interactionEvent), null);
                return narration.Actor != null;
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (_bolts.ServerSetBolted(_bolts.Map, _securing))
                {
                    ConstructionToolAudio.ServerPlaySecured(_bolts.transform.position);
                }
            }
        }
    }
}
