using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Area;
using SS3D.Systems.Audio;
using SS3D.Systems.Comms;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// The electronic lock on a crate a department ordered free (cargo.md §5, /tg/ <c>deliver_first.dm</c>): it opens only in
    /// a room of that department, and can't be sold before. Opening it there pays Cargo, and burns the lock out either way.
    /// </summary>
    public sealed class CrateDeliveryLock : NetworkActor, IEmaggable, IExamineContentProvider
    {
        /// <summary>/tg/ <c>buzz-two.ogg</c>.</summary>
        public const string DeniedSound = "5d0c6e1f4b7a4c0f9e2b8a37d1f6c254";

        private const float DeniedSoundSeconds = 2f;

        private const string FeedHeader = "Supply Crate";

        /// <summary>The department it goes to, as <see cref="Department"/>; 0 without a lock.</summary>
        private readonly SyncVar<int> _destination = new();

        private int _orderId;
        private float _nextDeniedSound;

        public Department Destination => (Department)_destination.Value;

        /// <summary>It hasn't been opened where it is going.</summary>
        public bool IsLocked => Destination != Department.None;

        bool IEmaggable.Emagged => !IsLocked;

        /// <summary>
        /// Server: sends the crate to <paramref name="department"/>, None for anywhere. A station without a room of theirs
        /// ships it without the lock, as in /tg/.
        /// </summary>
        public void ServerSet(Department department, int orderId)
        {
            if (this.RefuseOnClient()) return;
            _orderId = orderId;
            _destination.Value = (int)(HasRoom(department) ? department : Department.None);
        }

        /// <summary>Server: whether the lock lets go here; if not, it buzzes and tells <paramref name="user"/>.</summary>
        public bool ServerMayOpen(HumanInventory user)
        {
            if (this.RefuseOnClient()) return false;
            if (!IsLocked || IsThere())
            {
                return true;
            }

            NetworkConnection connection = user != null ? user.Owner : null;
            if (connection != null && SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.SendPrivateFeed(connection, FeedHeader, "Access denied until delivery!");
            }

            if (Time.time >= _nextDeniedSound && SubSystems.TryGet(out AudioSubSystem audio))
            {
                _nextDeniedSound = Time.time + DeniedSoundSeconds;
                audio.PlayAudioSource(AudioType.Sfx, DeniedSound, transform.position, null, false, 0.4f, 1f, 1f, 10f);
            }

            return false;
        }

        /// <summary>Server: the lid is off.</summary>
        public void ServerOpened()
        {
            if (this.RefuseOnClient()) return;
            if (!IsLocked)
            {
                return;
            }

            if (IsThere())
            {
                CargoLedger.Shared.PostDepartmentDelivery(_orderId, SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0);
            }

            BurnOut();
        }

        /// <inheritdoc />
        public bool ServerEmag()
        {
            if (this.RefuseOnClient()) return false;
            if (!IsLocked)
            {
                return false;
            }

            BurnOut();
            return true;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (IsLocked)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.Delivery, ExamineCargoKeys.DeliveryFallback, DepartmentDisplay.GetName(Destination))));
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCargoKeys.DeliverySale, ExamineCargoKeys.DeliverySaleFallback)));
            }
        }

        private static bool HasRoom(Department department)
        {
            if (department == Department.None || !SubSystems.TryGet(out AreaSubSystem areas))
            {
                return false;
            }

            foreach (AreaRecord room in areas.GetAllAreas())
            {
                if (IsOf(room, department))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsOf(AreaRecord room, Department department) => room.ParentTag == department.ToString();

        private bool IsThere() =>
            SubSystems.TryGet(out AreaSubSystem areas) && SubSystems.TryGet(out TileSubSystem tiles)
            && areas.TryGetAreaForTile(tiles.QueryService.WorldToTile(transform.position), out AreaRecord room) && IsOf(room, Destination);

        private void BurnOut()
        {
            _destination.Value = (int)Department.None;
            Sparks.ServerEmit(transform.position + (Vector3.up * 0.8f), this);
        }
    }
}
