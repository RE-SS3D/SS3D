using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using SS3D.Logging;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using ThreadPriority = System.Threading.ThreadPriority;

namespace SS3D.Systems.Bootstrap
{
    /// <summary>
    /// Compiles the game's code on a background thread while the game starts. Mono otherwise compiles each method the first
    /// time it runs, in the middle of play: a round's first explosion stopped for about 80 ms over 850 methods.
    /// Players only; the Editor would do it again on every Play.
    /// </summary>
    public static class CodeWarmup
    {
        private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public
            | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

#if ENABLE_MONO && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin()
        {
            new Thread(Run) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Code Warmup" }.Start();
        }
#endif

        private static void Run()
        {
            Stopwatch watch = Stopwatch.StartNew();
            int compiled = 0;

            // URP's decals too: the first scorch mark or crack compiles all of them.
            IEnumerable<Type> decals = typeof(DecalProjector).Assembly.GetTypes().Where(type => type.FullName.Contains("Decal"));
            foreach (Type type in typeof(CodeWarmup).Assembly.GetTypes().Concat(decals))
            {
                // Generic code is compiled per set of types it is used with, which isn't known here.
                if (type.ContainsGenericParameters)
                {
                    continue;
                }

                foreach (MethodInfo method in type.GetMethods(Declared))
                {
                    compiled += Compile(method) ? 1 : 0;
                }

                foreach (ConstructorInfo constructor in type.GetConstructors(Declared))
                {
                    compiled += Compile(constructor) ? 1 : 0;
                }
            }

            Log.Information(nameof(CodeWarmup), "Compiled {count} methods in {ms} ms", Logs.Generic, compiled, watch.ElapsedMilliseconds);
        }

        private static bool Compile(MethodBase method)
        {
            if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null)
            {
                return false;
            }

            try
            {
                // Asking where a method's machine code is makes Mono compile it, without running it.
                method.MethodHandle.GetFunctionPointer();
                return true;
            }
            catch (Exception)
            {
                // It fails the same way, and reports it, if the game ever calls it.
                return false;
            }
        }
    }
}
