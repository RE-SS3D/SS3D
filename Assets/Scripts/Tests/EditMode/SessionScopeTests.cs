using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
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

        // The leak scenarios see a scratch buffer only when something in their own run filled it, so 17 of them failed the
        // full nightly and passed alone (2026-12-21). This fills every declared one, then resets.
        [Test]
        public void ARoundReset_EmptiesEveryDeclaredBuffer_OfSceneObjects()
        {
            List<string> filled = new();
            List<(string Name, IEnumerable Buffer)> buffers = new();
            foreach (FieldInfo field in TypeCache.GetFieldsWithAttribute<RoundScopedAttribute>())
            {
                // An uninitialized instance stands in for a destroyed object: not null, and equal to null.
                if (!field.IsStatic || !IsGameMember(field) || field.GetValue(null) is not IList buffer
                    || SceneObjectType(ElementType(field.FieldType)) is not { } type)
                {
                    continue;
                }

                object stale = FormatterServices.GetUninitializedObject(type);
                if (field.FieldType.IsArray)
                {
                    buffer[0] = stale;
                }
                else
                {
                    buffer.Add(stale);
                }

                string name = $"{field.DeclaringType?.FullName}.{field.Name}";
                filled.Add(name);
                buffers.Add((name, buffer));
            }

            SessionScope.EndRound();

            Assert.That(filled, Has.Some.EndsWith("ItemDragPull.Nearby").And.Some.EndsWith("Pinpointer.Disks"), "arrays and lists are both filled");
            List<string> held = buffers.Where(b => b.Buffer.Cast<object>().Any(entry => entry is not null)).Select(b => b.Name).ToList();
            Assert.IsEmpty(held, "Still held after a round reset; clear them in the type's [SessionReset(StateScope.Round)] method:\n"
                + string.Join("\n", held));
        }

        // SS3D0015 leaves arrays out (a fixed-size buffer doesn't grow), but one of colliders still holds a round's objects.
        [Test]
        public void EveryStaticArray_OfSceneObjects_DeclaresAScope_InGameCode()
        {
            const BindingFlags statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            List<string> undeclared = new();
            foreach (FieldInfo field in GameTypes().SelectMany(type => type.GetFields(statics)))
            {
                if (field.FieldType.IsArray && typeof(UnityEngine.Component).IsAssignableFrom(field.FieldType.GetElementType())
                    && !field.IsDefined(typeof(RoundScopedAttribute)) && !field.IsDefined(typeof(SessionScopedAttribute))
                    && !field.IsDefined(typeof(ProcessScopedAttribute)))
                {
                    undeclared.Add($"{field.DeclaringType?.FullName}.{field.Name}");
                }
            }

            Assert.IsEmpty(undeclared, "A static array of scene objects keeps the last round's alive: add [RoundScoped] and clear it in a "
                + "[SessionReset(StateScope.Round)] method:\n" + string.Join("\n", undeclared));
        }

        private static Type ElementType(Type collection) =>
            collection.IsArray ? collection.GetElementType() : collection.IsGenericType ? collection.GetGenericArguments()[0] : null;

        /// <summary>A concrete Unity object type an element of <paramref name="element"/> can be, or null.</summary>
        private static Type SceneObjectType(Type element)
        {
            if (element == null || element.IsValueType || element.IsSealed && !typeof(UnityEngine.Object).IsAssignableFrom(element))
            {
                return null;
            }

            return TypeCache.GetTypesDerivedFrom(element).Prepend(element)
                .FirstOrDefault(type => typeof(UnityEngine.Object).IsAssignableFrom(type) && !type.IsAbstract && !type.ContainsGenericParameters);
        }

        // A Domain reset runs only on the editor's Play Mode entry, never in a build, so anything but clearing there is
        // missing from builds: BloodSplats subscribed its handlers in one (found in review). Setup goes in an
        // AfterAssembliesLoaded installer. Follows calls into the reset's own type, so a helper can't hide it.
        [Test]
        public void DomainResets_OnlyClear()
        {
            List<string> setUp = new();
            foreach (MethodInfo reset in TypeCache.GetMethodsWithAttribute<SessionResetAttribute>())
            {
                if (reset.GetCustomAttribute<SessionResetAttribute>().Scope != StateScope.Domain || !IsGameMember(reset))
                {
                    continue;
                }

                foreach (string what in SetupIn(reset, reset.DeclaringType, new HashSet<MethodBase>()))
                {
                    setUp.Add($"{reset.DeclaringType?.FullName}.{reset.Name} {what}");
                }
            }

            Assert.IsEmpty(setUp, "A Domain reset only clears; move setup to a [RuntimeInitializeOnLoadMethod(AfterAssembliesLoaded)] "
                + "installer:\n" + string.Join("\n", setUp));
        }

        private static readonly HashSet<string> Filling = new(StringComparer.Ordinal)
        {
            "Add", "TryAdd", "AddRange", "Insert", "Enqueue", "Push", "Register", "Subscribe", "Instantiate", "AddComponent",
        };

        /// <summary>What <paramref name="method"/> (and the methods of <paramref name="owner"/> it calls) sets up.</summary>
        private static IEnumerable<string> SetupIn(MethodBase method, Type owner, HashSet<MethodBase> seen)
        {
            if (!seen.Add(method))
            {
                yield break;
            }

            List<(OpCode Op, MethodBase Target)> calls = Calls(method).ToList();
            for (int k = 0; k < calls.Count; k++)
            {
                (OpCode op, MethodBase target) = calls[k];
                if (target == null)
                {
                    continue;
                }

                string name = $"{target.DeclaringType?.Name}.{target.Name}";
                if (op == OpCodes.Ldftn || op == OpCodes.Ldvirtftn)
                {
                    // `x -= Handler` builds the delegate to unsubscribe it: ldftn, the delegate's constructor, then remove_.
                    if (!IsUnsubscribe(calls, k))
                    {
                        yield return $"creates a delegate to {name}";
                    }
                }
                else if (op == OpCodes.Newobj && typeof(UnityEngine.Object).IsAssignableFrom(target.DeclaringType))
                {
                    yield return $"creates a {target.DeclaringType?.Name}";
                }
                else if (target.IsSpecialName && target.Name.StartsWith("add_", StringComparison.Ordinal))
                {
                    yield return $"subscribes {name.Replace("add_", "")}";
                }
                else if (target.DeclaringType == typeof(Delegate) && target.Name == nameof(Delegate.Combine))
                {
                    yield return "combines a delegate";
                }
                else if (Filling.Contains(target.Name))
                {
                    yield return $"calls {name}";
                }
                else if (target.DeclaringType == owner || target.DeclaringType?.DeclaringType == owner)
                {
                    foreach (string inner in SetupIn(target, owner, seen))
                    {
                        yield return inner;
                    }
                }
            }
        }

        private static bool IsUnsubscribe(List<(OpCode Op, MethodBase Target)> calls, int ldftn)
        {
            int next = ldftn + 1;
            if (next < calls.Count && calls[next].Op == OpCodes.Newobj && typeof(Delegate).IsAssignableFrom(calls[next].Target?.DeclaringType))
            {
                next++;
            }

            MethodBase then = next < calls.Count ? calls[next].Target : null;
            return then != null && (then.Name.StartsWith("remove_", StringComparison.Ordinal)
                || (then.DeclaringType == typeof(Delegate) && then.Name == nameof(Delegate.Remove)));
        }

        private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(f => (OpCode)f.GetValue(null))
            .ToDictionary(op => op.Value);

        /// <summary>The method-token instructions of <paramref name="method"/>'s IL.</summary>
        private static IEnumerable<(OpCode, MethodBase)> Calls(MethodBase method) =>
            Instructions(method).Where(i => i.Member is MethodBase).Select(i => (i.Op, (MethodBase)i.Member));

        /// <summary>
        /// <paramref name="method"/>'s IL, walked instruction by instruction: each opcode with its resolved method, field or
        /// type token (null when it has none or it can't be resolved) and its string literal.
        /// </summary>
        private static IEnumerable<(OpCode Op, MemberInfo Member, string Literal)> Instructions(MethodBase method)
        {
            byte[] il;
            try
            {
                il = method.GetMethodBody()?.GetILAsByteArray();
            }
            catch (Exception e) when (e is InvalidOperationException or NotSupportedException or BadImageFormatException)
            {
                yield break;
            }

            if (il == null)
            {
                yield break;
            }

            Type[] typeArgs = method.DeclaringType?.IsGenericType == true ? method.DeclaringType.GetGenericArguments() : null;
            Type[] methodArgs = method.IsGenericMethod ? method.GetGenericArguments() : null;
            int i = 0;
            while (i < il.Length)
            {
                short value = il[i] == 0xFE ? (short)(0xFE00 | il[i + 1]) : il[i];
                i += il[i] == 0xFE ? 2 : 1;
                if (!OpCodesByValue.TryGetValue(value, out OpCode op))
                {
                    yield break;
                }

                int size = op.OperandType switch
                {
                    OperandType.InlineNone => 0,
                    OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                    OperandType.InlineVar => 2,
                    OperandType.InlineI8 or OperandType.InlineR => 8,
                    OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, i),
                    _ => 4,
                };

                MemberInfo member = null;
                string literal = null;
                try
                {
                    int token = size == 4 ? BitConverter.ToInt32(il, i) : 0;
                    switch (op.OperandType)
                    {
                        case OperandType.InlineMethod:
                            member = method.Module.ResolveMethod(token, typeArgs, methodArgs);
                            break;
                        case OperandType.InlineField:
                            member = method.Module.ResolveField(token, typeArgs, methodArgs);
                            break;
                        case OperandType.InlineType:
                        case OperandType.InlineTok:
                            member = method.Module.ResolveMember(token, typeArgs, methodArgs);
                            break;
                        case OperandType.InlineString:
                            literal = method.Module.ResolveString(token);
                            break;
                    }
                }
                catch (ArgumentException)
                {
                    // A generic context this can't rebuild; nothing to report for it.
                }

                yield return (op, member, literal);
                i += size;
            }
        }

        // A Session or Round reset also runs when a session begins, so one that clears what startup set up (an installer's
        // handler, a process-wide service's subscription from its OnAwake) leaves every session without it, and no leak
        // check notices: PipeFaultSync.PipeRuptured was [SessionScoped] while its one subscriber lived for the process.
        [Test]
        public void SessionAndRoundResets_LeaveProcessSetupAlone()
        {
            Dictionary<FieldInfo, string> cleared = new();
            foreach (MethodInfo reset in TypeCache.GetMethodsWithAttribute<SessionResetAttribute>())
            {
                if (reset.GetCustomAttribute<SessionResetAttribute>().Scope == StateScope.Domain || !IsGameMember(reset))
                {
                    continue;
                }

                foreach (FieldInfo field in StaticFieldsIn(reset, reset.DeclaringType, Clears, new HashSet<MethodBase>()))
                {
                    cleared.TryAdd(field, $"{reset.DeclaringType?.Name}.{reset.Name}");
                }
            }

            List<string> conflicts = new();
            foreach ((MethodBase setup, string kind, bool followCalls) in ProcessSetupMethods())
            {
                // A service's OnAwake may call into per-session binding (the HUD binding its player), so only its own
                // statements count as process setup; an installer or static constructor is setup all the way down.
                HashSet<MethodBase> seen = followCalls ? new HashSet<MethodBase>() : null;
                foreach (FieldInfo field in StaticFieldsIn(setup, setup.DeclaringType, Fills, seen))
                {
                    if (cleared.TryGetValue(field, out string reset))
                    {
                        conflicts.Add($"{field.DeclaringType?.Name}.{field.Name}: set up by {setup.DeclaringType?.Name}.{setup.Name} "
                            + $"({kind}), cleared by {reset}");
                    }
                }
            }

            Assert.IsEmpty(conflicts.Distinct(), "A Session or Round reset clears what lives for the process: declare it "
                + "[ProcessScoped(reason)] and drop the reset, or set it up per session:\n" + string.Join("\n", conflicts.Distinct()));
        }

        private static readonly HashSet<string> Clearing = new(StringComparer.Ordinal) { "Clear", "Remove", "RemoveWhere", "RemoveAll" };

        // A static field set to null or emptied.
        private static bool Clears(List<(OpCode Op, MemberInfo Member, string Literal)> il, int k) =>
            il[k].Op == OpCodes.Stsfld && k > 0 && il[k - 1].Op == OpCodes.Ldnull
            || il[k].Op == OpCodes.Ldsfld && NextCall(il, k) is { } call && Clearing.Contains(call.Name);

        // A static field assigned, subscribed to or filled. Storing null or a newly constructed object (a field
        // initializer's `new()`, `new(comparer)` or `new T[n]`) only initializes it; a collection initializer's Add calls fill it.
        private static bool Fills(List<(OpCode Op, MemberInfo Member, string Literal)> il, int k) =>
            il[k].Op == OpCodes.Stsfld && k > 0 && il[k - 1].Op != OpCodes.Ldnull
                && il[k - 1].Op != OpCodes.Newobj && il[k - 1].Op != OpCodes.Newarr
            || il[k].Op == OpCodes.Ldsfld && NextCall(il, k) is { } call && Filling.Contains(call.Name);

        private static MethodBase NextCall(List<(OpCode Op, MemberInfo Member, string Literal)> il, int k)
        {
            for (int n = k + 1; n < il.Count && n <= k + 4; n++)
            {
                if (il[n].Member is MethodBase call && (il[n].Op == OpCodes.Call || il[n].Op == OpCodes.Callvirt))
                {
                    return call;
                }
            }

            return null;
        }

        /// <summary>
        /// The static fields <paramref name="method"/> (and the methods of <paramref name="owner"/> it calls) clears or fills,
        /// per <paramref name="matches"/>; an event's add_ counts as filling its backing field. With <paramref name="seen"/>
        /// null, only the method's own instructions.
        /// </summary>
        private static IEnumerable<FieldInfo> StaticFieldsIn(MethodBase method, Type owner,
            Func<List<(OpCode Op, MemberInfo Member, string Literal)>, int, bool> matches, HashSet<MethodBase> seen)
        {
            if (seen != null && !seen.Add(method))
            {
                yield break;
            }

            List<(OpCode Op, MemberInfo Member, string Literal)> il = Instructions(method).ToList();
            for (int k = 0; k < il.Count; k++)
            {
                if (il[k].Member is FieldInfo { IsStatic: true } field && matches(il, k))
                {
                    yield return field;
                }
                else if (il[k].Member is MethodBase { IsSpecialName: true } accessor && accessor.DeclaringType != null
                    && matches == Fills && accessor.Name.StartsWith("add_", StringComparison.Ordinal)
                    && accessor.DeclaringType.GetField(accessor.Name.Substring(4), AnyStatic) is { } backing)
                {
                    yield return backing;
                }
                else if (seen != null && il[k].Member is MethodBase callee
                    && (callee.DeclaringType == owner || callee.DeclaringType?.DeclaringType == owner) && callee != method)
                {
                    foreach (FieldInfo inner in StaticFieldsIn(callee, owner, matches, seen))
                    {
                        yield return inner;
                    }
                }
            }
        }

        /// <summary>
        /// The code that runs once per process: installers, static constructors, and the lifecycle methods of process-wide
        /// services (what <c>SystemsBootstrap.EnsureProcessWideServices</c> creates, and every type kept with
        /// <c>SessionScope.KeepAcrossScenes</c>).
        /// </summary>
        private static IEnumerable<(MethodBase, string, bool)> ProcessSetupMethods()
        {
            foreach (MethodInfo installer in TypeCache.GetMethodsWithAttribute<UnityEngine.RuntimeInitializeOnLoadMethodAttribute>())
            {
                if (IsGameMember(installer))
                    yield return (installer, "installer", true);
            }

            List<Type> game = GameTypes().ToList();
            foreach (Type type in game)
            {
                if (type.TypeInitializer is { } staticConstructor)
                    yield return (staticConstructor, "static constructor", true);
            }

            foreach (Type service in ProcessWideTypes(game))
            {
                foreach (MethodInfo lifecycle in service.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
                    | BindingFlags.DeclaredOnly))
                {
                    if (lifecycle.Name is "Awake" or "OnAwake" or "Start" or "OnStart" or "OnEnable" or "OnEnabled")
                        yield return (lifecycle, "process-wide " + lifecycle.Name, false);
                }
            }
        }

        private static HashSet<Type> ProcessWideTypes(List<Type> game)
        {
            HashSet<Type> types = new();
            Type bootstrap = game.FirstOrDefault(t => t.Name == "SystemsBootstrap");
            MethodInfo ensure = bootstrap?.GetMethod("EnsureProcessWideServices", AnyStatic);
            Assert.IsNotNull(ensure, "SystemsBootstrap.EnsureProcessWideServices, the list of process-wide services");
            foreach ((OpCode _, MemberInfo member, string literal) in Instructions(ensure))
            {
                if (member is MethodInfo { IsGenericMethod: true } generic && generic.Name.StartsWith("Ensure", StringComparison.Ordinal))
                    types.UnionWith(generic.GetGenericArguments());
                else if (member is MethodBase called && called.DeclaringType != bootstrap && called.DeclaringType != null && IsGameMember(called))
                    types.Add(called.DeclaringType);
                else if (member is FieldInfo { IsLiteral: true } named && named.GetRawConstantValue() is string typeName && Type.GetType(typeName) is { } byName)
                    types.Add(byName);
                else if (literal != null && Type.GetType(literal) is { } literalType)
                    types.Add(literalType);
            }

            // Hosts that keep themselves: KeepAcrossScenes(target, typeof(Owner)) loads the owner's token just before the call.
            foreach (Type type in game)
            {
                foreach (MethodBase method in type.GetMethods(AnyStatic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Cast<MethodBase>().Concat(type.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)))
                {
                    if (method.IsAbstract)
                        continue;

                    Type lastToken = null;
                    foreach ((OpCode op, MemberInfo member, string _) in Instructions(method))
                    {
                        if (op == OpCodes.Ldtoken && member is Type token)
                            lastToken = token;
                        else if (member is MethodBase { Name: "KeepAcrossScenes" } && lastToken != null)
                            types.Add(lastToken);
                    }
                }
            }

            return types;
        }

        private static IEnumerable<Type> GameTypes()
        {
            foreach (System.Reflection.Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = assembly.GetName().Name;
                if (!name.StartsWith("SS3D", StringComparison.Ordinal) || name.StartsWith("SS3D.Tests", StringComparison.Ordinal)
                    || name.Contains("Analyzers") || name.Contains("Editor"))
                    continue;

                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    types = e.Types.Where(t => t != null).ToArray();
                }

                foreach (Type type in types)
                {
                    if (!type.ContainsGenericParameters)
                        yield return type;
                }
            }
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

        private static IEnumerable<MethodInfo> GameResetMethods() =>
            TypeCache.GetMethodsWithAttribute<SessionResetAttribute>()
                .Where(m => !(m.DeclaringType?.Assembly.GetName().Name ?? "").StartsWith("SS3D.Tests", StringComparison.Ordinal)
                    && m.GetCustomAttribute<SessionResetAttribute>().Scope != StateScope.Domain);
    }
}
