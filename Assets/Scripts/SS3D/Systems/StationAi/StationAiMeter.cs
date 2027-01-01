using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Everything about one call to the model, as a line of JSON in the round's own file (<see cref="StationAiRecord"/>):
    /// why it was made, what it was made of, what it used and cost, and the texts, so that it can be asked again with
    /// another model or brief. Holds character names and no account names. <c>Testing/station-ai/usage.py</c> reads it.
    /// </summary>
    [Serializable]
    public sealed class StationAiCallRecord
    {
        public string at;
        public int round;
        /// <summary>Seconds into the shift at which it was asked.</summary>
        public float shift;
        /// <summary>What caused it, one of <see cref="StationAiCause"/>.</summary>
        public string cause;
        /// <summary>How it ended: answered, unreadable, late, dropped or failed.</summary>
        public string result;
        public string error;
        public string model;
        /// <summary>People it was to answer.</summary>
        public int callers;
        /// <summary>People on the crew manifest.</summary>
        public int crew;

        // What the prompt is made of, in characters.
        public int briefChars;
        public int logChars;
        public int nowChars;

        // Tokens, as the service counted them; estimated from the characters when it never said.
        public int cached;
        public int fresh;
        public int output;
        /// <summary>The part of <see cref="output"/> it spent thinking, where the service says so.</summary>
        public int thinking;
        public bool isEstimate;

        public float seconds;
        // US dollars, at the prices in the key file.
        public float cachedCost;
        public float freshCost;
        public float outputCost;
        public float cost;
        /// <summary>The round's total after this call.</summary>
        public float spent;

        /// <summary>The instructions, only on the first call and when they changed since the one before.</summary>
        public string brief;
        public string situation;
        public string reply;
    }

    /// <summary>Why a call was made. The words are in the files, so don't rename one lightly.</summary>
    public static class StationAiCause
    {
        public const string Asked = "asked";
        public const string Alarm = "alarm";
        /// <summary>It looked through the cameras and decides again.</summary>
        public const string Looked = "looked";
        /// <summary>A door or the air didn't do as it said.</summary>
        public const string NotDone = "not done";
        /// <summary>A reply failed at once, so it asks the same again.</summary>
        public const string Repeat = "repeat";
        /// <summary>It starts a conversation by itself.</summary>
        public const string Company = "company";
        /// <summary>A malfunctioning AI works on its own goal.</summary>
        public const string OwnTurn = "own turn";
        public const string Reconnect = "reconnect";
        public const string Summary = "summary";
    }

    /// <summary>Counts what a round's calls use and cost.</summary>
    public sealed class StationAiMeter
    {
        public const string Answered = "answered";

        private readonly StationAiPrices _prices;
        private readonly List<StationAiCallRecord> _calls = new();

        public StationAiMeter(StationAiPrices prices) => _prices = prices;

        /// <summary>US dollars spent this round.</summary>
        public double Spent { get; private set; }

        /// <summary>Fills in what the call used and adds it up. A call that failed may still be billed, so it counts by its size.</summary>
        public void Count(StationAiCallRecord call, StationAiReply reply)
        {
            call.isEstimate = reply.Usage.IsEmpty;
            StationAiUsage usage = call.isEstimate
                ? StationAiUsage.Estimate(call.briefChars + call.logChars + call.nowChars, reply.Text?.Length ?? 0)
                : reply.Usage;
            double cost = _prices.Of(usage);
            Spent += cost;
            call.cached = usage.CachedInput;
            call.fresh = usage.FreshInput;
            call.output = usage.Output;
            call.thinking = usage.Thinking;
            call.cachedCost = (float)_prices.Of(new StationAiUsage(usage.CachedInput, 0, 0));
            call.freshCost = (float)_prices.Of(new StationAiUsage(0, usage.FreshInput, 0));
            call.outputCost = (float)_prices.Of(new StationAiUsage(0, 0, usage.Output));
            call.cost = (float)cost;
            call.spent = (float)Spent;
            _calls.Add(call);
        }

        /// <summary>The round so far, for the console and the record: totals, then a line for each cause, dearest first.</summary>
        public string Describe(double shiftSeconds)
        {
            if (_calls.Count == 0) return "No calls to the model yet.";
            double input = _calls.Sum(call => (double)call.cached + call.fresh);
            double output = _calls.Sum(call => (double)call.output);
            float[] times = _calls.Where(call => call.result == Answered).Select(call => call.seconds).OrderBy(time => time).ToArray();
            StringBuilder text = new();
            text.Append(Format($"{_calls.Count} calls for ${Spent:0.0000}"));
            if (shiftSeconds >= 60) text.Append(Format($", ${Spent * 3600 / shiftSeconds:0.00} an hour"));
            text.Append(Format($". {input:0} tokens in, {(input > 0 ? _calls.Sum(call => (double)call.cached) / input : 0) * 100:0} % of them cached; "));
            text.Append(Format($"{output:0} out, {(output > 0 ? _calls.Sum(call => (double)call.thinking) / output : 0) * 100:0} % of them thinking."));
            if (times.Length > 0) text.Append(Format($" Answers took {times[times.Length / 2]:0.0} s, the slowest {times[^1]:0.0} s."));
            int lost = _calls.Count(call => call.result != Answered);
            if (lost > 0) text.Append(Format($" {lost} came to nothing."));
            foreach (IGrouping<string, StationAiCallRecord> cause in _calls.GroupBy(call => call.cause).OrderByDescending(calls => calls.Sum(call => call.cost)))
                text.Append(Format($"\n  {cause.Key}: {cause.Count()} for ${cause.Sum(call => call.cost):0.0000}"));
            return text.ToString();
        }

        private static string Format(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
