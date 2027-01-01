namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Pure parse/strip for T-compose routing: slash words (<c>/eng hello</c>) and SS13's radio keys (<c>;hello</c>,
    /// <c>:e hello</c>).
    /// </summary>
    public static class CommsComposePrefix
    {
        /// <summary>
        /// If <paramref name="raw"/> starts with <c>/token</c>, returns the token (lowercase) and
        /// the remainder after optional whitespace. Does not validate that the token is a known channel.
        /// </summary>
        public static bool TrySplit(string raw, out string token, out string body)
        {
            token = null;
            body = raw ?? string.Empty;

            if (string.IsNullOrEmpty(raw) || raw[0] != '/')
            {
                return false;
            }

            string rest = raw.Substring(1);
            int i = 0;
            while (i < rest.Length && !char.IsWhiteSpace(rest[i]))
            {
                i++;
            }

            if (i == 0)
            {
                return false;
            }

            token = rest.Substring(0, i).ToLowerInvariant();
            body = i < rest.Length ? rest.Substring(i).TrimStart() : string.Empty;
            return true;
        }

        /// <summary>
        /// If <paramref name="raw"/> starts with <c>;</c>, or <c>:</c> and a letter, returns that key (lowercase, its mark
        /// included) and the remainder; as on /tg/, no space has to follow. Does not validate that a channel has the key.
        /// </summary>
        public static bool TrySplitKey(string raw, out string key, out string body)
        {
            key = null;
            body = raw ?? string.Empty;
            int length = body.StartsWith(';') ? 1
                : body.Length > 1 && body[0] == ':' && char.IsLetter(body[1]) ? 2
                : 0;
            if (length == 0)
            {
                return false;
            }

            key = body.Substring(0, length).ToLowerInvariant();
            body = body.Substring(length).TrimStart();
            return true;
        }
    }
}
