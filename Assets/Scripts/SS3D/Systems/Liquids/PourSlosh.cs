using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Substances;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Server: the slosh everyone near hears when liquid is poured into a vessel by hand (/tg/'s <c>liquid_pour</c>), the
    /// scoop's clip. Substances can't reach audio, so it raises <see cref="HandPours.Poured"/> and this plays it.
    /// </summary>
    internal static class PourSlosh
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void Install()
        {
            HandPours.Poured -= Play;
            HandPours.Poured += Play;
        }

        private static void Play(SubstanceContainer into)
        {
            if (into != null && into.NetworkObject != null && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, ScoopInteraction.Slosh, into.transform.position, into.NetworkObject, false, 0.4f,
                    Random.Range(0.95f, 1.1f), 1f, 12f);
            }
        }
    }
}
