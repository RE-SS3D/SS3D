using System;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// The language model behind the station AI: text in, text out. The one real implementation is
    /// <see cref="ChatApiModel"/>; tests use a scripted one.
    /// </summary>
    public interface IStationAiModel : IDisposable
    {
        /// <summary>
        /// Asks once. <paramref name="done"/> runs on the main thread, also when the call fails, and never after
        /// <see cref="IDisposable.Dispose"/>.
        /// </summary>
        void Ask(StationAiRequest request, Action<StationAiReply> done);
    }

    /// <summary>One question to the model. <see cref="Brief"/> comes first and seldom changes, so the service's cache pays for most of it.</summary>
    public readonly struct StationAiRequest
    {
        public StationAiRequest(string model, string brief, string situation, int timeoutSeconds)
        {
            TimeoutSeconds = timeoutSeconds;
            Model = model;
            Brief = brief;
            Situation = situation;
        }

        public string Model { get; }

        /// <summary>Who the AI is, its laws and how it behaves.</summary>
        public string Brief { get; }

        /// <summary>The log, then what is happening now.</summary>
        public string Situation { get; }

        /// <summary>After this nobody waits for the answer any more.</summary>
        public int TimeoutSeconds { get; }

        public int Characters => (Brief?.Length ?? 0) + (Situation?.Length ?? 0);
    }

    /// <summary>What came back: the text and what it used, or what went wrong.</summary>
    public readonly struct StationAiReply
    {
        private StationAiReply(string text, string error, StationAiUsage usage)
        {
            Text = text;
            Error = error;
            Usage = usage;
        }

        public string Text { get; }

        /// <summary>What went wrong, for the server's log; null when it answered.</summary>
        public string Error { get; }

        public StationAiUsage Usage { get; }

        public bool Failed => Error != null;

        public static StationAiReply Answered(string text, StationAiUsage usage) => new(text, null, usage);

        /// <param name="usage">What it used all the same, if the service said.</param>
        public static StationAiReply Fail(string error, StationAiUsage usage = default) =>
            new(null, string.IsNullOrEmpty(error) ? "unknown error" : error, usage);
    }

    /// <summary>The tokens a reply reports, which the round's cost is counted from.</summary>
    public readonly struct StationAiUsage
    {
        /// <summary>A token is about this many characters; used only when a reply doesn't report its tokens.</summary>
        private const int CharactersPerToken = 4;

        public StationAiUsage(int cachedInput, int freshInput, int output, int thinking = 0)
        {
            Thinking = Math.Max(0, thinking);
            CachedInput = Math.Max(0, cachedInput);
            FreshInput = Math.Max(0, freshInput);
            Output = Math.Max(0, output);
        }

        public int CachedInput { get; }
        public int FreshInput { get; }
        public int Output { get; }

        /// <summary>The part of <see cref="Output"/> spent thinking; 0 when the service doesn't say.</summary>
        public int Thinking { get; }

        public bool IsEmpty => CachedInput + FreshInput + Output == 0;

        /// <summary>For a call that never reported: all its input counts as new, so the estimate is on the high side.</summary>
        public static StationAiUsage Estimate(int inputCharacters, int outputCharacters = 0) =>
            new(0, inputCharacters / CharactersPerToken, outputCharacters / CharactersPerToken);
    }
}
