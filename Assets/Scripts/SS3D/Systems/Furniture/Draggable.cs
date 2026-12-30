using System.Collections.Generic;
using FishNet.Component.Transforming;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using UnityEngine;
using SS3D.Systems.Inventory.Containers;

/// <summary>
/// Put this script on things that can be dragged by a player, such as unbolted furnitures.
/// </summary>
[RequireComponent(typeof(Selectable))]
public class Draggable : NetworkActor, IInteractionTarget, IGameObjectProvider, IDragTarget, IDragPlaceable, IMovableTileObject, IDeckRaised
{
    [SerializeField]
    private Transform _dragger;

    [SerializeField]
    [Tooltip("A long piece on wheels: it swings its nearer end toward the pull, as /tg/ turns what is pulled, instead of keeping its facing.")]
    private bool _turnsToPull;

    /// <summary>The dragging body. Replicated so every peer's <see cref="DragRegistry"/> knows who drags what.</summary>
    private readonly SyncVar<NetworkObject> _draggerObject = new();

    public bool Dragged => _draggerObject.Value != null;

    private readonly SyncVar<HandSide> _draggerHand = new();

    public HandSide DraggerHand => _draggerHand.Value;

    public NetworkObject DraggerObject => _draggerObject.Value;

    /// <summary>Server: it has been let go of, or a shove or a hit has finished sliding it.</summary>
    public event System.Action ServerCameToRest;

    /// <summary>Server: a drag, a shove or a hit has just moved it.</summary>
    public event System.Action ServerMoved;

    public GameObject GetGameObject() => gameObject;

    public Vector3 FootprintPosition => transform.position;

    private void OnDraggerObjectChanged(NetworkObject previous, NetworkObject next, bool asServer) =>
        DragRegistry.OnDraggerChanged(this, previous, next);

    /// <summary>Listed so an airlock sees furniture left in its doorway (<see cref="SS3D.Systems.Furniture.AirlockDoorway"/>).</summary>
    public override void OnStartNetwork()
    {
        base.OnStartNetwork();
        SceneRegistry<Draggable>.Register(this);
    }

    public override void OnStartServer()
    {
        base.OnStartServer();
        if (SettlesOnDeckStep && DeckSteps.TryGetTop(FootprintPosition, out _))
        {
            _raised = true;
            ServerWake();
        }
    }

    /// <summary>Client: each pose the server sends says what it is relative to, so a piece pushed aboard changes both at once.</summary>
    public override void OnStartClient()
    {
        base.OnStartClient();
        if (!IsServerInitialized && TryGetComponent(out NetworkTransform mover))
            mover.SetSynchronizeParent(true);
    }

    public override void OnStopNetwork()
    {
        SceneRegistry<Draggable>.Unregister(this);
        DragRegistry.Forget(this);
        base.OnStopNetwork();
    }

    public bool CanBeDraggedBy(Transform dragger) =>
        MayChangeDrag(true, dragger, Dragged ? _dragger : null, transform.position) && (Dragged || !IsLocked);

    /// <summary>
    /// The shared start cone (<see cref="DragRules.IsInDragCone"/>). It used to be a 20° cone around the pivot, and Drag
    /// came and went as the player turned beside a locker (owner hand test 2026-12-05).
    /// </summary>
    public bool IsInStartCone(Transform dragger) =>
        dragger != null && DragRules.IsInDragCone(dragger.position, dragger.forward, transform.position);

    public void ServerSetDrag(bool drag, Transform dragger, HandSide hand = HandSide.Right)
    {
        if (drag && !Dragged)
            _draggerHand.Value = hand;

        if (drag && !Dragged && IsLocked)
            return;

        // Only the body dragging it lets go; a second body can't take it over (Decision 13).
        if (Dragged && dragger != null && dragger != _dragger)
            return;

        ApplyDrag(drag, dragger);
    }

    /// <summary>Server: slides it along a route onto a tile's middle on the rope, swept like a drag (<see cref="DragPlaceInteraction"/>).</summary>
    public void ServerPlace(IReadOnlyList<Vector3> route)
    {
        if (IsServerInitialized && Dragged && _dragger != null)
            _rope.Place(transform, _dragger, route);
    }

    /// <summary>
    /// How far (horizontally) the server lets a client's body be from this object when it starts a drag. Generous,
    /// because the object's pivot can sit well past the edge the player clicked, and the server's copy of the body lags.
    /// </summary>
    public const float MaxDragStartDistance = DragRules.MaxStartDistance;

    /// <summary>Drag, or Drop on a drag; and Shove (F) while nobody drags it (<see cref="FurnitureShove"/>).</summary>
    public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
    {
        if (!Dragged && IsLocked)
            return System.Array.Empty<IInteraction>();

        // An occupied seat is dragged by its sitter (owner, 2026-12-15): the body goes on the rope and the seat follows it.
        if (!Dragged && TryGetComponent(out SeatAnchor seat) && seat.Phase != SeatPhase.Empty && seat.Sitter != null
            && seat.Sitter.TryGetComponent(out BodyDraggable sitter))
        {
            _shoveInteraction ??= new ShoveInteraction(Shove);
            return new IInteraction[] { new MenuOnlyDragInteraction(sitter), _shoveInteraction };
        }

        // On the menu and Ctrl + click, never a plain click's default (owner, 2026-12-14), to start or to let go.
        DragInteraction dragInteraction = new MenuOnlyDragInteraction(this);
        if (Dragged)
            return new IInteraction[] { dragInteraction };

        _shoveInteraction ??= new ShoveInteraction(Shove);
        return new IInteraction[] { dragInteraction, _shoveInteraction };
    }

    private FurnitureShove _shove;

    /// <summary>Server: it stands on a low step (<see cref="IDeckStep"/>), or hasn't come back down off one yet. Shared with any seat or vehicle on this object.</summary>
    private bool _raised;

    public bool Raised => _raised;

    /// <summary>Moves this piece toward the <see cref="IDeckStep"/> under it, or back down to the deck, sharing <see cref="Raised"/>.</summary>
    public void SettleDeck(float seconds, float heldAt = float.NegativeInfinity)
    {
        DeckSteps.Settle(transform, ref _raised, seconds, heldAt);
        if (_raised)
            ServerWake();
    }

    /// <summary>Living creatures settle in <c>NpcMover</c> and draggable items ride in <c>BeltRide</c>; plain furniture and corpses settle here.</summary>
    private bool SettlesOnDeckStep => !TryGetComponent(out Item _) && (!TryGetComponent(out ICreatureHealth health) || health.IsDead);

    /// <summary>Server: a belt or the like appeared under resting furniture; settle whatever stands over it.</summary>
    public static void ServerWakeOver(IDeckStep step)
    {
        IReadOnlyList<Draggable> all = SceneRegistry<Draggable>.All;
        for (int i = 0; i < all.Count; i++)
        {
            Draggable piece = all[i];
            if (piece != null && piece.IsServerInitialized && piece.SettlesOnDeckStep && step.TryGetTop(piece.FootprintPosition, out _))
            {
                piece._raised = true;
                piece.ServerWake();
            }
        }
    }

    private ShoveInteraction _shoveInteraction;

    /// <summary>The shove's slide (server), built at first use.</summary>
    private FurnitureShove Shove => _shove ??= new FurnitureShove(this);

    /// <summary>Server: the furniture is sliding from a shove or a hit.</summary>
    public bool ServerSliding => _shove != null && _shove.IsSliding;

    /// <summary>Server: passing through other loose furniture to clear a wedge on a conveyor.</summary>
    internal bool ServerPassingLoose => _shove != null && _shove.IsPassingLoose;

    /// <summary>
    /// Server: slides the furniture with <paramref name="velocity"/> from a hit (a chair bumped by another,
    /// <see cref="SeatAnchor"/>), slowing at <paramref name="decayRate"/> a second, held to <paramref name="cap"/> m/s; false
    /// while it is dragged or bolted down.
    /// </summary>
    public bool ServerPushSlide(Vector3 velocity, float decayRate, float cap)
    {
        if (!IsServerInitialized || Dragged || IsLocked)
            return false;

        Shove.ServerPush(velocity, decayRate, cap);
        return true;
    }

    /// <summary>Server: a mass driver throws it (<see cref="FurnitureShove.ServerFling"/>); false while it is dragged or bolted down.</summary>
    public bool ServerFling(Vector3 velocity, float decayRate)
    {
        if (!IsServerInitialized || Dragged || IsLocked)
            return false;

        Shove.ServerFling(velocity, decayRate);
        return true;
    }

    /// <summary>
    /// Server: gas jetting from its holes slides it at <paramref name="velocity"/> until the next call or half a second passes;
    /// ignored while it is dragged or fastened.
    /// </summary>
    public void ServerSetJet(Vector3 velocity)
    {
        if (NetworkObject != null && IsServerInitialized && !Dragged && !IsLocked)
            Shove.ServerSetJet(velocity);
    }

    /// <summary>Server: a belt carries it along (<see cref="FurnitureShove.ServerCarryAlong"/>); ignored like a jet, and with somebody in it, whom the belt carries.</summary>
    public void ServerCarryAlong(Vector3 velocity, float seconds, float grip, bool wayIsClear = false)
    {
        if (NetworkObject != null && IsServerInitialized && !Dragged && !IsLocked && !IsOccupied)
            Shove.ServerCarryAlong(velocity, seconds, grip, wayIsClear);
    }

    /// <summary>Server: ends a slide where it is.</summary>
    public void ServerStopSlide() => _shove?.Stop();

    /// <summary>True when a sibling <see cref="IDragLock"/> forbids starting a drag.</summary>
    public bool IsLocked => TryGetComponent(out IDragLock dragLock) && dragLock.DragLocked;

    /// <summary>Someone sits in it, or is getting in or out: it goes where they go, and stands as high.</summary>
    private bool IsOccupied => TryGetComponent(out ISeat seat) && seat.Phase != SeatPhase.Empty;

    /// <summary>The rope: its length, the snag timer and the swept box (<see cref="RopeDrag"/>).</summary>
    private readonly RopeDrag _rope = new();

    private SleepingUpdate _sliding;
    private SleepingLateUpdate _trailing;

    protected override void OnAwake()
    {
        base.OnAwake();
        _draggerObject.OnChange += OnDraggerObjectChanged;
    }

    /// <summary>Server: something set it moving or raised it, so <see cref="ServerSlide"/> runs until it rests. A station's furniture nearly all lies still.</summary>
    internal void ServerWake()
    {
        if (_sliding == null)
            _sliding = SleepingUpdate.On(gameObject, ServerSlide);
        else
            _sliding.Wake();
    }

    /// <summary>Server: it slides from a shove, while nobody drags it; false once it rests.</summary>
    private bool ServerSlide()
    {
        // Letting go of it wakes this again (ServerTrail).
        if (!IsServerInitialized || Dragged)
            return false;

        bool sliding = ServerSliding;
        _shove?.Tick(Time.deltaTime);
        if ((sliding || _raised) && !IsOccupied)
            DeckSteps.Settle(transform, ref _raised, Time.deltaTime);
        if (sliding)
            ServerFollowDeck();

        if (sliding && !ServerSliding)
            ServerCameToRest?.Invoke();

        return _raised || (_shove != null && _shove.NeedsTick);
    }

    /// <summary>
    /// The object trails on the rope (Decision 12) and never passes through walls, windows or closed door leaves: each
    /// step sweeps its colliders' box along the move and stops at the first hit (furniture map Pitfalls). The server runs
    /// the end rules here too (Decision 13). In LateUpdate, for the dragger's root is only where it is drawn from then on: in
    /// Update it is a step ahead on the frames with a tick, which shook the furniture.
    /// </summary>
    private bool ServerTrail()
    {
        // Let go, or whoever dragged it left the round: raised, it still has to come down.
        if (!IsServerInitialized || !Dragged)
        {
            ServerWake();
            return false;
        }

        if (_rope.Advance(transform, _dragger, Time.deltaTime) != DragEndReason.None)
        {
            ApplyDrag(false, null);
            ServerWake();
            return false;
        }

        DeckSteps.Settle(transform, ref _raised, Time.deltaTime);
        ServerFollowDeck();
        return true;
    }

    /// <summary>
    /// Server, whenever it is moved: loose furniture hangs under the shuttle whose floor it stands on, so it flies along, and
    /// comes off it again. Clients learn it from its poses (<see cref="OnStartClient"/>). The tile it is registered on is another matter
    /// (<see cref="TileRelocation"/>).
    /// </summary>
    public void ServerFollowDeck()
    {
        if (!IsServerInitialized || !SubSystems.TryGet(out TileSubSystem tiles))
            return;

        int deck = tiles.Maps.TryGetUnder(transform.position, out TileMap map) ? map.MapId : TileMapRegistry.StationId;
        TileRelocation.HangUnder(transform, deck);
        ServerMoved?.Invoke();
    }

    public void SetDrag(bool drag, Transform dragger)
    {
        if (IsServerInitialized)
        {
            ServerSetDrag(drag, dragger);
            return;
        }

        CmdSetDrag(drag);
    }

    /// <summary>
    /// The dragger is always the caller's own body, resolved on the server (networking §2). Starting needs that body
    /// within <see cref="MaxDragStartDistance"/>; only the body dragging the object may let go of it.
    /// </summary>
    [AuthorityCheck(AuthorityKind.ServerDerived)]
    [ServerRpc(RequireOwnership = false)]
    private void CmdSetDrag(bool drag, NetworkConnection conn = null)
    {
        if (!SubSystems.TryGet(out EntitySubSystem entities) || !entities.TryGetOwnedEntity(conn, out Entity entity))
            return;

        // It takes a hand to start; letting go takes none.
        if (drag && BodyGrab.HandsBound(entity))
            return;

        if (!MayChangeDrag(drag, entity.transform, Dragged ? _dragger : null, transform.position))
            return;

        ServerSetDrag(drag, entity.transform);
    }

    /// <summary>Server rule for a client's drag request; pure, so EditMode can test it.</summary>
    public static bool MayChangeDrag(bool drag, Transform caller, Transform currentDragger, Vector3 draggedPosition)
    {
        if (caller == null)
            return false;

        if (!drag)
            return currentDragger == null || currentDragger == caller;

        if (currentDragger != null && currentDragger != caller)
            return false;

        return DragRules.IsWithinStartDistance(caller.position, draggedPosition);
    }

    private void ApplyDrag(bool drag, Transform dragger)
    {
        _dragger = drag ? dragger : null;
        _draggerObject.Value = _dragger != null ? _dragger.GetComponent<NetworkObject>() : null;
        _rope.End();
        _shove?.Stop();

        if (_dragger == null)
        {
            ServerCameToRest?.Invoke();
            return;
        }

        _rope.Begin(transform, _dragger, _turnsToPull);
        if (_trailing == null)
            _trailing = SleepingLateUpdate.On(gameObject, ServerTrail);
        else
            _trailing.Wake();
    }
}
