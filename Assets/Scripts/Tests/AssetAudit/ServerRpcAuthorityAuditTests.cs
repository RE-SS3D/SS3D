using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Attributes;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// Guardrail G1 of the tech-debt paydown (Documents/architecture/2026-11_tech-debt-paydown.md, Phase 0).
    /// Every ServerRpc that any client may call (<c>RequireOwnership = false</c>), and every ServerRpc that takes a
    /// position, rotation or object reference from the client, carries <see cref="AuthorityCheckAttribute"/> naming the
    /// check that protects it. Analyzer rule SS3D0002 enforces this at compile time; this test is the second net, by
    /// reflection. <see cref="AuthorityKind.Unchecked"/> is a known hole (TECH_DEBT §1.19) that only Phase 1 items may hold.
    /// FishNet's weaver keeps both attributes on the original method, so reflection sees them.
    /// </summary>
    public sealed class ServerRpcAuthorityAuditTests
    {
        /// <summary>
        /// The only RPCs allowed to be <see cref="AuthorityKind.Unchecked"/> (<c>DeclaringType.Method</c>): the ones Phase 1
        /// fixes. Remove a name when its fix ships. Adding a name here needs the owner's sign-off (testing philosophy rule 7).
        /// </summary>
        private static readonly HashSet<string> Phase1Unchecked = new()
        {
        };

        private static readonly Type[] TrustedArgumentTypes =
        {
            typeof(Vector3), typeof(GridPoint), typeof(Quaternion), typeof(GameObject), typeof(NetworkObject),
        };

        [Test]
        public void Reflection_SeesServerRpcAttributes()
        {
            // If the weaver ever strips the attribute, every other test here would pass vacuously.
            Assert.That(AllServerRpcs().Count(), Is.GreaterThan(50),
                "Reflection found almost no [ServerRpc] methods; the audit must scan source instead.");
        }

        [Test]
        public void Reflection_SeesAuthorityCheckAttributes()
        {
            Assert.That(AllServerRpcs().Count(m => m.IsDefined(typeof(AuthorityCheckAttribute), false)), Is.GreaterThan(50),
                "Reflection found almost no [AuthorityCheck] methods; has the weaver stopped keeping custom attributes?");
        }

        [Test]
        public void EveryAuditedServerRpc_NamesItsCheck()
        {
            List<string> missing = AuditedServerRpcs().Where(m => !m.IsDefined(typeof(AuthorityCheckAttribute), false))
                .Select(Key).Distinct().OrderBy(k => k).ToList();
            Assert.That(missing, Is.Empty,
                "These ServerRpcs take a client position, rotation or object, or allow any caller, but name no check. "
                + "Add the server-side check, then mark the RPC [AuthorityCheck(AuthorityKind.…)]:\n  "
                + string.Join("\n  ", missing));
        }

        [Test]
        public void AuthorityCheck_IsOnlyOnAuditedServerRpcs()
        {
            HashSet<MethodInfo> audited = new(AuditedServerRpcs());
            List<string> stray = AllSS3DMethods().Where(m => m.IsDefined(typeof(AuthorityCheckAttribute), false) && !audited.Contains(m))
                .Select(Key).OrderBy(k => k).ToList();
            Assert.That(stray, Is.Empty,
                "[AuthorityCheck] is on methods that are not open ServerRpcs; remove it:\n  " + string.Join("\n  ", stray));
        }

        [Test]
        public void UncheckedEntries_AreOnlyPhase1Items()
        {
            Dictionary<string, AuthorityKind> kinds = AuditedServerRpcs()
                .Select(m => (Key: Key(m), Attribute: m.GetCustomAttribute<AuthorityCheckAttribute>(false)))
                .Where(p => p.Attribute != null)
                .GroupBy(p => p.Key)
                .ToDictionary(g => g.Key, g => g.First().Attribute.Kind);

            List<string> unexpected = kinds.Where(p => p.Value == AuthorityKind.Unchecked && !Phase1Unchecked.Contains(p.Key))
                .Select(p => p.Key).OrderBy(k => k).ToList();
            Assert.That(unexpected, Is.Empty,
                "Only the RPCs Phase 1 fixes may be Unchecked; add a server-side check instead:\n  " + string.Join("\n  ", unexpected));

            List<string> fixedButListed = Phase1Unchecked.Where(k => !kinds.TryGetValue(k, out AuthorityKind kind) || kind != AuthorityKind.Unchecked)
                .OrderBy(k => k).ToList();
            Assert.That(fixedButListed, Is.Empty,
                "These RPCs are no longer Unchecked; remove them from Phase1Unchecked:\n  " + string.Join("\n  ", fixedButListed));
        }

        private static string Key(MethodInfo method) => method.DeclaringType.Name + "." + method.Name;

        private static IEnumerable<MethodInfo> AuditedServerRpcs()
        {
            foreach (MethodInfo method in AllServerRpcs())
            {
                ServerRpcAttribute attribute = method.GetCustomAttribute<ServerRpcAttribute>(false);
                if (!attribute.RequireOwnership || method.GetParameters().Any(p => TakesTrustedArgument(p.ParameterType)))
                {
                    yield return method;
                }
            }
        }

        private static bool TakesTrustedArgument(Type type)
        {
            if (type.IsArray)
            {
                type = type.GetElementType();
            }

            return TrustedArgumentTypes.Contains(type) || typeof(NetworkBehaviour).IsAssignableFrom(type);
        }

        private static IEnumerable<MethodInfo> AllServerRpcs() =>
            AllSS3DMethods().Where(m => m.IsDefined(typeof(ServerRpcAttribute), false));

        private static IEnumerable<MethodInfo> AllSS3DMethods()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = assembly.GetName().Name;
                if (!name.StartsWith("SS3D", StringComparison.Ordinal) || name.StartsWith("SS3D.Tests", StringComparison.Ordinal))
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
                    types = e.Types.Where(t => t != null).ToArray();
                }

                foreach (Type type in types)
                {
                    foreach (MethodInfo method in type.GetMethods(flags))
                    {
                        yield return method;
                    }
                }
            }
        }
    }
}
