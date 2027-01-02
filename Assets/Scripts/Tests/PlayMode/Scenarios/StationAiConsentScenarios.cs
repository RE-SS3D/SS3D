using System;
using System.Collections;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using FishNet;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.Rounds;
using SS3D.Systems.StationAi;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: what a player says reaches the service only after they said yes, a no is told to them and takes effect at once,
    // and their account never goes along (ai-cyborgs.md §9, StationAiConsentLink, StationAiSubSystem) · Not cheaper because:
    // needs a live session for the answer, and the whole way from a chat line to the request. The service is a stand-in on
    // this computer, so it costs nothing.
    [Category(TestCategories.Scenarios)]
    public class StationAiConsentScenarios : ScenarioFixture
    {
        private const string Reply = "{\"choices\":[{\"message\":{\"content\":\"{\\\"why\\\":\\\"a reason\\\",\\\"say\\\":[]}\"}}],\"usage\":{\"prompt_tokens\":0,\"completion_tokens\":0}}";

        private readonly ConcurrentQueue<string> _requests = new();

        [UnityTest]
        public IEnumerator OnlyWhoSaidYes_IsSentToTheService()
        {
            string address = $"http://127.0.0.1:{UnityEngine.Random.Range(20000, 40000)}/";
            using HttpListener standIn = new();
            standIn.Prefixes.Add(address);
            standIn.Start();
            standIn.BeginGetContext(Take, standIn);

            StationAiSubSystem station = SubSystems.Get<StationAiSubSystem>();
            bool wasOn = SubSystems.Get<ServerSettingsService>().Current.StationAi;
            CommsSubSystem comms = SubSystems.Get<CommsSubSystem>();
            string account = Body.GetComponent<Entity>().Ckey;
            int told = 0;
            void Heard(CommsMessage message) => told += message.ChannelId == "Station AI" ? 1 : 0;
            comms.OnCommsMessageReceived += Heard;
            (string, string)[] variables =
            {
                (StationAiConfig.SwitchVariable, "on"), (StationAiConfig.AddressVariable, address), (StationAiConfig.KeyVariable, "stand-in"),
            };
            string[] before = variables.Select(variable => Environment.GetEnvironmentVariable(variable.Item1)).ToArray();
            try
            {
                foreach ((string name, string value) in variables) Environment.SetEnvironmentVariable(name, value);
                SwitchAi(false);
                yield return Hold(0.2f);
                SwitchAi(true);
                yield return WaitFor(() => SubSystems.Get<ServerSettingsService>().ChatService == "127.0.0.1", "players are told of the stand-in");
                Join(station);
                Assert.IsNotNull(station.Mind);

                Say(comms, account, "AI, plum");
                yield return WaitFor(() => told == 1, "no answer yet is a no, and they are told");
                InstanceFinder.ClientManager.Broadcast(new StationAiConsentMessage { Allows = false });
                yield return Hold(0.5f);
                InstanceFinder.ClientManager.Broadcast(new StationAiConsentMessage { Allows = true });
                yield return Hold(0.5f);
                Say(comms, account, "AI, quince");
                yield return Hold(2f);
                Assert.IsFalse(_requests.Any(request => request.Contains("plum") || request.Contains("quince")), "a yes after a no waits for the next round");

                Join(station);
                Say(comms, account, "AI, cherry");
                yield return WaitFor(() => _requests.Any(request => request.Contains("cherry")), "heard after their yes", 10f);
                InstanceFinder.ClientManager.Broadcast(new StationAiConsentMessage { Allows = false });
                yield return WaitFor(() => !station.Mind.Log.Write().Contains("cherry"), "what it had of them is gone");
                Assert.IsTrue(station.Crew.All(member => !member.IsHeard), "and it knows that it can't hear them");
                Say(comms, account, "AI, mango");
                yield return Hold(2f);
                Assert.IsFalse(_requests.Any(request => request.Contains("mango")), "a no counts at once");
                Assert.IsFalse(_requests.Any(request => request.Contains(account)), "the account's name never goes along");
            }
            finally
            {
                comms.OnCommsMessageReceived -= Heard;
                station.ServerSwitchOff();
                SwitchAi(wasOn);
                for (int i = 0; i < variables.Length; i++) Environment.SetEnvironmentVariable(variables[i].Item1, before[i]);
            }
        }

        /// <summary>In memory only: the lobby's way would save it.</summary>
        private static void SwitchAi(bool isOn)
        {
            ServerSettingsService service = SubSystems.Get<ServerSettingsService>();
            FieldInfo field = typeof(ServerSettingsService).GetField("_settings", BindingFlags.Instance | BindingFlags.NonPublic);
            ServerSettings settings = service.Current;
            settings.StationAi = isOn;
            field.SetValue(service, settings);
        }

        /// <summary>As a round's start does.</summary>
        private static void Join(StationAiSubSystem station) =>
            typeof(StationAiSubSystem).GetMethod("StartMind", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(station, null);

        /// <summary>As the server sends a player's line on.</summary>
        private static void Say(CommsSubSystem comms, string account, string text) =>
            typeof(CommsSubSystem).GetMethod("BroadcastCommsMessage", BindingFlags.Instance | BindingFlags.NonPublic, null,
                new[] { typeof(string), typeof(CommsMessage), typeof(string) }, null).Invoke(comms, new object[]
            {
                account, new CommsMessage { ChannelId = "Public", Sender = "Ana Reyes", Text = text, Kind = CommsChannelKind.Radio }, account,
            });

        private void Take(IAsyncResult result)
        {
            HttpListener standIn = (HttpListener)result.AsyncState;
            try
            {
                HttpListenerContext context = standIn.EndGetContext(result);
                standIn.BeginGetContext(Take, standIn);
                using (StreamReader reader = new(context.Request.InputStream, Encoding.UTF8)) _requests.Enqueue(reader.ReadToEnd());
                byte[] reply = Encoding.UTF8.GetBytes(Reply);
                context.Response.ContentType = "application/json";
                context.Response.OutputStream.Write(reply, 0, reply.Length);
                context.Response.Close();
            }
            catch (Exception exception) when (exception is ObjectDisposedException or HttpListenerException)
            {
                // The test ended.
            }
        }
    }
}
