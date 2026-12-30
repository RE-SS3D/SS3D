using System;
using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Construction;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// One tile of conveyor belt (/tg/ <c>machinery/conveyor</c>, design disposal.md "The trash room"). Placed facing the way
    /// it runs; a <see cref="ConveyorLever"/> with its link number starts it, and it needs the area's power. It bends by itself
    /// when a belt feeds it from one side only. Steel used on it lays the next one, a multitool switches it to the cable under
    /// it. The server moves items, lying bodies and furniture
    /// (<see cref="ConveyorCargo"/>); a standing body is carried in its own predicted step.
    /// </summary>
    [RequireComponent(typeof(MachineLink))]
    public sealed class ConveyorBelt : InteractionTargetNetworkBehaviour, IBodyCarrier, IItemCarrier, IDeckStep, IExamineContentProvider, IEditableSetup, IPlacementRule
    {
        /// <summary>The belt's top over its tile, metres.</summary>
        public const float Top = 0.27f;

        /// <summary>A body's feet this far off the belt's top still stand on it.</summary>
        private const float FeetReach = 0.12f;

        /// <summary>How many belts down the line it looks for something to wait for.</summary>
        private const int LookDown = 12;

        /// <summary>FishNet takes a rate of exactly 0 for "none given" and uses 0.1 s.</summary>
        private const float EveryTick = 0.001f;

        [SerializeField] private MachinePowerConsumer _power;

        /// <summary>Sent the tick it changes, not up to 0.1 s later: a rider there takes the change on the tick it says.</summary>
        private readonly SyncVar<ConveyorRun> _run = new(new SyncTypeSettings(EveryTick));
        private readonly SyncVar<byte> _shape = new();
        private readonly SyncVar<bool> _inverted = new();

        private readonly ConveyorCargo _cargo = new();

        /// <summary>What the lever asked for, before power and the screwdriver.</summary>
        private float _wanted;
        private bool _setUpInverted;
        private bool _setUpCable;
        private bool _shapeStale;
        private bool _neighboursStale;
        private IInteraction[] _interactions;

        /// <summary>Its bend or its running changed.</summary>
        public event Action Changed;

        public ConveyorShape Shape => ConveyorShape.Unpack(_shape.Value);

        /// <summary>1 the way the belt faces, −1 backwards, 0 stopped.</summary>
        public int Run => Math.Sign(Drive);

        /// <summary>Server: its lever has it running, with power or not.</summary>
        internal bool IsWanted => _wanted != 0;

        /// <summary>The same, with how fast (<see cref="ConveyorRun.Now"/>).</summary>
        internal float Drive => _run.Value.Now;

        /// <summary>The way it sends things, reversed or not, on its own map (/tg/ <c>forwards</c>).</summary>
        internal Direction Forwards => ConveyorRules.Forwards(GetComponent<PlacedTileObject>().Direction, Shape.Bend, _inverted.Value);

        string IPersistentSetup.SetupKey => "conveyor";

        string IEditableSetup.SetupTitle => "Conveyor belt";

        protected override void OnAwake()
        {
            base.OnAwake();
            _run.OnChange += (_, _, _) => Changed?.Invoke();
            _shape.OnChange += (_, _, _) => Changed?.Invoke();
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SceneRegistry<IBodyCarrier>.Register(this);
            SceneRegistry<IDeckStep>.Register(this);
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            SceneRegistry<IBodyCarrier>.Unregister(this);
            SceneRegistry<IDeckStep>.Unregister(this);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _inverted.Value = _setUpInverted;
            ServerTakeCable();
            // Both next step: a map lays its tiles one by one, and this one may not be on it yet.
            _shapeStale = _neighboursStale = true;
            Draggable.ServerWakeOver(this);
            if (_power != null)
            {
                _power.OnPowerStatusUpdated += HandlePower;
            }
        }

        public override void OnStopServer()
        {
            if (Drive != 0f)
            {
                _cargo.Halt(this);
            }

            if (_power != null)
            {
                _power.OnPowerStatusUpdated -= HandlePower;
            }

            MarkNeighbours();
            base.OnStopServer();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new MachineToolVerb("invert", 40, InteractionIconLookup.Wrench, () => "Reverse belt", ServerInvert,
                    held => MaintenancePanel.IsHolding(held, Items.ScrewdriverBlue)),
                new MachineToolVerb("wire", 40, InteractionIconLookup.Configure, () => "Toggle cable power", ServerSwitchWire,
                    held => MaintenancePanel.IsHolding(held, Items.Multitool)),
                new MachineToolVerb("extend", 40, InteractionIconLookup.Construct, () => "Extend belt",
                    use => ConveyorBuilding.ServerExtend(this, use), NextInLine.HoldsSteel),
            };

        string IPlacementRule.RefusalOn(PlacedTileObject floor, Transform builder) => ConveyorBuilding.BeltRefusal(floor, builder);

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_inverted.Value)
            {
                sections.Add(new ExamineSection("It's set to run in reverse."));
            }

            sections.Add(new ExamineSection("A multitool toggles whether it takes power from a cable."));
        }

        /// <summary>Server: a lever sets it running <paramref name="run"/> (1, −1 or 0), at <paramref name="pace"/> of the full speed.</summary>
        public void ServerSetRun(int run, float pace = 1f)
        {
            if (this.RefuseOnClient()) return;
            _wanted = Math.Sign(run) * pace;
            ServerApply();
        }

        /// <summary>Server: one that a lever has running goes on at <paramref name="pace"/> of the full speed, the same way; a stopped one stays so.</summary>
        public void ServerSetPace(float pace) => ServerSetRun(Math.Sign(_wanted), pace);

        /// <summary>Server: a machine that feeds belts stands there now, or is going; the belt it feeds looks at its shape again.</summary>
        public static void ServerFeederChanged<T>(T feeder)
            where T : Component, IBeltFeeder
        {
            if (TryGetAt(feeder.FeedsAt, TileMaps.TileOf(feeder.transform).MapId, out ConveyorBelt belt))
            {
                belt._shapeStale = true;
            }
        }

        public Vector3 VelocityAt(Vector3 position, uint seenTick, bool centred)
        {
            Vector3 offset = position - transform.position;
            // Most belts are far from most bodies: leave before asking the network anything.
            if (Mathf.Abs(offset.x) > 0.8f || Mathf.Abs(offset.z) > 0.8f || Mathf.Abs(offset.y - Top) > FeetReach)
            {
                return Vector3.zero;
            }

            float run = _run.Value.At(seenTick);
            return run == 0 ? Vector3.zero : FlowAt(position, run, centred);
        }

        public bool TryGetTop(Vector3 position, out float height)
        {
            height = transform.position.y + Top;
            return ConveyorRules.IsOn(ToLocal(position));
        }

        float IItemCarrier.TopHeight => transform.position.y + Top;

        Vector3 IItemCarrier.CarryAt(Vector3 position, Vector2 scatter, out float turn)
        {
            turn = ConveyorRules.Turn(Shape.Bend, Drive);
            return FlowAt(position, Drive, centred: true);
        }

        /// <summary>The velocity of a thing at <paramref name="position"/>, world space; zero off the belt.</summary>
        internal Vector3 FlowAt(Vector3 position, float run, bool centred)
        {
            Vector2 local = ToLocal(position);
            if (!ConveyorRules.IsOn(local))
            {
                return Vector3.zero;
            }

            Vector2 flow = ConveyorRules.Flow(Shape.Bend, local, run, centred);
            return transform.rotation * new Vector3(flow.x, 0f, flow.y);
        }

        internal bool IsOver(Vector3 position) => ConveyorRules.IsOn(ToLocal(position));

        string IPersistentSetup.CaptureSetup()
        {
            BeltSetup setup = Describe();
            return setup.inverted || setup.cable ? JsonUtility.ToJson(setup) : null;
        }

        void IPersistentSetup.RestoreSetup(string json) =>
            Set(string.IsNullOrEmpty(json) ? new BeltSetup() : JsonUtility.FromJson<BeltSetup>(json));

        object IEditableSetup.DescribeSetup() => Describe();

        bool IEditableSetup.ShowsSetupField(string field) => true;

        void IEditableSetup.ApplyEditedSetup(object setup) => Set((BeltSetup)setup);

        private BeltSetup Describe() => new() { inverted = _setUpInverted, cable = _setUpCable };

        private void FixedUpdate()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (_neighboursStale)
            {
                _neighboursStale = false;
                MarkNeighbours();
            }

            if (_shapeStale)
            {
                _shapeStale = false;
                ServerReshape();
            }

            _cargo.ServerStep(this, Time.fixedDeltaTime);
        }

        private void Set(BeltSetup setup)
        {
            _setUpInverted = setup.inverted;
            _setUpCable = setup.cable;
            if (IsSpawned && IsServerInitialized)
            {
                _inverted.Value = setup.inverted;
                ServerTakeCable();
                ServerApply();
            }
        }

        private void ServerInvert(InteractionEvent interactionEvent)
        {
            ConstructionToolAudio.ServerPlayScrewdriver(transform.position);
            Set(new BeltSetup { inverted = !_setUpInverted, cable = _setUpCable });
        }

        /// <summary>/tg/ <c>wire_mode</c>: the cable on its tile feeds it instead of the room, while there is one.</summary>
        private void ServerSwitchWire(InteractionEvent use)
        {
            Set(new BeltSetup { inverted = _setUpInverted, cable = !_setUpCable });
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Tell(ActionMessageKeys.ConveyorWire, InteractionActor.Of(use), _setUpCable ? "on" : "off");
            }
        }

        private void ServerTakeCable()
        {
            if (_power != null && _power.PrefersCable != _setUpCable)
            {
                _power.ServerPreferCable(_setUpCable);
            }
        }

        private void HandlePower(object sender, PowerStatus status) => ServerApply();

        private void ServerApply()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            bool powered = _power == null || _power.PowerStatus == PowerStatus.Powered;
            float run = powered ? _wanted * (_inverted.Value ? -1f : 1f) : 0f;
            if (_power != null)
            {
                _power.IsIdle = !IsWanted;
            }

            if (run != Drive)
            {
                _run.Value = _run.Value.Then(run, TimeManager.Tick);
            }
        }

        private void ServerReshape()
        {
            bool behind = IsFedFrom(Vector3.back);
            bool left = IsFedFrom(Vector3.left);
            bool right = IsFedFrom(Vector3.right);
            bool feeds = TryGetBelt(Vector3.forward, out ConveyorBelt next) && !next.LeadsTo(this);
            ConveyorBend bend = ConveyorRules.BendOf(behind, left, right);
            _shape.Value = new ConveyorShape(bend, behind || bend != ConveyorBend.Straight, feeds).Packed;
        }

        private bool IsFedFrom(Vector3 side)
        {
            if (TryGetBelt(side, out ConveyorBelt belt))
            {
                return belt.LeadsTo(this);
            }

            return TryGetAt(transform.TransformPoint(side), TileMaps.TileOf(transform).MapId, out IBeltFeeder feeder)
                && IsOver(feeder.FeedsAt);
        }

        private bool LeadsTo(ConveyorBelt other) => TryGetBelt(Vector3.forward, out ConveyorBelt next) && next == other;

        private void MarkNeighbours()
        {
            Mark(Vector3.forward);
            Mark(Vector3.back);
            Mark(Vector3.left);
            Mark(Vector3.right);
        }

        private void Mark(Vector3 side)
        {
            if (TryGetBelt(side, out ConveyorBelt belt))
            {
                belt._shapeStale = true;
            }
        }

        private bool TryGetBelt(Vector3 side, out ConveyorBelt belt) =>
            TryGetAt(transform.TransformPoint(side), TileMaps.TileOf(transform).MapId, out belt) && belt != this;

        /// <summary>
        /// Whether nothing down the line is to be waited for: no shut door, no glass pane, no belt that stands still, and no
        /// crate already waiting on the mass driver or past the open end of the line.
        /// </summary>
        internal bool IsWayClear()
        {
            int map = TileMaps.TileOf(transform).MapId;
            ConveyorBelt belt = this;
            ConveyorBelt last = null;
            for (int i = 0; i < LookDown && belt != null; i++)
            {
                // Each by its own running: a screwdriver turns one round among the others.
                Vector3 ahead = belt.transform.TransformPoint(belt.Drive < 0f ? belt.InSide : Vector3.forward);
                TileCoord here = TileAt(belt.transform.position, map);
                TileCoord aheadTile = TileAt(ahead, map);
                if (IsShut(here, aheadTile) || IsPaned(here, aheadTile)
                    || (TryGetAt(ahead, map, out MassDriver driver) && driver.HoldsFurniture))
                {
                    return false;
                }

                // On past a recycler, which stands between two belts.
                if (!TryGetAt(ahead, map, out ConveyorBelt next))
                {
                    TryGetAt((ahead * 2f) - belt.transform.position, map, out next);
                }

                // At an open end of the line, wait if a crate stands past it, or stands on the last belt up against a machine.
                if (next == null && (HasFurnitureAt(aheadTile, map) || (IsMachine(here, aheadTile) && HasFurnitureAt(here, map))))
                {
                    return false;
                }

                // One that stands still, or sends things back here: they come no further.
                if (next != null && (next.Drive == 0f || next == last))
                {
                    return false;
                }

                last = belt;
                belt = next;
            }

            return true;
        }

        /// <summary>Whether loose or bolted furniture stands on <paramref name="tile"/> (a crate stopped past an open end).</summary>
        private static bool HasFurnitureAt(TileCoord tile, int map)
        {
            IReadOnlyList<Draggable> all = SceneRegistry<Draggable>.All;
            for (int i = 0; i < all.Count; i++)
            {
                Draggable piece = all[i];
                if (piece != null && !piece.TryGetComponent(out Item _) && !piece.TryGetComponent(out ICreatureHealth _)
                    && TileAt(piece.FootprintPosition, map).Equals(tile))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The side it is fed from, where it lets out running backwards.</summary>
        private Vector3 InSide =>
            Shape.Bend == ConveyorBend.FromLeft ? Vector3.left : Shape.Bend == ConveyorBend.FromRight ? Vector3.right : Vector3.back;

        internal static TileCoord TileAt(Vector3 position, int map) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.QueryService != null ? tiles.QueryService.WorldToTile(position, map) : default;

        /// <summary>Whether <paramref name="next"/>, another tile than <paramref name="here"/>, has a wall in it or a door that is shut.</summary>
        internal static bool IsShut(TileCoord here, TileCoord next) =>
            !next.Equals(here) && TryGetOccupancy(next, out TileOccupancy occupancy) && occupancy.IsBarrier;

        /// <summary>Whether a glass pane stands between two tiles that share a side.</summary>
        internal static bool IsPaned(TileCoord here, TileCoord next) =>
            !next.Equals(here) && SubSystems.TryGet(out TileSubSystem tiles) && TileCrossing.IsSealed(tiles.QueryService, here.MapId, here.Grid, next.Grid);

        /// <summary>Whether <paramref name="next"/>, another tile than <paramref name="here"/>, is full of a machine.</summary>
        internal static bool IsMachine(TileCoord here, TileCoord next) =>
            !next.Equals(here) && TryGetOccupancy(next, out TileOccupancy occupancy) && occupancy.BlocksWalker;

        private static bool TryGetOccupancy(TileCoord tile, out TileOccupancy occupancy)
        {
            occupancy = default;
            return SubSystems.TryGet(out TileSubSystem tiles) && tiles.QueryService != null
                && tiles.QueryService.TryGetOccupancy(tile, out occupancy);
        }

        internal static bool TryGetAt<T>(Vector3 position, int map, out T found)
            where T : class
        {
            found = null;
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.QueryService == null)
            {
                return false;
            }

            TileCoord tile = tiles.QueryService.WorldToTile(position, map);
            return tiles.QueryService.TryGetOccupant(tile, TileLayer.FurnitureBase, Direction.North, out ITileOccupant occupant)
                && occupant is PlacedTileObject placed && placed != null && placed.TryGetComponent(out found);
        }

        private Vector2 ToLocal(Vector3 position)
        {
            Vector3 local = transform.InverseTransformPoint(position);
            return new Vector2(local.x, local.z);
        }

        [Serializable]
        private sealed class BeltSetup
        {
            [SetupField("Runs in reverse")]
            public bool inverted;

            [SetupField("Powered by its cable")]
            public bool cable;
        }
    }
}
