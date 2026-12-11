using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// The bones of a body part item, baked from the human (BodyPartBakeRecipe): the part's own piece of the skeleton,
    /// each jointed segment a rigidbody hung from the one above it, so an arm lying on the floor, thrown or held flops at
    /// the elbow. Each machine swings them itself; only the part's root is networked. They fall the way the root does,
    /// so a part floating in space doesn't hang its forearm "down". On the parts nested in the human prefabs this object
    /// is switched off, so the living body has none of it.
    /// </summary>
    public sealed class BodyPartBones : MonoBehaviour
    {
        /// <summary>
        /// What a baked bone's name starts with, before the human's bone name ("Bone forearm_l"). Unlike the body's own
        /// bones, so nothing that looks a bone up by name on a living body finds a part's.
        /// </summary>
        public const string BonePrefix = "Bone ";

        private Rigidbody _root;
        private Rigidbody[] _bodies;
        private Joint[] _joints;

        /// <summary>The baked bone made from the human's <paramref name="humanBone"/>, or null.</summary>
        public static Transform FindBone(Transform part, string humanBone)
        {
            string name = BonePrefix + humanBone;
            foreach (Transform child in part.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == name)
                {
                    return child;
                }
            }

            return null;
        }

        /// <summary>The part's first bone, the one the rest hang from (the upper arm of an arm), or null.</summary>
        public Transform RootBone
        {
            get
            {
                foreach (Transform child in transform)
                {
                    if (child.name.StartsWith(BonePrefix, System.StringComparison.Ordinal))
                    {
                        return child;
                    }
                }

                return null;
            }
        }

        /// <summary>
        /// Server: turns each bone as the body's bone of its name is turned, so the part comes off bent as the body stood,
        /// and makes that pose its joints' rest. The root bone is where the part was put; the others follow from it.
        /// </summary>
        public void PoseLike(IReadOnlyDictionary<string, Transform> skeleton)
        {
            foreach (Transform bone in GetComponentsInChildren<Transform>(true))
            {
                if (bone == transform || !bone.name.StartsWith(BonePrefix, System.StringComparison.Ordinal)
                    || !skeleton.TryGetValue(bone.name.Substring(BonePrefix.Length), out Transform body) || body == null)
                {
                    continue;
                }

                bone.rotation = body.rotation;
                if (bone.TryGetComponent(out Rigidbody segment))
                {
                    segment.position = bone.position;
                    segment.rotation = bone.rotation;
                }
            }

            Refit();
        }

        /// <summary>
        /// The joints take the bones as they are now as their rest: their lengths after the model was rescaled (a
        /// character's height), their bend after <see cref="PoseLike"/>.
        /// </summary>
        public void Refit()
        {
            Cache();
            foreach (Joint joint in _joints)
            {
                Rigidbody connected = joint.connectedBody;
                joint.connectedBody = null;
                joint.connectedBody = connected;
            }
        }

        private void Awake()
        {
            Cache();
        }

        // A heap of parts can jitter for good: GibSettle sleeps the bones once they have stopped. It also has them fall, or
        // float, as the root does.
        private void OnEnable()
        {
            Cache();
            if (_root != null)
            {
                GibSettle.Add(this, _root, _bodies);
            }
        }

        private void OnDisable()
        {
            GibSettle.Remove(this);
        }

        private void Cache()
        {
            if (_bodies != null)
            {
                return;
            }

            _bodies = GetComponentsInChildren<Rigidbody>(true);
            _joints = GetComponentsInChildren<Joint>(true);
            _root = transform.parent != null ? transform.parent.GetComponentInParent<Rigidbody>(true) : null;
        }
    }
}
