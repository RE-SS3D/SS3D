using System;
using System.Collections;
using FishNet.Connection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.UI.MachineInterface;
using UnityEngine;

namespace SS3D.Tests
{
    /// <summary>Sends the cargo shuttle back and forth without the minutes in between.</summary>
    internal static class CargoShuttleTrip
    {
        /// <summary>Long enough for it to come out of hyperspace and brake.</summary>
        private const float ShortTransit = 8f;

        /// <summary>Long enough for it to back off from the dock, charge and jump, or it would "reach CentCom" beside the station.</summary>
        private const float ShortWayBack = 13f;

        public static CargoShuttleSubSystem Shuttle => SubSystems.Get<CargoShuttleSubSystem>();

        /// <summary>The ID card the player of <paramref name="connection"/> goes by, as a computer finds it; null without one.</summary>
        public static IDCard CardOf(NetworkConnection connection) =>
            MachineInterfaceOperatorResolver.TryResolveInventory(connection, out HumanInventory inventory)
                && AccessCredentialResolver.TryResolveBoundRecord(inventory, out _, out IDCard card) ? card : null;

        /// <summary>It comes with what is in the cart; one that is at the dock goes away first.</summary>
        public static IEnumerator Fetch(CargoConsole console)
        {
            if (Shuttle.ServerPlace == CargoShuttlePlace.Station)
            {
                yield return SendAway(console);
            }

            Assert.AreEqual(CargoRefusal.None, console.ServerSendShuttle(), "It is called");
            yield return Arrive(CargoShuttlePlace.LeavingCentCom, CargoShuttlePlace.ToStation, ShortTransit);
            yield return Until(() => Shuttle.ServerPlace == CargoShuttlePlace.Station && Shuttle.ServerAtDock, 20f, "it docks");
        }

        public static IEnumerator SendAway(CargoConsole console)
        {
            Assert.AreEqual(CargoRefusal.None, console.ServerSendShuttle(), "It is sent away");
            yield return Leave();
        }

        /// <summary>From the press of the button to CentCom.</summary>
        public static IEnumerator Leave(Action onTheWay = null)
        {
            yield return Arrive(CargoShuttlePlace.LeavingStation, CargoShuttlePlace.ToCentCom, ShortWayBack);
            yield return new WaitForSeconds(1f);
            onTheWay?.Invoke();
            yield return Until(() => Shuttle.ServerPlace == CargoShuttlePlace.CentCom, 20f, "it gets to CentCom");
        }

        private static IEnumerator Arrive(CargoShuttlePlace leaving, CargoShuttlePlace going, float seconds)
        {
            Assert.AreEqual(leaving, Shuttle.ServerPlace);
            yield return Until(() => Shuttle.ServerPlace == going, 20f, "its engines light up and it goes");
            Shuttle.ServerHurry(seconds);
        }

        private static IEnumerator Until(Func<bool> met, float seconds, string what)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!met())
            {
                Assert.Less(Time.realtimeSinceStartup, end, "Waited for: " + what);
                yield return null;
            }
        }
    }
}
