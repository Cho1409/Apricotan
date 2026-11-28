using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace SidebarDiagnostics.Devices
{
    public sealed class XInputBatterySource : IDeviceBatterySource
    {
        private const byte BATTERY_DEVTYPE_GAMEPAD = 0x00;

        private const byte BATTERY_TYPE_DISCONNECTED = 0x00;
        private const byte BATTERY_TYPE_WIRED = 0x01;
        private const byte BATTERY_TYPE_ALKALINE = 0x02;
        private const byte BATTERY_TYPE_NIMH = 0x03;

        private const byte BATTERY_LEVEL_EMPTY = 0x00;
        private const byte BATTERY_LEVEL_LOW = 0x01;
        private const byte BATTERY_LEVEL_MEDIUM = 0x02;
        private const byte BATTERY_LEVEL_FULL = 0x03;

        private const uint ERROR_SUCCESS = 0;

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_BATTERY_INFORMATION
        {
            public byte BatteryType;
            public byte BatteryLevel;
        }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetBatteryInformation")]
        private static extern uint XInputGetBatteryInformation(uint dwUserIndex, byte devType, out XINPUT_BATTERY_INFORMATION pBatteryInformation);

        public string Name => "XInput";

        public int Priority => 4;

        public Task<IReadOnlyList<DeviceBatteryReading>> PollAsync(DeviceBatteryPollContext context, CancellationToken cancellationToken)
        {
            var results = new List<DeviceBatteryReading>();

            for (uint slot = 0; slot < 4; slot++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                uint rc;
                XINPUT_BATTERY_INFORMATION info;
                try
                {
                    rc = XInputGetBatteryInformation(slot, BATTERY_DEVTYPE_GAMEPAD, out info);
                }
                catch (DllNotFoundException)
                {
                    break;
                }
                catch (EntryPointNotFoundException)
                {
                    break;
                }

                if (rc != ERROR_SUCCESS || info.BatteryType == BATTERY_TYPE_DISCONNECTED)
                {
                    continue;
                }

                bool hasWirelessBattery = info.BatteryType == BATTERY_TYPE_ALKALINE || info.BatteryType == BATTERY_TYPE_NIMH;
                CoarseBatteryLevel? coarse = hasWirelessBattery ? MapLevel(info.BatteryLevel) : (CoarseBatteryLevel?)null;

                results.Add(new DeviceBatteryReading
                {
                    Id = "xinput_" + slot,
                    Name = slot == 0 ? "Xbox Controller" : string.Format("Xbox Controller #{0}", slot + 1),
                    Kind = DeviceKind.Controller,
                    Connection = info.BatteryType == BATTERY_TYPE_WIRED ? DeviceConnection.Usb : DeviceConnection.WirelessAdapter,
                    Percent = null,
                    CoarseLevel = coarse,
                    IsCharging = null,
                    SourceName = Name,
                    SourcePriority = Priority,
                    IsConnected = true,
                    MergeKeys = new[] { "xinput_" + slot }
                });
            }

            return Task.FromResult<IReadOnlyList<DeviceBatteryReading>>(results);
        }

        public static CoarseBatteryLevel MapLevel(byte level)
        {
            switch (level)
            {
                case BATTERY_LEVEL_EMPTY: return CoarseBatteryLevel.Empty;
                case BATTERY_LEVEL_LOW: return CoarseBatteryLevel.Low;
                case BATTERY_LEVEL_MEDIUM: return CoarseBatteryLevel.Medium;
                case BATTERY_LEVEL_FULL: return CoarseBatteryLevel.Full;
                default: return CoarseBatteryLevel.Unknown;
            }
        }
    }
}
