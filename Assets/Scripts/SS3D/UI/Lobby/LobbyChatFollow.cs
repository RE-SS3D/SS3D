namespace SS3D.UI.Lobby
{
    /// <summary>
    /// Whether the Chat tab's log follows new lines, and how many arrived while the reader was further up (the "N new
    /// messages" pill). Pure state with no UI Toolkit types, so it is EditMode-tested; <see cref="LobbyChatView"/> feeds
    /// it what the reader does and acts on what it says.
    /// <para>
    /// Following is what the reader <i>did</i> (scrolled to the end, sent a line, opened the tab), never a measurement
    /// taken after a line was added: the new row's layout lands a frame after the add, so right then the log is one line
    /// short of its new end and a measurement says "not at the bottom". That measurement stopped the log following after
    /// its first new line (the owner's "chat does not auto-scroll even at the bottom").
    /// </para>
    /// </summary>
    public sealed class LobbyChatFollow
    {
        /// <summary>How far above the end of the log still counts as being at the bottom, in pixels.</summary>
        public const float BottomSlack = 4f;

        /// <summary>New lines scroll into view. True from the start, while the log has nothing to scroll.</summary>
        public bool Following { get; private set; } = true;

        /// <summary>Lines that arrived while <see cref="Following"/> was off and have not been read.</summary>
        public int Unread { get; private set; }

        /// <summary>Whether a scroll position is at the end of a log whose end is <paramref name="highest"/>.</summary>
        public static bool AtBottom(float offset, float highest) => offset >= highest - BottomSlack;

        /// <summary>Lines were added at the end: they are unread unless the log follows.</summary>
        public void LinesAdded(int count)
        {
            if (count > 0 && !Following) Unread += count;
        }

        /// <summary>
        /// The reader (or a clamp after the log shrank) moved the log. Reaching the end resumes following and reads
        /// whatever came in; anywhere else stops following. Layout growth moves nothing, so it never comes through here.
        /// </summary>
        public void Scrolled(float offset, float highest)
        {
            if (AtBottom(offset, highest))
            {
                Following = true;
                Unread = 0;
            }
            else
            {
                Following = false;
            }
        }

        /// <summary>The reader sent a line, pressed the pill or opened the tab: to the end, everything read.</summary>
        public void JumpToBottom()
        {
            Following = true;
            Unread = 0;
        }

        /// <summary>The pill's text.</summary>
        public static string PillText(int unread) => unread == 1 ? "1 new message" : unread + " new messages";
    }
}
