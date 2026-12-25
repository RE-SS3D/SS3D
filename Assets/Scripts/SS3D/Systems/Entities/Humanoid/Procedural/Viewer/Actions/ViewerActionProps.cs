using Coimbra;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The fittings an action works, plain blocks in the body's lane: a switch on a wall panel, an airlock's leaf that slides
    /// away, a wall to work at, a floor plate to kneel by. Each stands with its near face at the action's spot.
    /// </summary>
    internal sealed class ViewerActionProps
    {
        /// <summary>The door slides this long, from the moment the action starts as in the game, where it opens at once.</summary>
        private const float DoorSeconds = 0.7f;

        private const float DoorWidth = 1f;

        private static readonly Color PanelColor = new(0.36f, 0.34f, 0.32f);
        private static readonly Color DoorColor = new(0.45f, 0.5f, 0.56f);
        private static readonly Color ButtonColor = new(1f, 0.75f, 0.2f);
        private static readonly Color PressedColor = new(0.45f, 0.9f, 0.65f);

        private readonly Transform _parent;

        private GameObject _root;
        private ViewerActionProp _built;
        // The door's leaf, and the switch's button.
        private Transform _leaf;
        private Renderer _button;
        private bool _pressed;

        internal ViewerActionProps(Transform parent)
        {
            _parent = parent;
        }

        /// <summary>
        /// Every frame: <paramref name="prop"/> at <paramref name="spot"/> (world space) as it is at <paramref name="time"/> into
        /// the action, its contact at <paramref name="contact"/>; nothing for a prop that is no fitting.
        /// </summary>
        internal void Show(ViewerActionProp prop, Vector3 spot, float time, float contact)
        {
            if (prop is not (ViewerActionProp.Switch or ViewerActionProp.Door or ViewerActionProp.Wall or ViewerActionProp.Tile))
            {
                Clear();
                return;
            }

            if (_root == null || _built != prop)
            {
                Build(prop, spot.y);
            }

            _root.transform.position = new Vector3(spot.x, 0f, spot.z);
            if (prop == ViewerActionProp.Door)
            {
                // Away from the camera, which looks from the body's right.
                float slid = Mathf.SmoothStep(0f, 1f, time / DoorSeconds) * DoorWidth;
                _leaf.localPosition = new Vector3(-slid, 1.05f, 0.03f);
            }
            else if (prop == ViewerActionProp.Switch && _pressed != (time >= contact))
            {
                _pressed = !_pressed;
                ViewerScene.SetColor(_button, _pressed ? PressedColor : ButtonColor);
            }
        }

        internal void Clear()
        {
            if (_root != null)
            {
                _root.Dispose(true);
                _root = null;
            }
        }

        private void Build(ViewerActionProp prop, float height)
        {
            Clear();
            _built = prop;
            _pressed = false;
            _root = new GameObject("Action fitting");
            _root.transform.SetParent(_parent, false);
            switch (prop)
            {
                case ViewerActionProp.Switch:
                    Block(new Vector3(0f, 0.95f, 0.06f), new Vector3(0.5f, 1.9f, 0.06f), PanelColor);
                    _button = Block(new Vector3(0f, height, 0.015f), new Vector3(0.1f, 0.1f, 0.03f), ButtonColor).GetComponent<Renderer>();
                    break;
                case ViewerActionProp.Door:
                    _leaf = Block(new Vector3(0f, 1.05f, 0.03f), new Vector3(DoorWidth, 2.1f, 0.06f), DoorColor);
                    Block(new Vector3((DoorWidth * 0.5f) + 0.04f, 1.1f, 0.03f), new Vector3(0.06f, 2.2f, 0.12f), PanelColor);
                    Block(new Vector3((DoorWidth * -0.5f) - 0.04f, 1.1f, 0.03f), new Vector3(0.06f, 2.2f, 0.12f), PanelColor);
                    break;
                case ViewerActionProp.HeldItem:
                    break;
                case ViewerActionProp.Wall:
                    Block(new Vector3(0f, 1f, 0.04f), new Vector3(0.9f, 2f, 0.08f), PanelColor);
                    break;
                default:
                    Block(new Vector3(0f, 0.01f, 0f), new Vector3(0.5f, 0.02f, 0.5f), PanelColor);
                    break;
            }
        }

        private Transform Block(Vector3 position, Vector3 size, Color color)
        {
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(block.GetComponent<Collider>());
            block.transform.SetParent(_root.transform, false);
            block.transform.localPosition = position;
            block.transform.localScale = size;
            ViewerScene.SetColor(block.GetComponent<Renderer>(), color);
            return block.transform;
        }
    }
}
