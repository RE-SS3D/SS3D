namespace SS3D.Systems.Comms
{
    /// <summary>What every line goes through before the server sends it: one line of text, no longer than a message may be.</summary>
    internal static class CommsText
    {
        public static bool TryNormalize(string text, out string normalized)
        {
            normalized = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            normalized = text.Replace("\r", string.Empty).Replace("\n", " ").Trim();
            if (normalized.Length == 0)
            {
                return false;
            }

            if (normalized.Length > CommsSubSystem.MaxMessageLength)
            {
                normalized = normalized.Substring(0, CommsSubSystem.MaxMessageLength);
            }

            return true;
        }
    }
}
