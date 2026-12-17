using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// A wall sensor for a chamber nobody stands in (/tg/ <c>_air_sensor.dm</c>). The air alarms of its area read the air in
    /// front of it instead of in front of themselves, so an engine's alarm can hang outside the chamber. /tg/ links the two
    /// by hand; here sharing an area links them.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject))]
    [RequireComponent(typeof(BasicPowerConsumer))]
    public sealed class GasSensorController : NetworkBehaviour
    {
        [SerializeField]
        private BasicPowerConsumer _powerConsumer;

        private PlacedTileObject _tileObject;

        /// <summary>Powered and not smashed. One that isn't gives its room's alarms no reading at all.</summary>
        public bool IsWorking => !IsBroken && AtmosPortPower.IsPowered(_powerConsumer);

        /// <summary>Its casing is smashed; set by the StructuralDamage side, which knows.</summary>
        public bool IsBroken { get; set; }

        public PlacedTileObject TileObject
        {
            get
            {
                if (_tileObject == null)
                    TryGetComponent(out _tileObject);

                return _tileObject;
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            SceneRegistry<GasSensorController>.Register(this);
        }

        public override void OnStopServer()
        {
            SceneRegistry<GasSensorController>.Unregister(this);
            base.OnStopServer();
        }

        private void OnDestroy() => SceneRegistry<GasSensorController>.Unregister(this);

        /// <summary>Server: the sensor in <paramref name="area"/> nearest to <paramref name="from"/>, or null with none.</summary>
        public static GasSensorController NearestInArea(AreaSubSystem areas, AreaId area, Vector3 from)
        {
            IReadOnlyList<GasSensorController> sensors = SceneRegistry<GasSensorController>.All;
            GasSensorController nearest = null;
            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < sensors.Count; i++)
            {
                GasSensorController sensor = sensors[i];
                float distance = (sensor.transform.position - from).sqrMagnitude;
                if (distance < nearestDistance
                    && sensor.TileObject != null
                    && areas.TryGetAreaForDevice(sensor.TileObject, out AreaRecord record)
                    && record.Id == area)
                {
                    nearest = sensor;
                    nearestDistance = distance;
                }
            }

            return nearest;
        }
    }
}
