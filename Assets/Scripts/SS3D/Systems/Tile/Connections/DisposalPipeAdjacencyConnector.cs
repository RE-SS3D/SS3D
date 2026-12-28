using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.Connections.AdjacencyTypes;
using SS3D.Systems.Tile.TileMapCreator;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// A piece of disposal pipe: its kind, which ways it is open, what a sorting piece takes aside, and its mesh.
    /// <para>
    /// Pipes join only where both are open to each other (/tg/). A junction's ends follow the way it faces. A segment
    /// takes its two from what it is laid against and keeps them, so two lines can run side by side. A unit or outlet
    /// stands on a trunk, one end toward the run and the other up into it; a map-placed segment under one, joined on one side
    /// at most, turns into one.
    /// </para>
    /// </summary>
    public class DisposalPipeAdjacencyConnector : InteractionTargetNetworkBehaviour, IAdjacencyConnector, ICustomAdjacencyRecompute,
        IEditableSetup, IExamineContentProvider, IExamineDescriptionProvider,
        IStructuralBreak, IDrawnFacing, IGridSidedSetup
    {
        /// <summary>
        /// The height a piece wearing the bend up into a machine is drawn at, so it runs from the other pipes' level up to
        /// the floor: that mesh's origin is this far under the floor in the model, where every other piece's is on it.
        /// </summary>
        public const float VerticalMeshHeight = -0.67f;

        /// <summary>/tg/ <c>use_tool(src, user, 30)</c> to slice a pipe.</summary>
        private const float SliceSeconds = 3f;

        /// <summary>The bit of <see cref="Sorts"/> that takes wrapped parcels; the rest are destinations.</summary>
        private const long WrappedBit = 1L;

        [SerializeField] private DisposalPipeConnector _pipeAdjacency;

        [SerializeField] private DisposalPipeKind _kind;

        private AdjacencyMap _adjacencyMap;
        private MeshFilter _filter;
        private PlacedTileObject _placedObject;
        private DisposalPipeConnectionRule _connectionRule;
        private bool _initialized;
        private bool _verticalConnection;
        private Direction _direction;
        private bool _published;

        /// <summary>A segment's two ends as laid; a trunk uses only the one toward <see cref="_direction"/>.</summary>
        private byte _shape;

        private long _sorts;

        /// <summary>Welded down in the round: it keeps the ends it was built with, and turns toward nothing (/tg/).</summary>
        private bool _fixedShape;

        private readonly SyncVar<uint> _syncedAdjacencyPayload = new();

        private readonly SyncVar<long> _syncedSorts = new();

        private uint _pendingAdjacencyPayload;
        private bool _hasPendingAdjacency;

        protected override void OnAwake()
        {
            base.OnAwake();
            _syncedAdjacencyPayload.OnChange += SyncAdjacencyPayload;
        }

        public PlacedTileObject PlacedObject => _placedObject;

        public DisposalPipeKind Kind => _kind;

        /// <summary>A trunk, or a segment that turned into one under a unit or outlet.</summary>
        public bool VerticalConnection => _verticalConnection;

        /// <summary>A trunk's one end, else the way the piece was placed.</summary>
        public Direction FacingDirection => _verticalConnection ? _direction : PlacedDirection;

        /// <summary>A fixed piece keeps one mesh, turned from this to its facing; a segment's follows its ends.</summary>
        public Direction DrawnFacing => _kind switch
        {
            DisposalPipeKind.Junction or DisposalPipeKind.Sorting => Direction.East,
            DisposalPipeKind.JunctionFlipped or DisposalPipeKind.SortingFlipped => Direction.West,
            DisposalPipeKind.YJunction or DisposalPipeKind.Trunk => Direction.South,
            _ => Direction.North,
        };

        /// <summary>The ways this piece is open, one <see cref="DisposalPipeRouting.Bit"/> each.</summary>
        public byte Ends
        {
            get
            {
                Setup();
                if (_kind != DisposalPipeKind.Segment)
                {
                    return DisposalPipeRouting.FixedEnds(_kind, PlacedDirection);
                }

                return _verticalConnection ? DisposalPipeRouting.Bit(_direction) : _shape;
            }
        }

        public int HorizontalConnectionCount => DisposalPipeRouting.Count(Ends);

        /// <summary>A sorting piece: wrapped parcels, or the destinations in <see cref="DisposalDestinations.Bit"/>s.</summary>
        public long Sorts => _syncedSorts.Value == 0 || IsServerInitialized ? _sorts : _syncedSorts.Value;

        public bool SortsWrapped => (Sorts & WrappedBit) != 0;

        /// <summary>Its tile on its own map; one that isn't placed goes by where it stands.</summary>
        private TileCoord Cell => _placedObject != null
            ? new TileCoord(_placedObject.MapId, _placedObject.WorldOrigin)
            : DisposalBuilding.CellOf(transform.position);

        private Direction PlacedDirection => _placedObject != null ? _placedObject.Direction : Direction.North;

        public IConnectionRule ConnectionRule
        {
            get
            {
                Setup();
                return _connectionRule ??= new DisposalPipeConnectionRule(this);
            }
        }

        /// <summary>Whether a sorting piece takes aside what is bound for <paramref name="destination"/>.</summary>
        public bool TakesAside(DisposalDestination destination, bool wrapped) =>
            SortsWrapped ? wrapped : (Sorts & DisposalDestinations.Bit(destination)) != 0;

        /// <summary>A mail sorter takes its destinations from a tagger (/tg/ <c>sorting/mail</c>).</summary>
        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            DisposalSliceInteraction slice = new(this, SliceSeconds, _ => true, ServerSlice, MaySlice);
            return DisposalPipeRouting.IsSorting(_kind) && !SortsWrapped
                ? new IInteraction[] { new FilterInteraction(this), slice }
                : new IInteraction[] { slice };
        }

        /// <summary>
        /// Whether a unit or outlet could be built on it: a trunk (/tg/), or a map's own segment joined on one side at most,
        /// so what a map placed can be taken up and put back.
        /// </summary>
        public bool CanCarryMachine(TileMap map)
        {
            Setup();
            return _kind == DisposalPipeKind.Trunk
                || (_kind == DisposalPipeKind.Segment && !_fixedShape && DisposalPipeRouting.Count(Bound(map, Ends)) <= 1);
        }

        /// <summary>The mesh and turn of a segment open toward <paramref name="ends"/>: a loose piece looks like it.</summary>
        public (Mesh Mesh, float Yaw) ShapeFor(byte ends)
        {
            AdjacencyMap map = new();
            map.DeserializeFromByte(ends);
            var shape = _pipeAdjacency.GetMeshRotationShape(map, false);
            return (shape.Item1, shape.Item2);
        }

        /// <summary>Server: a pipe welded down in the round takes <paramref name="ends"/> and keeps them.</summary>
        public void ServerLay(byte ends)
        {
            Setup();
            _shape = ends;
            _fixedShape = true;
            Reshape();
        }

        /// <summary>A trunk can't be cut from under its machine (/tg/ <c>can_be_deconstructed</c>).</summary>
        private bool MaySlice(InteractionEvent interactionEvent)
        {
            TileMap map = TileMaps.MapOf(_placedObject);
            if (map == null || !_verticalConnection || !HasMachine(map))
                return true;

            DisposalBuilding.Warn(ActionMessageKeys.DisposalMachineAbove, DisposalActor.Of(interactionEvent));
            return false;
        }

        /// <summary>Server: the welder takes it up as a piece still attached there; what was inside spills.</summary>
        private void ServerSlice(InteractionEvent interactionEvent)
        {
            if (!IsServerInitialized)
                return;

            (DisposalPiece piece, Direction facing) = DisposalPieces.Of(_kind, Ends, PlacedDirection);
            TileCoord cell = Cell;
            if (DisposalBuilding.TryClear(cell, TileLayer.Disposal, PlacedDirection))
                DisposalConstruct.ServerSpawn(piece, facing, DisposalBuilding.World(cell), anchored: true);
        }

        /// <summary>A destroyed pipe leaves a broken stub toward each end (/tg/ <c>atom_deconstruct</c>).</summary>
        void IStructuralBreak.ServerBrokenByDamage()
        {
            byte ends = Ends;
            Vector3 world = DisposalBuilding.World(Cell);
            foreach (Direction direction in DisposalPipeRouting.Cardinals)
            {
                if (!DisposalPipeRouting.Has(ends, direction))
                    continue;

                DisposalConstruct.ServerSpawn(DisposalPiece.Broken, direction, world, anchored: true);
            }
        }

        private void Reshape()
        {
            TileMap map = TileMaps.MapOf(_placedObject);
            if (map == null)
                return;

            map.AdjacencyEngine.QueueUpdate(_placedObject);
            QueueCardinalDisposalNeighbours(map);
            map.AdjacencyEngine.ProcessQueue();
        }

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (sections == null || !DisposalPipeRouting.IsSorting(_kind))
                return;

            string line;
            if (SortsWrapped)
            {
                line = ExamineText.Get(DisposalExamineKeys.SortsWrapped, DisposalExamineKeys.SortsWrappedFallback);
            }
            else
            {
                List<string> names = new();
                for (int i = 1; i < DisposalDestinations.Count; i++)
                {
                    if ((Sorts & (1L << i)) != 0)
                        names.Add(DisposalDestinations.NameOf((DisposalDestination)i));
                }

                line = names.Count == 0
                    ? ExamineText.Get(DisposalExamineKeys.SortsNothing, DisposalExamineKeys.SortsNothingFallback)
                    : ExamineText.Get(DisposalExamineKeys.SortsThese, DisposalExamineKeys.SortsTheseFallback, string.Join(", ", names));
            }

            sections.Add(new ExamineSection(line, ExamineBand.Close));
        }

        /// <summary>/tg/ describes a sorting pipe by what it does.</summary>
        string IExamineDescriptionProvider.Describe(string staticDescription) =>
            !DisposalPipeRouting.IsSorting(_kind) ? staticDescription
            : SortsWrapped ? ExamineText.Get(DisposalExamineKeys.WrapSortingPipe, DisposalExamineKeys.WrapSortingPipeFallback)
            : ExamineText.Get(DisposalExamineKeys.SortingPipe, DisposalExamineKeys.SortingPipeFallback);

        /// <summary>Server: the tagger's destination joins the filter, or leaves it.</summary>
        private void ServerToggleFilter(DisposalDestination destination, NetworkObject actor)
        {
            long bit = DisposalDestinations.Bit(destination);
            if (bit == 0)
                return;

            bool had = (Sorts & bit) != 0;
            SetSorts(Sorts ^ bit);
            DisposalEffects.Play(DisposalAudioTrackIds.TaggerBeep, transform.position);
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Tell(had ? ActionMessageKeys.DisposalFilterRemoved : ActionMessageKeys.DisposalFilterAdded, actor,
                    DisposalDestinations.NameOf(destination));
            }
        }

        private void Setup()
        {
            if (_initialized)
                return;

            _adjacencyMap = new AdjacencyMap();
            _filter = GetComponent<MeshFilter>();
            _placedObject = GetComponent<PlacedTileObject>();
            _initialized = true;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();

            _syncedSorts.Value = _sorts;
            if (_hasPendingAdjacency)
                PublishAdjacency(AdjacencyPayload.UnpackDisposal(_pendingAdjacencyPayload));
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Setup();

            if (!IsServerInitialized)
                ReceiveAdjacency(_syncedAdjacencyPayload.Value);
        }

        public void SetAdjacencyConnections(byte horizontalConnections)
        {
            PublishAdjacency(AdjacencyPayload.ForDisposal(horizontalConnections, _verticalConnection, _direction));
        }

        public void RecomputeAdjacency(TileMap map)
        {
            Setup();

            byte before = _published ? Ends : (byte)0;
            bool trunk = _kind == DisposalPipeKind.Trunk;
            Direction facing = PlacedDirection;

            if (_kind == DisposalPipeKind.Segment)
            {
                _shape = Shape(map);
                if (HasMachine(map))
                {
                    byte bound = Bound(map, _shape);
                    if (DisposalPipeRouting.Count(bound) <= 1)
                    {
                        trunk = true;
                        facing = DisposalPipeRouting.First(bound, facing);
                    }
                }
            }

            _verticalConnection = trunk;
            _direction = facing;
            PublishAdjacency(AdjacencyPayload.ForDisposal(Ends, trunk, facing));

            // What opened or closed here changes what its neighbours may join.
            if (Ends != before)
                QueueCardinalDisposalNeighbours(map);
        }

        public bool IsConnected(PlacedTileObject neighbourObject)
        {
            Setup();
            return ConnectionRule.IsConnected(_placedObject, neighbourObject);
        }

        public bool UpdateSingleConnection(Direction dir, PlacedTileObject neighbourObject, bool updateNeighbour)
        {
            Setup();

            TileMap map = TileMaps.MapOf(_placedObject);
            if (map == null)
                return false;

            map.AdjacencyEngine.QueueUpdate(_placedObject);

            if (updateNeighbour && neighbourObject != null)
            {
                if (neighbourObject.TryGetComponent<IEngineDrivenAdjacency>(out _))
                    map.AdjacencyEngine.QueueUpdate(neighbourObject);
            }

            map.AdjacencyEngine.ProcessQueue();
            return true;
        }

        public void UpdateAllConnections()
        {
            Setup();

            TileMap map = TileMaps.MapOf(_placedObject);
            if (map == null)
                return;

            map.AdjacencyEngine.QueueCascadeFrom(_placedObject);
            map.AdjacencyEngine.ProcessQueue();
        }

        public List<PlacedTileObject> GetNeighbours()
        {
            Setup();

            List<PlacedTileObject> neighbours = new();
            TileMap map = TileMaps.MapOf(_placedObject);
            if (DisposalPipeConnectionRule.TryGetDisposalElementAbovePipe(map, _placedObject, out IDisposalElement disposalElement))
            {
                PlacedTileObject placedDisposal = disposalElement.GameObject.GetComponent<PlacedTileObject>();
                if (placedDisposal != null)
                    neighbours.Add(placedDisposal);
            }

            if (map != null)
            {
                neighbours.AddRange(map.GetNeighbourPlacedObjects(_placedObject.Layer, TileFootprint.Position(map, _placedObject)));
                neighbours.RemoveAll(x => x == null);
            }

            return neighbours;
        }

        string IPersistentSetup.SetupKey => "disposal.pipe";

        string IEditableSetup.SetupTitle => "Disposal pipe";

        string IPersistentSetup.CaptureSetup()
        {
            if (_kind == DisposalPipeKind.Segment)
                return _shape == 0 ? null : JsonUtility.ToJson(new PipeSetup { ends = _shape, fixedShape = _fixedShape });

            return _sorts == 0 ? null : JsonUtility.ToJson(new PipeSetup { sorts = _sorts });
        }

        void IPersistentSetup.RestoreSetup(string json)
        {
            Setup();
            PipeSetup setup = string.IsNullOrEmpty(json) ? new PipeSetup() : JsonUtility.FromJson<PipeSetup>(json);
            _shape = (byte)setup.ends;
            _fixedShape = setup.fixedShape;
            SetSorts(setup.sorts);

            // Undo and redo restore a pipe already on the map; a load or placement shapes it afterwards.
            if (_published)
                Reshape();
        }

        /// <summary>The ends are a bit per direction, two directions to a quarter turn.</summary>
        string IGridSidedSetup.TurnSetup(string json, int quarterTurns)
        {
            if (string.IsNullOrEmpty(json))
                return json;

            PipeSetup setup = JsonUtility.FromJson<PipeSetup>(json);
            int bits = (quarterTurns & 3) * 2;
            setup.ends = ((setup.ends << bits) | (setup.ends >> (8 - bits))) & 0xFF;
            return JsonUtility.ToJson(setup);
        }

        object IEditableSetup.DescribeSetup() => new PipeSetup
        {
            ends = _shape,
            fixedShape = _fixedShape,
            sorts = _sorts,
            wrapped = SortsWrapped,
            destination = (int)FirstDestination(_sorts),
        };

        bool IEditableSetup.ShowsSetupField(string field) =>
            DisposalPipeRouting.IsSorting(_kind) && (field == nameof(PipeSetup.wrapped) || field == nameof(PipeSetup.destination));

        void IEditableSetup.ApplyEditedSetup(object setup)
        {
            PipeSetup edited = (PipeSetup)setup;
            long destinations = edited.sorts & ~WrappedBit;

            // The panel shows one destination; a piece that sorts several keeps them unless that one changed.
            if (edited.destination != (int)FirstDestination(edited.sorts))
                destinations = DisposalDestinations.Bit((DisposalDestination)edited.destination);

            SetSorts(destinations | (edited.wrapped ? WrappedBit : 0));
        }

        private static DisposalDestination FirstDestination(long sorts)
        {
            for (int i = 1; i < DisposalDestinations.Count; i++)
            {
                if ((sorts & (1L << i)) != 0)
                    return (DisposalDestination)i;
            }

            return DisposalDestination.None;
        }

        private void SetSorts(long sorts)
        {
            _sorts = sorts;
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized)
                _syncedSorts.Value = sorts;
        }

        private bool HasMachine(TileMap map) =>
            DisposalPipeConnectionRule.TryGetDisposalElementAbovePipe(map, _placedObject, out _);

        /// <summary>
        /// A segment's two ends. One already laid keeps them, and turns an unjoined end toward a piece that has come to
        /// point at it. A new one joins what points at it, then pieces with an end to spare, and runs on straight.
        /// </summary>
        private byte Shape(TileMap map)
        {
            if (_fixedShape && _shape != 0)
                return _shape;

            byte bound = 0;
            byte incoming = 0;
            byte spare = 0;
            foreach (Direction direction in DisposalPipeRouting.Cardinals)
            {
                if (!TryGetNeighbour(map, direction, out DisposalPipeAdjacencyConnector other))
                    continue;

                byte bit = DisposalPipeRouting.Bit(direction);
                if (DisposalPipeRouting.Has(other.Ends, TileHelper.GetOpposite(direction)))
                {
                    if ((_shape & bit) != 0)
                        bound |= bit;
                    else
                        incoming |= bit;
                }
                else if (_shape == 0 && other.HasEndToSpare(map))
                {
                    spare |= bit;
                }
            }

            if (_shape != 0 && incoming == 0)
                return _shape;

            byte ends = AddUpToTwo(bound, incoming);
            if (_shape == 0)
                ends = AddUpToTwo(ends, spare);

            int count = DisposalPipeRouting.Count(ends);
            if (count == 2)
                return ends;

            Direction first = DisposalPipeRouting.First(ends, PlacedDirection);
            return (byte)(DisposalPipeRouting.Bit(first) | DisposalPipeRouting.Bit(TileHelper.GetOpposite(first)));
        }

        private bool HasEndToSpare(TileMap map)
        {
            Setup();
            return _kind == DisposalPipeKind.Segment
                && DisposalPipeRouting.Count(Bound(map, _shape)) < (HasMachine(map) ? 1 : 2);
        }

        /// <summary>The ends of <paramref name="ends"/> with a piece open back toward this one.</summary>
        private byte Bound(TileMap map, byte ends)
        {
            byte bound = 0;
            foreach (Direction direction in DisposalPipeRouting.Cardinals)
            {
                if (DisposalPipeRouting.Has(ends, direction)
                    && TryGetNeighbour(map, direction, out DisposalPipeAdjacencyConnector other)
                    && DisposalPipeRouting.Has(other.Ends, TileHelper.GetOpposite(direction)))
                {
                    bound |= DisposalPipeRouting.Bit(direction);
                }
            }

            return bound;
        }

        private static byte AddUpToTwo(byte ends, byte more)
        {
            foreach (Direction direction in DisposalPipeRouting.Cardinals)
            {
                if (DisposalPipeRouting.Count(ends) >= 2)
                    break;

                if (DisposalPipeRouting.Has(more, direction))
                    ends |= DisposalPipeRouting.Bit(direction);
            }

            return ends;
        }

        private bool TryGetNeighbour(TileMap map, Direction direction, out DisposalPipeAdjacencyConnector other)
        {
            other = null;
            PlacedTileObject[] neighbours = map.GetNeighbourPlacedObjects(_placedObject.Layer, TileFootprint.Position(map, _placedObject));
            PlacedTileObject neighbour = neighbours[(int)direction];
            if (neighbour == null || !neighbour.TryGetComponent(out other))
                return false;

            other.Setup();
            return true;
        }

        private void QueueCardinalDisposalNeighbours(TileMap map)
        {
            PlacedTileObject[] neighbours = map.GetNeighbourPlacedObjects(_placedObject.Layer, TileFootprint.Position(map, _placedObject));
            foreach (Direction direction in TileHelper.CardinalDirections())
            {
                PlacedTileObject neighbour = neighbours[(int)direction];
                if (neighbour != null && neighbour.TryGetComponent<IEngineDrivenAdjacency>(out _))
                    map.AdjacencyEngine.QueueUpdate(neighbour);
            }
        }

        private void PublishAdjacency(AdjacencyPayload payload)
        {
            _published = true;
            ApplyAdjacency(payload);

            _pendingAdjacencyPayload = payload.PackDisposal();
            _hasPendingAdjacency = true;

            // NetworkObject first — IsServer NREs when _networkObjectCache is null (EditMode).
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized)
            {
                _syncedAdjacencyPayload.Value = _pendingAdjacencyPayload;
                _hasPendingAdjacency = false;
            }
        }

        private void ApplyAdjacency(AdjacencyPayload payload)
        {
            _adjacencyMap.DeserializeFromByte(payload.HorizontalConnections);
            _verticalConnection = payload.VerticalConnection;
            _direction = payload.Facing;
            UpdateMeshAndDirection();
        }

        /// <summary>A client has no shape of its own; it takes the server's.</summary>
        private void ReceiveAdjacency(uint packed)
        {
            AdjacencyPayload payload = AdjacencyPayload.UnpackDisposal(packed);
            _shape = payload.HorizontalConnections;
            ApplyAdjacency(payload);
        }

        private void UpdateMeshAndDirection()
        {
            if (_filter == null || _adjacencyMap == null)
                return;

            // A junction's or rotator's mesh is fixed: turn it so the arrow overlay reads for the way it faces.
            if (_kind != DisposalPipeKind.Segment && _kind != DisposalPipeKind.Trunk)
            {
                transform.localRotation = Quaternion.Euler(0f,
                    TileHelper.GetRotationAngle(PlacedDirection) - TileHelper.GetRotationAngle(DrawnFacing), 0f);
                return;
            }

            var info = _pipeAdjacency.GetMeshRotationShape(_adjacencyMap, _verticalConnection);
            transform.localRotation = Quaternion.identity;

            Vector3 pos = transform.position;
            Quaternion localRotation = _filter.transform.localRotation;
            Vector3 eulerRotation = localRotation.eulerAngles;
            _filter.sharedMesh = info.Item1;

            if (info.Item3 == AdjacencyShape.Vertical)
            {
                transform.position = new Vector3(pos.x, VerticalMeshHeight, pos.z);
                // verticalMesh opens opposite its connection-facing direction (model south vs world north)
                Direction meshRotation = TileHelper.GetOpposite(_direction);
                _filter.transform.localRotation = Quaternion.Euler(
                    eulerRotation.x, TileHelper.GetRotationAngle(meshRotation), eulerRotation.z);
            }
            else
            {
                transform.position = new Vector3(pos.x, 0f, pos.z);
                _filter.transform.localRotation = Quaternion.Euler(eulerRotation.x, info.Item2, eulerRotation.z);
            }
        }

        private void SyncAdjacencyPayload(uint _, uint newValue, bool asServer)
        {
            if (!asServer)
            {
                Setup();
                ReceiveAdjacency(newValue);
            }
        }

        private sealed class FilterInteraction : IInteraction
        {
            private readonly DisposalPipeAdjacencyConnector _pipe;

            public FilterInteraction(DisposalPipeAdjacencyConnector pipe) => _pipe = pipe;

            public int Priority => 35;

            public string GetName(InteractionEvent interactionEvent) => "Toggle filter";

            public Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Configure);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _pipe != null && InteractionExtensions.RangeCheck(interactionEvent) && Tagger(interactionEvent) != null;

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                DestinationTagger tagger = Tagger(interactionEvent);
                if (tagger != null && CanInteract(interactionEvent))
                    _pipe.ServerToggleFilter(tagger.Destination, DisposalActor.Of(interactionEvent));

                return false;
            }

            private static DestinationTagger Tagger(InteractionEvent interactionEvent)
            {
                Item held = HeldItems.GetHeldItem(interactionEvent);
                return held != null && held.TryGetComponent(out DestinationTagger tagger) ? tagger : null;
            }
        }

        /// <summary>What a map keeps of a pipe, and what the editor's panel shows of it.</summary>
        [Serializable]
        private sealed class PipeSetup
        {
            public int ends;

            public bool fixedShape;

            public long sorts;

            [SetupField("Wrapped parcels")]
            public bool wrapped;

            [SetupField("Sorts", Choices = typeof(DisposalDestination))]
            public int destination;
        }
    }
}
