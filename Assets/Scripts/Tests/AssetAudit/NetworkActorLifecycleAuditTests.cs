using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core.Behaviours;
using UnityEditor;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// <see cref="NetworkActor"/> owns the Unity messages (<c>Awake</c>, <c>Start</c>, <c>OnEnable</c>, <c>OnDisable</c>,
    /// <c>OnDestroy</c>) and forwards them to <c>OnAwake</c>, <c>OnStart</c> and the rest. Unity calls a message on the
    /// most derived type that declares it, so a subclass that declares its own <c>Awake</c> silently skips
    /// <c>NetworkActor.Awake</c> and every <c>OnAwake</c> in the chain. Since FishNet 4, <c>OnAwake</c> is where SyncVar
    /// hooks subscribe, so a hidden <c>Awake</c> leaves remote clients with stale state (the wall connectors in PR #1610).
    /// </summary>
    public sealed class NetworkActorLifecycleAuditTests
    {
        /// <summary>
        /// FishNet's codegen gives every NetworkBehaviour a public virtual <c>Awake</c>, so reflection can't see a
        /// hand-written one by name. It moves a hand-written body into this method and then, unlike its own
        /// generated <c>Awake</c>, does not call <c>base.Awake()</c>.
        /// </summary>
        private const string AwakeUserLogicPrefix = "Awake_UserLogic_";

        // Codegen leaves these alone, so a declaration on the subclass is the hand-written one.
        private static readonly string[] OtherUnityMessages = { "Start", "OnEnable", "OnDisable", "OnDestroy" };

        private const BindingFlags DeclaredInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        [Test]
        public void Reflection_SeesNetworkActorSubclasses()
        {
            // If the scan finds nothing, the next test passes vacuously.
            Assert.That(TypeCache.GetTypesDerivedFrom<NetworkActor>().Count, Is.GreaterThan(50));
        }

        [Test]
        public void Reflection_SeesCodegenAwakeUserLogic()
        {
            // NetworkActor's own Awake is hand-written; if codegen renames the copy, the audit below would pass vacuously.
            Assert.That(HasHandWrittenAwake(typeof(NetworkActor)), Is.True,
                "FishNet codegen no longer copies a hand-written Awake into " + AwakeUserLogicPrefix + "…; update this audit.");
        }

        [Test]
        public void NoNetworkActorSubclass_DeclaresAUnityMessage()
        {
            List<string> hiding = new();
            foreach (Type type in TypeCache.GetTypesDerivedFrom<NetworkActor>())
            {
                if (HasHandWrittenAwake(type))
                {
                    hiding.Add(type.FullName + ".Awake");
                }

                foreach (string message in OtherUnityMessages)
                {
                    if (type.GetMethod(message, DeclaredInstance, null, Type.EmptyTypes, null) != null)
                    {
                        hiding.Add(type.FullName + "." + message);
                    }
                }
            }

            Assert.That(hiding.OrderBy(h => h), Is.Empty,
                "These NetworkActor subclasses declare a Unity message, which hides NetworkActor's and skips OnAwake/OnStart/"
                + "OnEnabled/OnDisabled/OnDestroyed (and the SyncVar hooks subscribed there). Override the On… method instead:\n  "
                + string.Join("\n  ", hiding.OrderBy(h => h)));
        }

        private static bool HasHandWrittenAwake(Type type) =>
            type.GetMethods(DeclaredInstance).Any(m => m.Name.StartsWith(AwakeUserLogicPrefix, StringComparison.Ordinal));
    }
}
