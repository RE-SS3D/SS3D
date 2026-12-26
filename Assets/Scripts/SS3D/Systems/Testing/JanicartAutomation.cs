using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FishNet;
using FishNet.Managing.Predicting;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:janicart. <c>run_janicart</c> and <c>check_janicart</c>: a remote client rides, drives and
    /// leaves a keyed cart under lag, and the server doesn't pull it about. <c>check_janicart_ridden</c> and
    /// <c>watch_janicart</c>: the client comes back to a cart the host rides, and sees its rider, key, bag and buffer.
    /// </summary>
    public sealed class JanicartAutomation : IRemoteProofSteps
    {
        /// <summary>The most one reconcile may move a driver, metres: more is a visible jerk.</summary>
        private const float MaxCorrection = 0.25f;

        /// <summary>The cart is drawn where its rider's root is, metres.</summary>
        private const float MaxGap = 0.05f;

        private const int Litter = 8;

        // testroom's floor runs from -2 to 2 across: a tile of room behind the cart for its rider, and the bodies out of its way.
        private static readonly Vector3 Start = new(-1f, 0f, 0f);
        private static readonly Vector3 HostAside = new(0f, 0f, -3f);
        private static readonly Vector3 ClientAside = new(1f, 0f, -3f);

        public bool Handles(string opcode) => opcode is "run_janicart" or "check_janicart" or "watch_janicart" or "check_janicart_ridden";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "run_janicart" => Drive(timeoutSeconds),
            "check_janicart" => CheckDrive(timeoutSeconds),
            "watch_janicart" => Watch(timeoutSeconds),
            "check_janicart_ridden" => CheckRidden(timeoutSeconds),
            _ => throw new InvalidOperationException($"JanicartAutomation has no step {opcode}"),
        };

        /// <summary>Client: gets on, drives there and back, gets off with the run key, and notes the worst it saw.</summary>
        private static IEnumerator Drive(float timeoutSeconds)
        {
            yield return Wait(() => File.Exists(PathOf("placed")), timeoutSeconds, "the server's cart");
            yield return Wait(() => Cart() != null && Cart().MayDrive, timeoutSeconds, "the cart and its key to arrive here");
            RiddenVehicle cart = Cart();
            Entity own = OwnBody();
            yield return GetOn(own, cart, timeoutSeconds);

            float worst = 0f;
            bool driving = true;
            Vector3 before = own.transform.position;
            void Pre(uint clientTick, uint serverTick) => before = own.transform.position;
            void Post(uint clientTick, uint serverTick) => worst = driving ? Mathf.Max(worst, Vector3.Distance(before, own.transform.position)) : worst;
            PredictionManager prediction = InstanceFinder.PredictionManager;
            prediction.OnPreReconcile += Pre;
            prediction.OnPostReconcile += Post;
            Seen seen = new();
            try
            {
                using Keys keys = new();
                yield return keys.Steer(Vector3.right, 1f, () => seen.Note(cart));
                yield return keys.Steer(Vector3.left, 1.3f, () => seen.Note(cart));
                yield return new WaitForSeconds(0.5f);
                driving = false; // Getting off is the server's step aside, as from a chair, not a correction.
                keys.Press(Key.Space);
                yield return Wait(() => cart.Phase == SeatPhase.Empty, timeoutSeconds, "the run key to let the rider off");
            }
            finally
            {
                prediction.OnPreReconcile -= Pre;
                prediction.OnPostReconcile -= Post;
            }

            yield return new WaitForSeconds(1f);
            Write("drove", FormattableString.Invariant($"{worst},{seen.Report},{cart.transform.position.x},{cart.transform.position.z}"));
        }

        /// <summary>Server: sets the cart up beside the client's body and judges the client's ride against its own.</summary>
        private static IEnumerator CheckDrive(float timeoutSeconds)
        {
            foreach (string stale in new[] { "placed", "drove", "ridden", "back", "watched" })
                File.Delete(PathOf(stale));

            Entity remote = null;
            yield return Wait(() => TryGetRemoteBody(out remote), timeoutSeconds, "the client's body");
            RiddenVehicle cart = Place(remote);
            StandAside(OwnBody(), HostAside);
            BodyMover.ServerTeleport(remote.gameObject, Behind(cart, remote), Quaternion.identity);
            yield return new WaitForSeconds(1.5f);
            Write("placed", "");

            float farthest = 0f;
            yield return Wait(() =>
            {
                farthest = Mathf.Max(farthest, Vector3.Distance(Flat(cart.transform.position), Start));
                return File.Exists(PathOf("drove"));
            }, timeoutSeconds, "the client's ride");
            float[] there = Read("drove");
            Vector3 here = cart.transform.position;
            float apart = Vector2.Distance(new Vector2(there[5], there[6]), new Vector2(here.x, here.z));
            string measured = FormattableString.Invariant($"driven {farthest:F2} m; {Seen.Describe(there, 1)}; worst correction {there[0]:F3} m, {apart:F3} m apart once left");
            Debug.Log($"[janicart] a client's ride: {measured}");
            if (farthest < 1.5f || there[0] > MaxCorrection || apart > MaxGap || cart.Phase != SeatPhase.Empty || !Seen.IsRight(there, 1))
                throw new InvalidOperationException($"check_janicart: {measured}, phase {cart.Phase}");

            StandAside(remote, ClientAside);
        }

        /// <summary>Server: the host gets on while the client is away, and drives once it is back.</summary>
        private static IEnumerator CheckRidden(float timeoutSeconds)
        {
            yield return Wait(() => !TryGetRemoteBody(out _), timeoutSeconds, "the client to leave");
            RiddenVehicle cart = Cart();
            Entity own = OwnBody();
            BodyMover.ServerTeleport(own.gameObject, Behind(cart, own), Quaternion.identity);
            yield return new WaitForSeconds(0.5f);
            yield return GetOn(own, cart, timeoutSeconds);
            Write("ridden", "");
            yield return Wait(() => File.Exists(PathOf("back")), timeoutSeconds, "the client to come back and see it");
            using (Keys keys = new())
            {
                yield return keys.Steer(Vector3.right, 1.3f, null);
                yield return keys.Steer(Vector3.left, 1.8f, null);
            }

            yield return Wait(() => File.Exists(PathOf("watched")), timeoutSeconds, "what the client saw");
            float[] there = Read("watched");
            string measured = FormattableString.Invariant($"{Seen.Describe(there, 0)}; key {there[4]}, {there[5]} in the bag, buffer {there[6]}, driven {there[7]:F2} m");
            Debug.Log($"[janicart] what a late joiner saw: {measured}");
            if (!Seen.IsRight(there, 0) || there[4] < 1f || (int)there[5] != Litter || there[6] < 1f || there[7] < 1f)
                throw new InvalidOperationException($"check_janicart_ridden: {measured}");

            TestSignal.Emit(own, "Janicart");
        }

        /// <summary>Client, back in the round: waits until it sees the cart ridden, then watches it go.</summary>
        private static IEnumerator Watch(float timeoutSeconds)
        {
            yield return Wait(() => File.Exists(PathOf("ridden")), timeoutSeconds, "the host to ride");
            yield return Wait(() => Cart() != null && Cart().Phase == SeatPhase.Seated && Cart().Sitter != null, timeoutSeconds, "the ridden cart to arrive here");
            RiddenVehicle cart = Cart();
            Janicart janicart = cart.GetComponent<Janicart>();
            yield return new WaitForSeconds(1f);
            Vector3 from = cart.transform.position;
            Write("back", "");
            Seen seen = new();
            float farthest = 0f;
            for (float start = Time.time; Time.time - start < 4f;)
            {
                yield return new WaitForEndOfFrame();
                seen.Note(cart);
                farthest = Mathf.Max(farthest, Vector3.Distance(from, cart.transform.position));
            }

            int inside = janicart.Bag != null ? janicart.Bag.Contents.ItemCount : -1;
            Write("watched", FormattableString.Invariant($"{seen.Report},{(cart.MayDrive ? 1 : 0)},{inside},{(janicart.Upgrade != null ? 1 : 0)},{farthest}"));
        }

        private static RiddenVehicle Place(Entity near)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("Janicart"), Start, Direction.East, replaceExisting: false);
            if (!placed.Success)
                throw new InvalidOperationException("check_janicart: no room for the cart at " + Start);

            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            RiddenVehicle cart = placed.Instance.GetComponent<RiddenVehicle>();
            Janicart janicart = cart.GetComponent<Janicart>();
            Hand hand = near.GetComponent<Hands>().SelectedHand;
            hand.Container.Purge();
            cart.GetComponent<VehicleIgnition>().ServerInsert(items.SpawnItemInContainer(Items.JanicartKey, hand.Container), null);
            janicart.ServerFit(items.SpawnItemInContainer(Items.JanicartBuffer, hand.Container), null);
            janicart.ServerFit(items.SpawnItemInContainer(Items.TrashBag, hand.Container), null);
            for (int i = 0; i < Litter; i++)
                items.SpawnItemInContainer(Items.GlassShard, janicart.Bag.Contents);

            return cart;
        }

        private static IEnumerator GetOn(Entity body, RiddenVehicle cart, float timeoutSeconds)
        {
#if UNITY_EDITOR
            string refusal = null;
            yield return Wait(() => (refusal = body.GetComponent<InteractionController>().RunInteractionForTesting(cart.gameObject,
                cart.transform.position + (Vector3.up * 0.7f), "RideInteraction", IntentType.Help)) == null, timeoutSeconds, () => "Ride: " + refusal);
#endif
            yield return Wait(() => cart.Phase == SeatPhase.Seated && cart.Sitter == body.gameObject, timeoutSeconds, () => $"{body.name} to get on");
            yield return new WaitForSeconds(0.5f);
        }

        private static RiddenVehicle Cart() => InstanceFinder.ClientManager.Objects.Spawned.Values
            .Select(spawned => spawned != null ? spawned.GetComponent<RiddenVehicle>() : null).FirstOrDefault(cart => cart != null);

        private static Entity OwnBody() =>
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own) ? own
                : throw new InvalidOperationException("mppm:janicart: no body of its own");

        private static bool TryGetRemoteBody(out Entity remote)
        {
            remote = SubSystems.Get<EntitySubSystem>().SpawnedPlayers
                .FirstOrDefault(body => body != null && !body.IsOwner && body.Owner.IsActive && body.Owner.LoadedStartScenes());
            return remote != null;
        }

        private static Vector3 Behind(RiddenVehicle cart, Entity body)
        {
            Vector3 spot = cart.transform.position - (cart.transform.forward * 1.1f);
            return new Vector3(spot.x, body.transform.position.y, spot.z);
        }

        private static void StandAside(Entity body, Vector3 spot) =>
            BodyMover.ServerTeleport(body.gameObject, new Vector3(spot.x, body.transform.position.y, spot.z), Quaternion.identity);

        private static Vector3 Flat(Vector3 point) => new(point.x, 0f, point.z);

        private static string PathOf(string step) =>
            Path.Combine(SS3D.Application.MultiplayerPlayModePlayer.ResultDirectory, $"janicart-{step}.txt");

        private static float[] Read(string step) =>
            File.ReadAllText(PathOf(step)).Split(',').Select(number => float.Parse(number, CultureInfo.InvariantCulture)).ToArray();

        /// <summary>Written aside and moved, so the other side never reads half a file.</summary>
        private static void Write(string step, string text)
        {
            string path = PathOf(step);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path + ".part", text);
            File.Move(path + ".part", path);
        }

        private static IEnumerator Wait(Func<bool> done, float timeoutSeconds, string what) => Wait(done, timeoutSeconds, () => what);

        private static IEnumerator Wait(Func<bool> done, float timeoutSeconds, Func<string> what)
        {
            for (float start = Time.time; !done();)
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"mppm:janicart: timed out waiting for {what()}");

                yield return null;
            }
        }

        /// <summary>The worst one peer saw of a ridden cart, frame by frame.</summary>
        private sealed class Seen
        {
            private float _gap;
            private float _shake;
            private float _spin;
            private float _step;
            private Vector3? _last;
            private Quaternion _brushWas;

            public string Report => FormattableString.Invariant($"{_gap},{_shake},{_spin},{_step}");

            public void Note(RiddenVehicle cart)
            {
                if (cart.Sitter == null)
                    return;

                Transform brush = cart.GetComponentInChildren<BufferBrush>().transform.Find("Brush");
                _gap = Mathf.Max(_gap, Vector3.Distance(Flat(cart.transform.position), Flat(cart.Sitter.transform.position)));
                _shake = Mathf.Max(_shake, Quaternion.Angle(Quaternion.identity, cart.transform.Find("Body").localRotation));
                if (_last.HasValue)
                {
                    _spin = Mathf.Max(_spin, Quaternion.Angle(_brushWas, brush.localRotation) / Mathf.Max(Time.deltaTime, 0.001f));
                    _step = Mathf.Max(_step, Vector3.Distance(_last.Value, cart.transform.position) - (Time.deltaTime * cart.Profile.Drive.Speed));
                }

                _last = cart.transform.position;
                _brushWas = brush.localRotation;
            }

            public static string Describe(IReadOnlyList<float> seen, int at) => FormattableString.Invariant(
                $"{seen[at]:F3} m between cart and rider, shaking {seen[at + 1]:F2} degrees, brush at {seen[at + 2]:F0} degrees/s, jumped {seen[at + 3]:F3} m past its speed");

            public static bool IsRight(IReadOnlyList<float> seen, int at) =>
                seen[at] < MaxGap && seen[at + 1] > 0.2f && seen[at + 2] > 200f && seen[at + 3] < MaxCorrection;
        }

        /// <summary>A keyboard of its own, which types whichever window has the focus.</summary>
        private sealed class Keys : IDisposable
        {
            private static readonly Key[] Moves = { Key.W, Key.D, Key.S, Key.A };

            private readonly InputSettings.BackgroundBehavior _background = InputSystem.settings.backgroundBehavior;
            private readonly InputSettings.EditorInputBehaviorInPlayMode _editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            private readonly Keyboard _keyboard;

            public Keys()
            {
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                _keyboard = InputSystem.AddDevice<Keyboard>("JanicartKeyboard");
            }

            /// <summary>Holds the move key that points nearest to <paramref name="way"/> as the camera looks.</summary>
            public IEnumerator Steer(Vector3 way, float seconds, Action eachFrame)
            {
                float wanted = Mathf.Repeat(Quaternion.LookRotation(way).eulerAngles.y - Camera.main.transform.eulerAngles.y, 360f);
                Press(Moves[Mathf.RoundToInt(wanted / 90f) % Moves.Length]);
                for (float start = Time.time; Time.time - start < seconds;)
                {
                    yield return new WaitForEndOfFrame();
                    eachFrame?.Invoke();
                }

                InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            }

            public void Press(Key key) => InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));

            public void Dispose()
            {
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
                InputSystem.RemoveDevice(_keyboard);
                InputSystem.settings.backgroundBehavior = _background;
                InputSystem.settings.editorInputBehaviorInPlayMode = _editor;
            }
        }
    }
}
