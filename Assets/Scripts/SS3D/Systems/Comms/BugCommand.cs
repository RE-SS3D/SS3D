using FishNet.Connection;
using SS3D.Systems.BugReports;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// The <c>/bug &lt;note&gt;</c> chat command: reads it and hands it to the bug reports. It lives here, not in BugReports,
    /// so that folder needn't know chat.
    /// </summary>
    public static class BugCommand
    {
        public const string Usage = "Usage: /bug <what happened>";
        public const int MaxNoteLength = 500;

        /// <summary>True for any <c>/bug</c> message; <paramref name="note"/> is empty when none was given.</summary>
        public static bool TryParse(string text, out string note)
        {
            note = null;
            if (!CommsComposePrefix.TrySplit(text, out string token, out string body) || token != "bug")
                return false;

            note = body.Trim();
            if (note.Length > MaxNoteLength)
                note = note.Substring(0, MaxNoteLength);
            return true;
        }

        /// <summary>Client: opens the bug report dialog for a <c>/bug</c> with no note; false for any other text, or with no dialog to open.</summary>
        public static bool TryOpenDialog(string text) =>
            TryParse(text, out string note) && note.Length == 0 && BugReportRequests.RequestOpen();

        /// <summary>Server: files <paramref name="note"/> and returns the reply for the player, the usage when it is empty.</summary>
        public static string File(NetworkConnection conn, string ckey, string note) =>
            note.Length == 0 ? Usage : BugReportRequests.FileChatNote(conn, ckey, note);
    }
}
