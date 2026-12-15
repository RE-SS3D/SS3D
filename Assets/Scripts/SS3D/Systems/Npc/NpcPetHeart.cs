using SS3D.Rendering.URP;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Clients: a heart that rises off a petted pet and fades (npcs.md §8, /tg/ <c>pet_bonus</c>'s heart emote). One sprite,
    /// made on first use and reused; it faces the camera. It hangs under the pet's NetworkObject, so it hides through
    /// <see cref="RendererHiding"/>, never <see cref="Renderer.enabled"/>, which FishNet owns on a host.
    /// </summary>
    public sealed class NpcPetHeart : MonoBehaviour
    {
        private const float Seconds = 1.2f;
        private const float StartHeight = 0.7f;
        private const float Rise = 0.5f;
        private const float Size = 0.3f;
        private static readonly Color Tint = new(1f, 0.35f, 0.5f, 1f);

        [SerializeField]
        private Texture2D _heart;

        private NpcActor _actor;
        private SpriteRenderer _shown;
        private float _age = float.PositiveInfinity;

        private void Awake()
        {
            _actor = GetComponent<NpcActor>();
        }

        private void OnEnable() => _actor.Petted += Show;

        private void OnDisable()
        {
            _actor.Petted -= Show;
            RendererHiding.Set(_shown, RendererHiding.Reason.EffectIdle, true);
        }

        private void Show()
        {
            // RpcPetted runs locally on the server too: a dedicated server draws nothing.
            if (_heart == null || !_actor.IsClientInitialized)
            {
                return;
            }

            if (_shown == null)
            {
                GameObject heart = new("PetHeart");
                heart.transform.SetParent(transform, false);
                _shown = heart.AddComponent<SpriteRenderer>();
                _shown.sprite = Sprite.Create(_heart, new Rect(0f, 0f, _heart.width, _heart.height), new Vector2(0.5f, 0.5f),
                    _heart.width / Size);
            }

            _age = 0f;
            RendererHiding.Set(_shown, RendererHiding.Reason.EffectIdle, false);
        }

        private void LateUpdate()
        {
            if (_shown == null || _age >= Seconds)
            {
                return;
            }

            _age += Time.deltaTime;
            float t = Mathf.Clamp01(_age / Seconds);
            Transform heart = _shown.transform;
            heart.position = transform.position + (Vector3.up * (StartHeight + (Rise * t)));
            Camera view = Camera.main;
            if (view != null)
            {
                heart.rotation = view.transform.rotation;
            }

            Color color = Tint;
            color.a = 1f - (t * t);
            _shown.color = color;
            RendererHiding.Set(_shown, RendererHiding.Reason.EffectIdle, t >= 1f);
        }
    }
}
