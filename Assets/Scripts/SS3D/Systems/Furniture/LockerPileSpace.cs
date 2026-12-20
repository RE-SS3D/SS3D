#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Empty physics worlds for <see cref="LockerPile"/>: a pile rents one while something in it moves, so it can be stepped
    /// on its own, as fast as it likes, and never meets the station. The scenes are kept and reused.
    /// </summary>
    public static class LockerPileSpace
    {
        private static readonly Stack<Scene> Free = new();
        private static int Made;

        public static Scene Rent()
        {
            while (Free.Count > 0)
            {
                Scene scene = Free.Pop();
                if (scene.IsValid() && scene.isLoaded)
                {
                    return scene;
                }
            }

#if UNITY_EDITOR
            if (!UnityEngine.Application.isPlaying)
            {
                return EditorSceneManager.NewPreviewScene();
            }
#endif
            return SceneManager.CreateScene($"LockerPile {Made++}", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        }

        public static void Return(Scene scene) => Free.Push(scene);

#if UNITY_EDITOR
        /// <summary>EditMode tests close the preview scenes they used.</summary>
        public static void CloseAll()
        {
            while (Free.Count > 0)
            {
                Scene scene = Free.Pop();
                if (scene.IsValid())
                {
                    EditorSceneManager.ClosePreviewScene(scene);
                }
            }
        }
#endif

        // Entering Play Mode without a domain reload must not hand out the last session's scenes.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Free.Clear();
            Made = 0;
        }
    }
}
