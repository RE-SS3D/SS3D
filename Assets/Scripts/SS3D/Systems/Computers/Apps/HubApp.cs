using System.IO;
using UnityEngine;

namespace SS3D.Systems.Computers.Apps
{
    /// <summary>
    /// The Software Hub (pda.md §3; /tg/ <c>ntdownloader.dm</c>): downloads the apps the station offers and removes installed
    /// ones, and copies apps to and from a data disk. One download runs at a time, with its room kept for it. It goes on while
    /// the Hub is closed, waits without a signal, and is lost when the device goes dark.
    /// </summary>
    public sealed class HubApp : ComputerApp
    {
        public const string AppId = "hub";

        /// <summary>Each names an app in <see cref="ComputerInput.Text"/>.</summary>
        public const byte Download = 1;
        public const byte Cancel = 2;
        public const byte Remove = 3;

        /// <summary>From the device to the data disk in it.</summary>
        public const byte CopyToDisk = 4;

        /// <summary>From the disk to the device: it asks for no signal and no card.</summary>
        public const byte CopyFromDisk = 5;
        public const byte RemoveFromDisk = 6;

        /// <summary>Names no app: the disk comes out.</summary>
        public const byte EjectDisk = 7;

        /// <summary>/tg/'s <c>download_netspeed</c>, in units a second: a tick there is two seconds.</summary>
        public const float WirelessSpeed = 0.5f;
        public const float WiredSpeed = 1f;

        private ComputerAppDefinition _downloading;
        private float _done;
        private bool _waits;

        public override string Id => AppId;

        public override bool IsTheCards => false;

        public override int MaxTextLength => 40;

        private int Percent => _downloading == null ? 0 : Mathf.FloorToInt(100f * _done / _downloading.Size);

        private int Free => Device.Storage.Free - (_downloading != null ? _downloading.Size : 0);

        public HubState StateOf(ComputerAppDefinition app)
        {
            if (Device.Storage.Has(app.Id))
            {
                return HubState.Installed;
            }

            if (_downloading == app)
            {
                return HubState.Downloading;
            }

            if ((app.RunsOn & Device.Kind) == 0)
            {
                return HubState.NotForThisDevice;
            }

            if (!Device.HasSignal)
            {
                return HubState.NoSignal;
            }

            if (!ComputerAppAccess.MayDownload(app, Device.Access))
            {
                return HubState.NoAccess;
            }

            if (app.Size > Free)
            {
                return HubState.NoSpace;
            }

            return _downloading != null ? HubState.Busy : HubState.Available;
        }

        public override void Write(BinaryWriter data)
        {
            HubReport report = new()
            {
                Capacity = Device.Storage.Capacity,
                Used = Device.Storage.Used,
                Free = Free,
                Downloading = _downloading != null ? _downloading.Id : string.Empty,
                Percent = Percent,
            };
            foreach (ComputerAppDefinition app in ComputerAppCatalog.All)
            {
                if (app.InStore && !app.IsSystem)
                {
                    report.Set(app.Id, StateOf(app));
                }
            }

            if (Device.Slots.Disk is { } disk)
            {
                report.HasDisk = true;
                report.DiskCapacity = disk.Storage.Capacity;
                report.DiskUsed = disk.Storage.Used;
                foreach (ComputerAppDefinition app in disk.Storage.Apps)
                {
                    report.DiskApps.Add(app.Id);
                }
            }

            report.Write(data);
        }

        public override void Input(in ComputerInput input)
        {
            switch (input.Action)
            {
                case Download:
                {
                    if (ComputerAppCatalog.TryGet(input.Text, out ComputerAppDefinition app) && app.InStore)
                    {
                        Begin(app);
                    }

                    break;
                }

                case Cancel:
                {
                    Forget();
                    break;
                }

                case Remove:
                {
                    Device.ServerRemove(input.Text);
                    break;
                }

                case EjectDisk:
                {
                    Device.Slots.ServerTakeOut(DeviceSlotKind.Disk, input.Hand);
                    break;
                }

                default:
                {
                    WorkDisk(input);
                    break;
                }
            }

            Changed();
        }

        /// <summary>Starts a download; false when <see cref="StateOf"/> says it can't. An app of no size is there at once.</summary>
        public bool Begin(ComputerAppDefinition app)
        {
            if (StateOf(app) != HubState.Available)
            {
                return false;
            }

            _downloading = app;
            _done = 0f;
            _waits = false;
            FinishIfDone();
            return true;
        }

        public override void Run(float seconds)
        {
            if (_downloading == null)
            {
                return;
            }

            bool waited = _waits;
            int before = Percent;
            _waits = !Device.HasSignal;
            if (!_waits)
            {
                _done += seconds * (Device.Kind == ComputerKinds.Computer ? WiredSpeed : WirelessSpeed);
                FinishIfDone();
            }

            if (waited != _waits || before != Percent)
            {
                Changed();
            }
        }

        public override void OnWentDark() => Forget();

        private void WorkDisk(in ComputerInput input)
        {
            if (Device.Slots.Disk is not { } disk)
            {
                return;
            }

            switch (input.Action)
            {
                case CopyToDisk when Device.Storage.Find(input.Text) is { IsSystem: false } app:
                {
                    disk.Storage.Install(app);
                    break;
                }

                case CopyFromDisk when disk.Storage.Find(input.Text) is { } app && app.Size <= Free:
                {
                    if (app == _downloading)
                    {
                        Forget();
                    }

                    Device.ServerInstall(app);
                    break;
                }

                case RemoveFromDisk:
                {
                    disk.Storage.Remove(input.Text);
                    break;
                }
            }
        }

        private void FinishIfDone()
        {
            if (_done < _downloading.Size)
            {
                return;
            }

            ComputerAppDefinition app = _downloading;
            Forget();
            Device.ServerInstall(app);
        }

        private void Forget()
        {
            _downloading = null;
            _done = 0f;
        }
    }
}
