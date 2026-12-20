using System;
using System.Collections.Generic;
using System.Reflection;
using SS3D.Attributes;
using SS3D.Logging;
using UnityEngine;

namespace SS3D.Core
{
    /// <summary>
    /// An object that holds session or round state and resets it when <see cref="SessionScope"/> says so: a process-wide
    /// service or a lazily created runner that outlives the session. Register on enable, unregister on disable.
    /// </summary>
    public interface ISessionScoped
    {
        StateScope Scope { get; }

        ResetExpect Expect { get; }

        /// <summary>Drops the state and returns how many entries it found.</summary>
        int ResetScopedState();
    }

    /// <summary>What one reset found.</summary>
    public readonly struct ResetCount
    {
        public ResetCount(string name, StateScope scope, ResetExpect expect, int count)
        {
            Name = name;
            Scope = scope;
            Expect = expect;
            Count = count;
        }

        public string Name { get; }

        public StateScope Scope { get; }

        public ResetExpect Expect { get; }

        public int Count { get; }

        /// <summary>State that should already have been empty was not.</summary>
        public bool IsLeak => Expect == ResetExpect.Empty && Count > 0;

        public override string ToString() => $"{Name} ({Scope}, {Expect}): {Count}";
    }

    /// <summary>
    /// The one owner of session and round resets (contributor-scale debt E1). Static state declares its scope with a private
    /// <c>[SessionReset]</c> method, and objects with <see cref="ISessionScoped"/>; this class runs them:
    /// <list type="bullet">
    /// <item><see cref="BeginSession"/> and <see cref="EndSession"/>, when the transport goes from stopped to starting and back
    /// (<c>ClientConnectionRecovery</c>): Session and Round resets.</item>
    /// <item><see cref="EndRound"/>, when a round's station unloads and before the next one loads (the round loop): Round
    /// resets.</item>
    /// <item>Entering Play Mode without a domain reload: every reset, Domain included.</item>
    /// </list>
    /// Every reset is idempotent and independent of the others. In release builds the reset is the fix; in the editor and
    /// development builds a <see cref="ResetExpect.Empty"/> reset that found something logs a warning, and the leak tests fail on it.
    /// </summary>
    public static class SessionScope
    {
        [ProcessScoped("the list of resets and registered objects itself")]
        private static readonly Registry State = new();

        /// <summary>What the last <see cref="EndSession"/> or <see cref="BeginSession"/> found.</summary>
        public static IReadOnlyList<ResetCount> LastSessionReset => State.LastSession;

        /// <summary>What the last <see cref="EndRound"/> found.</summary>
        public static IReadOnlyList<ResetCount> LastRoundReset => State.LastRound;

        /// <summary>Clears <paramref name="collection"/> and returns how much it held: the whole body of most resets.</summary>
        public static int Clear<T>(ICollection<T> collection)
        {
            int count = collection.Count;
            collection.Clear();
            return count;
        }

        /// <summary>The static resets found, as "Type.Method (scope)", for the audit tests.</summary>
        public static IReadOnlyList<string> StaticResetNames
        {
            get
            {
                List<string> names = new();
                foreach (StaticReset reset in State.Statics())
                {
                    names.Add($"{reset.Name} ({reset.Scope})");
                }

                return names;
            }
        }

        /// <summary>The transport is starting with nothing running: drop whatever a previous session may have left.</summary>
        [SingleWriter("SS3D.Networking.ClientConnectionRecovery")]
        public static void BeginSession() => State.LastSession = Run(StateScope.Session, warnOnLeaks: false);

        /// <summary>The transport has fully stopped: drop the session's state and report what should already have gone.</summary>
        [SingleWriter("SS3D.Networking.ClientConnectionRecovery")]
        public static void EndSession() => State.LastSession = Run(StateScope.Session, warnOnLeaks: true);

        /// <summary>The round's station has unloaded, or the next round is about to load one: drop the round's state.</summary>
        [SingleWriter("SS3D.Systems.Rounds.RoundSubSystemBase", "SS3D.Systems.Rounds.RoundSubSystem", "SS3D.Systems.Rounds.RoundObservability")]
        public static void EndRound() => State.LastRound = Run(StateScope.Round, warnOnLeaks: true);

        public static void Register(ISessionScoped scoped)
        {
            if (scoped != null && !State.Objects.Contains(scoped))
            {
                State.Objects.Add(scoped);
            }
        }

        public static void Unregister(ISessionScoped scoped) => State.Objects.Remove(scoped);

        /// <summary>
        /// The one way to keep an object across scene loads (<see cref="UnityEngine.Object.DontDestroyOnLoad"/>). Such a root
        /// outlives every session, so <paramref name="owner"/> must say what becomes of its state: <c>[ProcessScoped]</c> on
        /// the class, <see cref="ISessionScoped"/>, or a <c>[SessionReset]</c> method. The leak test checks every root that
        /// survives a session was kept here.
        /// </summary>
        public static void KeepAcrossScenes(UnityEngine.Object target, Type owner)
        {
            if (target == null)
            {
                return;
            }

            UnityEngine.Object.DontDestroyOnLoad(target);
            GameObject root = target is Component component ? component.transform.root.gameObject : target as GameObject;
            if (root != null && !State.Kept.ContainsKey(root))
            {
                State.Kept.Add(root, owner);
            }

            if (Debug.isDebugBuild && !DeclaresLifetime(owner))
            {
                Log.Error(typeof(SessionScope), "{owner} keeps {root} across scenes but declares no lifetime: add [ProcessScoped(reason)], "
                    + "ISessionScoped or a [SessionReset] method", Logs.Important, owner?.FullName ?? "null", target.name);
            }
        }

        /// <summary>The roots kept with <see cref="KeepAcrossScenes"/> that still exist, with their owners (for the leak test).</summary>
        public static IReadOnlyDictionary<GameObject, Type> KeptRoots
        {
            get
            {
                List<GameObject> gone = new();
                foreach (GameObject root in State.Kept.Keys)
                {
                    if (root == null)
                    {
                        gone.Add(root);
                    }
                }

                foreach (GameObject root in gone)
                {
                    State.Kept.Remove(root);
                }

                return State.Kept;
            }
        }

        /// <summary>Whether <paramref name="owner"/> says what becomes of its state when a session or round ends.</summary>
        public static bool DeclaresLifetime(Type owner)
        {
            if (owner == null)
            {
                return false;
            }

            if (owner.IsDefined(typeof(ProcessScopedAttribute), inherit: false) || typeof(ISessionScoped).IsAssignableFrom(owner))
            {
                return true;
            }

            foreach (MethodInfo method in owner.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public
                | BindingFlags.DeclaredOnly))
            {
                if (method.IsDefined(typeof(SessionResetAttribute), inherit: false))
                {
                    return true;
                }
            }

            return false;
        }

#if UNITY_EDITOR
        /// <summary>Entering Play Mode without a domain reload keeps every static: reset all of them, Domain state included.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDomain()
        {
            Run(StateScope.Domain, warnOnLeaks: false);
            State.Objects.Clear();
            State.LastSession = Array.Empty<ResetCount>();
            State.LastRound = Array.Empty<ResetCount>();
        }
#endif

        /// <summary>
        /// Runs the resets of <paramref name="scope"/> and of every narrower scope (Domain runs all, Session runs Session and
        /// Round). Registered objects first: process-wide hosts let go of what they bound to (a HUD's handlers on a static
        /// event), so a static reset that expects to be empty finds only real leaks.
        /// </summary>
        private static List<ResetCount> Run(StateScope scope, bool warnOnLeaks)
        {
            List<ResetCount> counts = new();
            // Copied: a reset may unregister its own object.
            ISessionScoped[] objects = State.Objects.ToArray();
            foreach (ISessionScoped scoped in objects)
            {
                if (scoped is UnityEngine.Object unityObject && unityObject == null)
                {
                    State.Objects.Remove(scoped);
                    continue;
                }

                if (!Covers(scope, scoped.Scope))
                {
                    continue;
                }

                int found;
                try
                {
                    found = scoped.ResetScopedState();
                }
                catch (Exception e)
                {
                    Log.Error(typeof(SessionScope), e, "Reset of {object} threw", Logs.Important, scoped.GetType().Name);
                    continue;
                }

                counts.Add(new ResetCount(scoped.GetType().FullName, scoped.Scope, scoped.Expect, found));
            }

            foreach (StaticReset reset in State.Statics())
            {
                if (!Covers(scope, reset.Scope))
                {
                    continue;
                }

                int found;
                try
                {
                    found = (int)reset.Method.Invoke(null, null);
                }
                catch (Exception e)
                {
                    Log.Error(typeof(SessionScope), e.InnerException ?? e, "Reset {reset} threw", Logs.Important, reset.Name);
                    continue;
                }

                counts.Add(new ResetCount(reset.Name, reset.Scope, reset.Expect, found));
            }

            if (warnOnLeaks && Debug.isDebugBuild)
            {
                foreach (ResetCount count in counts)
                {
                    if (count.IsLeak)
                    {
                        Log.Warning(typeof(SessionScope), "{reset} still held {count} entries at the end of the {scope}; it should have been empty",
                            Logs.Important, count.Name, count.Count, scope);
                    }
                }
            }

            return counts;
        }

        private static bool Covers(StateScope running, StateScope state) => running switch
        {
            StateScope.Domain => true,
            StateScope.Session => state is StateScope.Session or StateScope.Round,
            _ => state == StateScope.Round,
        };

        private sealed class StaticReset
        {
            public MethodInfo Method;
            public string Name;
            public StateScope Scope;
            public ResetExpect Expect;
        }

        private sealed class Registry
        {
            public readonly List<ISessionScoped> Objects = new();
            public readonly Dictionary<GameObject, Type> Kept = new();
            public IReadOnlyList<ResetCount> LastSession = Array.Empty<ResetCount>();
            public IReadOnlyList<ResetCount> LastRound = Array.Empty<ResetCount>();
            private List<StaticReset> _statics;

            /// <summary>The <c>[SessionReset]</c> methods, found once per domain.</summary>
            public List<StaticReset> Statics()
            {
                if (_statics != null)
                {
                    return _statics;
                }

                _statics = new List<StaticReset>();
                foreach (MethodInfo method in FindResetMethods())
                {
                    SessionResetAttribute attribute = method.GetCustomAttribute<SessionResetAttribute>();
                    string name = $"{method.DeclaringType?.FullName}.{method.Name}";
                    if (!method.IsStatic || method.ReturnType != typeof(int) || method.GetParameters().Length != 0
                        || method.ContainsGenericParameters)
                    {
                        Log.Error(typeof(SessionScope), "{reset} is not a static int method without parameters; it doesn't run",
                            Logs.Important, name);
                        continue;
                    }

                    _statics.Add(new StaticReset { Method = method, Name = name, Scope = attribute.Scope, Expect = attribute.Expect });
                }

                // A fixed order, so a run is repeatable; the resets may not depend on it (the tests shuffle them).
                _statics.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
                return _statics;
            }

            private static IEnumerable<MethodInfo> FindResetMethods()
            {
#if UNITY_EDITOR
                // Tests may declare their own; only the game's run.
                foreach (MethodInfo method in UnityEditor.TypeCache.GetMethodsWithAttribute<SessionResetAttribute>())
                {
                    if (IsGameAssembly(method.DeclaringType?.Assembly))
                    {
                        yield return method;
                    }
                }
#else
                foreach (MethodInfo method in ScanPlayerAssemblies())
                {
                    yield return method;
                }
#endif
            }

            private static bool IsGameAssembly(Assembly assembly)
            {
                string name = assembly?.GetName().Name ?? string.Empty;
                return name.StartsWith("SS3D", StringComparison.Ordinal) && !name.StartsWith("SS3D.Tests", StringComparison.Ordinal);
            }

#if !UNITY_EDITOR
            private static IEnumerable<MethodInfo> ScanPlayerAssemblies()
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
                List<MethodInfo> found = new();
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (!IsGameAssembly(assembly))
                    {
                        continue;
                    }

                    Type[] types;
                    try
                    {
                        types = assembly.GetTypes();
                    }
                    catch (ReflectionTypeLoadException e)
                    {
                        types = e.Types;
                    }

                    foreach (Type type in types)
                    {
                        if (type == null)
                        {
                            continue;
                        }

                        foreach (MethodInfo method in type.GetMethods(flags))
                        {
                            if (method.IsDefined(typeof(SessionResetAttribute), false))
                            {
                                found.Add(method);
                            }
                        }
                    }
                }

                Log.Information(typeof(SessionScope), "Found {count} session resets in {ms} ms", Logs.Important, found.Count,
                    clock.Elapsed.TotalMilliseconds);
                return found;
            }
#endif
        }
    }
}
