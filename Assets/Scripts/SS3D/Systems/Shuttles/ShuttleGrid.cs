using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Serializing;
using FishNet.Transporting;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// A moving grid's one networked root (Documents/plans/shuttle-grids.plan.md, Phase 1). The server says where it is once
    /// a tick (<see cref="ServerSetFrame"/>), and only that pose is sent; its parts and everything aboard follow from it.
    /// <para>
    /// Every peer, the server too, shows the grid between the poses it holds, on a render clock of its own, once a frame
    /// before anything aboard is drawn. The tick's own pose is never put in the scene, so steps, raycasts and physics all meet
    /// the hull where it is drawn. What rides on it (<see cref="IGridPassenger"/>) is carried along by the
    /// same move, and is stepped and sent relative to it, so peers that show the grid at different ticks still agree on it.
    /// </para>
    /// <para>The deck is level with the station's, so a grid moves in the plane and turns about the vertical.</para>
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class ShuttleGrid : NetworkBehaviour, IMapRoot, IStandsOnGround
    {
        /// <summary>No grid: positions are the world's (and the station's).</summary>
        public const ushort NoGrid = 0;

        /// <summary>
        /// How far behind the newest pose it holds a peer shows the grid (ticks): the same as for a body
        /// (<c>BodyRenderClock</c>), so what stands beside it on a client is shown at about its tick.
        /// </summary>
        private const float ServerDelayTicks = 1f;
        private const float ClientDelayTicks = 2f;

        /// <summary>A grid at rest sends its pose this often anyway, for a lost packet (ticks).</summary>
        private const uint KeyframeTicks = 30;

        /// <summary>How far above and below the deck still counts as on it (metres).</summary>
        private const float DeckBelow = 0.5f;
        private const float DeckAbove = 3f;

        /// <summary>The solid deck of a grid without tiles, in its own coordinates (x and z, metres); empty for one with tiles.</summary>
        [SerializeField] private Rect _deck;

        private readonly GridTrack _track = new();
        private readonly List<IGridPassenger> _passengers = new();
        private readonly List<IGridPassenger> _carrying = new();
        private GridClock _clock;
        private GridHull _hull;

        /// <summary>Client: the deck's height, which never changes.</summary>
        private float _height;

        /// <summary>Server: where the grid is at this tick; shown only later, through the track.</summary>
        private GridFrame _serverFrame;
        private GridFrame _sentFrame;

        /// <summary>Server: the last tick's pose with the speed it had, which drawing in starts from.</summary>
        private GridFrame _serverMotion;
        private GridDocking _docking;
        private uint _sentTick;
        private bool _sentMoving;

        /// <summary>Where this peer draws the grid now, and how it moves there: what everything aboard is relative to.</summary>
        public GridFrame Shown { get; private set; }

        /// <summary>The server tick <see cref="Shown"/> is of.</summary>
        public double ShownTick => _clock?.Tick ?? 0d;

        /// <summary>What names this grid on the wire, and its tile map; 0 is no grid.</summary>
        public ushort Id => (ushort)(ObjectId + 1);

        private GridHull Hull => _hull ??= new GridHull(_deck);

        NetworkBehaviour IMapRoot.AsParent => this;

        /// <summary>Server: how far it is with docking; while not <see cref="DockPhase.Free"/> the dock places it.</summary>
        public DockPhase ServerDockPhase => _docking?.Phase ?? DockPhase.Free;

        /// <summary>The grid's bytes sent to one client since it spawned, headers aside.</summary>
        public long ServerBytesPerClient { get; private set; }

        /// <summary>The grid named <paramref name="id"/>, if this peer has it. Never one for <see cref="NoGrid"/>.</summary>
        public static bool TryGet(ushort id, out ShuttleGrid grid)
        {
            IReadOnlyList<ShuttleGrid> grids = SceneRegistry<ShuttleGrid>.All;
            for (int i = 0; id != NoGrid && i < grids.Count; i++)
            {
                if (grids[i].Id == id)
                {
                    grid = grids[i];
                    return true;
                }
            }

            grid = null;
            return false;
        }

        /// <summary>The grid whose deck is under <paramref name="world"/>, or null.</summary>
        public static ShuttleGrid At(Vector3 world)
        {
            IReadOnlyList<ShuttleGrid> grids = SceneRegistry<ShuttleGrid>.All;
            for (int i = 0; i < grids.Count; i++)
            {
                if (grids[i].HasDeckUnder(world))
                {
                    return grids[i];
                }
            }

            return null;
        }

        /// <summary>The grid whose hull <paramref name="world"/> is over or beside, its outer face too, or null.</summary>
        public static ShuttleGrid Near(Vector3 world) =>
            TryGet((ushort)MapPoint.Near(world).Tile.MapId, out ShuttleGrid grid) ? grid : null;

        /// <summary>What a spot at <paramref name="world"/> moves with; null for the station and space.</summary>
        public static Transform GroundNear(Vector3 world) => Near(world) is { } grid ? grid.transform : null;

        /// <summary>For the parts and items under it.</summary>
        Transform IStandsOnGround.Ground => transform;

        public bool HasDeckUnder(Vector3 world)
        {
            Vector3 local = Shown.PointToLocal(world);
            return local.y > -DeckBelow && local.y < DeckAbove && Hull.HasFloor(local);
        }

        /// <summary>How far <paramref name="world"/> is from the rectangle around the deck, in the plane; 0 over it (metres).</summary>
        public float DistanceFromDeck(Vector3 world) => Hull.DistanceTo(Shown.PointToLocal(world));

        /// <summary>
        /// Server: where it will appear out of hyperspace, so clients near there get its parts beforehand. Sent only once it is
        /// there, the hull would come together in plain view.
        /// </summary>
        public GridFrame? ServerBoundFor { get; set; }

        /// <summary>Server: how far <paramref name="world"/> is from the deck, here or where it is bound for, whichever is nearer (metres).</summary>
        public float ServerDistanceFromWay(Vector3 world)
        {
            float here = DistanceFromDeck(world);
            return ServerBoundFor is { } there ? Mathf.Min(here, Hull.DistanceTo(there.PointToLocal(world))) : here;
        }

        /// <summary>Server: takes the grid out of the game, its tiles before the root they hang under.</summary>
        public void ServerDespawn()
        {
            if (this.RefuseOnClient()) return;
            if (SubSystems.TryGet(out TileSubSystem tiles))
            {
                tiles.RemoveMap(Id);
            }

            Despawn();
        }

        /// <summary>Server, once a tick: where the grid is now. Ignored while it docks or is docked.</summary>
        public void ServerSetFrame(Vector3 position, float yaw)
        {
            if (ServerDockPhase == DockPhase.Free)
            {
                _serverFrame = new GridFrame(position, yaw);
            }
        }

        /// <summary>Server: has it drawn in with <paramref name="hatch"/>, on its own map, against the station's <paramref name="dock"/>.</summary>
        public DockRefusal ServerDock(TileEdge hatch, TileEdge dock) => _docking?.TryStart(_serverMotion, hatch, dock) ?? DockRefusal.NoPort;

        /// <summary>Server: lets go of the dock. It stays where it is until <see cref="ServerSetFrame"/> moves it.</summary>
        public void ServerUndock() => _docking?.Release();

        /// <summary>What goes along with it, on this peer.</summary>
        public IReadOnlyList<IGridPassenger> Passengers => _passengers;

        /// <summary>It goes where the grid goes from now on.</summary>
        public void AddPassenger(IGridPassenger passenger) => _passengers.Add(passenger);

        public void RemovePassenger(IGridPassenger passenger) => _passengers.Remove(passenger);

        private void LetPassengersGo()
        {
            while (_passengers.Count > 0)
            {
                _passengers[^1].Leave();
            }
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            Shown = new GridFrame(transform.position, transform.eulerAngles.y);
            _clock = new GridClock(IsServerInitialized ? ServerDelayTicks : ClientDelayTicks);
            if (IsServerInitialized)
            {
                _serverFrame = Shown;
                _serverMotion = Shown;
                TimeManager.OnPostTick += ServerPostTick;
            }

            if (SubSystems.TryGet(out TileSubSystem tiles))
            {
                Hull.SetMap(tiles.AddMap(Id, name, transform));
                _docking = IsServerInitialized ? new GridDocking(tiles.Maps, Id) : null;
            }

            SceneRegistry<ShuttleGrid>.Register(this);
        }

        public override void OnStopServer()
        {
            // Before a despawn switches the root off, which on a host comes frames before OnStopNetwork: a body aboard takes no
            // speed while it is off.
            LetPassengersGo();
            base.OnStopServer();
        }

        public override void OnStopNetwork()
        {
            if (TimeManager != null)
            {
                TimeManager.OnPostTick -= ServerPostTick;
            }

            SceneRegistry<ShuttleGrid>.Unregister(this);
            LetPassengersGo();
            if (SubSystems.TryGet(out TileSubSystem tiles))
            {
                tiles.RemoveMap(Id);
            }

            _docking = null;
            _track.Clear();
            base.OnStopNetwork();
        }

        /// <summary>A joining peer gets the grid where the server has it.</summary>
        public override void WritePayload(NetworkConnection connection, Writer writer)
        {
            base.WritePayload(connection, writer);
            writer.WriteUInt32(TimeManager.Tick);
            writer.WriteSingle(_serverFrame.Position.y);
            writer.WriteSingle(_serverFrame.Position.x);
            writer.WriteSingle(_serverFrame.Position.z);
            writer.WriteSingle(_serverFrame.Yaw);
        }

        public override void ReadPayload(NetworkConnection connection, Reader reader)
        {
            base.ReadPayload(connection, reader);
            uint tick = reader.ReadUInt32();
            _height = reader.ReadSingle();
            Receive(tick, reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        }

        /// <summary>Server: keeps this tick's pose, and sends it while the grid moves, once more as it stops, and now and then at rest.</summary>
        private void ServerPostTick()
        {
            float seconds = (float)TimeManager.TickDelta;
            if (ServerDockPhase != DockPhase.Free)
            {
                _serverFrame = _docking.Step(seconds);
            }

            _serverMotion = GridFrame.Between(_serverMotion, _serverFrame, 1f, seconds);
            uint tick = TimeManager.Tick;
            bool first = _track.Count == 0;
            bool moving = first || (_serverFrame.Position - _sentFrame.Position).sqrMagnitude > 1e-10f
                || Mathf.Abs(Mathf.DeltaAngle(_serverFrame.Yaw, _sentFrame.Yaw)) > 1e-3f;
            if (!moving && !_sentMoving && tick - _sentTick < KeyframeTicks)
            {
                return;
            }

            if (moving && !_sentMoving && !first && tick - _sentTick > 1)
            {
                // It moves off: the last tick at rest first, or it would seem to have set off when that was last sent.
                Send(tick - 1, _sentFrame);
            }

            Send(tick, _serverFrame);
            (_sentFrame, _sentTick, _sentMoving) = (_serverFrame, tick, moving);
        }

        private void Send(uint tick, in GridFrame frame)
        {
            _track.Add(tick, frame);
            RpcFrame(tick, frame.Position.x, frame.Position.z, frame.Yaw);
            ServerBytesPerClient += 16;
        }

        [ObserversRpc(ExcludeServer = true)]
        private void RpcFrame(uint tick, float x, float z, float yaw, Channel channel = Channel.Unreliable) => Receive(tick, x, z, yaw);

        private void Receive(uint tick, float x, float z, float yaw)
        {
            if (this != null && !IsServerInitialized)
            {
                _track.Add(tick, new GridFrame(new Vector3(x, _height, z), yaw));
            }
        }

        private void Update()
        {
            if (!IsSpawned || _track.Count == 0)
            {
                return;
            }

            _clock.Advance(Time.deltaTime, TimeManager.TickRate, _track.NewestTick, !Shown.Moves);
            if (_track.Sample(_clock.Tick, (float)TimeManager.TickDelta, out GridFrame frame))
            {
                Show(frame);
            }

            if (SubSystems.TryGet(out TileSubSystem tiles))
            {
                tiles.Maps.Chart.Publish();
            }
        }

        /// <summary>Draws the grid at <paramref name="frame"/> and takes everything aboard along.</summary>
        private void Show(in GridFrame frame)
        {
            GridFrame from = Shown;
            Shown = frame;
            if (from.Position == frame.Position && Mathf.DeltaAngle(from.Yaw, frame.Yaw) == 0f)
            {
                return;
            }

            GridShift shift = new(from, frame);
            transform.SetPositionAndRotation(frame.Position, frame.Rotation);
            _carrying.Clear();
            _carrying.AddRange(_passengers);
            foreach (IGridPassenger passenger in _carrying)
            {
                passenger.Carry(shift);
            }

            // The project doesn't sync transforms by itself: controllers and casts must meet the hull where it is now.
            Physics.SyncTransforms();
            foreach (IGridPassenger passenger in _carrying)
            {
                passenger.Rest();
            }
        }
    }
}
