using System;
using System.Collections.Generic;
using System.IO;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Computers;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>Where the Janitor's things are: mops, buckets, carts and cleanbots, the nearest first (/tg/ <c>radar.dm</c>).</summary>
    public sealed class CustodialLocatorApp : ComputerApp
    {
        public const string AppId = "custodial";

        private const int MostListed = 40;

        private static readonly string[] Bearings = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };

        public override string Id => AppId;

        public static List<(string Name, string Place)> Read(BinaryReader data)
        {
            List<(string, string)> tools = new();
            for (int left = data.ReadByte(); left > 0; left--)
            {
                tools.Add((data.ReadString(), data.ReadString()));
            }

            return tools;
        }

        /// <summary>How far and which way, on the floor: "12 m north-east", or "Here".</summary>
        public static string Way(Vector3 from, Vector3 to)
        {
            Vector2 way = new(to.x - from.x, to.z - from.z);
            int metres = Mathf.RoundToInt(way.magnitude);
            if (metres == 0)
            {
                return "Here";
            }

            float degrees = Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg;
            return $"{metres} m {Bearings[Mathf.RoundToInt((degrees + 360f) / 45f) % Bearings.Length]}";
        }

        public override void Write(BinaryWriter data)
        {
            Vector3 here = Device.transform.position;
            List<ICustodialTool> tools = new(SceneRegistry<ICustodialTool>.All);
            tools.RemoveAll(tool => !StationNetwork.HasSignalAt(tool.LocatorPosition));
            tools.Sort((a, b) => (a.LocatorPosition - here).sqrMagnitude.CompareTo((b.LocatorPosition - here).sqrMagnitude));
            int count = Math.Min(MostListed, tools.Count);
            data.Write((byte)count);
            for (int i = 0; i < count; i++)
            {
                data.Write(tools[i].LocatorName);
                data.Write(PlaceOf(here, tools[i].LocatorPosition));
            }
        }

        public override void Run(float seconds) => Changed();

        private static string PlaceOf(Vector3 here, Vector3 there)
        {
            string way = Way(here, there);
            return SubSystems.TryGet(out AreaSubSystem areas) && areas.TryGetAreaForWorldPosition(there, out AreaRecord area)
                && !string.IsNullOrWhiteSpace(area.DisplayName)
                ? $"{way}, {area.DisplayName.Trim()}"
                : way;
        }
    }
}
