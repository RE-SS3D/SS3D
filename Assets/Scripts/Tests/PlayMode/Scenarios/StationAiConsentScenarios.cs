using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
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

        /// <summary>A name of its own: this player's saved settings may hold an answer for this computer's address, which the game then sends.</summary>
        private const string Service = "Consent test";

        private readonly ConcurrentQueue<string> _requests = new();
        private readonly Stack<Action> _undo = new();

        /// <summary>
        /// Here and not in a <c>finally</c>: the runner drops a failed test's enumerator without running those, and the
        /// variables then stayed in the editor, where the next round's AI asked a stand-in that was gone.
        /// </summary>
        [TearDown]
        public void PutBack()
        {
            while (_undo.Count > 0) _undo.Pop()();
        }

        [UnityTest]
        public IEnumerator OnlyWhoSaidYes_IsSentToTheService()
        {
            string address = $"http://127.0.0.1:{UnityEngine.Random.Range(20000, 40000)}/";
            HttpListener standIn = new();
            _undo.Push(standIn.Close);
            standIn.Prefixes.Add(address);
            standIn.Start();
            standIn.BeginGetContext(Take, standIn);

            StationAiSubSystem station = SubSystems.Get<StationAiSubSystem>();
            bool wasOn = SubSystems.Get<ServerSettingsService>().Current.StationAi;
            _undo.Push(() => SwitchAi(wasOn));
            _undo.Push(() => station.ServerSwitchOff());
            CommsSubSystem comms = SubSystems.Get<CommsSubSystem>();
            string account = Body.GetComponent<Entity>().Ckey;
            int told = 0;
            void Heard(CommsMessage message) => told += message.ChannelId == "Station AI" ? 1 : 0;
            comms.OnCommsMessageReceived += Heard;
            _undo.Push(() => comms.OnCommsMessageReceived -= Heard);
            SetVariable(StationAiConfig.SwitchVariable, "on");
            SetVariable(StationAiConfig.AddressVariable, address);
            SetVariable(StationAiConfig.KeyVariable, "stand-in");
            SetVariable(StationAiConfig.ServiceVariable, Service);
            SwitchAi(false);
            yield return Hold(0.2f);
            SwitchAi(true);
            yield return WaitFor(() => SubSystems.Get<ServerSettingsService>().ChatService == Service, "players are told of the stand-in");
            Join(station);
            Assert.IsNotNull(station.Mind);

            Say(comms, account, "AI, plum");
            yield return WaitFor(() => told == 1, "no answer yet is a no, and they are told");
            InstanceFinder.ClientManager.Broadcast(new StationAiConsentMessage { Service = "elsewhere.example", Allows = true });
            yield return Hold(0.5f);
            Say(comms, account, "AI, medlar");
            yield return Hold(2f);
            Assert.IsFalse(_requests.Any(request => request.Contains("medlar")), "a yes to another service isn't one to this");
            InstanceFinder.ClientManager.Broadcast(new StationAiConsentMessage { Service = Service, Allows = false });
            yield return Hold(0.5f);
            InstanceFinder.ClientManager.Broadcast(new StationAiConsentMessage { Service = Service, Allows = true });
            yield return Hold(0.5f);
            Say(comms, account, "AI, quince");
            yield return Hold(2f);
            Assert.IsFalse(_requests.Any(request => request.Contains("plum") || request.Contains("quince")), "a yes after a no waits for the next round");

            Join(station);
            Say(comms, account, "AI, cherry");
            yield return WaitFor(() => _requests.Any(request => request.Contains("cherry")), "heard after their yes", 10f);
            InstanceFinder.ClientManager.Broadcast(new StationAiConsentMessage { Service = Service, Allows = false });
            yield return WaitFor(() => !station.Mind.Log.Write().Contains("cherry"), "what it had of them is gone");
            Assert.IsTrue(station.Crew.All(member => !member.IsHeard), "and it knows that it can't hear them");
            Say(comms, account, "AI, mango");
            yield return Hold(2f);
            Assert.IsFalse(_requests.Any(request => request.Contains("mango")), "a no counts at once");
            Assert.IsFalse(_requests.Any(request => request.Contains(account)), "the account's name never goes along");
        }

        private void SetVariable(string name, string value)
        {
            string before = Environment.GetEnvironmentVariable(name);
            _undo.Push(() => Environment.SetEnvironmentVariable(name, before));
            Environment.SetEnvironmentVariable(name, value);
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
