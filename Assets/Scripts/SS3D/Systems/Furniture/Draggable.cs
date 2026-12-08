using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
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
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Selection;
using UnityEngine;
using SS3D.Systems.Inventory.Containers;

/// <summary>
/// Put this script on things that can be dragged by a player, such as unbolted furnitures.
/// </summary>
[RequireComponent(typeof(Selectable))]
public class Draggable : NetworkActor, IInteractionTarget, IGameObjectProvider, IDragTarget
{
    [SerializeField]
    private Transform _dragger;

    /// <summary>The dragging body. Replicated so every peer's <see cref="DragRegistry"/> knows who drags what.</summary>
    private readonly SyncVar<NetworkObject> _draggerObject = new();

    public bool Dragged => _draggerObject.Value != null;

    private readonly SyncVar<HandSide> _draggerHand = new();

    public HandSide DraggerHand => _draggerHand.Value;

    public NetworkObject DraggerObject => _draggerObject.Value;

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

    public override void OnStopNetwork()
    {
        SceneRegistry<Draggable>.Unregister(this);
        DragRegistry.Forget(this);
        base.OnStopNetwork();
    }

    public bool CanBeDraggedBy(Transform dragger) =>
        MayChangeDrag(true, dragger, Dragged ? _dragger : null, transform.position) && (Dragged || !IsLocked);

    /// <summary>Furniture keeps the narrow 20° cone it always had: its pivot is the thing in front of you.</summary>
    public bool IsInStartCone(Transform dragger)
    {
        Vector3 toTarget = transform.position - dragger.position;
        return Vector3.Angle(dragger.forward, toTarget.normalized) <= 20f;
    }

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

    /// <summary>
    /// How far (horizontally) the server lets a client's body be from this object when it starts a drag. Generous,
    /// because the object's pivot can sit well past the edge the player clicked, and the server's copy of the body lags.
    /// </summary>
    public const float MaxDragStartDistance = 3f;

    public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
    {
        if (!Dragged && IsLocked)
            return System.Array.Empty<IInteraction>();

        DragInteraction dragInteraction = new DragInteraction(this);
        return new IInteraction[] { dragInteraction };
    }

    /// <summary>True when a sibling <see cref="IDragLock"/> forbids starting a drag.</summary>
    public bool IsLocked => TryGetComponent(out IDragLock dragLock) && dragLock.DragLocked;

    protected override void OnStart()
    {
        AddHandle(UpdateEvent.AddListener(HandleUpdate));
    }

    /// <summary>Rope length, set when the drag starts (<see cref="DragRules.RestDistance"/>).</summary>
    private float _restDistance;
    private float _breakOverSeconds;

    /// <summary>The solid colliders' box relative to the transform, captured when the drag starts.</summary>
    private Vector3 _sweepCentreOffset;
    private Vector3 _sweepExtents;
    private bool _hasSweepBox;

    private static readonly RaycastHit[] SweepHits = new RaycastHit[16];
    private static int SweepMask = -1;

    protected override void OnAwake()
    {
        base.OnAwake();
        _draggerObject.OnChange += OnDraggerObjectChanged;
    }

    /// <summary>
    /// The object trails on the rope (Decision 12) and never passes through walls, windows or closed door leaves: each
    /// step sweeps its colliders' box along the move and stops at the first hit (furniture map Pitfalls). The server runs
    /// the end rules here too (Decision 13).
    /// </summary>
    private void HandleUpdate(ref EventContext context, in UpdateEvent e)
    {
        if (!IsServerInitialized || !Dragged)
            return;

        DragEndReason reason = EvaluateEnd(Time.deltaTime);
        if (reason != DragEndReason.None)
        {
            ApplyDrag(false, null);
            return;
        }

        Vector3 tether = DragRules.TetherPoint(_dragger.position, transform.position, _restDistance);
        Vector3 delta = tether - transform.position;
        delta.y = 0f;
        if (delta.sqrMagnitude < 0.000001f)
            return;

        transform.position += DragRules.SweptStep(delta, TrySweep(delta, out float hitDistance), hitDistance);
    }

    private DragEndReason EvaluateEnd(float seconds)
    {
        bool draggerGone = _dragger == null;
        Vector3 apart = draggerGone ? Vector3.zero : _dragger.position - transform.position;
        apart.y = 0f;
        return DragRules.EvaluateEnd(new DragEndInputs
        {
            DraggerGone = draggerGone,
            DraggerCanAct = draggerGone || !_dragger.TryGetComponent(out Ragdoll body)
                || body.Presentation == BodyPresentationState.Locomotion,
            Snagged = DragRules.TickBreak(ref _breakOverSeconds, apart.magnitude, seconds),
            DraggerFloating = !draggerGone && HumanoidSpaceSupport.IsUnsupportedAt(_dragger.position),
            TargetFloating = HumanoidSpaceSupport.IsUnsupportedAt(transform.position),
        });
    }

    /// <summary>
    /// Casts the box around this object's solid colliders along <paramref name="delta"/>, lifted and trimmed off the
    /// floor it stands on. Bodies and items (other layers) and this object's own colliders don't stop it.
    /// </summary>
    private bool TrySweep(Vector3 delta, out float hitDistance)
    {
        hitDistance = 0f;
        if (!_hasSweepBox)
            return false;

        // From the transform, not the colliders' bounds: with auto sync transforms off, a collider only catches up
        // with this Update-rate move at the next physics step, so its bounds can already sit inside the wall, and a
        // cast ignores what it starts inside (owner hand test 2026-11-20: a locker walked through a wall).
        Bounds bounds = new(transform.position + _sweepCentreOffset, _sweepExtents * 2f);

        if (SweepMask == -1)
            SweepMask = LayerMask.GetMask("Default", "Walls");

        const float floorClearance = 0.06f;
        Vector3 extents = bounds.extents;
        extents.y = Mathf.Max(0.01f, extents.y - floorClearance);
        Vector3 centre = bounds.center + Vector3.up * floorClearance;
        float distance = delta.magnitude;
        int count = Physics.BoxCastNonAlloc(centre, extents, delta / distance, SweepHits, Quaternion.identity, distance,
            SweepMask, QueryTriggerInteraction.Ignore);

        bool hit = false;
        hitDistance = distance;
        for (int i = 0; i < count; i++)
        {
            RaycastHit candidate = SweepHits[i];
            if (candidate.collider == null || candidate.collider.transform.IsChildOf(transform) || candidate.distance <= 0f)
                continue;

            if (candidate.distance < hitDistance)
            {
                hitDistance = candidate.distance;
                hit = true;
            }
        }

        return hit;
    }

    private bool TryGetSolidBounds(out Bounds bounds)
    {
        bounds = default;
        bool any = false;
        foreach (Collider solid in GetComponentsInChildren<Collider>())
        {
            if (!solid.enabled || solid.isTrigger)
                continue;

            if (any)
                bounds.Encapsulate(solid.bounds);
            else
                bounds = solid.bounds;

            any = true;
        }

        return any;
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

        Vector3 offset = draggedPosition - caller.position;
        offset.y = 0f;
        return offset.sqrMagnitude <= MaxDragStartDistance * MaxDragStartDistance;
    }

    private void ApplyDrag(bool drag, Transform dragger)
    {
        _dragger = drag ? dragger : null;
        _draggerObject.Value = _dragger != null ? _dragger.GetComponent<NetworkObject>() : null;
        _breakOverSeconds = 0f;

        if (_dragger == null)
            return;

        Vector3 apart = transform.position - _dragger.position;
        apart.y = 0f;
        _restDistance = DragRules.RestDistance(isBody: false, apart.magnitude);
        // At rest when the drag starts, so the colliders' bounds are in sync with the transform here.
        _hasSweepBox = TryGetSolidBounds(out Bounds solid);
        _sweepCentreOffset = solid.center - transform.position;
        _sweepExtents = solid.extents;
    }
}
