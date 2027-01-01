using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.ScreenEffects;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Furniture.LockerHiding
{
    /// <summary>
    /// The people shut in a locker (design inventory-storage.md §8, /tg/ <c>closets.dm</c>). An open one is walked into
    /// (<see cref="LockerWalls"/>) and holds nobody: they just stand there. Shutting the door, by whatever means, takes in whoever is
    /// in the locker's tile: from then on they are stowed (<see cref="LockerStow"/>), as in a disposal unit, and are seen to go in
    /// (<see cref="LockerWayIn"/>) while the door waits. Opening it lets everyone go where they are. <see cref="Locker"/> adds one to itself and syncs who is inside, by object id; every peer holds whoever it
    /// names.
    /// </summary>
    public sealed class LockerOccupants : MonoBehaviour, IShoveReceiver
    {
        private const float SecondsBetweenKicks = 0.35f;
        private const float KickSpeed = 34f;

        /// <summary>A bang with every so many kicks at the door.</summary>
        private const int KicksPerBang = 4;

        /// <summary>A shutting door logs what becomes of whoever is this near, metres.</summary>
        private const float LoggedMetres = 1.5f;

        /// <summary>A lying body is moved along once the locker has gone this far, metres.</summary>
        private const float CarryStep = 0.01f;

        /// <summary>
        /// Where someone who can't stay in it goes, in the locker's space: before the door, side by side, then beside it, further out
        /// and behind.
        /// </summary>
        private static readonly Vector3[] Before =
        {
            new(0f, 0f, 0.8f), new(-0.6f, 0f, 0.8f), new(0.6f, 0f, 0.8f), new(-0.8f, 0f, 0f), new(0.8f, 0f, 0f), new(0f, 0f, 1.4f), new(0f, 0f, -0.8f),
        };

        /// <summary>Where the first one on their feet is as the door opens: still in it.</summary>
        private static readonly Vector3[] InIt = { LockerHideRules.Stand };

        private readonly Dictionary<int, (GameObject Body, LockerStow Stow)> _held = new();
        private readonly List<int> _gone = new();

        /// <summary>Server: who goes down once the door has shut on them, for how long and pushed from where.</summary>
        private readonly Dictionary<int, (float Seconds, Vector3 From)> _downs = new();
        private Locker _locker;
        private LockerDoor _door;
        private FurnitureParcel _parcel;
        private Vector3 _carriedAt;
        private float _nextKick;
        private int _kicks;
        private bool _enclosed;

        /// <summary>Server: people have gone in since the door last shut; it hasn't been heard yet, and they aren't settled.</summary>
        private bool _unheard;
        private bool _unsettled;

        /// <summary>What keeps the shut door from opening for whoever is inside.</summary>
        public LockerBar Bar => LockerHideRules.Bar(_locker.IsLocked.Value, _parcel != null && _parcel.Wrapped, _parcel != null && _parcel.Stowed);

        /// <summary>The door stands open: someone can be put in.</summary>
        public bool IsOpen => _locker.IsOpen.Value;

        /// <summary>The door hasn't fallen on its frame yet.</summary>
        private bool IsAjar => _door != null && !_door.IsShut;

        /// <summary>
        /// Whoever the door is shutting on can still be seen. Not through its last bit, where a backpack would show through it.
        /// </summary>
        internal bool ShowsInside => IsAjar && Mathf.Abs(_door.Angle) > LockerHideRules.HidesBelow;

        /// <summary>Someone is still on their way in, by this peer's clock. They are shut in already: the door only waits to show it.</summary>
        internal bool IsGoingIn => SecondsToGoIn > 0f;

        private float SecondsToGoIn
        {
            get
            {
                float longest = 0f;
                foreach ((GameObject _, LockerStow stow) in _held.Values)
                {
                    longest = Mathf.Max(longest, stow.SecondsLeft);
                }

                return longest;
            }
        }

        public bool IsEmpty => _locker.Occupants.Count == 0;

        public NetworkObject NetworkObject => _locker.NetworkObject;

        /// <summary>Where whoever is in it stands, in the world.</summary>
        internal Vector3 Inside => transform.TransformPoint(LockerHideRules.Stand);

        /// <summary>
        /// What breaking out of a locked one takes, seconds. A test or a recording may shorten it, on the peers it runs on.
        /// </summary>
        public float LockedSeconds { get; set; } = LockerHideRules.LockedSeconds;

        /// <summary>What forcing the door as it is now takes, seconds.</summary>
        internal float BreakOutSeconds => Bar == LockerBar.Locked ? LockedSeconds : LockerHideRules.BreakOutSeconds(Bar);

        private void Awake()
        {
            _locker = GetComponent<Locker>();
            _door = GetComponent<LockerDoor>();
            _parcel = GetComponent<FurnitureParcel>();
            enabled = false;
        }

        private void LateUpdate()
        {
            if (_locker.IsServerInitialized)
            {
                ServerForgetTheGone();
            }

            Hold();
            HoldDoor();
            if (_locker.IsServerInitialized)
            {
                ServerSettle();
            }

            if (_locker.ForcedBy.Value != Locker.Nobody)
            {
                Kick();
            }

            // Behind the shut door too, so they don't stick out through it as it opens.
            bool holds = _held.Count > 0 || _locker.Occupants.Count > 0;
            if (IsAjar || holds)
            {
                DrawInArms();
            }

            enabled = IsAjar || holds;
        }

        private void OnDestroy() => LetGo();

        /// <summary>Every peer: who is inside has changed, or the door has moved.</summary>
        internal void Wake() => enabled = true;

        /// <summary>Every peer: the door waits for whoever is on their way in.</summary>
        internal void HoldDoor()
        {
            if (_door != null)
            {
                _door.WaitToShut(SecondsToGoIn);
            }
        }

        /// <summary>Every peer: holds nobody any more, as the locker is leaving the game.</summary>
        internal void LetGo()
        {
            foreach ((GameObject body, LockerStow _) in _held.Values)
            {
                StowRegistry.Clear(body);
            }

            _held.Clear();
            ShowEnclosure();
        }

        public bool Holds(GameObject body) =>
            body != null && body.TryGetComponent(out NetworkObject found) && _locker.Occupants.Contains(found.ObjectId);

        /// <summary>Whether <paramref name="position"/> is before the door.</summary>
        public bool IsInFront(Vector3 position) => LockerHideRules.IsInFront(transform.InverseTransformPoint(position));

        /// <summary>
        /// Server: <paramref name="body"/> goes in through the open door, which shuts on it, and on whoever stands there already
        /// while there is room. Once it has, they go down for <paramref name="downSeconds"/>, pushed from <paramref name="pushedFrom"/>.
        /// </summary>
        public bool ServerTryShutIn(GameObject body, float downSeconds = 0f, Vector3 pushedFrom = default)
        {
            if (PeerGuard.RefuseOnClient(this) || !IsOpen || !ServerTryTake(body))
            {
                return false;
            }

            if (downSeconds > 0f)
            {
                _downs[body.GetComponent<NetworkObject>().ObjectId] = (downSeconds, pushedFrom);
            }

            _locker.ServerSetOpen(false);
            return true;
        }

        /// <summary>
        /// Server, as the door shuts: takes in whoever is in the locker's tile, on their feet or lying there (/tg/
        /// <c>take_contents</c>). One there is no room for is put before it, as the shut locker is solid where they are. Where they
        /// are is where their last step left them: the server draws them a moment behind that, outside the locker they have just
        /// walked into.
        /// </summary>
        internal void ServerTakeIn()
        {
            if (PeerGuard.RefuseOnClient(this))
            {
                return;
            }

            // Not SceneRegistry<Entity>, which lists the bodies a client sees: on a dedicated server it is empty.
            foreach (HumanHealthController health in HumanHealthController.ServerInstances)
            {
                if (health == null || !health.TryGetComponent(out Entity person) || !health.TryGetComponent(out BodyDraggable body)
                    || StowRegistry.IsStowed(body.gameObject))
                {
                    continue;
                }

                Vector3 stands = transform.InverseTransformPoint(body.ServerBodyPosition);
                Vector3 drawn = transform.InverseTransformPoint(body.BodyPosition);
                if (!LockerHideRules.IsInTile(stands))
                {
                    if (stands.sqrMagnitude < LoggedMetres * LoggedMetres)
                    {
                        LogShut("passed over", person, stands, drawn);
                    }

                    continue;
                }

                bool taken = ServerTryTake(body.gameObject);
                LogShut(taken ? "taken in" : "put out, no room", person, stands, drawn);
                if (!taken)
                {
                    BodyExit.Put(body.gameObject, transform, Before);
                }
            }
        }

        /// <summary>
        /// Who a shutting door took in or passed over, and why: both positions are in the locker's space, its tile half a metre each
        /// way. A player goes by their ckey, as every human body has the same name.
        /// </summary>
        private void LogShut(string outcome, Entity body, Vector3 stands, Vector3 drawn) =>
            Log.Information(this, "{locker} shut: {body} {outcome}, standing at {stands}, drawn at {drawn}", Logs.ServerOnly,
                name, body.Ckey ?? body.name, outcome, stands, drawn);

        /// <summary>Every peer: whoever stands in the locker keeps their arms within it.</summary>
        private void DrawInArms()
        {
            IReadOnlyList<Entity> bodies = SceneRegistry<Entity>.All;
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i] != null && LockerHideRules.IsInTile(transform.InverseTransformPoint(bodies[i].transform.position)))
                {
                    LockerArms.DrawIn(bodies[i].gameObject);
                }
            }
        }

        private bool ServerTryTake(GameObject body)
        {
            if (body == null || !LockerHideRules.HasRoom(_locker.Occupants.Count) || StowRegistry.IsStowed(body)
                || !body.TryGetComponent(out NetworkObject found) || !found.IsSpawned)
            {
                return false;
            }

            if (body.TryGetComponent(out HumanoidBodyStateMachine state))
            {
                state.ServerGetOutOfSeat();
            }

            if (body.TryGetComponent(out BodyDraggable draggable) && draggable.Dragged)
            {
                draggable.ServerSetDrag(false, draggable.DraggerObject.transform);
            }

            // Lying awake they don't fit in it either, and only a limp body can be tipped upright (LockerHoist).
            if (body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsDowned)
            {
                ragdoll.ServerKnockdownAtLeast(LockerHideRules.LimpSeconds);
            }

            _locker.Occupants.Add(found.ObjectId);
            Hold();
            _unheard = IsGoingIn;
            _unsettled = true;
            if (!IsGoingIn)
            {
                StowRegistry.Place(body, Inside);
            }

            return true;
        }

        /// <summary>
        /// Server: once everyone is in, the door is heard to shut; once it has, they are at rest in there, and whoever was put or
        /// shoved in goes down, where nobody sees that they don't fit.
        /// </summary>
        private void ServerSettle()
        {
            if (IsGoingIn)
            {
                return;
            }

            if (_unheard)
            {
                _unheard = false;
                _locker.ServerPlaySound(LockerAudioTrackIds.Door);
            }

            if (!_unsettled || IsAjar)
            {
                return;
            }

            _unsettled = false;
            foreach ((int id, (GameObject body, LockerStow stow)) in _held)
            {
                if (body != null)
                {
                    stow.ServerLayDown();
                    StowRegistry.Place(body, Inside);
                    ServerKnockDown(id, body);
                }
            }

            _downs.Clear();
        }

        private void ServerKnockDown(int id, GameObject body)
        {
            if (_downs.Remove(id, out (float Seconds, Vector3 From) down) && body.TryGetComponent(out Ragdoll ragdoll))
            {
                ragdoll.ServerKnockdownAtLeast(down.Seconds, down.From);
            }
        }

        /// <summary>
        /// Server: lets everyone go. Someone on their feet still stands in it, in plain view; one who can't stand falls out before it,
        /// and so does whoever finds the place taken.
        /// </summary>
        public void ServerLetAllOut()
        {
            if (PeerGuard.RefuseOnClient(this))
            {
                return;
            }

            _locker.ForcedBy.Value = Locker.Nobody;
            _unheard = false;
            _unsettled = false;
            // Not asked for room there: the door was shut, so only the hand that opens it can be in the way.
            bool taken = false;
            foreach (int id in _locker.Occupants.ToArray())
            {
                _locker.Occupants.Remove(id);
                Release(id, out GameObject body, out LockerStow stow);
                if (body != null)
                {
                    stow.ServerLayDown();
                    ServerKnockDown(id, body);
                    bool stays = LockerHideRules.StaysIn(body.TryGetComponent(out Ragdoll ragdoll) ? ragdoll.Presentation : BodyPresentationState.Locomotion, taken);
                    taken |= stays;
                    BodyExit.Put(body, transform, stays ? InIt : Before);
                }
            }

            _downs.Clear();
            ShowEnclosure();
        }

        /// <summary>Server: what a shove did to a body before the locker (/tg/ <c>locker_living</c>).</summary>
        bool IShoveReceiver.ServerTryReceive(GameObject body, GameObject shover)
        {
            switch (LockerHideRules.Shoved(_locker.IsOpen.Value, Bar, IsInFront(body.transform.position)))
            {
                case LockerShove.GoesIn when ServerTryShutIn(body, ShoveRules.KnockdownSeconds, shover.transform.position):
                    Narrate(ActionMessageKeys.LockerShoved, shover.GetComponent<NetworkObject>(), body.GetComponent<NetworkObject>(), NetworkObject);
                    return true;
                case LockerShove.BurstsOpen:
                    // They fall before it, among whoever comes out.
                    _locker.ServerSetOpen(true);
                    return false;
                default:
                    return false;
            }
        }

        /// <summary>The owner of <paramref name="body"/> tries to get out (<see cref="LockerStow"/>).</summary>
        internal void RequestOut(NetworkObject body) => _locker.RequestOut(body);

        /// <summary>
        /// Server: <paramref name="body"/> pushes at the door from inside. It opens unless something bars it, or their hands are
        /// cuffed (/tg/ <c>can_open</c>).
        /// </summary>
        internal void ServerTryOut(NetworkObject body)
        {
            if (PeerGuard.RefuseOnClient(this) || !CanTry(body))
            {
                return;
            }

            if (BodyRestraint.Holds(body))
            {
                ServerRefuse(body, ActionMessageKeys.LockerCuffed);
            }
            else if (Bar != LockerBar.None)
            {
                ServerRefuse(body, ActionMessageKeys.LockerStuck);
            }
            else
            {
                _locker.ServerSetOpen(true);
                Narrate(ActionMessageKeys.LockerPushedOpen, body, NetworkObject, null);
            }
        }

        /// <summary>
        /// Whether <paramref name="body"/> can start forcing the barred door or, once <paramref name="started"/>, go on. One at a
        /// time: there is one door, and it lets everyone out.
        /// </summary>
        internal bool MayForce(NetworkObject body, bool started) =>
            CanTry(body) && !BodyRestraint.Holds(body) && !float.IsPositiveInfinity(BreakOutSeconds) && Bar != LockerBar.None
            && _locker.ForcedBy.Value == (started ? body.ObjectId : Locker.Nobody);

        /// <summary>Server: <paramref name="body"/> goes at the door, for everyone to see and hear.</summary>
        internal void ServerBeginForcing(NetworkObject body)
        {
            if (PeerGuard.RefuseOnClient(this))
            {
                return;
            }

            _locker.ForcedBy.Value = body.ObjectId;
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.TellActor(ActionMessageKeys.LockerForcing, body, NetworkObject);
                // From the locker, not from whoever is inside: nobody learns their name.
                messages.Narrate(ActionMessageKeys.LockerShaking, NetworkObject, null, null, ActionVisibility.Public);
            }
        }

        /// <summary>Server: <paramref name="body"/> leaves the door alone; nothing if it wasn't them at it.</summary>
        internal void ServerStopForcing(NetworkObject body)
        {
            if (!PeerGuard.RefuseOnClient(this) && body != null && _locker.ForcedBy.Value == body.ObjectId)
            {
                _locker.ForcedBy.Value = Locker.Nobody;
            }
        }

        /// <summary>
        /// Server: <paramref name="body"/> has worked at the door long enough. Paper tears, a lock gives way for good (/tg/
        /// <c>bust_open</c>), and with nothing left to hold it the door flies open.
        /// </summary>
        internal void ServerForceOpen(NetworkObject body)
        {
            if (PeerGuard.RefuseOnClient(this))
            {
                return;
            }

            ServerStopForcing(body);
            if (Bar == LockerBar.Wrapped)
            {
                _parcel.ServerUnwrap(null);
            }
            else
            {
                _locker.ServerBreakLock();
            }

            if (Bar != LockerBar.None)
            {
                return;
            }

            DisposalEffects.Play(DisposalAudioTrackIds.Clang, transform.position);
            _locker.ServerSetOpen(true);
            Narrate(ActionMessageKeys.LockerBrokenOut, body, NetworkObject, null);
        }

        private static void Narrate(string key, NetworkObject actor, NetworkObject target, NetworkObject item)
        {
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, actor, target, item, ActionVisibility.Public);
            }
        }

        /// <summary>In here, and awake: the unconscious and the dead don't push at doors, nor does whoever the door is yet to shut on.</summary>
        private bool CanTry(NetworkObject body) => body != null && _locker.Occupants.Contains(body.ObjectId)
            && !IsGoingIn && !_downs.ContainsKey(body.ObjectId)
            && body.TryGetComponent(out Ragdoll ragdoll) && !ragdoll.IsKnockedDown;

        private void ServerRefuse(NetworkObject body, string key)
        {
            if (_held.TryGetValue(body.ObjectId, out (GameObject Body, LockerStow Stow) held)
                && Time.time >= held.Stow.RefusedAt + LockerHideRules.RefusalEverySeconds && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                held.Stow.RefusedAt = Time.time;
                messages.Warn(key, body);
            }
        }

        /// <summary>Server: a body that left the round leaves the locker.</summary>
        private void ServerForgetTheGone()
        {
            for (int i = _locker.Occupants.Count - 1; i >= 0; i--)
            {
                if (!InstanceFinder.ServerManager.Objects.Spawned.ContainsKey(_locker.Occupants[i]))
                {
                    _locker.Occupants.RemoveAt(i);
                }
            }

            if (_locker.ForcedBy.Value != Locker.Nobody && !_locker.Occupants.Contains(_locker.ForcedBy.Value))
            {
                _locker.ForcedBy.Value = Locker.Nobody;
            }
        }

        /// <summary>
        /// Every peer: holds each body the locker names, and lets go of those it no longer does. Looked up every frame, as a late
        /// joiner may hear of the locker before the bodies.
        /// </summary>
        private void Hold()
        {
            foreach (int id in _locker.Occupants)
            {
                if ((!_held.TryGetValue(id, out (GameObject Body, LockerStow Stow) held) || held.Body == null) && TryFind(id, out NetworkObject found))
                {
                    held = (found.gameObject, new LockerStow(this, found, IsAjar));
                    _held[id] = held;
                    StowRegistry.Set(held.Body, held.Stow);
                    _carriedAt = Vector3.positiveInfinity;
                }
            }

            _gone.Clear();
            _gone.AddRange(_held.Keys.Where(id => !_locker.Occupants.Contains(id)));
            foreach (int id in _gone)
            {
                Release(id, out _, out _);
            }

            Vector3 inside = Inside;
            bool moved = (inside - _carriedAt).sqrMagnitude > CarryStep * CarryStep;
            _carriedAt = moved ? inside : _carriedAt;
            foreach ((GameObject body, LockerStow stow) in _held.Values)
            {
                StowRegistry.Refresh(body);
                if (body == null || !_locker.IsServerInitialized)
                {
                    continue;
                }

                if (stow.SecondsLeft > 0f)
                {
                    stow.ServerCarry();
                }
                else if (moved)
                {
                    StowRegistry.Carry(body, inside);
                }
            }

            ShowEnclosure();
        }

        private bool TryFind(int id, out NetworkObject found)
        {
            IReadOnlyDictionary<int, NetworkObject> spawned = _locker.IsServerInitialized
                ? InstanceFinder.ServerManager.Objects.Spawned
                : InstanceFinder.ClientManager.Objects.Spawned;
            return spawned.TryGetValue(id, out found) && found != null;
        }

        private void Release(int id, out GameObject body, out LockerStow stow)
        {
            _held.Remove(id, out (GameObject Body, LockerStow Stow) held);
            (body, stow) = held;
            StowRegistry.Clear(body);
        }

        /// <summary>This peer's own body in here sees only a little round it (/tg/ <c>get_remote_view_fullscreens</c>), once the door shuts on it.</summary>
        private void ShowEnclosure()
        {
            bool enclosed = !ShowsInside && _held.Values.Any(held => held.Body != null && held.Body.TryGetComponent(out NetworkObject body) && body.IsOwner);
            if (enclosed != _enclosed && SubSystems.TryGet(out ScreenEffectsSubSystem effects))
            {
                _enclosed = enclosed;
                effects.SetEffect(ScreenEffectType.Enclosed, enclosed ? 1f : 0f);
            }
        }

        /// <summary>Every peer: someone inside throws themself at the door (/tg/ "begins to shake violently").</summary>
        private void Kick()
        {
            if (Time.time < _nextKick)
            {
                return;
            }

            _nextKick = Time.time + SecondsBetweenKicks;
            _kicks++;
            if (_door != null)
            {
                _door.Rock(new Vector2(KickSpeed, (_kicks % 2 == 0 ? KickSpeed : -KickSpeed) * 0.6f));
            }

            if (_locker.IsServerInitialized && _kicks % KicksPerBang == 0)
            {
                DisposalEffects.Play(DisposalAudioTrackIds.Clang, transform.position);
            }
        }
    }
}
