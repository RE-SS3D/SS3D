using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SS3D.Application;
using SS3D.Data;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Server: where the model's service is, which model to ask for and the key for it. Read from <c>Config/station-ai.txt</c> beside the server
    /// (<c>name=value</c> lines) and from environment variables, which win. The key is never logged, sent to a client or
    /// put in <c>ServerSettings</c>. The address stays with it, because whoever can change the address can collect the key.
    /// </summary>
    public sealed class StationAiConfig
    {
        public const string FileName = "station-ai.txt";
        public const string KeyVariable = "SS3D_STATION_AI_KEY";
        public const string AddressVariable = "SS3D_STATION_AI_ADDRESS";
        public const string ServiceVariable = "SS3D_STATION_AI_SERVICE";
        public const string ModelVariable = "SS3D_STATION_AI_MODEL";

        /// <summary>
        /// "on" lets an <see cref="AutomatedRun"/> call the service, which costs money; anything else forbids every run to.
        /// Unset, a round that people play has its AI and an automated one doesn't.
        /// </summary>
        public const string SwitchVariable = "SS3D_STATION_AI";

        public const string DefaultAddress = "https://api.deepseek.com";

        /// <summary>
        /// Who runs <see cref="DefaultAddress"/>. Players read it in the lobby's pop-up, where they choose, and nowhere else
        /// (owner, 2027-01-02). Their answer is kept by this name, so a new default address needs a new one here.
        /// </summary>
        public const string DefaultService = "DeepSeek";

        public const string DefaultModel = "deepseek-flash";
        public const int DefaultCapCents = 50;
        public const int DefaultDayCapCents = 200;

        private StationAiConfig(string key, Uri address, string service, string model, StationAiPrices prices, int capCents, int dayCapCents, string problem)
        {
            Key = key;
            Address = address;
            Service = service;
            Model = model;
            Prices = prices;
            CapCents = capCents;
            DayCapCents = dayCapCents;
            Problem = problem;
        }

        public static string FilePath => Paths.GetPath(GamePaths.Config, true) + "/" + FileName;

        /// <summary>Never write this anywhere.</summary>
        internal string Key { get; }

        public Uri Address { get; }

        /// <summary>The service's name as players read it in the lobby's pop-up.</summary>
        public string Service { get; }

        /// <summary>The model to ask for, by the service's name for it. Here and not in the lobby: it goes with the address and the prices.</summary>
        public string Model { get; }

        public StationAiPrices Prices { get; }

        /// <summary>
        /// What the model may cost in one round, in US cents; past it the AI goes offline until the next round. Only in the
        /// file, never in the lobby: whoever owns the key pays, and that needn't be the admin (owner, 2027-01-01).
        /// </summary>
        public int CapCents { get; }

        /// <summary>The same for a day (UTC), over every round: see <see cref="StationAiDaySpending"/>.</summary>
        public int DayCapCents { get; }

        /// <summary>Why there can be no AI, for the server's log and the console; null when it can run.</summary>
        public string Problem { get; }

        public bool IsUsable => Problem == null;

        public static StationAiConfig Load()
        {
            if (!MayCall(Environment.GetEnvironmentVariable(SwitchVariable), AutomatedRun.IsActive))
                return Refused($"automated runs don't call the service; {SwitchVariable}=on allows it");

            string[] lines = Array.Empty<string>();
            try
            {
                if (File.Exists(FilePath)) lines = File.ReadAllLines(FilePath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return Refused($"{FileName} can't be read: {exception.GetType().Name}");
            }

            return Parse(lines, Environment.GetEnvironmentVariable);
        }

        public static bool MayCall(string switchValue, bool isAutomated) =>
            string.IsNullOrWhiteSpace(switchValue) ? !isAutomated : string.Equals(switchValue.Trim(), "on", StringComparison.OrdinalIgnoreCase);

        /// <param name="variable">Looks up an environment variable; null when it isn't set.</param>
        public static StationAiConfig Parse(IEnumerable<string> lines, Func<string, string> variable)
        {
            Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                int split = line.IndexOf('=');
                if (line.StartsWith("#", StringComparison.Ordinal) || split <= 0) continue;
                values[line.Substring(0, split).Trim()] = line.Substring(split + 1).Trim();
            }

            string key = Pick(variable(KeyVariable), values, "key");
            if (key == null) return Refused($"no key: put one in {FileName} or {KeyVariable}");
            foreach (char c in key)
                if (c <= ' ' || c > '~') return Refused("the key has a character that can't be sent");

            string addressText = Pick(variable(AddressVariable), values, "address") ?? DefaultAddress;
            if (!Uri.TryCreate(addressText.TrimEnd('/') + "/", UriKind.Absolute, out Uri address)
                || (address.Scheme != Uri.UriSchemeHttps && !(address.Scheme == Uri.UriSchemeHttp && address.IsLoopback)))
                return Refused("the address must start with https:// (http:// only for this computer)");

            // Another address without a name shows its host: the lobby must never name a service the chat doesn't go to, and a new one is asked about again.
            string service = Pick(variable(ServiceVariable), values, "service")
                ?? (addressText.TrimEnd('/') == DefaultAddress ? DefaultService : address.Host);
            string model = Pick(variable(ModelVariable), values, "model") ?? DefaultModel;
            StationAiPrices usual = StationAiPrices.Default;
            StationAiPrices prices = new(Price(values, "price-cached", usual.Cached), Price(values, "price-input", usual.Input),
                Price(values, "price-output", usual.Output));
            return new StationAiConfig(key, address, StationAiText.OneLine(service, 40), model, prices,
                Cents(values, "cap-cents", DefaultCapCents), Cents(values, "cap-cents-day", DefaultDayCapCents), null);
        }

        private static StationAiConfig Refused(string problem) => new(null, null, null, null, StationAiPrices.Default, 0, 0, problem);

        private static string Pick(string variable, Dictionary<string, string> values, string name)
        {
            if (!string.IsNullOrWhiteSpace(variable)) return variable.Trim();
            return values.TryGetValue(name, out string value) && value.Length > 0 ? value : null;
        }

        private static int Cents(Dictionary<string, string> values, string name, int usual) =>
            values.TryGetValue(name, out string text)
            && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int cents) ? cents : usual;

        private static double Price(Dictionary<string, string> values, string name, double usual) =>
            values.TryGetValue(name, out string text)
            && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double price) && price >= 0
                ? price
                : usual;
    }

    /// <summary>US dollars per million tokens.</summary>
    public readonly struct StationAiPrices
    {
        public StationAiPrices(double cached, double input, double output)
        {
            Cached = cached;
            Input = input;
            Output = output;
        }

        /// <summary>DeepSeek Flash at its peak hours (2026-12); half that off-peak, so the count errs on the high side.</summary>
        public static StationAiPrices Default => new(0.006, 0.30, 1.20);

        public double Cached { get; }
        public double Input { get; }
        public double Output { get; }

        /// <summary>US dollars.</summary>
        public double Of(StationAiUsage usage) =>
            (usage.CachedInput * Cached + usage.FreshInput * Input + usage.Output * Output) / 1_000_000d;
    }
}
