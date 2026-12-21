using System;

namespace SS3D.Attributes
{
    /// <summary>
    /// How long a piece of state lives (contributor-scale debt E1). <c>SS3D.Core.SessionScope</c> runs the resets:
    /// <list type="bullet">
    /// <item><see cref="Round"/> state is about the world's objects; it resets when a round's station unloads.</item>
    /// <item><see cref="Session"/> state is about connections, players or the running session; it resets when the process
    /// has no session left (Leave, a lost connection, a stopped server), and with every round reset.</item>
    /// <item><see cref="Domain"/> state is input to a session's start, settings, caches and process services; it resets only
    /// when the editor enters Play Mode without a domain reload, together with everything else.</item>
    /// </list>
    /// </summary>
    public enum StateScope
    {
        Domain,
        Session,
        Round,
    }

    /// <summary>What a reset expects to find (contributor-scale debt E-14).</summary>
    public enum ResetExpect
    {
        /// <summary>Despawn and unregister should already have emptied it: anything the reset finds is a leak.</summary>
        Empty,

        /// <summary>The reset exists to drop it (client-local or never-despawned state); finding some is normal.</summary>
        Clears,
    }

    /// <summary>
    /// A private static method <c>int Name()</c> that resets static state of one <see cref="StateScope"/> and returns how many
    /// entries it found. <c>SessionScope</c> finds it by reflection and is its only caller. An <see cref="ResetExpect.Clears"/>
    /// reset names, in <see cref="Reason"/>, the state it drops or the unregister that is missing.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, Inherited = false, AllowMultiple = false)]
    public sealed class SessionResetAttribute : Attribute
    {
        public SessionResetAttribute(StateScope scope, ResetExpect expect = ResetExpect.Empty)
        {
            Scope = scope;
            Expect = expect;
        }

        public StateScope Scope { get; }

        public ResetExpect Expect { get; }

        public string Reason { get; set; }
    }

    /// <summary>Static state that lives one session; a <see cref="SessionResetAttribute"/> method of the same type resets it.</summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Event, Inherited = false)]
    public sealed class SessionScopedAttribute : Attribute
    {
    }

    /// <summary>Static state that lives one round; a <see cref="SessionResetAttribute"/> method of the same type resets it.</summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Event, Inherited = false)]
    public sealed class RoundScopedAttribute : Attribute
    {
    }

    /// <summary>
    /// State that outlives sessions on purpose: settings, an immutable asset cache, a log sink, a process service. On a
    /// component class it marks a <c>DontDestroyOnLoad</c> root that may stay after Leave. The reason is reviewed: session or
    /// round state doesn't belong here.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Event | AttributeTargets.Class,
        Inherited = false)]
    public sealed class ProcessScopedAttribute : Attribute
    {
        public ProcessScopedAttribute(string reason)
        {
            Reason = reason;
        }

        public string Reason { get; }
    }
}
