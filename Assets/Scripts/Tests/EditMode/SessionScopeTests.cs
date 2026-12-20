using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Attributes;
using SS3D.Core;
using UnityEditor;

namespace SS3D.Tests.EditMode
{
    /// <summary>Contributor-scale debt E1: one owner runs every session and round reset.</summary>
    public sealed class SessionScopeTests
    {
        private sealed class FakeScoped : ISessionScoped
        {
            public FakeScoped(StateScope scope, ResetExpect expect = ResetExpect.Empty)
            {
                Scope = scope;
                Expect = expect;
            }

            public StateScope Scope { get; }

            public ResetExpect Expect { get; }

            public int Held { get; set; }

            public int Resets { get; private set; }

            public int ResetScopedState()
            {
                Resets++;
                int held = Held;
                Held = 0;
                return held;
            }
        }

        private readonly List<FakeScoped> _registered = new();

        [TearDown]
        public void UnregisterFakes()
        {
            foreach (FakeScoped fake in _registered)
            {
                SessionScope.Unregister(fake);
            }

            _registered.Clear();
        }

        private FakeScoped Register(StateScope scope, ResetExpect expect = ResetExpect.Empty)
        {
            FakeScoped fake = new(scope, expect);
            _registered.Add(fake);
            SessionScope.Register(fake);
            return fake;
        }

        [Test]
        public void EndRound_ResetsRoundState_Only()
        {
            FakeScoped round = Register(StateScope.Round);
            FakeScoped session = Register(StateScope.Session);
            FakeScoped domain = Register(StateScope.Domain);

            SessionScope.EndRound();

            Assert.AreEqual(1, round.Resets);
            Assert.AreEqual(0, session.Resets, "a round reset leaves the session alone");
            Assert.AreEqual(0, domain.Resets);
        }

        [Test]
        public void EndSession_ResetsSessionAndRoundState_ButNotDomainState()
        {
            FakeScoped round = Register(StateScope.Round);
            FakeScoped session = Register(StateScope.Session);
            FakeScoped domain = Register(StateScope.Domain);

            SessionScope.EndSession();
            SessionScope.BeginSession();

            Assert.AreEqual(2, round.Resets);
            Assert.AreEqual(2, session.Resets);
            Assert.AreEqual(0, domain.Resets, "settings, caches and services survive a session");
        }

        [Test]
        public void AnEmptyResetThatFindsSomething_IsReportedAsALeak_AndAClearsResetIsNot()
        {
            FakeScoped leaking = Register(StateScope.Round);
            FakeScoped clearing = Register(StateScope.Round, ResetExpect.Clears);
            leaking.Held = 3;
            clearing.Held = 5;

            SessionScope.EndRound();

            ResetCount leak = SessionScope.LastRoundReset.Single(c => c.Name == typeof(FakeScoped).FullName && c.Expect == ResetExpect.Empty);
            ResetCount cleared = SessionScope.LastRoundReset.Single(c => c.Name == typeof(FakeScoped).FullName && c.Expect == ResetExpect.Clears);
            Assert.IsTrue(leak.IsLeak);
            Assert.AreEqual(3, leak.Count);
            Assert.IsFalse(cleared.IsLeak, "a Clears reset exists to drop what it finds");
        }

        [Test]
        public void AnUnregisteredObject_IsNotReset()
        {
            FakeScoped fake = Register(StateScope.Round);
            SessionScope.Unregister(fake);

            SessionScope.EndRound();

            Assert.AreEqual(0, fake.Resets);
        }

        // E-10: resets are idempotent and independent. Run every static reset once, in a shuffled order, then again through
        // the scope: nothing is left for the second pass.
        [Test]
        public void EveryStaticReset_IsIdempotent_InAnyOrder()
        {
            List<MethodInfo> resets = GameResetMethods().ToList();
            Random random = new(20261220);
            foreach (MethodInfo reset in resets.OrderBy(_ => random.Next()))
            {
                reset.Invoke(null, null);
            }

            SessionScope.EndSession();
            List<string> notIdempotent = SessionScope.LastSessionReset.Where(c => c.Count != 0).Select(c => c.ToString()).ToList();
            Assert.IsEmpty(notIdempotent, "A second reset still found state:\n" + string.Join("\n", notIdempotent));
        }

        // E-32: SessionScope is the only caller. A private method can't be called from anywhere else.
        [Test]
        public void EverySessionResetMethod_IsPrivateStaticInt_WithNoParameters_InGameCode()
        {
            List<string> wrong = new();
            foreach (MethodInfo method in TypeCache.GetMethodsWithAttribute<SessionResetAttribute>())
            {
                string name = $"{method.DeclaringType?.FullName}.{method.Name}";
                string assembly = method.DeclaringType?.Assembly.GetName().Name ?? "";
                if (assembly.StartsWith("SS3D.Tests", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!method.IsPrivate || !method.IsStatic || method.ReturnType != typeof(int) || method.GetParameters().Length != 0)
                {
                    wrong.Add(name);
                }
                else if (!assembly.StartsWith("SS3D", StringComparison.Ordinal))
                {
                    wrong.Add($"{name} (in {assembly}, which SessionScope doesn't scan)");
                }
            }

            Assert.IsEmpty(wrong, "[SessionReset] methods must be private static int Name():\n" + string.Join("\n", wrong));
        }

        // E-13: SessionScope's Domain reset is the only SubsystemRegistration hook, so nothing can register into a static
        // and then have the reset wipe it (Unity doesn't order hooks of one load type). Registration runs later.
        [Test]
        public void SessionScope_IsTheOnlySubsystemRegistrationHook_InGameCode()
        {
            List<string> hooks = new();
            foreach (MethodInfo method in TypeCache.GetMethodsWithAttribute<UnityEngine.RuntimeInitializeOnLoadMethodAttribute>())
            {
                string assembly = method.DeclaringType?.Assembly.GetName().Name ?? "";
                if (!assembly.StartsWith("SS3D", StringComparison.Ordinal) || assembly.StartsWith("SS3D.Tests", StringComparison.Ordinal)
                    || method.DeclaringType == typeof(SessionScope))
                {
                    continue;
                }

                foreach (UnityEngine.RuntimeInitializeOnLoadMethodAttribute hook in
                    method.GetCustomAttributes<UnityEngine.RuntimeInitializeOnLoadMethodAttribute>())
                {
                    if (hook.loadType == UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)
                    {
                        hooks.Add($"{method.DeclaringType?.FullName}.{method.Name}");
                    }
                }
            }

            Assert.IsEmpty(hooks, "Reset with [SessionReset(scope)] instead; register at AfterAssembliesLoaded:\n" + string.Join("\n", hooks));
        }

        [Test]
        public void SessionScope_KeepAcrossScenes_IsTheOnlyDontDestroyOnLoad_InGameCode()
        {
            string root = System.IO.Path.Combine(UnityEngine.Application.dataPath, "Scripts", "SS3D");
            string[] allowed =
            {
                "Core/SessionScope.cs", // the choke point itself
                "Utils/DontDestroyOnLoad.cs", // the scene component, declared [ProcessScoped]
            };
            System.Text.RegularExpressions.Regex call = new(@"\bDontDestroyOnLoad\s*\(");
            List<string> raw = new();
            foreach (string path in System.IO.Directory.EnumerateFiles(root, "*.cs", System.IO.SearchOption.AllDirectories))
            {
                string relative = path.Substring(root.Length + 1).Replace('\\', '/');
                if (allowed.Contains(relative))
                {
                    continue;
                }

                string[] lines = System.IO.File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    if (call.IsMatch(lines[i]) && !lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal))
                    {
                        raw.Add($"{relative}:{i + 1}");
                    }
                }
            }

            Assert.IsEmpty(raw, "Keep an object across scenes with SessionScope.KeepAcrossScenes(target, typeof(Owner)):\n"
                + string.Join("\n", raw));
        }

        [Test]
        public void SubSystems_AreAwaitedWithWaitForRegistered_NotPolled_InGameCode()
        {
            string root = System.IO.Path.Combine(UnityEngine.Application.dataPath, "Scripts", "SS3D");
            // Quickplay waits from before the session begins, which cancels earlier waits; it polls on purpose.
            string[] allowed = { "Systems/Testing/QuickplaySubSystem.cs" };
            System.Text.RegularExpressions.Regex poll = new(@"WaitUntil\(\s*\(\)\s*=>\s*SubSystems\.TryGet");
            List<string> polls = new();
            foreach (string path in System.IO.Directory.EnumerateFiles(root, "*.cs", System.IO.SearchOption.AllDirectories))
            {
                string relative = path.Substring(root.Length + 1).Replace('\\', '/');
                string source = System.Text.RegularExpressions.Regex.Replace(System.IO.File.ReadAllText(path), @"\s+", " ");
                if (!allowed.Contains(relative) && poll.IsMatch(source))
                {
                    polls.Add(relative);
                }
            }

            Assert.IsEmpty(polls, "Await SubSystems.WaitForRegistered<T>(token) (or WhenRegistered) instead of polling TryGet:\n"
                + string.Join("\n", polls));
        }

        // A Domain reset runs only on the editor's Play Mode entry, never in a build: subscribing there leaves builds without
        // the handler (BloodSplats, found in review). Setup goes in an AfterAssembliesLoaded installer.
        [Test]
        public void DomainResets_OnlyClear_NeverSubscribeAnEvent()
        {
            List<string> subscribing = new();
            foreach (MethodInfo reset in TypeCache.GetMethodsWithAttribute<SessionResetAttribute>())
            {
                if (reset.GetCustomAttribute<SessionResetAttribute>().Scope != StateScope.Domain)
                {
                    continue;
                }

                foreach (MethodBase called in CalledMethods(reset))
                {
                    if (called.IsSpecialName && called.Name.StartsWith("add_", StringComparison.Ordinal)
                        && called.DeclaringType?.GetEvent(called.Name.Substring(4), AnyStatic | BindingFlags.Instance) != null)
                    {
                        subscribing.Add($"{reset.DeclaringType?.FullName}.{reset.Name} subscribes {called.DeclaringType?.Name}.{called.Name.Substring(4)}");
                    }
                }
            }

            Assert.IsEmpty(subscribing, "Move the subscription to a [RuntimeInitializeOnLoadMethod(AfterAssembliesLoaded)] installer:\n"
                + string.Join("\n", subscribing));
        }

        // A [SessionScoped] or [RoundScoped] member passes SS3D0013 and SS3D0015, so a declaration with no reset behind it
        // would silence the analyzer while nothing ever clears the state.
        [Test]
        public void ScopedMembers_HaveAResetOfTheirScope_InTheirType()
        {
            List<string> unreset = new();
            foreach ((MemberInfo member, StateScope scope) in ScopedMembers())
            {
                Type owner = member.DeclaringType;
                bool resets = owner != null && owner.GetMethods(AnyStatic)
                    .Any(m => m.GetCustomAttribute<SessionResetAttribute>() is { } reset && reset.Scope == scope);
                if (!resets)
                {
                    unreset.Add($"{owner?.FullName}.{member.Name} ({scope})");
                }
            }

            Assert.IsEmpty(unreset, "Add a private static [SessionReset(scope)] method that clears it:\n" + string.Join("\n", unreset));
        }

        private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static IEnumerable<(MemberInfo, StateScope)> ScopedMembers()
        {
            IEnumerable<MemberInfo> session = TypeCache.GetFieldsWithAttribute<SessionScopedAttribute>().Cast<MemberInfo>();
            IEnumerable<MemberInfo> round = TypeCache.GetFieldsWithAttribute<RoundScopedAttribute>().Cast<MemberInfo>();
            foreach (Type type in TypeCache.GetTypesDerivedFrom<object>().Where(t => t.Namespace?.StartsWith("SS3D", StringComparison.Ordinal) == true
                && !(t.Assembly.GetName().Name ?? "").StartsWith("SS3D.Tests", StringComparison.Ordinal)))
            {
                foreach (MemberInfo member in type.GetProperties(AnyStatic | BindingFlags.DeclaredOnly).Cast<MemberInfo>()
                    .Concat(type.GetEvents(AnyStatic | BindingFlags.DeclaredOnly)))
                {
                    if (member.IsDefined(typeof(SessionScopedAttribute), false))
                        yield return (member, StateScope.Session);
                    if (member.IsDefined(typeof(RoundScopedAttribute), false))
                        yield return (member, StateScope.Round);
                }
            }

            foreach (MemberInfo field in session.Where(IsGameMember))
                yield return (field, StateScope.Session);
            foreach (MemberInfo field in round.Where(IsGameMember))
                yield return (field, StateScope.Round);
        }

        private static bool IsGameMember(MemberInfo member) =>
            !(member.DeclaringType?.Assembly.GetName().Name ?? "").StartsWith("SS3D.Tests", StringComparison.Ordinal);

        /// <summary>The methods a method's IL calls (<c>call</c> and <c>callvirt</c>).</summary>
        private static IEnumerable<MethodBase> CalledMethods(MethodInfo method)
        {
            byte[] il = method.GetMethodBody()?.GetILAsByteArray();
            if (il == null)
            {
                yield break;
            }

            for (int i = 0; i + 4 < il.Length; i++)
            {
                if (il[i] != 0x28 && il[i] != 0x6F)
                {
                    continue;
                }

                MethodBase called = null;
                try
                {
                    called = method.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1), method.DeclaringType?.GetGenericArguments(),
                        method.GetGenericArguments());
                }
                catch (ArgumentException)
                {
                    // An operand byte that only looks like a call; skip it.
                }

                if (called != null)
                {
                    yield return called;
                }
            }
        }

        private static IEnumerable<MethodInfo> GameResetMethods() =>
            TypeCache.GetMethodsWithAttribute<SessionResetAttribute>()
                .Where(m => !(m.DeclaringType?.Assembly.GetName().Name ?? "").StartsWith("SS3D.Tests", StringComparison.Ordinal)
                    && m.GetCustomAttribute<SessionResetAttribute>().Scope != StateScope.Domain);
    }
}
