using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using SidebarDiagnostics.Monitoring;
using SidebarDiagnostics.Utilities;

namespace SidebarDiagnostics.Devices
{
    public enum DevicePromptAction : byte
    {
        NotNow = 0,
        Monitor = 1,
        Never = 2
    }

    public static class FullscreenNotificationChecker
    {
        public enum QUERY_USER_NOTIFICATION_STATE
        {
            QUNS_NOT_PRESENT = 1,
            QUNS_BUSY = 2,
            QUNS_RUNNING_D3D_FULL_SCREEN = 3,
            QUNS_PRESENTATION_MODE = 4,
            QUNS_ACCEPTS_NOTIFICATIONS = 5,
            QUNS_QUIET_TIME = 6,
            QUNS_APP = 7
        }

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE pquns);

        public static bool IsSuppressingState(QUERY_USER_NOTIFICATION_STATE state)
        {
            return state == QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY ||
                   state == QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN ||
                   state == QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE;
        }

        public static bool IsFullscreenAppActive()
        {
            try
            {
                int hr = SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE state);
                if (hr == 0)
                {
                    return IsSuppressingState(state);
                }
            }
            catch
            {
            }

            return false;
        }
    }

    /// <summary>
    /// Pure, clock- and fullscreen-injectable decision policy for first-connect device prompts.
    /// </summary>
    public sealed class DevicePromptPolicy
    {
        public static readonly TimeSpan NotNowCooldown = TimeSpan.FromDays(1);

        private sealed class NotNowRecord
        {
            public DateTime LastNotNowUtc { get; set; }
            public bool SawDisconnect { get; set; }
        }

        private readonly Func<DateTime> _utcNow;
        private readonly Func<bool> _isFullscreenActive;
        private readonly object _lock = new object();

        private readonly Queue<DeviceBatteryReading> _queue = new Queue<DeviceBatteryReading>();
        private readonly HashSet<string> _queuedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, NotNowRecord> _notNow = new Dictionary<string, NotNowRecord>(StringComparer.OrdinalIgnoreCase);
        private DeviceBatteryReading _activePrompt;

        public DevicePromptPolicy(Func<DateTime> utcNow = null, Func<bool> isFullscreenActive = null)
        {
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _isFullscreenActive = isFullscreenActive ?? FullscreenNotificationChecker.IsFullscreenAppActive;
        }

        public DeviceBatteryReading ActivePrompt
        {
            get
            {
                lock (_lock)
                {
                    return _activePrompt?.Clone();
                }
            }
        }

        public int PendingCount
        {
            get
            {
                lock (_lock)
                {
                    return _queue.Count;
                }
            }
        }

        public DeviceBatteryReading EvaluateSnapshot(IReadOnlyList<DeviceBatteryReading> snapshot, MonitorConfig devicesConfig)
        {
            lock (_lock)
            {
                DateTime now = _utcNow();
                var connectedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (snapshot != null)
                {
                    foreach (DeviceBatteryReading r in snapshot)
                    {
                        if (r != null && r.IsConnected && !string.IsNullOrWhiteSpace(r.Id))
                        {
                            connectedIds.Add(r.Id);
                        }
                    }
                }

                // Track disconnects for devices previously answered "Not now".
                foreach (KeyValuePair<string, NotNowRecord> kv in _notNow)
                {
                    if (!connectedIds.Contains(kv.Key))
                    {
                        kv.Value.SawDisconnect = true;
                    }
                }

                // Drop queued items that disconnected before being shown.
                if (_queue.Count > 0)
                {
                    int count = _queue.Count;
                    for (int i = 0; i < count; i++)
                    {
                        DeviceBatteryReading item = _queue.Dequeue();
                        if (connectedIds.Contains(item.Id))
                        {
                            _queue.Enqueue(item);
                        }
                        else
                        {
                            _queuedIds.Remove(item.Id);
                        }
                    }
                }

                if (!IsAskEnabled(devicesConfig))
                {
                    _queue.Clear();
                    _queuedIds.Clear();
                    return null;
                }

                HashSet<string> configuredIds = GetConfiguredIds(devicesConfig);

                if (snapshot != null)
                {
                    foreach (DeviceBatteryReading reading in snapshot)
                    {
                        if (reading == null || !reading.IsConnected || !reading.HasBattery || string.IsNullOrWhiteSpace(reading.Id))
                        {
                            continue;
                        }

                        if (configuredIds.Contains(reading.Id))
                        {
                            continue;
                        }

                        if (_activePrompt != null && string.Equals(_activePrompt.Id, reading.Id, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        if (_queuedIds.Contains(reading.Id))
                        {
                            continue;
                        }

                        if (_notNow.TryGetValue(reading.Id, out NotNowRecord rec))
                        {
                            if (!rec.SawDisconnect || (now - rec.LastNotNowUtc) < NotNowCooldown)
                            {
                                continue;
                            }
                        }

                        _queue.Enqueue(reading.Clone());
                        _queuedIds.Add(reading.Id);
                    }
                }

                return TryDequeueLocked(devicesConfig);
            }
        }

        public DeviceBatteryReading TryDequeuePending(MonitorConfig devicesConfig)
        {
            lock (_lock)
            {
                if (!IsAskEnabled(devicesConfig))
                {
                    _queue.Clear();
                    _queuedIds.Clear();
                    return null;
                }

                return TryDequeueLocked(devicesConfig);
            }
        }

        public void RecordAnswer(string deviceId, DevicePromptAction action)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return;
            }

            lock (_lock)
            {
                if (_activePrompt != null && string.Equals(_activePrompt.Id, deviceId, StringComparison.OrdinalIgnoreCase))
                {
                    _activePrompt = null;
                }

                if (action == DevicePromptAction.NotNow)
                {
                    _notNow[deviceId] = new NotNowRecord
                    {
                        LastNotNowUtc = _utcNow(),
                        SawDisconnect = false
                    };
                }
                else
                {
                    _notNow.Remove(deviceId);
                }
            }
        }

        private DeviceBatteryReading TryDequeueLocked(MonitorConfig devicesConfig)
        {
            if (_activePrompt != null || _queue.Count == 0)
            {
                return null;
            }

            if (_isFullscreenActive())
            {
                return null;
            }

            HashSet<string> configuredIds = GetConfiguredIds(devicesConfig);

            while (_queue.Count > 0)
            {
                DeviceBatteryReading next = _queue.Dequeue();
                _queuedIds.Remove(next.Id);

                if (configuredIds.Contains(next.Id))
                {
                    continue;
                }

                _activePrompt = next;
                return next.Clone();
            }

            return null;
        }

        private static bool IsAskEnabled(MonitorConfig devicesConfig)
        {
            if (devicesConfig?.Params == null)
            {
                return true;
            }

            ConfigParam param = devicesConfig.Params.FirstOrDefault(p => p != null && p.Key == ParamKey.DeviceAskOnConnect);
            if (param == null || !(param.Value is bool enabled))
            {
                return true;
            }

            return enabled;
        }

        private static HashSet<string> GetConfiguredIds(MonitorConfig devicesConfig)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (devicesConfig?.Hardware == null)
            {
                return set;
            }

            foreach (HardwareConfig hc in devicesConfig.Hardware)
            {
                if (hc != null && !string.IsNullOrWhiteSpace(hc.ID))
                {
                    set.Add(hc.ID);
                }
            }

            return set;
        }
    }

    public sealed class DevicePromptHost
    {
        private static readonly Lazy<DevicePromptHost> _instance = new Lazy<DevicePromptHost>(() => new DevicePromptHost());

        public static DevicePromptHost Instance => _instance.Value;

        private readonly DevicePromptPolicy _policy = new DevicePromptPolicy();
        private DispatcherTimer _fullscreenWaitTimer;
        private DevicePromptWindow _activeWindow;
        private bool _started;

        private DevicePromptHost() { }

        public void Start()
        {
            if (_started)
            {
                return;
            }

            _started = true;
            DeviceBatteryService.Instance.DevicesUpdated += OnDevicesUpdated;
        }

        public void Stop()
        {
            if (!_started)
            {
                return;
            }

            _started = false;
            DeviceBatteryService.Instance.DevicesUpdated -= OnDevicesUpdated;

            UiNotify.Post(this, "StopPromptHost", () =>
            {
                StopFullscreenTimer();
                try { _activeWindow?.Close(); } catch { }
                _activeWindow = null;
            });
        }

        private void OnDevicesUpdated(IReadOnlyList<DeviceBatteryReading> snapshot)
        {
            if (!_started)
            {
                return;
            }

            MonitorConfig devicesCfg = GetDevicesMonitorConfig();
            DeviceBatteryReading toShow = _policy.EvaluateSnapshot(snapshot, devicesCfg);

            if (toShow != null)
            {
                UiNotify.Post(this, "ShowDevicePrompt", () => ShowPromptWindow(toShow));
            }
            else if (_policy.PendingCount > 0 && _policy.ActivePrompt == null)
            {
                UiNotify.Post(this, "EnsureFullscreenTimer", EnsureFullscreenTimer);
            }
        }

        private void ShowPromptWindow(DeviceBatteryReading device)
        {
            if (!_started || device == null)
            {
                return;
            }

            StopFullscreenTimer();

            if (_activeWindow != null)
            {
                try { _activeWindow.Close(); } catch { }
                _activeWindow = null;
            }

            try
            {
                var window = new DevicePromptWindow(device);
                _activeWindow = window;
                window.PromptCompleted += (sender, action) => OnPromptCompleted(device, action);
                window.Show();
            }
            catch (Exception ex)
            {
                _activeWindow = null;
                _policy.RecordAnswer(device.Id, DevicePromptAction.NotNow);
                ErrorLog.Write("DevicePromptHost: failed to show popup: " + DeviceBatteryIdentity.SanitizeLogText(ex.Message));
            }
        }

        private void OnPromptCompleted(DeviceBatteryReading device, DevicePromptAction action)
        {
            _activeWindow = null;
            _policy.RecordAnswer(device.Id, action);

            try
            {
                if (action == DevicePromptAction.Monitor)
                {
                    ApplyMonitorChoice(device);
                }
                else if (action == DevicePromptAction.Never)
                {
                    ApplyNeverChoice(device);
                }
            }
            catch (Exception ex)
            {
                ErrorLog.Write("DevicePromptHost: failed to apply prompt choice: " + DeviceBatteryIdentity.SanitizeLogText(ex.Message));
            }

            MonitorConfig devicesCfg = GetDevicesMonitorConfig();
            DeviceBatteryReading next = _policy.TryDequeuePending(devicesCfg);
            if (next != null)
            {
                ShowPromptWindow(next);
            }
            else if (_policy.PendingCount > 0)
            {
                EnsureFullscreenTimer();
            }
        }

        private static void ApplyMonitorChoice(DeviceBatteryReading device)
        {
            Framework.Settings settings = Framework.Settings.Instance;
            settings.MonitorConfig = MonitorConfig.CheckConfig(settings.MonitorConfig);
            MonitorConfig devicesCfg = settings.MonitorConfig.FirstOrDefault(c => c.Type == MonitorType.Devices);
            if (devicesCfg == null)
            {
                return;
            }

            devicesCfg.Enabled = true;

            var list = new List<HardwareConfig>(devicesCfg.Hardware ?? Array.Empty<HardwareConfig>());
            HardwareConfig existing = list.FirstOrDefault(h => h != null && string.Equals(h.ID, device.Id, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.Enabled = true;
                existing.Dismissed = false;
                existing.ActualName = device.Name;
            }
            else
            {
                byte maxOrder = list.Count > 0 ? list.Max(h => h.Order) : (byte)0;
                byte nextOrder = maxOrder < byte.MaxValue ? (byte)(maxOrder + 1) : byte.MaxValue;
                list.Add(new HardwareConfig
                {
                    ID = device.Id,
                    Name = null,
                    ActualName = device.Name,
                    Enabled = true,
                    Dismissed = false,
                    Order = nextOrder
                });
            }

            devicesCfg.Hardware = list.ToArray();
            settings.Save();

            Sidebar sidebar = App.Current?.Sidebar;
            if (sidebar != null)
            {
                sidebar.RefreshDevicesPanel();
            }
        }

        private static void ApplyNeverChoice(DeviceBatteryReading device)
        {
            Framework.Settings settings = Framework.Settings.Instance;
            settings.MonitorConfig = MonitorConfig.CheckConfig(settings.MonitorConfig);
            MonitorConfig devicesCfg = settings.MonitorConfig.FirstOrDefault(c => c.Type == MonitorType.Devices);
            if (devicesCfg == null)
            {
                return;
            }

            var list = new List<HardwareConfig>(devicesCfg.Hardware ?? Array.Empty<HardwareConfig>());
            HardwareConfig existing = list.FirstOrDefault(h => h != null && string.Equals(h.ID, device.Id, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.Enabled = false;
                existing.Dismissed = true;
                existing.ActualName = device.Name;
            }
            else
            {
                list.Add(new HardwareConfig
                {
                    ID = device.Id,
                    Name = null,
                    ActualName = device.Name,
                    Enabled = false,
                    Dismissed = true,
                    Order = 0
                });
            }

            devicesCfg.Hardware = list.ToArray();
            settings.Save();
        }

        private void EnsureFullscreenTimer()
        {
            if (_fullscreenWaitTimer != null || _policy.PendingCount == 0 || _policy.ActivePrompt != null)
            {
                return;
            }

            if (Application.Current?.Dispatcher == null)
            {
                return;
            }

            _fullscreenWaitTimer = new DispatcherTimer(DispatcherPriority.Background, Application.Current.Dispatcher)
            {
                Interval = TimeSpan.FromSeconds(3)
            };
            _fullscreenWaitTimer.Tick += FullscreenWaitTimer_Tick;
            _fullscreenWaitTimer.Start();
        }

        private void StopFullscreenTimer()
        {
            if (_fullscreenWaitTimer != null)
            {
                _fullscreenWaitTimer.Stop();
                _fullscreenWaitTimer.Tick -= FullscreenWaitTimer_Tick;
                _fullscreenWaitTimer = null;
            }
        }

        private void FullscreenWaitTimer_Tick(object sender, EventArgs e)
        {
            if (!_started || _policy.PendingCount == 0)
            {
                StopFullscreenTimer();
                return;
            }

            MonitorConfig devicesCfg = GetDevicesMonitorConfig();
            DeviceBatteryReading next = _policy.TryDequeuePending(devicesCfg);
            if (next != null)
            {
                StopFullscreenTimer();
                ShowPromptWindow(next);
            }
        }

        private static MonitorConfig GetDevicesMonitorConfig()
        {
            try
            {
                MonitorConfig[] configs = Framework.Settings.Instance?.MonitorConfig;
                return configs?.FirstOrDefault(c => c != null && c.Type == MonitorType.Devices);
            }
            catch
            {
                return null;
            }
        }
    }
}
