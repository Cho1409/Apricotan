using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SidebarDiagnostics.Devices
{
    public sealed class DeviceBatteryPollContext
    {
        private readonly HashSet<string> _coveredKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public void MarkCovered(DeviceBatteryReading reading)
        {
            if (reading == null || !reading.Percent.HasValue)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(reading.Id))
            {
                _coveredKeys.Add(reading.Id);
            }

            if (reading.MergeKeys != null)
            {
                foreach (string key in reading.MergeKeys)
                {
                    if (!string.IsNullOrWhiteSpace(key))
                    {
                        _coveredKeys.Add(key);
                    }
                }
            }
        }

        public bool IsCovered(params string[] keys)
        {
            if (keys == null)
            {
                return false;
            }

            foreach (string key in keys)
            {
                if (!string.IsNullOrWhiteSpace(key) && _coveredKeys.Contains(key))
                {
                    return true;
                }
            }

            return false;
        }
    }

    public interface IDeviceBatterySource
    {
        string Name { get; }

        /// <summary>Lower value means higher priority when two sources report the same precision tier.</summary>
        int Priority { get; }

        Task<IReadOnlyList<DeviceBatteryReading>> PollAsync(DeviceBatteryPollContext context, CancellationToken cancellationToken);
    }
}
