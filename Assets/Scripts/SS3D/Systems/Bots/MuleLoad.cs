using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Cargo;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>What stands on a MULEbot's bed, and where the last thing was put down.</summary>
    public struct MuleLoadState
    {
        public const int Nothing = -1;

        /// <summary>The load's object id rather than the object: a client that doesn't see it yet finds it later.</summary>
        public int LoadId;

        /// <summary>The map the last one was put on: <see cref="LeftAt"/> and <see cref="LeftHeading"/> are in its coordinates.</summary>
        public int LeftOn;

        public Vector3 LeftAt;
        public float LeftHeading;
    }

    /// <summary>
    /// The bed of a MULEbot and the crate on it (/tg/ <c>mulebot_delivery.dm</c>). The crate stays the same networked object:
    /// the server takes it off its tile (<see cref="TileRelocation.TryLift"/>), and every peer draws its own copy on the bed,
    /// out of the way of hands and feet, until it is stood on a tile again.
    /// </summary>
    [DefaultExecutionOrder(100)] // Its LateUpdate comes after NpcAnimationDriver has moved the model, and the bed on it.
    public sealed class MuleLoad : NetworkActor, ILiftedLoad
    {
        [SerializeField]
        [Tooltip("Where a crate stands on it: a child of the model, which glides, not of the body, which moves in network ticks.")]
        private Transform _bed;

        private readonly SyncVar<MuleLoadState> _state = new(new MuleLoadState { LoadId = MuleLoadState.Nothing });
        private readonly UntouchableParts _parts = new();
        private NetworkObject _load;

        /// <summary>Something stands on it.</summary>
        public bool IsLoaded => _state.Value.LoadId != MuleLoadState.Nothing;

        /// <summary>What stands on it, on a peer that sees it.</summary>
        public NetworkObject Load => IsLoaded && TryFindLoad() ? _load : null;

        /// <summary>What to call it: a crate's order, or what kind of thing it is.</summary>
        public string LoadName
        {
            get
            {
                NetworkObject load = Load;
                if (load == null)
                {
                    return string.Empty;
                }

                return load.TryGetComponent(out SupplyCrate crate) && !string.IsNullOrEmpty(crate.PackName) ? crate.PackName
                    : load.TryGetComponent(out PlacedTileObject placed) ? SupplyManifest.Readable(placed.NameString) : "crate";
            }
        }

        PlacedTileObject ILiftedLoad.Lifted => Load is { } load && load.TryGetComponent(out PlacedTileObject placed) && placed.IsLifted ? placed : null;

        Vector3 ILiftedLoad.LiftedFrom => transform.position;

        Direction ILiftedLoad.LiftedFacing => Facing;

        private Direction Facing => FreeTile.Facing(TileMaps.FrameOf(TileMaps.TileUnder(transform.position).MapId).HeadingToMap(transform.eulerAngles.y), out _);

        /// <summary>
        /// Whether <paramref name="thing"/> may go on: a crate, or anything loose with
        /// <paramref name="takesAnything"/> (the load check wire is cut). Never what somebody could sit in.
        /// </summary>
        public static bool Takes(GameObject thing, bool takesAnything) =>
            thing != null && thing.TryGetComponent(out PlacedTileObject placed) && !placed.IsLifted && thing.TryGetComponent(out Draggable dragged)
            && (thing.TryGetComponent(out SupplyCrate _)
                || (takesAnything && !dragged.IsLocked && thing.GetComponentInChildren<ISeat>() == null));

        protected override void OnAwake()
        {
            base.OnAwake();
            _state.OnChange += HandleStateChanged;
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            SceneRegistry<ILiftedLoad>.Register(this);
        }

        public override void OnStopServer()
        {
            // Deleted or blown up with a crate on it: left off its tile, nothing could save, move or carry that again.
            ServerPutDown();
            base.OnStopServer();
        }

        public override void OnStopNetwork()
        {
            SceneRegistry<ILiftedLoad>.Unregister(this);
            _parts.GiveBack();
            _load = null;
            base.OnStopNetwork();
        }

        /// <summary>Server: <paramref name="thing"/> goes on the bed, shut and out of whoever's hands dragged it. The caller has asked <see cref="Takes"/>.</summary>
        public bool ServerTake(GameObject thing)
        {
            if (!IsServerInitialized || IsLoaded || thing == null || !thing.TryGetComponent(out PlacedTileObject placed)
                || !thing.TryGetComponent(out NetworkObject load))
            {
                return false;
            }

            if (thing.TryGetComponent(out Draggable dragged))
            {
                dragged.ServerSetDrag(false, null);
                dragged.ServerStopSlide();
            }

            if (thing.TryGetComponent(out SupplyCrate crate))
            {
                crate.ServerClose();
            }

            if (!placed.IsLifted && !TileRelocation.TryLift(TileMaps.MapOf(placed), placed))
            {
                return false;
            }

            _state.Value = new MuleLoadState { LoadId = load.ObjectId };
            MuleSounds.PlayThud(transform.position);
            return true;
        }

        /// <summary>
        /// Server: stands the load on <paramref name="cell"/>, or beside the bot when it can't stand there. False with nothing
        /// on it, or no free tile anywhere near.
        /// </summary>
        public bool ServerPutDown(Vector2Int? cell = null)
        {
            if (!IsServerInitialized || Load is not { } load || !load.TryGetComponent(out PlacedTileObject placed))
            {
                return false;
            }

            TileMap map = TileMaps.MapWithId(TileMaps.TileUnder(transform.position).MapId);
            if (map == null)
            {
                return false;
            }

            Vector3 feet = map.Frame.ToMap(transform.position);
            Direction facing = Facing;
            bool stood = cell is { } wanted && CanStandOn(map, placed, feet, wanted, facing) && TileRelocation.TrySetDown(map, placed, wanted, facing);
            for (int turn = 1; turn <= 4 && !stood; turn++)
            {
                // Right, behind, left, and only then in front, where it drives on.
                Direction side = (Direction)(((int)facing + (turn * 2)) % 8);
                Vector2Int beside = TileRelocation.CellAt(map, feet) + TileHelper.CoordinateDifferenceInFrontFacingDirection(side);
                stood = CanStandOn(map, placed, feet, beside, facing) && TileRelocation.TrySetDown(map, placed, beside, facing);
            }

            stood = stood || (CarryRules.TryFindNear(map, placed, feet, facing, out Vector2Int near) && TileRelocation.TrySetDown(map, placed, near, facing));
            if (!stood)
            {
                return false;
            }

            MapFrame frame = TileMaps.FrameOf(placed.MapId);
            _state.Value = new MuleLoadState
            {
                LoadId = MuleLoadState.Nothing, LeftOn = placed.MapId,
                LeftAt = frame.ToMap(load.transform.position), LeftHeading = frame.HeadingToMap(load.transform.eulerAngles.y),
            };
            MuleSounds.PlayThud(transform.position);
            return true;
        }

        void ILiftedLoad.ServerLetGo() => ServerPutDown();

        private static bool CanStandOn(TileMap map, PlacedTileObject placed, Vector3 feet, Vector2Int cell, Direction facing) =>
            CarryRules.CanPutDown(map, placed, feet, cell, facing);

        // After the bot's model is moved for the frame (the execution order above), so the crate doesn't trail it.
        private void LateUpdate()
        {
            if (!IsLoaded)
            {
                return;
            }

            if (TryFindLoad())
            {
                Follow();
            }
            else if (IsServerInitialized)
            {
                // Blown up or deleted on the way.
                _state.Value = new MuleLoadState { LoadId = MuleLoadState.Nothing };
            }
        }

        private void HandleStateChanged(MuleLoadState previous, MuleLoadState next, bool asServer)
        {
            if (previous.LoadId == next.LoadId)
            {
                return;
            }

            NetworkObject left = _load;
            _load = null;
            _parts.GiveBack();
            if (next.LoadId != MuleLoadState.Nothing)
            {
                if (TryFindLoad())
                {
                    Follow();
                }
            }
            else if (left != null)
            {
                MapFrame frame = TileMaps.FrameOf(next.LeftOn);
                left.transform.SetPositionAndRotation(frame.ToWorld(next.LeftAt), frame.ToWorld(Quaternion.Euler(0f, next.LeftHeading, 0f)));
            }
        }

        private bool TryFindLoad()
        {
            if (_load != null)
            {
                return true;
            }

            int id = _state.Value.LoadId;
            bool found = IsServerInitialized
                ? ServerManager.Objects.Spawned.TryGetValue(id, out _load)
                : ClientManager.Objects.Spawned.TryGetValue(id, out _load);
            if (!found || _load == null)
            {
                return false;
            }

            _parts.Take(_load.gameObject);
            return true;
        }

        private void Follow() => _load.transform.SetPositionAndRotation(_bed.position, _bed.rotation);
    }
}
