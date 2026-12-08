using System;
using Coimbra;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    public enum PaperShape : byte
    {
        Flat = 0,
        Crumpled = 1,
        Plane = 2,
    }

    /// <summary>
    /// A sheet's shape: flat, crumpled into a ball, or folded into a plane. One NetworkObject with a child visual per
    /// shape (inventory.md: never a second NetworkObject for an alternate form); the writing is kept in every shape,
    /// but you can only read or write a flat sheet. The shape sets the collider, the grip, and the throw: a flat
    /// sheet flutters down a step or two away, a ball flies like anything light, and a plane glides.
    /// </summary>
    [RequireComponent(typeof(Item))]
    public sealed class PaperForm : NetworkBehaviour, IThrowFlightModifier, IThrowReleaseHandler, IExamineContentProvider
    {
        private const float AirborneSeconds = 4f;

        [SerializeField]
        private GameObject _flat;

        [SerializeField]
        private GameObject _crumpled;

        [SerializeField]
        private GameObject _plane;

        [SerializeField]
        private BoxCollider _collider;

        [SerializeField]
        private Transform _grip;

        [Tooltip("The plane's nose, in the item's space (the way it flies).")]
        [SerializeField]
        private Vector3 _planeNose = Vector3.forward;

        private readonly SyncVar<PaperShape> _shape = new();

        /// <summary>Crumpled once and smoothed out again: the page stays a little grey.</summary>
        private readonly SyncVar<bool> _wrinkled = new();

        private Item _item;
        private Rigidbody _body;
        private float _airborneUntil;
        private bool _airborne;
        private float _flutterSeed;

        /// <summary>Client and server: the shape changed (after the visuals are swapped).</summary>
        public event Action<PaperShape> ShapeChanged;

        public PaperShape Shape => _shape.Value;

        public bool IsFlat => _shape.Value == PaperShape.Flat;

        public bool Wrinkled => _wrinkled.Value;

        public float RangeMultiplier => _shape.Value switch
        {
            PaperShape.Flat => 0.15f,
            PaperShape.Plane => 1.3f,
            _ => 1f,
        };

        public float FlightTimeMultiplier => _shape.Value switch
        {
            PaperShape.Flat => 1.6f,
            PaperShape.Plane => 1.5f,
            _ => 1f,
        };

        public float GravityScale => _shape.Value switch
        {
            PaperShape.Flat => 0.3f,
            PaperShape.Plane => 0.2f,
            _ => 1f,
        };

        public bool UsesGrenadeThrow => false;

        /// <summary>
        /// A flat sheet's grip (its attachment point), for the Pinch: the middle of its right long edge, just inside it
        /// (the left hand takes the left edge, mirrored). In the Pinch the sheet stands upright like a page being read:
        /// long edges vertical, short edges top and bottom, square to the body: the page reaches straight across it
        /// from the pinch and the written face (Y) faces straight back at the holder. The turn is measured on the Pinch
        /// pose (the hold bone sits about 50° from the hand's usual turn), so it isn't a round number.
        /// </summary>
        public static Vector3 FlatGripPosition => new((PaperSurface.SheetSize.x * 0.5f) - 0.012f, 0f, 0f);

        public static Quaternion FlatGripRotation => new(0.2676962f, -0.3267395f, 0.7043902f, 0.5704514f);

        private Item Item => _item != null ? _item : _item = GetComponent<Item>();

#if UNITY_EDITOR
        /// <summary>Editor recipe: the per-shape children, the collider and the grip.</summary>
        public void EditorSet(GameObject flat, GameObject crumpled, GameObject plane, BoxCollider collider, Transform grip, Vector3 planeNose)
        {
            _flat = flat;
            _crumpled = crumpled;
            _plane = plane;
            _collider = collider;
            _grip = grip;
            _planeNose = planeNose;
        }
#endif

        private void Awake()
        {
            _shape.OnChange += HandleShapeChanged;
            _wrinkled.OnChange += HandleWrinkledChanged;
            _body = GetComponent<Rigidbody>();
            // No Apply here: the prefab starts flat, and an icon clone (Item.GenerateIcon) keeps the shape it was cloned in.
        }

        /// <summary>Server: crumples, folds or unfolds the sheet. Smoothing a ball out leaves it wrinkled.</summary>
        [Server]
        public void SetShape(PaperShape shape)
        {
            if (shape == _shape.Value)
            {
                return;
            }

            if (_shape.Value == PaperShape.Crumpled && shape == PaperShape.Flat)
            {
                _wrinkled.Value = true;
            }

            PaperShape previous = _shape.Value;
            _shape.Value = shape;
            // The SyncVar callback doesn't run on the server for a change made there, so apply it here too.
            Apply(previous, shape);
        }

        private void HandleShapeChanged(PaperShape previous, PaperShape next, bool asServer)
        {
            if (!asServer)
            {
                Apply(previous, next);
            }
        }

        private void HandleWrinkledChanged(bool previous, bool next, bool asServer) => ShapeChanged?.Invoke(_shape.Value);

        /// <summary>Shows the shape's child, sets the collider and the grip, and re-seats the item if it's held.</summary>
        private void Apply(PaperShape previous, PaperShape next)
        {
            GameObject from = Root(previous);
            GameObject to = Root(next);
            // Item.SetVisibility only reaches active renderers, so the incoming shape takes the hidden-or-shown
            // state of the one it replaces (a sheet crumpled inside a bag stays hidden).
            bool hidden = false;
            if (from != null && from.activeSelf)
            {
                Renderer shown = from.GetComponentInChildren<Renderer>();
                hidden = shown != null && (!shown.enabled || RendererHiding.IsHidden(shown, RendererHiding.Reason.Stored));
            }

            foreach (PaperShape shape in new[] { PaperShape.Flat, PaperShape.Crumpled, PaperShape.Plane })
            {
                GameObject root = Root(shape);
                if (root != null)
                {
                    root.SetActive(shape == next);
                }
            }

            if (to != null)
            {
                foreach (Renderer renderer in to.GetComponentsInChildren<Renderer>())
                {
                    renderer.enabled = !hidden;
                    RendererHiding.Set(renderer, RendererHiding.Reason.Stored, hidden);
                }
            }

            (Vector3 size, Vector3 gripPosition, Quaternion gripRotation) = Layout(next);
            if (_collider != null)
            {
                _collider.center = Vector3.zero;
                _collider.size = size;
            }

            if (_grip != null)
            {
                _grip.SetLocalPositionAndRotation(gripPosition, gripRotation);
            }

            // Only a flat sheet fits the pinch; a ball or a plane would go through the fingers.
            if (TryGetComponent(out ItemHoldStyle hold))
            {
                hold.SetStyle(next == PaperShape.Flat ? HoldStyle.Pinch : HoldStyle.Auto);
            }

            Regrip();
            if (Item != null)
            {
                // A new icon for the new shape; a content change makes the HUD and storage slots draw it.
                Item.ItemSprite = null;
                AttachedContainer holder = Item.Container;
                if (holder != null)
                {
                    holder.InvokeOnContentChanged(Item, Item, ContainerChangeType.None);
                }
            }

            ShapeChanged?.Invoke(next);
        }

        private GameObject Root(PaperShape shape) => shape switch
        {
            PaperShape.Crumpled => _crumpled,
            PaperShape.Plane => _plane,
            _ => _flat,
        };

        /// <summary>
        /// Collider size and grip per shape. Flat: held upright by the side edge (<see cref="FlatGripPosition"/>), in the
        /// Pinch hold. Ball: knuckles (F) along its X, thumb (U) up, at its middle. Plane: held level by the belly,
        /// knuckles down, thumb along the nose. The ball and the plane let their size pick the hold.
        /// </summary>
        private (Vector3 Size, Vector3 GripPosition, Quaternion GripRotation) Layout(PaperShape shape)
        {
            Vector2 sheet = PaperSurface.SheetSize;
            return shape switch
            {
                PaperShape.Crumpled => (new Vector3(0.1f, 0.116f, 0.112f), Vector3.zero, Quaternion.LookRotation(Vector3.right, Vector3.down)),
                PaperShape.Plane => (new Vector3(0.212f, 0.058f, 0.323f), Vector3.zero, Quaternion.LookRotation(Vector3.down, _planeNose)),
                _ => (new Vector3(sheet.x, 0.004f, sheet.y), FlatGripPosition, FlatGripRotation),
            };
        }

        /// <summary>A held sheet is parented at its grip (ContainerItemDisplay.PlaceAtDisplay); a new grip needs a new seat.</summary>
        private void Regrip()
        {
            Transform pivot = transform.parent;
            if (pivot == null || pivot.name != "TempPivotPoint" || pivot.parent == null || Item == null || Item.Container == null)
            {
                return;
            }

            bool mirrored = false;
            foreach (ContainerItemDisplay display in SceneRegistry<ContainerItemDisplay>.All)
            {
                if (display.attachedContainer == Item.Container)
                {
                    mirrored = display.Mirrored;
                    break;
                }
            }

            ContainerItemDisplay.PlaceAtDisplay(Item, pivot.parent, mirrored);
            pivot.gameObject.Dispose(true);
        }

        // ---------------------------------------------------------------- flight (server)

        public void ServerOnThrown(string throwerCkey)
        {
            if (_body == null || _shape.Value == PaperShape.Crumpled)
            {
                return;
            }

            _airborne = true;
            _airborneUntil = Time.time + AirborneSeconds;
            _flutterSeed = UnityEngine.Random.value * 100f;
            if (_shape.Value == PaperShape.Plane)
            {
                _body.angularVelocity = Vector3.zero;
                AlignNose();
            }
            else
            {
                // A loose sheet tumbles slowly rather than spinning like a thrown rock.
                _body.angularVelocity *= 0.25f;
            }
        }

        private void FixedUpdate()
        {
            if (!_airborne || _body == null)
            {
                return;
            }

            if (_body.isKinematic || Time.time > _airborneUntil || Item == null || Item.Container != null)
            {
                _airborne = false;
                return;
            }

            if (_body.useGravity)
            {
                // The flight was planned with part of gravity; lift carries the rest while it's in the air.
                _body.AddForce(-Physics.gravity * (1f - GravityScale), ForceMode.Acceleration);
            }

            if (_shape.Value == PaperShape.Plane)
            {
                AlignNose();
            }
            else
            {
                // A flat sheet wobbles side to side as it flutters down.
                float t = (Time.time * 3f) + _flutterSeed;
                Vector3 side = new(Mathf.PerlinNoise(t, 0f) - 0.5f, 0f, Mathf.PerlinNoise(0f, t) - 0.5f);
                _body.AddForce(side * 6f, ForceMode.Acceleration);
            }
        }

        private void OnCollisionEnter(Collision collision) => _airborne = false;

        /// <summary>Points the plane's nose along its flight.</summary>
        private void AlignNose()
        {
            Vector3 velocity = _body.linearVelocity;
            if (velocity.sqrMagnitude < 0.25f)
            {
                return;
            }

            Quaternion noseToForward = Quaternion.FromToRotation(_planeNose, Vector3.forward);
            _body.MoveRotation(Quaternion.LookRotation(velocity, Vector3.up) * noseToForward);
        }

        // ---------------------------------------------------------------- examine

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            switch (_shape.Value)
            {
                case PaperShape.Crumpled:
                    sections.Add(new ExamineSection("It's crumpled into a ball."));
                    break;
                case PaperShape.Plane:
                    sections.Add(new ExamineSection("It's folded into a paper plane."));
                    break;
                default:
                    if (_wrinkled.Value)
                    {
                        sections.Add(new ExamineSection("It's been crumpled and smoothed out again."));
                    }

                    break;
            }
        }
    }
}
