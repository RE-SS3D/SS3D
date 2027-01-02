using System;
using System.Collections.Generic;
using System.IO;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Computers;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>
    /// The station's bots from afar (/tg/ <c>robocontrol.dm</c>, BotKeeper): those the device's card has access to, a
    /// MULEbot with every order it takes and any other with its patrol.
    /// </summary>
    public sealed class BotKeeperApp : ComputerApp
    {
        public const string AppId = "botkeeper";

        /// <summary>Starts or stops the patrol of the bot in <see cref="ComputerInput.Value"/>.</summary>
        public const byte Patrol = 100;

        private const int MostListed = 40;

        private readonly List<DeliveryBeacon> _beacons = new();

        public override string Id => AppId;

        public override int MaxTextLength => 64;

        public override void Write(BinaryWriter data)
        {
            AccessMask access = Device.Access;
            BotKeeperReport report = new() { HasCard = Device.Card != null };
            foreach (MuleControls mule in SceneRegistry<MuleControls>.All)
            {
                if (report.Bots.Count < MostListed && Hears(mule, access))
                {
                    report.Bots.Add(Describe(mule));
                }
            }

            foreach (BotControls bot in Bots())
            {
                if (report.Bots.Count < MostListed && Hears(bot, access))
                {
                    report.Bots.Add(new BotKeeperBot
                    {
                        Id = bot.ObjectId, Name = "Cleanbot", Place = PlaceOf(bot.transform.position), IsOn = bot.IsOn, Patrols = bot.Patrols,
                        Mode = !bot.IsOn ? "Off" : bot.IsCleaning ? "Cleaning" : bot.Patrols ? "On patrol" : "Ready",
                    });
                }
            }

            DeliveryBeacons.Collect(_beacons);
            for (int i = 0; i < Math.Min(_beacons.Count, byte.MaxValue); i++)
            {
                report.Beacons.Add(_beacons[i].Name);
            }

            report.Write(data);
        }

        public override void Input(in ComputerInput input)
        {
            AccessMask access = Device.Access;
            int id = input.Value;
            if (input.Action == Patrol)
            {
                foreach (BotControls bot in Bots())
                {
                    if (bot.ObjectId == id && Hears(bot, access))
                    {
                        bot.ServerSetPatrol(!bot.Patrols);
                        break;
                    }
                }
            }
            else
            {
                foreach (MuleControls mule in SceneRegistry<MuleControls>.All)
                {
                    if (mule.ObjectId == id && Hears(mule, access))
                    {
                        mule.ServerOrder((MuleOrder)input.Action, input.Text);
                        break;
                    }
                }
            }

            Changed();
        }

        // They drive about and use up their charge.
        public override void Run(float seconds) => Changed();

        private static IEnumerable<BotControls> Bots()
        {
            foreach (ICustodialTool tool in SceneRegistry<ICustodialTool>.All)
            {
                if (tool is BotControls bot)
                {
                    yield return bot;
                }
            }
        }

        private static bool Hears(MuleControls mule, AccessMask access) =>
            mule != null && mule.IsWhole && mule.Receives && access.HasAny(MuleAccess.Controls) && StationNetwork.HasSignalAt(mule.transform.position);

        private static bool Hears(BotControls bot, AccessMask access) =>
            bot != null && bot.IsWhole && access.HasAny(BotAccess.Controls) && StationNetwork.HasSignalAt(bot.transform.position);

        private static BotKeeperBot Describe(MuleControls mule)
        {
            MuleBrain brain = mule.Brain;
            return new BotKeeperBot
            {
                Id = mule.ObjectId, Name = mule.BotName, Number = mule.Number, IsMule = true, IsOn = mule.IsOn,
                Mode = mule.IsOn ? MuleBrain.Describe(brain.Mode) : "Off", Place = PlaceOf(mule.transform.position),
                Charge = mule.Cell.Cell != null ? mule.Cell.Cell.Percent : -1, Load = mule.Load.LoadName,
                Destination = brain.Destination, Home = brain.Home,
                AutoReturn = brain.AutoReturn, AutoPickup = brain.AutoPickup, Reports = brain.ReportDelivery,
            };
        }

        private static string PlaceOf(Vector3 there) =>
            SubSystems.TryGet(out AreaSubSystem areas) && areas.TryGetAreaForWorldPosition(there, out AreaRecord area)
            && !string.IsNullOrWhiteSpace(area.DisplayName)
                ? area.DisplayName.Trim()
                : "Unknown";
    }
}
