using Coimbra;
using SS3D.Core;
using SS3D.Data.Generated;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using SS3D.Data;

namespace SS3D.Systems.Tile.TileMapCreator
{
    /// <summary>
    /// Represent a hologram tile object used for construction, through the tilemap menu.
    /// </summary>
    public class ConstructionHologram
    {
        public GameObject Hologram;
        private Vector3 _targetPosition;
        private Direction _direction;
        private Quaternion _worldRestRotation;
        private readonly float _drawnAngle;
        public Direction Direction => _direction;
        public bool ActiveSelf => Hologram.activeSelf;
        public bool SetActive { set => Hologram.SetActive(value); }
        public Vector3 TargetPosition { get => _targetPosition; set => _targetPosition = value; }
        /// <summary>Height above the floor: the object's own offset, plus the table's top for a tabletop machine over one.</summary>
        public float PlacementYOffset => _placementYOffset
            + (_tile != null && _tile.tabletop ? FurnitureStacking.HeightAt(SubSystems.GetOrNull<TileSubSystem>()?.CurrentMap, _tile, _targetPosition) : 0f);

        private readonly float _placementYOffset;
        private readonly TileObjectSo _tile;

        /// <summary>
        /// Degrees the ghost is turned off its direction: furniture, machines and items set at an angle by click and hold.
        /// A placement sends it with the direction (<see cref="SetHeading"/>); R clears it.
        /// </summary>
        public float YawOffset { get; private set; }

        /// <summary>Yaw from direction and offset composed with the rest pose (an item's, or a tile object's root rotation).</summary>
        public Quaternion TargetWorldRotation =>
            _shapeRotation ?? SS3D.Systems.Inventory.Items.ItemPlacement.WorldRotation(
                _worldRestRotation,
                TileHelper.GetRotationAngle(_direction) - _drawnAngle + YawOffset);

        // Set when an adjacency connector on the root turned the ghost to its joined shape (a wall): it keeps that turn.
        private Quaternion? _shapeRotation;

        /// <summary>Keeps the turn a connector on the root just gave the ghost (<see cref="ConstructionGhostAdjacency"/>).</summary>
        public void HoldShapeRotation() => _shapeRotation = Hologram.transform.rotation;

        /// <summary>Faces <paramref name="heading"/> degrees (0 = north, clockwise): the nearest side, and the turn off it.</summary>
        public void SetHeading(float heading)
        {
            (Direction direction, float yaw) = MapEditor.MapEditorPlacementRules.SplitHeading(heading);
            _direction = direction;
            YawOffset = yaw;
        }

        /// <summary>
        /// Build a new hologram
        /// </summary>
        /// <param name="ghostObject"> the game object we want to make a hologram from.</param>
        /// <param name="targetTargetPosition"> the initial position of the hologram in space.</param>
        /// <param name="dir"> the expected original direction. Note that not all directions are compatible with
        /// all tile objects. If it's not, it will choose another available direction.</param>
        /// <param name="tile">The tile object shown, so a tabletop machine's ghost stands on the table under it.</param>
        public ConstructionHologram(GameObject ghostObject, Vector3 targetPosition, Direction dir, float placementYOffset = 0f, ConstructionMode mode = ConstructionMode.Valid,
            TileObjectSo tile = null)
        {

            DisableBehaviours(ghostObject);

            Hologram = ghostObject;
            _targetPosition = targetPosition;
            _placementYOffset = placementYOffset;
            _tile = tile;
            _direction = dir;
            // Capture the rest pose before CreateHologram overwrites the root with yaw-only (M4 -90° X, etc.).
            _worldRestRotation = ghostObject.TryGetComponent(out SS3D.Systems.Inventory.Items.Item ghostItem)
                ? ghostItem.WorldRestRotation
                : ghostObject.transform.localRotation;
            _drawnAngle = ghostObject.TryGetComponent(out IDrawnFacing drawn)
                ? TileHelper.GetRotationAngle(drawn.DrawnFacing)
                : 0f;

            if (ghostObject.TryGetComponent(out ICustomGhostRotation customRotationComponent) 
                && !customRotationComponent.GetAllowedRotations().Contains(dir))
            {
                _direction = customRotationComponent.DefaultDirection;
            }

            if (ghostObject.TryGetComponent(out Rigidbody ghostRigidbody))
            {
                ghostRigidbody.useGravity = false;
                ghostRigidbody.isKinematic = true;
            }
            var colliders = ghostObject.GetComponentsInChildren<Collider>();
            foreach (Collider col in colliders)
            {
                col.enabled = false;
            }
            foreach (HologramOnly hologramOnly in ghostObject.GetComponentsInChildren<HologramOnly>(true))
            {
                hologramOnly.gameObject.SetActive(true);
            }
            foreach (FloorVisuals.FloorInsetLid lid in ghostObject.GetComponentsInChildren<FloorVisuals.FloorInsetLid>())
            {
                lid.gameObject.SetActive(false);
            }

            ChangeHologramColor(mode);
        }

        private ConstructionMode _appliedMode = (ConstructionMode)(-1);

        /// <summary>
        /// Chooses which material to set on the ghost based on which mode we are building.
        /// </summary>
        public void ChangeHologramColor(ConstructionMode mode)
        {
            if (_appliedMode == mode)
                return;

            _appliedMode = mode;
            Material ghostMat = null;

            string ghostMatName = mode switch
            {
                ConstructionMode.Valid => Materials.ValidConstruction,
                ConstructionMode.Invalid => Materials.InvalidConstruction,
                ConstructionMode.Delete => Materials.DeleteConstruction,
                _ => null,
            };

            if (ghostMatName != null)
            {
                ghostMat = Assets.Get<Material>(AssetDatabases.Materials, ghostMatName);
            }

            foreach (MeshRenderer mr in Hologram.GetComponentsInChildren<MeshRenderer>())
            {
                Material[] materials = mr.materials;
                for (int i = 0; i < materials.Length; i++)
                {
                    materials[i] = ghostMat;
                }

                mr.materials = materials;
            }

            foreach (SkinnedMeshRenderer smr in Hologram.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                Material[] materials = smr.materials;
                for (int i = 0; i < materials.Length; i++)
                {
                    materials[i] = ghostMat;
                }

                smr.materials = materials;
            }
        }

        /// <summary>How far above its target the ghost is drawn, so it doesn't fight what is already placed there.</summary>
        public const float Lift = 0.1f;

        // How fast the cursor ghost eases onto its tile: quick enough that a click never lands while it is still sliding.
        private const float FollowRate = 30f;

        /// <summary>
        /// Smoothly change rotation and position for better visual effects.
        /// </summary>
        public void UpdateRotationAndPosition()
        {
            // Small offset is added so that meshes don't overlap with already placed objects.
            float t = 1f - Mathf.Exp(-FollowRate * Time.unscaledDeltaTime);
            Hologram.transform.position = Vector3.Lerp(
                Hologram.transform.position,
                _targetPosition + new Vector3(0, PlacementYOffset + Lift, 0),
                t);
            Hologram.transform.rotation = Quaternion.Slerp(Hologram.transform.rotation, TargetWorldRotation, t);
        }

        /// <summary>
        /// Set the next allowed rotation, depends on the tile object.
        /// </summary>
        public void SetNextRotation()
        {
            YawOffset = 0f;
            if (Hologram.TryGetComponent(out ICustomGhostRotation customRotationComponent))
            {
                _direction = customRotationComponent.GetNextDirection(_direction);
            }
            else
            {
                _direction = TileHelper.GetNextCardinalDir(_direction);
            }
        }

        /// <summary>
        /// Face <paramref name="direction"/> when the object allows it; with <paramref name="acceptOpposite"/> (a door,
        /// where only the axis matters) the opposite direction will do. False, unchanged, when neither is allowed.
        /// </summary>
        public bool TrySetDirection(Direction direction, bool acceptOpposite)
        {
            if (!Hologram.TryGetComponent(out ICustomGhostRotation customRotationComponent))
            {
                _direction = direction;
                return true;
            }

            Direction[] allowed = customRotationComponent.GetAllowedRotations();
            if (allowed.Contains(direction))
            {
                _direction = direction;
                return true;
            }

            Direction opposite = TileHelper.GetOpposite(direction);
            if (acceptOpposite && allowed.Contains(opposite))
            {
                _direction = opposite;
                return true;
            }

            return false;
        }

        public void Destroy()
        {
            Hologram.Dispose(true);
            Hologram = null;
        }

        private void DisableBehaviours(GameObject ghostObject)
        {
            List<MonoBehaviour> components = ghostObject.GetComponentsInChildren<MonoBehaviour>()
                .Where(x => x is not ICustomGhostRotation).ToList();

            components.ForEach(x => x.enabled = false);
        }
    }
}