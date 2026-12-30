using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// Shows a belt's bend and whether it runs: the mesh for its shape, and ribs that travel over it. The ribs repeat, so they
    /// move by one gap and start again. Each belt counts how far it has run, so its ribs go on from where they stopped; a line of
    /// belts starts and stops as one and stays in step, and a new belt takes the count of the one beside it.
    /// </summary>
    public sealed class ConveyorBeltView : MonoBehaviour
    {
        /// <summary>The gap between ribs, metres on a straight belt and degrees on a bend; Tools/export_trash_room.py builds them so.</summary>
        private const float StraightGap = 0.25f;
        private const float CornerGap = 30f;

        /// <summary>The bend's middle line is half a metre from its inside corner.</summary>
        private const float CornerRadius = 0.5f;

        [SerializeField] private ConveyorBelt _belt;
        [SerializeField] private MeshFilter _body;
        [SerializeField] private MeshFilter _ribs;

        [Header("Open at both ends, at the back only, at neither, round a corner")]
        [SerializeField] private Mesh _through;
        [SerializeField] private Mesh _openBehind;
        [SerializeField] private Mesh _alone;
        [SerializeField] private Mesh _corner;

        [SerializeField] private Mesh _straightRibs;

        /// <summary>One rib fewer, evenly about the middle.</summary>
        [SerializeField] private Mesh _innerRibs;
        [SerializeField] private Mesh _cornerRibs;

        /// <summary>Near enough for the belt on the next tile, metres.</summary>
        private const float NextTile = 1.1f;

        private Renderer _renderer;

        /// <summary>How far it has run, metres; less when it runs backwards.</summary>
        private float _ran;

        private void Awake()
        {
            _renderer = _ribs.GetComponent<Renderer>();
            _belt.Changed += Show;
        }

        private void OnEnable() => SceneRegistry<ConveyorBeltView>.Register(this);

        private void OnDisable() => SceneRegistry<ConveyorBeltView>.Unregister(this);

        private void Start()
        {
            foreach (ConveyorBeltView other in SceneRegistry<ConveyorBeltView>.All)
            {
                if (other != this && Vector3.Distance(other.transform.position, transform.position) < NextTile && other._ran != 0f)
                {
                    _ran = other._ran;
                    break;
                }
            }

            Show();
        }

        private void OnDestroy()
        {
            if (_belt != null)
            {
                _belt.Changed -= Show;
            }
        }

        private void Update()
        {
            if (_belt.Drive == 0f)
            {
                return;
            }

            _ran += Time.deltaTime * ConveyorRules.Speed * _belt.Drive;
            if (_renderer.isVisible)
            {
                MoveRibs();
            }
        }

        private void Show()
        {
            ConveyorShape shape = _belt.Shape;
            bool straight = shape.Bend == ConveyorBend.Straight;
            // The corner's mesh is open at the back and the left; the capped one at the back.
            _body.sharedMesh = !straight ? _corner : shape.Fed && shape.Feeds ? _through : shape.Fed || shape.Feeds ? _openBehind : _alone;
            float turn = shape.Bend == ConveyorBend.FromRight ? 180f : shape.Bend == ConveyorBend.FromLeft ? 90f : shape.Feeds && !shape.Fed ? 180f : 0f;
            _body.transform.localRotation = Quaternion.Euler(0f, turn, 0f);
            _ribs.sharedMesh = straight ? _straightRibs : _cornerRibs;
            MoveRibs();
        }

        /// <summary>
        /// Leaves out the rib that is past the roller at an end where the belt rolls under, half a gap from the tile's edge: it
        /// would stand out in the air. So in one half of the way it is the first rib, in the other the last.
        /// </summary>
        private void PlaceStraight(float along)
        {
            ConveyorShape shape = _belt.Shape;
            bool early = along < StraightGap * 0.5f;
            bool whole = early ? shape.Fed : shape.Feeds;
            Mesh mesh = whole ? _straightRibs : _innerRibs;
            if (_ribs.sharedMesh != mesh)
            {
                _ribs.sharedMesh = mesh;
            }

            float at = whole || early ? along : along - StraightGap;
            _ribs.transform.SetLocalPositionAndRotation(new Vector3(0f, 0f, at), Quaternion.identity);
        }

        /// <summary>Puts the ribs where a belt that has run so far has them.</summary>
        private void MoveRibs()
        {
            ConveyorBend bend = _belt.Shape.Bend;
            if (bend == ConveyorBend.Straight)
            {
                PlaceStraight(Mathf.Repeat(_ran, StraightGap));
                return;
            }

            // The rib mesh turns about the inside of the bend, its bars from the corner mesh's right edge toward its front.
            bool right = bend == ConveyorBend.FromRight;
            float degrees = _ran / CornerRadius * Mathf.Rad2Deg * (right ? -1f : 1f);
            Quaternion body = _body.transform.localRotation;
            _ribs.transform.SetLocalPositionAndRotation(body * new Vector3(-0.5f, 0f, -0.5f),
                body * Quaternion.Euler(0f, -Mathf.Repeat(degrees, CornerGap), 0f));
        }
    }
}
