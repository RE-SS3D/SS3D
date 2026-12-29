using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FishNet;
using FishNet.Managing.Predicting;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:conveyor. <c>ride_conveyor</c>, the client, stands on the trash room's belts of the
    /// <c>disposaltest</c> station and notes how far each reconcile moves it; <c>check_conveyor</c>, the host, puts it there,
    /// starts the belts, slows them, stops them and runs them backwards, and judges what the client noted.
    /// </summary>
    public sealed class ConveyorAutomation : IRemoteProofSteps
    {
        /// <summary>The most one reconcile may move the rider, metres. A belt known a round trip too late makes 30 cm.</summary>
        private const float MaxCorrection = 0.1f;

        /// <summary>The most the two may differ on where it stands in the end, metres.</summary>
        private const float MaxApart = 0.05f;

        /// <summary>The least the belts must have moved it, metres, or the run says nothing.</summary>
        private const float LeastRidden = 2f;

        /// <summary>The least it must go on while it gets up, metres.</summary>
        private const float LeastRisen = 0.5f;

        /// <summary>The fastest it may be drawn going once it stands again, m/s: the belt under it does half a metre a second.</summary>
        private const float MaxDrawnSpeed = 2f;

        /// <summary>The fastest it may be drawn going after sitting down or getting up on a full-speed belt (2 m/s plus the fade).</summary>
        private const float MaxSeatDrawnSpeed = 5f;

        /// <summary>For that the belts take two seconds a tile: this many tenths more than their fastest.</summary>
        private const int KnockedSlower = 15;

        /// <summary>What the lever is set to and how many tenths of a second a tile are added first, and for how long.</summary>
        private static readonly (int Run, int Slower, float Seconds)[] Ride =
        {
            (1, 0, 0.9f), (1, 5, 0.8f), (0, 0, 0.6f), (-1, 0, 0.8f), (-1, -5, 0.6f), (1, 0, 0.8f),
            // Several throws within the client's lag.
            (0, 0, 0.1f), (1, 0, 0.1f), (0, 0, 0.6f), (-1, 0, 0.1f), (0, 0, 0.1f), (1, 0, 0.1f), (0, 0, 1.5f),
        };

        public bool Handles(string opcode) => opcode is "ride_conveyor" or "check_conveyor";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "ride_conveyor" => RideAlong(timeoutSeconds),
            "check_conveyor" => Check(timeoutSeconds),
            _ => throw new InvalidOperationException($"ConveyorAutomation has no step {opcode}"),
        };

        private static IEnumerator RideAlong(float timeoutSeconds)
        {
            yield return Wait(() => File.Exists(PathOf("placed")), timeoutSeconds, "the server to put it on the belt");
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own))
                throw new InvalidOperationException("ride_conveyor: no body of its own");

            // The move there arrives as a correction of its own.
            yield return Wait(() => ConveyorBelt.TryGetAt(own.transform.position, TileMapRegistry.StationId, out ConveyorBelt _), timeoutSeconds, "the belt to be under it here");
            yield return new WaitForSeconds(0.5f);
            float worst = 0f;
            float caughtUp = 0f;
            float drawnSpeed = 0f;
            float seatDrawnSpeed = 0f;
            bool rose = false;
            bool seating = false;
            Ragdoll ragdoll = own.GetComponentInChildren<Ragdoll>();
            Vector3 before = own.transform.position;
            void Pre(uint clientTick, uint serverTick) => before = own.transform.position;
            void Post(uint clientTick, uint serverTick)
            {
                float moved = Vector3.Distance(before, own.transform.position);
                if (seating)
                {
                    // Seat phase transitions on a running belt fade in like a get-up; judged by seatDrawnSpeed below.
                }
                else if (rose && caughtUp <= 0f)
                {
                    // It got up as late as this client sees things, and the belt ran on: the first one brings it level.
                    caughtUp = moved;
                }
                else
                {
                    worst = Mathf.Max(worst, moved);
                }

                if (moved > 0.01f)
                    Debug.Log(FormattableString.Invariant($"[conveyor] corrected {moved:F3} m at {own.transform.position}"));
            }

            PredictionManager prediction = InstanceFinder.PredictionManager;
            prediction.OnPreReconcile += Pre;
            prediction.OnPostReconcile += Post;
            try
            {
                Write("watching", "");
                yield return Wait(() => ragdoll.IsGettingUp, timeoutSeconds, "it to get up here");
                yield return Wait(() => !ragdoll.IsGettingUp, timeoutSeconds, "it to stand here");
                rose = true;
                yield return new WaitForEndOfFrame();
                Vector3 drawn = own.transform.position;
                for (float stood = Time.time; Time.time - stood < 1f;)
                {
                    yield return new WaitForEndOfFrame();
                    drawnSpeed = Mathf.Max(drawnSpeed, Vector3.Distance(drawn, own.transform.position) / Time.deltaTime);
                    drawn = own.transform.position;
                }

                // Sitting down and getting up on a running belt: once seated and once standing again, any lag is faded in.
                seating = true;
                yield return Wait(() => SeatRegistry.TryGetSeatOf(own.gameObject, out ISeat seat) && seat.Phase == SeatPhase.Seated, timeoutSeconds, "it to sit here");
                yield return new WaitForEndOfFrame();
                drawn = own.transform.position;
                for (float seatedAt = Time.time; Time.time - seatedAt < 0.7f;)
                {
                    yield return new WaitForEndOfFrame();
                    if (!SeatRegistry.TryGetSeatOf(own.gameObject, out ISeat seat) || seat.Phase != SeatPhase.Seated)
                    {
                        break;
                    }

                    seatDrawnSpeed = Mathf.Max(seatDrawnSpeed, Vector3.Distance(drawn, own.transform.position) / Time.deltaTime);
                    drawn = own.transform.position;
                }

                yield return Wait(() => !SeatRegistry.TryGetSeatOf(own.gameObject, out ISeat _), timeoutSeconds, "it to leave the seat here");
                yield return new WaitForEndOfFrame();
                drawn = own.transform.position;
                for (float leftAt = Time.time; Time.time - leftAt < 0.7f;)
                {
                    yield return new WaitForEndOfFrame();
                    seatDrawnSpeed = Mathf.Max(seatDrawnSpeed, Vector3.Distance(drawn, own.transform.position) / Time.deltaTime);
                    drawn = own.transform.position;
                }

                yield return Wait(() => File.Exists(PathOf("done")), timeoutSeconds, "the ride to end");
            }
            finally
            {
                prediction.OnPreReconcile -= Pre;
                prediction.OnPostReconcile -= Post;
            }

            Write("ridden", FormattableString.Invariant($"{worst},{own.transform.position.x},{own.transform.position.z},{caughtUp},{drawnSpeed},{seatDrawnSpeed}"));
        }

        private static IEnumerator Check(float timeoutSeconds)
        {
            foreach (string stale in new[] { "placed", "watching", "done", "ridden" })
                File.Delete(PathOf(stale));

            Entity remote = null;
            yield return Wait(() => (remote = SubSystems.Get<EntitySubSystem>().SpawnedPlayers.FirstOrDefault(body =>
                body != null && !body.IsOwner && body.Owner.IsActive && body.Owner.LoadedStartScenes())) != null, timeoutSeconds, "the client's body");
            ConveyorLever lever = Linked<ConveyorLever>();
            Vector3 driver = Linked<MassDriver>().transform.position;

            // Where the belts turn west, four tiles before their next bend.
            Vector3 start = driver + new Vector3(4f, ConveyorBelt.Top, -4f);
            BodyMover.ServerTeleport(remote.gameObject, start, Quaternion.identity);
            yield return new WaitForSeconds(1.5f);
            Write("placed", "");
            yield return Wait(() => File.Exists(PathOf("watching")), timeoutSeconds, "the client to watch");

            float ridden = 0f;
            Vector3 last = remote.transform.position;
            foreach ((int run, int slower, float seconds) in Ride)
            {
                ((IMachinePanel)lever).ServerPanelAction(slower);
                lever.ServerSet(run);
                for (float began = Time.time; Time.time - began < seconds;)
                {
                    yield return null;
                    ridden += Vector3.Distance(last, remote.transform.position);
                    last = remote.transform.position;
                }
            }

            // Knocked over on a slow belt: lying, getting up and standing again it goes on with it, for both the same.
            ((IMachinePanel)lever).ServerPanelAction(KnockedSlower);
            lever.ServerSet(1);
            Ragdoll ragdoll = remote.GetComponentInChildren<Ragdoll>();
            ragdoll.ServerKnockdown(1f);
            yield return Wait(() => ragdoll.IsGettingUp, timeoutSeconds, "it to get up");
            Vector3 lay = remote.transform.position;
            yield return Wait(() => !ragdoll.IsGettingUp, timeoutSeconds, "it to stand");
            float rose = Vector3.Distance(lay, remote.transform.position);
            yield return new WaitForSeconds(0.6f);
            lever.ServerSet(0);
            yield return new WaitForSeconds(1.2f);

            // Sit down on an office chair and get up again while the belt runs at full speed.
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            GameObject chairObj = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("OfficeChair"), new Vector3(8f, 0f, -6f), Direction.West, replaceExisting: false).Instance;
            SeatAnchor chair = chairObj.GetComponent<SeatAnchor>();
            chair.transform.position = start;
            BodyMover.ServerTeleport(remote.gameObject, start + (Vector3.right * 0.4f), Quaternion.identity);
            yield return new WaitForSeconds(0.8f);
            ((IMachinePanel)lever).ServerPanelAction(-KnockedSlower);
            lever.ServerSet(1);
            HumanoidBodyStateMachine bodyState = remote.GetComponent<HumanoidBodyStateMachine>();
            bodyState.ServerTrySit(chair);
            yield return Wait(() => chair.Phase == SeatPhase.Seated, timeoutSeconds, "it to sit down");
            yield return new WaitForSeconds(0.9f);
            bodyState.ServerTryStand();
            yield return Wait(() => chair.Phase == SeatPhase.Empty, timeoutSeconds, "it to get up from the chair");
            yield return new WaitForSeconds(0.9f);
            lever.ServerSet(0);
            yield return new WaitForSeconds(1.5f);

            Write("done", "");
            yield return Wait(() => File.Exists(PathOf("ridden")), timeoutSeconds, "what the client noted");
            List<float> there = File.ReadAllText(PathOf("ridden")).Split(',').Select(number => float.Parse(number, CultureInfo.InvariantCulture)).ToList();
            Vector3 here = remote.transform.position;
            float apart = Vector2.Distance(new Vector2(there[1], there[2]), new Vector2(here.x, here.z));
            string measured = FormattableString.Invariant($"ridden {ridden:F2} m, worst correction {there[0]:F3} m, {apart:F3} m apart in the end, {rose:F2} m on while it got up, then {there[3]:F3} m to catch up, drawn at {there[4]:F2} m/s (seat {there[5]:F2} m/s) at most");
            Debug.Log($"[conveyor] a client on the belts: {measured}");
            if (ridden < LeastRidden || rose < LeastRisen || there[4] > MaxDrawnSpeed || there[5] > MaxSeatDrawnSpeed || there[0] > MaxCorrection || apart > MaxApart)
                throw new InvalidOperationException($"check_conveyor: {measured}");
        }

        private static T Linked<T>()
            where T : Component => SceneRegistry<MachineLink>.All.Select(link => link.GetComponent<T>()).First(linked => linked != null);

        private static string PathOf(string step) =>
            Path.Combine(SS3D.Application.MultiplayerPlayModePlayer.ResultDirectory, $"conveyor-{step}.txt");

        /// <summary>Written aside and moved, so the other side never reads half a file.</summary>
        private static void Write(string step, string text)
        {
            string path = PathOf(step);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path + ".part", text);
            File.Move(path + ".part", path);
        }

        private static IEnumerator Wait(Func<bool> done, float timeoutSeconds, string what)
        {
            for (float start = Time.time; !done();)
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"mppm:conveyor: timed out waiting for {what}");

                yield return null;
            }
        }
    }
}
