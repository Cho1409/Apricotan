using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using global::Windows.Devices.Bluetooth;
using global::Windows.Devices.Bluetooth.GenericAttributeProfile;
using global::Windows.Devices.Enumeration;
using global::Windows.Storage.Streams;

namespace SidebarDiagnostics.Devices
{
    public sealed class BleGattBatterySource : IDeviceBatterySource
    {
        private static readonly TimeSpan PerDeviceTimeout = TimeSpan.FromSeconds(5);

        private static readonly string[] AdditionalProperties = new[]
        {
            "System.Devices.ContainerId",
            "System.Devices.Aep.DeviceAddress",
            "System.Devices.Aep.Category"
        };

        public string Name => "Bluetooth LE GATT";

        public int Priority => 2;

        public async Task<IReadOnlyList<DeviceBatteryReading>> PollAsync(DeviceBatteryPollContext context, CancellationToken cancellationToken)
        {
            var results = new List<DeviceBatteryReading>();

            string selector = BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
            DeviceInformationCollection devices = await DeviceInformation.FindAllAsync(selector, AdditionalProperties)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);

            if (devices == null || devices.Count == 0)
            {
                return results;
            }

            foreach (DeviceInformation devInfo in devices)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (devInfo == null)
                {
                    continue;
                }

                Guid containerId = TryGetGuidProperty(devInfo.Properties, "System.Devices.ContainerId");
                string ctrKey = DeviceBatteryIdentity.HashContainerId(containerId);
                string rawAddr = TryGetStringProperty(devInfo.Properties, "System.Devices.Aep.DeviceAddress");
                string btKey = DeviceBatteryIdentity.HashBluetoothAddress(rawAddr);

                // Skip connected BLE devices already covered with an exact % by Source 1 (PnP).
                if (context != null && context.IsCovered(btKey, ctrKey))
                {
                    continue;
                }

                using (var deviceCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    deviceCts.CancelAfter(PerDeviceTimeout);

                    try
                    {
                        DeviceBatteryReading reading = await ReadBleBatteryAsync(devInfo, btKey, ctrKey, deviceCts.Token).ConfigureAwait(false);
                        if (reading != null)
                        {
                            if (reading.Percent.HasValue)
                            {
                                context?.MarkCovered(reading);
                            }

                            results.Add(reading);
                        }
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        // Single BLE device timed out; skip it without failing the whole source.
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch
                    {
                        // Single BLE device unreachable or does not expose Battery Service; skip it.
                    }
                }
            }

            return results;
        }

        private async Task<DeviceBatteryReading> ReadBleBatteryAsync(
            DeviceInformation devInfo,
            string btKey,
            string ctrKey,
            CancellationToken ct)
        {
            using (BluetoothLEDevice bleDevice = await BluetoothLEDevice.FromIdAsync(devInfo.Id).AsTask(ct).ConfigureAwait(false))
            {
                if (bleDevice == null || bleDevice.ConnectionStatus != BluetoothConnectionStatus.Connected)
                {
                    return null;
                }

                btKey ??= DeviceBatteryIdentity.HashBluetoothAddress(bleDevice.BluetoothAddress);

                // Check again in case BluetoothAddress resolved a key already covered by PnP.
                string stableId = btKey ?? ctrKey ?? DeviceBatteryIdentity.HashGenericId("ble", devInfo.Id);
                var mergeKeys = new List<string> { stableId };
                if (!string.IsNullOrEmpty(btKey) && !mergeKeys.Contains(btKey)) mergeKeys.Add(btKey);
                if (!string.IsNullOrEmpty(ctrKey) && !mergeKeys.Contains(ctrKey)) mergeKeys.Add(ctrKey);

                // Read-only GATT Battery Service (0x180F) -> Battery Level characteristic (0x2A19).
                // Never pair, never write (not even CCCD descriptors).
                GattDeviceServicesResult svcResult = await bleDevice.GetGattServicesForUuidAsync(
                    GattServiceUuids.Battery,
                    BluetoothCacheMode.Uncached).AsTask(ct).ConfigureAwait(false);

                if (svcResult == null || svcResult.Status != GattCommunicationStatus.Success || svcResult.Services.Count == 0)
                {
                    svcResult = await bleDevice.GetGattServicesForUuidAsync(
                        GattServiceUuids.Battery,
                        BluetoothCacheMode.Cached).AsTask(ct).ConfigureAwait(false);
                }

                if (svcResult == null || svcResult.Status != GattCommunicationStatus.Success || svcResult.Services.Count == 0)
                {
                    return null;
                }

                int? percent = null;

                foreach (GattDeviceService service in svcResult.Services)
                {
                    using (service)
                    {
                        GattCharacteristicsResult charResult = await service.GetCharacteristicsForUuidAsync(
                            GattCharacteristicUuids.BatteryLevel,
                            BluetoothCacheMode.Uncached).AsTask(ct).ConfigureAwait(false);

                        if (charResult == null || charResult.Status != GattCommunicationStatus.Success || charResult.Characteristics.Count == 0)
                        {
                            charResult = await service.GetCharacteristicsForUuidAsync(
                                GattCharacteristicUuids.BatteryLevel,
                                BluetoothCacheMode.Cached).AsTask(ct).ConfigureAwait(false);
                        }

                        if (charResult == null || charResult.Status != GattCommunicationStatus.Success)
                        {
                            continue;
                        }

                        foreach (GattCharacteristic characteristic in charResult.Characteristics)
                        {
                            if (!characteristic.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Read))
                            {
                                continue;
                            }

                            GattReadResult readResult = await characteristic.ReadValueAsync(BluetoothCacheMode.Uncached)
                                .AsTask(ct)
                                .ConfigureAwait(false);

                            if (readResult == null || readResult.Status != GattCommunicationStatus.Success || readResult.Value == null || readResult.Value.Length == 0)
                            {
                                readResult = await characteristic.ReadValueAsync(BluetoothCacheMode.Cached)
                                    .AsTask(ct)
                                    .ConfigureAwait(false);
                            }

                            if (readResult != null && readResult.Status == GattCommunicationStatus.Success && readResult.Value != null && readResult.Value.Length >= 1)
                            {
                                using (DataReader reader = DataReader.FromBuffer(readResult.Value))
                                {
                                    byte raw = reader.ReadByte();
                                    if (raw <= 100)
                                    {
                                        percent = raw;
                                        break;
                                    }
                                }
                            }
                        }

                        if (percent.HasValue)
                        {
                            break;
                        }
                    }
                }

                if (!percent.HasValue)
                {
                    return null;
                }

                string displayName = DeviceBatteryIdentity.SanitizeDisplayName(bleDevice.Name)
                    ?? DeviceBatteryIdentity.SanitizeDisplayName(devInfo.Name)
                    ?? "Bluetooth LE Device";

                string category = TryGetCategoryProperty(devInfo.Properties, "System.Devices.Aep.Category");

                return new DeviceBatteryReading
                {
                    Id = stableId,
                    Name = displayName,
                    Kind = DeviceBatteryIdentity.ClassifyKind(displayName, category),
                    Connection = DeviceConnection.Bluetooth,
                    Percent = percent,
                    CoarseLevel = null,
                    IsCharging = null,
                    SourceName = Name,
                    SourcePriority = Priority,
                    IsConnected = true,
                    MergeKeys = mergeKeys
                };
            }
        }

        private static Guid TryGetGuidProperty(IReadOnlyDictionary<string, object> props, string key)
        {
            if (props != null && props.TryGetValue(key, out object val))
            {
                if (val is Guid g) return g;
                if (val is string s && Guid.TryParse(s, out Guid parsed)) return parsed;
            }

            return Guid.Empty;
        }

        private static string TryGetStringProperty(IReadOnlyDictionary<string, object> props, string key)
        {
            if (props != null && props.TryGetValue(key, out object val) && val is string s && !string.IsNullOrWhiteSpace(s))
            {
                return s.Trim();
            }

            return null;
        }

        private static string TryGetCategoryProperty(IReadOnlyDictionary<string, object> props, string key)
        {
            if (props == null || !props.TryGetValue(key, out object val) || val == null)
            {
                return null;
            }

            if (val is string s) return s;
            if (val is IEnumerable<string> seq) return string.Join(" ", seq);
            return null;
        }
    }
}
