using System.IO;
using SS3D.Systems.Computers;
using SS3D.Systems.IdAccess;

namespace SS3D.UI.Computers
{
    /// <summary>Server: what a device's screen shows now, whichever kind of device and window it is.</summary>
    public static class ComputerSnapshots
    {
        public static ComputerSnapshot Of(ComputerDevice device, string interfaceId, string deviceName, bool starting = false)
        {
            string[] apps = new string[device.Storage.Apps.Count];
            bool[] news = new bool[apps.Length];
            for (int i = 0; i < apps.Length; i++)
            {
                apps[i] = device.Storage.Apps[i].Id;
                news[i] = device.HasNews(apps[i]);
            }

            bool hasCard = device.Card != null;
            return new ComputerSnapshot
            {
                InterfaceId = interfaceId,
                DeviceName = deviceName,
                Kind = device.Kind,
                HasCard = hasCard,
                CardIsWorn = device.CardIsWorn,
                UserName = hasCard ? device.Card.OwnerName : string.Empty,
                UserJob = hasCard ? device.Card.RoleName : string.Empty,
                UserDepartment = hasCard ? DepartmentDisplay.GetName(device.Card.Department) : string.Empty,
                Theme = device.Theme,
                Muted = device.Muted,
                LightOn = device.LightOn,
                LightColour = device.LightColour,
                Charge = device.Charge ?? ComputerSnapshot.NoCell,
                HasSignal = device.HasSignal,
                Starting = starting,
                Apps = apps,
                News = news,
                OpenApp = device.OpenAppId,
                Opening = device.Opening,
                AppData = DataOf(device.OpenApp != null && device.CanWork(device.Storage.Find(device.OpenAppId)) ? device.OpenApp : null),
            };
        }

        /// <summary>What an app sends its view; nothing for null.</summary>
        public static byte[] DataOf(ComputerApp app)
        {
            if (app == null)
            {
                return System.Array.Empty<byte>();
            }

            using MemoryStream stream = new();
            using (BinaryWriter writer = new(stream))
            {
                app.Write(writer);
            }

            return stream.ToArray();
        }
    }
}
