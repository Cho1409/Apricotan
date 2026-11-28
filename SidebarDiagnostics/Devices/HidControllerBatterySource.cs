using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HidSharp;

namespace SidebarDiagnostics.Devices
{
    public static class SonyHidBatteryParser
    {
        public const int SonyVendorId = 0x054C;
        public const int PidDualSense = 0x0CE6;
        public const int PidDualSenseEdge = 0x0DF2;
        public const int PidDualShock4V1 = 0x05C4;
        public const int PidDualShock4V2 = 0x09CC;

        public static bool IsSupportedSonyProduct(int vendorId, int productId)
        {
            if (vendorId != SonyVendorId)
            {
                return false;
            }

            return productId == PidDualSense ||
                   productId == PidDualSenseEdge ||
                   productId == PidDualShock4V1 ||
                   productId == PidDualShock4V2;
        }

        public static bool IsDualSense(int productId)
        {
            return productId == PidDualSense || productId == PidDualSenseEdge;
        }

        public static bool IsDualShock4(int productId)
        {
            return productId == PidDualShock4V1 || productId == PidDualShock4V2;
        }

        public static string GetDefaultName(int productId)
        {
            switch (productId)
            {
                case PidDualSense: return "DualSense Wireless Controller";
                case PidDualSenseEdge: return "DualSense Edge Wireless Controller";
                case PidDualShock4V1:
                case PidDualShock4V2: return "DualShock 4 Wireless Controller";
                default: return "PlayStation Controller";
            }
        }

        /// <summary>
        /// Parses DualSense (USB report 0x01, len >= 54; Bluetooth report 0x31, len >= 55) battery fields.
        /// Mirrors Linux drivers/hid/hid-playstation.c dualsense_parse_report.
        /// </summary>
        public static bool TryParseDualSense(byte[] report, bool isBluetooth, out int percent, out bool isCharging)
        {
            percent = 0;
            isCharging = false;

            if (report == null || report.Length == 0)
            {
                return false;
            }

            byte reportId = report[0];
            int statusOffset;

            if (!isBluetooth && reportId == 0x01 && report.Length >= 54)
            {
                statusOffset = 53;
            }
            else if (isBluetooth && reportId == 0x31 && report.Length >= 55)
            {
                statusOffset = 54;
            }
            else if (reportId == 0x31 && report.Length >= 55)
            {
                statusOffset = 54;
            }
            else if (reportId == 0x01 && report.Length >= 64)
            {
                // Full-length USB report 0x01 (Bluetooth minimal report 0x01 is only 10 bytes and has no battery).
                statusOffset = 53;
            }
            else
            {
                return false;
            }

            byte status0 = report[statusOffset];
            int batteryData = status0 & 0x0F;
            int chargingStatus = (status0 & 0xF0) >> 4;

            switch (chargingStatus)
            {
                case 0x0: // Discharging
                    percent = Math.Min(batteryData * 10 + 5, 100);
                    isCharging = false;
                    return true;

                case 0x1: // Charging
                    percent = Math.Min(batteryData * 10 + 5, 100);
                    isCharging = true;
                    return true;

                case 0x2: // Full / charged
                    percent = 100;
                    isCharging = false;
                    return true;

                default:
                    // 0xA (voltage/temp out of range), 0xB (temp error), 0xF (charging error)
                    return false;
            }
        }

        /// <summary>
        /// Parses DualShock 4 (USB report 0x01, len >= 31; Bluetooth report 0x11, len >= 33) battery fields.
        /// Mirrors Linux drivers/hid/hid-playstation.c dualshock4_parse_report.
        /// </summary>
        public static bool TryParseDualShock4(byte[] report, bool isBluetooth, out int percent, out bool isCharging)
        {
            percent = 0;
            isCharging = false;

            if (report == null || report.Length == 0)
            {
                return false;
            }

            byte reportId = report[0];
            int statusOffset;

            if (!isBluetooth && reportId == 0x01 && report.Length >= 31)
            {
                statusOffset = 30;
            }
            else if (isBluetooth && reportId == 0x11 && report.Length >= 33)
            {
                statusOffset = 32;
            }
            else if (reportId == 0x11 && report.Length >= 33)
            {
                statusOffset = 32;
            }
            else if (reportId == 0x01 && report.Length >= 64)
            {
                // Full-length USB report 0x01 (BT minimal 0x01 is 10 bytes and carries no battery).
                statusOffset = 30;
            }
            else
            {
                return false;
            }

            byte status0 = report[statusOffset];
            int batteryData = status0 & 0x0F;
            bool cableConnected = (status0 & 0x10) != 0;

            if (cableConnected)
            {
                if (batteryData < 10)
                {
                    percent = Math.Min(batteryData * 10 + 5, 100);
                    isCharging = true;
                }
                else if (batteryData == 10 || batteryData == 11)
                {
                    percent = 100;
                    isCharging = false;
                }
                else
                {
                    return false;
                }
            }
            else
            {
                if (batteryData > 10)
                {
                    return false;
                }

                percent = Math.Min(batteryData * 10 + 5, 100);
                isCharging = false;
            }

            return true;
        }
    }

    public sealed class HidControllerBatterySource : IDeviceBatterySource
    {
        public string Name => "HID Controller";

        public int Priority => 5;

        public Task<IReadOnlyList<DeviceBatteryReading>> PollAsync(DeviceBatteryPollContext context, CancellationToken cancellationToken)
        {
            var results = new List<DeviceBatteryReading>();
            HidDevice[] devices;

            try
            {
                devices = DeviceList.Local
                    .GetHidDevices(SonyHidBatteryParser.SonyVendorId)
                    .Where(d => SonyHidBatteryParser.IsSupportedSonyProduct(d.VendorID, d.ProductID))
                    .ToArray();
            }
            catch
            {
                return Task.FromResult<IReadOnlyList<DeviceBatteryReading>>(results);
            }

            foreach (HidDevice device in devices)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    DeviceBatteryReading reading = TryReadSonyDevice(device);
                    if (reading != null)
                    {
                        results.Add(reading);
                    }
                }
                catch
                {
                    // Skip a single busy or inaccessible HID device without disabling the whole source.
                }
            }

            return Task.FromResult<IReadOnlyList<DeviceBatteryReading>>(results);
        }

        private DeviceBatteryReading TryReadSonyDevice(HidDevice device)
        {
            int maxInputLen = device.GetMaxInputReportLength();
            if (maxInputLen < 31)
            {
                return null;
            }

            bool isBluetooth = IsBluetoothHidPath(device.DevicePath) || maxInputLen >= 78;

            string serial = null;
            try { serial = device.GetSerialNumber(); } catch { }

            string productName = null;
            try { productName = device.GetProductName(); } catch { }

            string displayName = DeviceBatteryIdentity.SanitizeDisplayName(productName)
                ?? SonyHidBatteryParser.GetDefaultName(device.ProductID);

            var mergeKeys = new List<string>();
            string stableId = null;

            string btFromSerial = DeviceBatteryIdentity.HashBluetoothAddress(serial);
            if (!string.IsNullOrEmpty(btFromSerial))
            {
                stableId = btFromSerial;
                mergeKeys.Add(btFromSerial);
            }

            string vidPidKey = string.Format("vidpid_{0:x4}_{1:x4}", device.VendorID, device.ProductID);
            if (!string.IsNullOrWhiteSpace(serial))
            {
                string serialKey = DeviceBatteryIdentity.HashGenericId("hid", vidPidKey + ":" + serial);
                mergeKeys.Add(serialKey);
                stableId ??= serialKey;
            }
            else
            {
                string pathKey = DeviceBatteryIdentity.HashGenericId("hid", vidPidKey + ":" + device.DevicePath);
                mergeKeys.Add(pathKey);
                stableId ??= pathKey;
            }
            mergeKeys.Add(vidPidKey);

            int? parsedPercent = null;
            bool? parsedCharging = null;

            // Read input reports ONLY; never send output or feature reports.
            var openConfig = new OpenConfiguration();
            openConfig.SetOption(OpenOption.Priority, OpenPriority.Low);

            if (device.TryOpen(openConfig, out HidStream stream))
            {
                using (stream)
                {
                    stream.ReadTimeout = 250;
                    byte[] buffer = new byte[maxInputLen];

                    // Read up to 2 reports in case the first buffered report is stale/empty.
                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        int bytesRead;
                        try
                        {
                            bytesRead = stream.Read(buffer, 0, buffer.Length);
                        }
                        catch (TimeoutException)
                        {
                            break;
                        }

                        if (bytesRead <= 0)
                        {
                            break;
                        }

                        byte[] slice = bytesRead == buffer.Length ? buffer : buffer.Take(bytesRead).ToArray();
                        bool ok = SonyHidBatteryParser.IsDualSense(device.ProductID)
                            ? SonyHidBatteryParser.TryParseDualSense(slice, isBluetooth, out int pct, out bool chg)
                            : SonyHidBatteryParser.TryParseDualShock4(slice, isBluetooth, out pct, out chg);

                        if (ok)
                        {
                            parsedPercent = pct;
                            parsedCharging = chg;
                            break;
                        }
                    }
                }
            }

            return new DeviceBatteryReading
            {
                Id = stableId,
                Name = displayName,
                Kind = DeviceKind.Controller,
                Connection = isBluetooth ? DeviceConnection.Bluetooth : DeviceConnection.Usb,
                Percent = parsedPercent,
                CoarseLevel = null,
                IsCharging = parsedCharging,
                SourceName = Name,
                SourcePriority = Priority,
                IsConnected = true,
                MergeKeys = mergeKeys
            };
        }

        private static bool IsBluetoothHidPath(string devicePath)
        {
            if (string.IsNullOrEmpty(devicePath))
            {
                return false;
            }

            return devicePath.IndexOf("{00001124-0000-1000-8000-00805f9b34fb}", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   devicePath.IndexOf("bth", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
