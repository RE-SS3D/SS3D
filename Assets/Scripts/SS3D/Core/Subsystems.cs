#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using JetBrains.Annotations;
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using SS3D.Logging;
using SS3D.Core.Behaviours;

namespace SS3D.Core
{
    /// <summary>
    /// System locator class used to get game subsystems.
    /// Uses generics and then making cache of said subsystems.
    /// </summary>
    public static class SubSystems
    {
        /// <summary>
        /// A dictionary containing all the objects that registered themselves.
        /// </summary>
        private static readonly Dictionary<Type, ISubSystem> RegisteredSubsystems = new();

        /// <summary>
        /// True once the application has started quitting. During teardown, GameObjects are destroyed in
        /// an arbitrary order, so a subsystem being unavailable to a late OnDestroy callback is expected
        /// rather than an error worth logging.
        /// </summary>
        private static bool IsQuitting;

        /// <summary>
        /// When true, missing <see cref="Get{T}"/> lookups stay silent (WaitingForServer / offline Empty
        /// after Boot unload — same class as teardown).
        /// </summary>
        private static bool SuppressMissingErrors;

        /// <summary>How long a wait may stay pending before the editor and development builds warn about it (E-25).</summary>
        private const float SlowWaitSeconds = 30f;

        /// <summary>
        /// Waits for a subsystem that hasn't registered yet (<see cref="WhenRegistered{T}"/>, <see cref="WaitForRegistered{T}"/>).
        /// A wait belongs to the session it was made in: the session's end cancels it.
        /// </summary>
        [SS3D.Attributes.SessionScoped]
        private static readonly List<PendingWait> Waits = new();

        /// <summary>Types already warned about as slow, so each warns once per process (E-25).</summary>
        [SS3D.Attributes.ProcessScoped("one slow-wait warning per subsystem type per process")]
        private static readonly HashSet<Type> WarnedSlow = new();

        static SubSystems()
        {
            UnityEngine.Application.quitting += () => IsQuitting = true;
        }

        /// <summary>
        /// Entering Play Mode without a domain reload (the MCP / Test Runner path) keeps statics: without this reset a
        /// previous session's quit flag made every <see cref="Get{T}"/> return null, and its instances lingered.
        /// </summary>
        [SS3D.Attributes.SessionReset(SS3D.Attributes.StateScope.Domain)]
        private static int ResetForNewSession()
        {
            IsQuitting = false;
            SuppressMissingErrors = false;
            RegisteredSubsystems.Clear();
            WarnedSlow.Clear();
            return 0;
        }

        /// <summary>The session ended (or a new one began): cancel the waits made in it.</summary>
        [SS3D.Attributes.SessionReset(SS3D.Attributes.StateScope.Session, SS3D.Attributes.ResetExpect.Clears)]
        private static int CancelWaits()
        {
            PendingWait[] pending = Waits.ToArray();
            foreach (PendingWait wait in pending)
            {
                wait.Cancel();
            }

            return pending.Length;
        }

        /// <summary>
        /// Calls <paramref name="onRegistered"/> once with the <typeparamref name="T"/> subsystem: now if it's registered,
        /// else when it registers. Nothing is called if <paramref name="owner"/> is destroyed or the session ends first.
        /// The callback runs inside <see cref="Register"/>, before the rest of the registrant's <c>OnAwake</c>: read only
        /// what it sets before registering. Waits for registration only; world phases are
        /// <c>WorldReadinessSubSystem.WaitUntilAsync</c>.
        /// </summary>
        public static void WhenRegistered<T>([NotNull] UnityEngine.MonoBehaviour owner, [NotNull] Action<T> onRegistered)
            where T : class, ISubSystem =>
            WhenRegistered(owner.destroyCancellationToken, onRegistered);

        /// <summary><see cref="WhenRegistered{T}(UnityEngine.MonoBehaviour, Action{T})"/>, cancelled by a token instead of an owner.</summary>
        public static void WhenRegistered<T>(CancellationToken cancellation, [NotNull] Action<T> onRegistered) where T : class, ISubSystem
        {
            if (TryGet(out T registered))
            {
                onRegistered(registered);
                return;
            }

            if (!cancellation.IsCancellationRequested)
            {
                Wait(typeof(T), subsystem => onRegistered((T)subsystem), null, cancellation);
            }
        }

        /// <summary>
        /// The <typeparamref name="T"/> subsystem once it has registered: at once if it already has. Cancelled by
        /// <paramref name="cancellation"/> or the session's end. A synchronous continuation runs inside
        /// <see cref="Register"/>, before the rest of the registrant's <c>OnAwake</c>. Waits for registration only; world phases are
        /// <c>WorldReadinessSubSystem.WaitUntilAsync</c>.
        /// </summary>
        public static UniTask<T> WaitForRegistered<T>(CancellationToken cancellation) where T : class, ISubSystem
        {
            if (TryGet(out T registered))
            {
                return UniTask.FromResult(registered);
            }

            if (cancellation.IsCancellationRequested)
            {
                return UniTask.FromCanceled<T>(cancellation);
            }

            UniTaskCompletionSource<T> source = new();
            Wait(typeof(T), subsystem => source.TrySetResult((T)subsystem), () => source.TrySetCanceled(cancellation), cancellation);
            return source.Task;
        }

        /// <summary>Waits not yet answered or cancelled.</summary>
        public static int PendingWaitCount => Waits.Count;

        private static void Wait(Type type, Action<ISubSystem> deliver, Action cancelled, CancellationToken cancellation)
        {
            PendingWait wait = new(type, deliver, cancelled);
            Waits.Add(wait);
            if (cancellation.CanBeCanceled)
            {
                wait.Registration = cancellation.Register(wait.Cancel);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!WarnedSlow.Contains(type))
            {
                WarnIfStillWaiting(type).Forget();
            }
#endif
        }

        private static async UniTaskVoid WarnIfStillWaiting(Type type)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(SlowWaitSeconds), ignoreTimeScale: true);
            if (Waits.Exists(wait => wait.Type == type) && WarnedSlow.Add(type))
            {
                Log.Warning(typeof(SubSystems), "Still waiting for {type} to register after {seconds} s; is it built on this peer?",
                    Logs.Important, type.Name, SlowWaitSeconds);
            }
        }

        /// <summary>Answers the waits for <paramref name="subSystem"/>'s type, each once.</summary>
        private static void DeliverWaits(ISubSystem subSystem)
        {
            Type type = subSystem.GetType();
            if (!Waits.Exists(wait => wait.Type == type))
            {
                return;
            }

            List<PendingWait> due = Waits.FindAll(wait => wait.Type == type);
            Waits.RemoveAll(wait => wait.Type == type);
            foreach (PendingWait wait in due)
            {
                wait.Registration.Dispose();
                try
                {
                    wait.Deliver(subSystem);
                }
                catch (Exception exception)
                {
                    Log.Error(typeof(SubSystems), exception, "A wait for {type} threw when it registered", Logs.Important, type.Name);
                }
            }
        }

        private sealed class PendingWait
        {
            private readonly Action _cancelled;

            public PendingWait(Type type, Action<ISubSystem> deliver, Action cancelled)
            {
                Type = type;
                Deliver = deliver;
                _cancelled = cancelled;
            }

            public Type Type { get; }

            public Action<ISubSystem> Deliver { get; }

            public CancellationTokenRegistration Registration { get; set; }

            public void Cancel()
            {
                if (!Waits.Remove(this))
                {
                    return;
                }

                Registration.Dispose();
                _cancelled?.Invoke();
            }
        }

        /// <summary>
        /// Suppresses missing-subsystem Errors while disconnected / waiting to reconnect.
        /// </summary>
        public static void SetSuppressMissingErrors(bool suppress) => SuppressMissingErrors = suppress;

        /// <summary>
        /// Tries to get a subsystem at runtime, make sure there's no duplicates of said subsystem before using.
        /// </summary>
        /// <typeparam name="T">The Type of object you want to get.</typeparam>
        /// <returns>If the subsystem is found or not</returns>
        public static bool TryGet<T>([CanBeNull] out T subsystem) where T : class, ISubSystem
        {
            subsystem = TryGetLive(typeof(T), out ISubSystem match) ? match as T : null;
            return subsystem != null;
        }

        /// <summary>
        /// <see cref="TryGet{T}"/> as an expression: the subsystem, or null with no error and no scene scan. Use it where a
        /// miss is expected (<c>SubSystems.GetOrNull&lt;T&gt;()?.Method()</c>); <see cref="Get{T}"/> logs an error on a miss.
        /// </summary>
        [CanBeNull]
        public static T GetOrNull<T>() where T : class, ISubSystem => TryGet(out T subsystem) ? subsystem : null;

        /// <summary>The registered instance for <paramref name="type"/>; a destroyed Unity object counts as missing and is dropped.</summary>
        private static bool TryGetLive(Type type, out ISubSystem match)
        {
            if (!RegisteredSubsystems.TryGetValue(type, out match))
            {
                return false;
            }

            if (match is UnityEngine.Object unityObject && unityObject == null)
            {
                RegisteredSubsystems.Remove(type);
                match = null;
                return false;
            }

            return true;
        }

        /// <summary>
        /// Gets any system at runtime, make sure there's no duplicates of said system before using.
        /// Prefer <see cref="TryGet{T}"/>. FindObject fallback is legacy (TECH_DEBT §1.12) and skipped
        /// while quitting or waiting-for-server.
        /// </summary>
        /// <typeparam name="T">The Type of object you want to get.</typeparam>
        /// <returns>The found subsystem</returns>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0003:Don't search the scene for objects", Justification = "Fallback for a subsystem that hasn't registered; logs a warning on every hit and goes once none are logged (TECH_DEBT 1.12).")]
        public static T Get<T>() where T : class, ISubSystem
        {
            if (TryGetLive(typeof(T), out ISubSystem match))
            {
                return match as T;
            }

            if (IsQuitting || SuppressMissingErrors)
            {
                return null;
            }

            UnityEngine.Object subsystem = UnityEngine.Object.FindObjectOfType(typeof(T), true);

            if (subsystem != null)
            {
                // Tech-debt P6.4: this scan goes once nothing hits it. A hit means T didn't register itself in time.
                Log.Warning(typeof(SubSystems), "SubSystems.Get<{type}> fell back to a scene scan; it should register itself", Logs.Important, typeof(T).Name);
                Register(subsystem as T);
                return subsystem as T;
            }

            string message = $"Couldn't find subsystem of {typeof(T).Name} in the scene";

            // ReSharper disable once Unity.PerformanceCriticalCodeInvocation
            Log.Error(typeof(SubSystems), message, Logs.Important);

            return null;
        }

        /// <summary>
        /// Registers a subsystem in the dictionary so we don't have to use find object of type.
        /// </summary>
        /// <param name="subSystem">The subsystem to register and be stored.</param>
        public static void Register([NotNull] ISubSystem subSystem)
        {
            Type type = subSystem.GetType();

            // A previously registered instance that was destroyed without calling Unregister() (e.g. an
            // exception skipped cleanup) must not permanently block re-registration of a fresh instance.
            if (!RegisteredSubsystems.TryGetValue(type, out ISubSystem existing) || existing is UnityEngine.Object existingObject && existingObject == null)
            {
                Log.Debug(typeof(SubSystems), "Registering subsystem {subSystemType}", Logs.Generic, subSystem.GetType().Name);
                RegisteredSubsystems[type] = subSystem;
                DeliverWaits(subSystem);
            }
        }

        /// <summary>
        /// Unregister the subsystem from the dictionary. 
        /// </summary>
        /// <param name="subSystem">The subsystem to unregister.</param>
        public static void Unregister([NotNull] ISubSystem subSystem)
        {
            // Only the registered instance may unregister: a destroyed duplicate (a content-prefab copy next to the
            // bootstrap one) must not evict the live subsystem.
            Type type = subSystem.GetType();
            if (!RegisteredSubsystems.TryGetValue(type, out ISubSystem registered) || !ReferenceEquals(registered, subSystem))
            {
                return;
            }

            Log.Debug(typeof(SubSystems), "Unregistering subsystem {subSystemType}", Logs.Generic, type.Name);
            RegisteredSubsystems.Remove(type);
        }
    }
}
