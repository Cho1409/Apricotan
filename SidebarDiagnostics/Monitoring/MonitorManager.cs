using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Windows.Media;
using LibreHardwareMonitor.Hardware;
using SidebarDiagnostics.Framework;

namespace SidebarDiagnostics.Monitoring
{
    public class MonitorManager : INotifyPropertyChanged, IDisposable
    {
        public MonitorManager(MonitorPanel[] panels)
        {
            MonitorPanels = panels ?? Array.Empty<MonitorPanel>();
        }

        public MonitorManager(MonitorConfig[] config)
        {
            try
            {
                bool enableCpu = config.Any(c => c.Enabled && c.Type == MonitorType.CPU);
                bool enableGpu = config.Any(c => c.Enabled && c.Type == MonitorType.GPU);
                bool enableMotherboard = config.Any(c => c.Enabled && (
                    c.Type == MonitorType.Motherboard ||
                    c.Type == MonitorType.Fans ||
                    (c.Type == MonitorType.CPU && c.Metrics.Any(m => m.Enabled && (m.Key == MetricKey.CPUFan || m.Key == MetricKey.CPUVoltage))) ||
                    (c.Type == MonitorType.RAM && c.Metrics.Any(m => m.Enabled && m.Key == MetricKey.RAMVoltage))
                ));
                bool enableMemory = config.Any(c => c.Enabled && c.Type == MonitorType.RAM);
                bool enableBattery = config.Any(c => c.Enabled && c.Type == MonitorType.Battery);
                if (TestHookForceHardwareFail != null && TestHookForceHardwareFail()) throw new ArgumentNullException("identity");
                _computer = new Computer()
                {
                    IsCpuEnabled = enableCpu,
                    IsControllerEnabled = enableMotherboard,
                    IsGpuEnabled = enableGpu,
                    IsStorageEnabled = false,
                    IsMotherboardEnabled = enableMotherboard,
                    IsMemoryEnabled = enableMemory,
                    IsNetworkEnabled = false,
                    IsBatteryEnabled = enableBattery
                };
                _computer.Open();
                _registeredLiveComputer = true;
                Interlocked.Increment(ref _activeLiveComputers);
                _board = GetHardware(HardwareType.Motherboard).FirstOrDefault();

                UpdateBoard();

                MonitorPanels = config.Where(c => c.Enabled).OrderByDescending(c => c.Order).Select(c => NewPanel(c)).Where(p => p != null).ToArray();
            }
            catch (Exception e)
            {
                Utilities.ErrorLog.Write(e);

                if (e is ArgumentNullException) // ArgumentNullException("identity")
                {
                    HardwareLimited = true;
                    try { _computer?.Close(); } catch { }
                    try
                    {
                        _computer = new Computer()
                        {
                            IsCpuEnabled = false,
                            IsControllerEnabled = false,
                            IsGpuEnabled = false,
                            IsStorageEnabled = false,
                            IsMotherboardEnabled = false,
                            IsMemoryEnabled = true,
                            IsNetworkEnabled = false,
                            IsBatteryEnabled = true
                        };
                        _computer.Open();
                        if (!_registeredLiveComputer)
                        {
                            _registeredLiveComputer = true;
                            Interlocked.Increment(ref _activeLiveComputers);
                        }
                        _board = null;
                        
                        MonitorPanels = config.Where(c => c.Enabled).OrderByDescending(c => c.Order).Select(c => NewPanel(c)).Where(p => p != null).ToArray();
                    }
                    catch
                    {
                        MonitorPanels = Array.Empty<MonitorPanel>();
                    }
                }
                else
                {
                    MonitorPanels = Array.Empty<MonitorPanel>();
                }
            }
        }



        public bool HardwareLimited { get; private set; }
        public static Func<bool> TestHookForceHardwareFail { get; set; }

        public string HardwareLimitedReason { get { return global::SidebarDiagnostics.Framework.Resources.HardwareLimitedWarning; } }

        public void Dispose()

        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    foreach (MonitorPanel _panel in MonitorPanels)
                    {
                        _panel.Dispose();
                    }

                    _computer?.Close();
                    if (_registeredLiveComputer)
                    {
                        _registeredLiveComputer = false;
                        Interlocked.Decrement(ref _activeLiveComputers);
                    }

                    _monitorPanels = null;
                    _computer = null;
                    _board = null;
                }

                _disposed = true;
            }
        }

        ~MonitorManager()
        {
            Dispose(false);
        }

        private static readonly MonitorType[] OfflineProbeTypes = new MonitorType[]
        {
            MonitorType.CPU,
            MonitorType.RAM,
            MonitorType.GPU,
            MonitorType.Motherboard,
            MonitorType.Battery,
            MonitorType.Fans
        };

        private static readonly ConcurrentDictionary<MonitorType, HardwareConfig[]> _offlineHardwareCache = new ConcurrentDictionary<MonitorType, HardwareConfig[]>();
        private static readonly SemaphoreSlim _probeLock = new SemaphoreSlim(1, 1);
        private static readonly ConcurrentQueue<MonitorType> _probeQueue = new ConcurrentQueue<MonitorType>();
        private static readonly ConcurrentDictionary<MonitorType, byte> _probeQueued = new ConcurrentDictionary<MonitorType, byte>();
        private static int _cacheGeneration;
        private static int _probeWorkerRunning;

        public static event Action<MonitorType> OfflineHardwareCached;

        public static void InvalidateOfflineHardwareCache()
        {
            Interlocked.Increment(ref _cacheGeneration);
            _offlineHardwareCache.Clear();
        }

        public static bool TryGetCachedOfflineHardware(MonitorType type, out HardwareConfig[] hardware)
        {
            if (_offlineHardwareCache.TryGetValue(type, out HardwareConfig[] cached))
            {
                hardware = CloneHardwareList(cached);
                return true;
            }

            hardware = null;
            return false;
        }

        private static HardwareConfig[] CloneHardwareList(HardwareConfig[] list)
        {
            if (list == null || list.Length == 0)
            {
                return Array.Empty<HardwareConfig>();
            }

            HardwareConfig[] copy = new HardwareConfig[list.Length];
            for (int i = 0; i < list.Length; i++)
            {
                copy[i] = list[i].Clone();
            }
            return copy;
        }

        private bool IsLiveGroupEnabled(MonitorType type)
        {
            if (_computer == null)
            {
                return false;
            }

            switch (type)
            {
                case MonitorType.CPU: return _computer.IsCpuEnabled;
                case MonitorType.RAM: return _computer.IsMemoryEnabled;
                case MonitorType.GPU: return _computer.IsGpuEnabled;
                case MonitorType.Motherboard: return _computer.IsMotherboardEnabled;
                case MonitorType.Battery: return _computer.IsBatteryEnabled;
                case MonitorType.Fans: return _computer.IsMotherboardEnabled;
                default: return false;
            }
        }

        public bool TryGetHardwareCached(MonitorType type, out HardwareConfig[] hardware)
        {
            switch (type)
            {
                case MonitorType.CPU:
                case MonitorType.RAM:
                case MonitorType.GPU:
                case MonitorType.Motherboard:
                case MonitorType.Battery:
                    if (IsLiveGroupEnabled(type))
                    {
                        hardware = GetHardware(type.GetHardwareTypes())
                            .Select(h => new HardwareConfig() { ID = h.Identifier.ToString(), Name = h.Name, ActualName = h.Name })
                            .ToArray();
                        return true;
                    }

                    return TryGetCachedOfflineHardware(type, out hardware);

                case MonitorType.HD:
                    hardware = DriveMonitor.GetHardware().ToArray();
                    return true;

                case MonitorType.Network:
                    hardware = NetworkMonitor.GetHardware().ToArray();
                    return true;

                case MonitorType.AIUsage:
                    hardware = UsageRegistry.GetHardware();
                    return true;

                case MonitorType.Fans:
                    if (IsLiveGroupEnabled(MonitorType.Fans))
                    {
                        hardware = FanMonitor.DiscoverFans(_board);
                        return true;
                    }

                    return TryGetCachedOfflineHardware(MonitorType.Fans, out hardware);

                case MonitorType.Devices:
                    hardware = DeviceMonitor.DiscoverDevices();
                    return true;

                default:
                    throw new ArgumentException("Invalid MonitorType.");
            }
        }

        public HardwareConfig[] GetHardware(MonitorType type)
        {
            return TryGetHardwareCached(type, out HardwareConfig[] hardware)
                ? hardware
                : Array.Empty<HardwareConfig>();
        }

        public void StartOfflineHardwarePrewarm()
        {
            if (_disposed)
            {
                return;
            }

            bool enqueuedAny = false;
            foreach (MonitorType type in OfflineProbeTypes)
            {
                if (IsLiveGroupEnabled(type) || _offlineHardwareCache.ContainsKey(type))
                {
                    continue;
                }

                if (_probeQueued.TryAdd(type, 0))
                {
                    _probeQueue.Enqueue(type);
                    enqueuedAny = true;
                }
            }

            if (enqueuedAny)
            {
                EnsureProbeWorkerRunning();
            }
        }

        private static void EnsureProbeWorkerRunning()
        {
            if (Interlocked.CompareExchange(ref _probeWorkerRunning, 1, 0) != 0)
            {
                return;
            }

            _ = Task.Run(RunProbeWorkerAsync);
        }

        private static async Task RunProbeWorkerAsync()
        {
            try
            {
                while (_probeQueue.TryDequeue(out MonitorType type))
                {
                    _probeQueued.TryRemove(type, out _);

                    if (_offlineHardwareCache.ContainsKey(type))
                    {
                        continue;
                    }

                    await _probeLock.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        if (_offlineHardwareCache.ContainsKey(type))
                        {
                            continue;
                        }

                        int generation = Volatile.Read(ref _cacheGeneration);
                        ProbeOfflineType(type, generation);
                    }
                    finally
                    {
                        _probeLock.Release();
                    }
                }
            }
            catch (Exception ex)
            {
                SidebarDiagnostics.Utilities.ErrorLog.Write(ex);
            }
            finally
            {
                Interlocked.Exchange(ref _probeWorkerRunning, 0);

                if (!_probeQueue.IsEmpty)
                {
                    EnsureProbeWorkerRunning();
                }
            }
        }

        private static void ProbeOfflineType(MonitorType type, int generation)
        {
            var probe = new Computer();
            HardwareConfig[] discovered = Array.Empty<HardwareConfig>();
            HardwareConfig[] discoveredFans = null;
            HardwareConfig[] discoveredBoard = null;

            bool probeMotherboardPair = type == MonitorType.Motherboard || type == MonitorType.Fans;

            try
            {
                switch (type)
                {
                    case MonitorType.CPU: probe.IsCpuEnabled = true; break;
                    case MonitorType.RAM: probe.IsMemoryEnabled = true; break;
                    case MonitorType.GPU: probe.IsGpuEnabled = true; break;
                    case MonitorType.Motherboard:
                    case MonitorType.Fans:
                        probe.IsMotherboardEnabled = true;
                        probe.IsControllerEnabled = true;
                        break;
                    case MonitorType.Battery: probe.IsBatteryEnabled = true; break;
                }

                probe.Open();

                if (probeMotherboardPair)
                {
                    var boardTypes = MonitorType.Motherboard.GetHardwareTypes();
                    discoveredBoard = probe.Hardware
                        .Where(h => boardTypes.Contains(h.HardwareType))
                        .Select(h => new HardwareConfig() { ID = h.Identifier.ToString(), Name = h.Name, ActualName = h.Name })
                        .ToArray();

                    IHardware probeBoard = probe.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Motherboard);
                    probeBoard?.Update();
                    UpdateSubHardwareStatic(probeBoard);
                    discoveredFans = FanMonitor.DiscoverFans(probeBoard);
                }
                else
                {
                    var types = type.GetHardwareTypes();
                    discovered = probe.Hardware
                        .Where(h => types.Contains(h.HardwareType))
                        .Select(h => new HardwareConfig() { ID = h.Identifier.ToString(), Name = h.Name, ActualName = h.Name })
                        .ToArray();
                }
            }
            catch (Exception _ex)
            {
                // probing is best-effort (driver / permission problems): never let it take the
                // Settings window or the app down, just show no devices for this monitor
                SidebarDiagnostics.Utilities.ErrorLog.Write(_ex);
                if (probeMotherboardPair)
                {
                    discoveredBoard = Array.Empty<HardwareConfig>();
                    discoveredFans = Array.Empty<HardwareConfig>();
                }
            }
            finally
            {
                // LibreHardwareMonitor's Computer.Close() unconditionally calls static
                // OpCode.Close() and Mutexes.Close(), which tears down global driver state
                // used by the live Computer and breaks Cpu/Motherboard updates on every tick.
                // Clearing the Is*Enabled flags removes and calls IGroup.Close() on every
                // hardware group opened by this probe without touching static OpCode/Mutexes.
                CloseProbeGroups(probe);
            }

            if (Volatile.Read(ref _cacheGeneration) != generation)
            {
                return;
            }

            if (probeMotherboardPair)
            {
                _offlineHardwareCache[MonitorType.Motherboard] = discoveredBoard ?? Array.Empty<HardwareConfig>();
                _offlineHardwareCache[MonitorType.Fans] = discoveredFans ?? Array.Empty<HardwareConfig>();
                RaiseOfflineHardwareCached(MonitorType.Motherboard);
                RaiseOfflineHardwareCached(MonitorType.Fans);
            }
            else
            {
                _offlineHardwareCache[type] = discovered ?? Array.Empty<HardwareConfig>();
                RaiseOfflineHardwareCached(type);
            }
        }

        private static void CloseProbeGroups(Computer probe)
        {
            if (probe == null)
            {
                return;
            }

            try { probe.IsCpuEnabled = false; } catch { }
            try { probe.IsMemoryEnabled = false; } catch { }
            try { probe.IsGpuEnabled = false; } catch { }
            try { probe.IsMotherboardEnabled = false; } catch { }
            try { probe.IsControllerEnabled = false; } catch { }
            try { probe.IsBatteryEnabled = false; } catch { }
        }

        private static void RaiseOfflineHardwareCached(MonitorType type)
        {
            try
            {
                OfflineHardwareCached?.Invoke(type);
            }
            catch (Exception ex)
            {
                SidebarDiagnostics.Utilities.ErrorLog.Write(ex);
            }
        }

        private static void UpdateSubHardwareStatic(IHardware hardware)
        {
            if (hardware?.SubHardware == null)
            {
                return;
            }

            foreach (IHardware sub in hardware.SubHardware)
            {
                if (sub == null)
                {
                    continue;
                }

                try
                {
                    sub.Update();
                }
                catch { }

                UpdateSubHardwareStatic(sub);
            }
        }

        public void Update()
        {
            if (_computer != null)
            {
                foreach (IHardware hw in _computer.Hardware)
                {
                    hw.Update();
                    UpdateSubHardware(hw);
                }
            }

            foreach (iMonitor _monitor in MonitorPanels.SelectMany(p => p.Monitors))
            {
                _monitor.Update();
            }
        }

        public void NotifyPropertyChanged(string propertyName)
        {
            if (PropertyChanged == null)
            {
                return;
            }

            UiNotify.Post(this, propertyName, () =>
            {
                var _h = PropertyChanged;
                if (_h != null) _h(this, new PropertyChangedEventArgs(propertyName));
            });
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private IEnumerable<IHardware> GetHardware(params HardwareType[] types)
        {
            return _computer == null ? Enumerable.Empty<IHardware>() : _computer.Hardware.Where(h => types.Contains(h.HardwareType));
        }

        private MonitorPanel NewPanel(MonitorConfig config)
        {
            switch (config.Type)
            {
                case MonitorType.CPU:
                    return OHMPanel(
                        config.Type,
                        "M9 2v3 M15 2v3 M9 19v3 M15 19v3 M2 9h3 M2 15h3 M19 9h3 M19 15h3 M7 5h10a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2Z M10 10h4v4h-4Z",
                        config.Hardware,
                        config.Metrics,
                        config.Params,
                        config.Type.GetHardwareTypes()
                        );

                case MonitorType.RAM:
                    return OHMPanel(
                        config.Type,
                        "M4 6h16a1 1 0 0 1 1 1v8H3V7a1 1 0 0 1 1-1Z M6 15v3 M10 15v3 M14 15v3 M18 15v3 M7.5 9v3 M12 9v3 M16.5 9v3",
                        config.Hardware,
                        config.Metrics,
                        config.Params,
                        config.Type.GetHardwareTypes()
                        );

                case MonitorType.GPU:
                    return OHMPanel(
                        config.Type,
                        "M3 5v15 M3 7h17a1 1 0 0 1 1 1v8a1 1 0 0 1-1 1H3 M7 17v3 M11 17v3 M17 12a3 3 0 1 1-6 0 3 3 0 0 1 6 0Z",
                        config.Hardware,
                        config.Metrics,
                        config.Params,
                        config.Type.GetHardwareTypes()
                        );

                case MonitorType.Motherboard:
                    return OHMPanel(
                        config.Type,
                        "M4 5h16a1 1 0 0 1 1 1v12a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V6a1 1 0 0 1 1-1Z M8 9h8v6H8Z M2 9h2 M2 13h2 M20 9h2 M20 13h2 M8 3v2 M12 3v2 M16 3v2 M8 19v2 M12 19v2 M16 19v2",
                        config.Hardware,
                        config.Metrics,
                        config.Params,
                        config.Type.GetHardwareTypes()
                        );

                case MonitorType.Battery:
                    return OHMPanel(
                        config.Type,
                        "M7 7h11a2 2 0 0 1 2 2v6a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V9a2 2 0 0 1 2-2Z M20 10v4 M7 10v4",
                        config.Hardware,
                        config.Metrics,
                        config.Params,
                        config.Type.GetHardwareTypes()
                        );

                case MonitorType.HD:
                    return DrivePanel(
                        config.Type,
                        config.Hardware,
                        config.Metrics,
                        config.Params
                        );

                case MonitorType.Network:
                    return NetworkPanel(
                        config.Type,
                        config.Hardware,
                        config.Metrics,
                        config.Params
                        );

                case MonitorType.AIUsage:
                    return UsagePanel(
                        config.Type,
                        config.Hardware,
                        config.Metrics,
                        config.Params
                        );

                case MonitorType.Fans:
                    return FanPanel(
                        config.Type,
                        config.Hardware,
                        config.Params
                        );

                case MonitorType.Devices:
                    return DevicePanel(
                        config.Type,
                        config.Hardware,
                        config.Params
                        );

                default:
                    throw new ArgumentException("Invalid MonitorType.");
            }
        }

        private MonitorPanel OHMPanel(MonitorType type, string pathData, HardwareConfig[] hardwareConfig, MetricConfig[] metrics, ConfigParam[] parameters, params HardwareType[] hardwareTypes)
        {
            return new MonitorPanel(
                type,
                type.GetDescription(),
                pathData,
                OHMMonitor.GetInstances(hardwareConfig, metrics, parameters, type, _board, GetHardware(hardwareTypes).ToArray())
                );
        }

        private MonitorPanel DrivePanel(MonitorType type, HardwareConfig[] hardwareConfig, MetricConfig[] metrics, ConfigParam[] parameters)
        {
            return new MonitorPanel(
                type,
                type.GetDescription(),
                "M22 12H2 M5.45 5.11 2 12v6a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-6l-3.45-6.89A2 2 0 0 0 16.76 4H7.24a2 2 0 0 0-1.79 1.11Z M6 16h.01 M10 16h.01",
                DriveMonitor.GetInstances(hardwareConfig, metrics, parameters)
                );
        }

        private MonitorPanel NetworkPanel(MonitorType type, HardwareConfig[] hardwareConfig, MetricConfig[] metrics, ConfigParam[] parameters)
        {
            return new MonitorPanel(
                type,
                type.GetDescription(),
                "M9 2h6v6H9Z M3 16h6v6H3Z M15 16h6v6h-6Z M6 16v-3h12v3 M12 8v5",
                NetworkMonitor.GetInstances(hardwareConfig, metrics, parameters)
                );
        }

        // null when no provider is switched on, so an empty card never shows in the sidebar
        private MonitorPanel UsagePanel(MonitorType type, HardwareConfig[] hardwareConfig, MetricConfig[] metrics, ConfigParam[] parameters)
        {
            iMonitor[] _monitors = UsageMonitor.GetInstances(hardwareConfig, metrics, parameters);

            if (_monitors.Length == 0)
            {
                return null;
            }

            return new MonitorPanel(
                type,
                type.GetDescription(),
                "M12 3v3 M12 18v3 M3 12h3 M18 12h3 M5.6 5.6l2.1 2.1 M16.3 16.3l2.1 2.1 M5.6 18.4l2.1-2.1 M16.3 7.7l2.1-2.1 M12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6Z",
                _monitors
                );
        }

        // null when no fans are enabled or detected, so an empty card never shows in the sidebar
        private MonitorPanel FanPanel(MonitorType type, HardwareConfig[] hardwareConfig, ConfigParam[] parameters)
        {
            iMonitor[] _monitors = FanMonitor.GetInstances(_board, hardwareConfig, parameters);

            if (_monitors.Length == 0)
            {
                return null;
            }

            return new MonitorPanel(
                type,
                type.GetDescription(),
                FanMonitor.IconPathData,
                _monitors
                );
        }

        // null when no devices are enabled, so an empty card never shows in the sidebar
        private MonitorPanel DevicePanel(MonitorType type, HardwareConfig[] hardwareConfig, ConfigParam[] parameters)
        {
            iMonitor[] _monitors = DeviceMonitor.GetInstances(hardwareConfig, parameters);

            if (_monitors.Length == 0)
            {
                return null;
            }

            return new MonitorPanel(
                type,
                type.GetDescription(),
                DeviceMonitor.IconPathData,
                _monitors
                );
        }

        // Adds, updates or removes the Devices panel in-place without reopening LibreHardwareMonitor
        // or reloading any other monitor panels.
        public void RefreshDevicesPanel(MonitorConfig[] config)
        {
            if (_disposed || config == null)
            {
                return;
            }

            MonitorPanel[] current = _monitorPanels ?? Array.Empty<MonitorPanel>();
            var remaining = new List<MonitorPanel>(current.Length + 1);

            foreach (MonitorPanel panel in current)
            {
                if (panel?.Monitors != null && panel.Monitors.Any(m => m is DeviceMonitor))
                {
                    panel.Dispose();
                }
                else if (panel != null)
                {
                    remaining.Add(panel);
                }
            }

            MonitorConfig devicesCfg = config.FirstOrDefault(c => c != null && c.Type == MonitorType.Devices);
            if (devicesCfg != null && devicesCfg.Enabled)
            {
                MonitorPanel newPanel = DevicePanel(devicesCfg.Type, devicesCfg.Hardware, devicesCfg.Params);
                if (newPanel != null)
                {
                    int insertIndex = remaining.Count;
                    var orderedEnabled = config.Where(c => c != null && c.Enabled).OrderByDescending(c => c.Order).ToList();
                    int cfgPos = orderedEnabled.FindIndex(c => c.Type == MonitorType.Devices);
                    if (cfgPos >= 0)
                    {
                        var titlesBefore = new HashSet<string>(
                            orderedEnabled.Take(cfgPos).Select(c => c.Type.GetDescription()),
                            StringComparer.Ordinal);
                        insertIndex = 0;
                        while (insertIndex < remaining.Count && titlesBefore.Contains(remaining[insertIndex].Title))
                        {
                            insertIndex++;
                        }
                    }

                    remaining.Insert(insertIndex, newPanel);
                }
            }

            MonitorPanels = remaining.ToArray();
        }

        private void UpdateBoard()
        {
            _board?.Update();
            UpdateSubHardware(_board);
        }

        private void UpdateSubHardware(IHardware hardware)
        {
            if (hardware?.SubHardware == null)
            {
                return;
            }

            foreach (IHardware sub in hardware.SubHardware)
            {
                if (sub == null)
                {
                    continue;
                }

                try
                {
                    sub.Update();
                }
                catch (Exception ex)
                {
                    string key = sub.Identifier?.ToString() ?? sub.Name ?? "SubHardware";
                    if (_loggedSubHardwareErrors.Add(key))
                    {
                        Utilities.ErrorLog.Write(ex);
                    }
                }

                UpdateSubHardware(sub);
            }
        }

        private readonly HashSet<string> _loggedSubHardwareErrors = new HashSet<string>();

        private MonitorPanel[] _monitorPanels { get; set; }

        public MonitorPanel[] MonitorPanels
        {
            get
            {
                return _monitorPanels;
            }
            private set
            {
                _monitorPanels = value;

                NotifyPropertyChanged("MonitorPanels");
            }
        }

        private Computer _computer { get; set; }

        private IHardware _board { get; set; }

        private static int _activeLiveComputers;
        internal static bool HasActiveLiveComputer => Volatile.Read(ref _activeLiveComputers) > 0;
        private bool _registeredLiveComputer;

        private bool _disposed { get; set; } = false;
    }

    public class MonitorPanel : INotifyPropertyChanged, IDisposable
    {
        public MonitorPanel(string title, string iconData, params iMonitor[] monitors)
            : this(MonitorType.CPU, title, iconData, monitors)
        {
        }

        public MonitorPanel(MonitorType panelType, string title, string iconData, params iMonitor[] monitors)
            : this(panelType, title, iconData, null, monitors)
        {
        }

        public MonitorPanel(MonitorType panelType, string title, string iconData, string headlineOverride, params iMonitor[] monitors)
        {
            PanelType = panelType;
            IconPath = Geometry.Parse(iconData);
            ModernIconGeometry = ParseModernIcon(panelType);
            Title = title;
            Monitors = monitors ?? Array.Empty<iMonitor>();

            if (Monitors.Length > 1)
            {
                // When multiple CPUs/GPUs exist, keep temperature visible in each hardware's rows
                foreach (iMonitor m in Monitors)
                {
                    if (m is BaseMonitor bm)
                    {
                        bm.IncludeHeadlineInModernMetrics();
                    }
                }
            }

            if (headlineOverride != null)
            {
                StaticHeadlineText = headlineOverride;
            }
            else
            {
                ResolveHeadline();
            }
        }

        private void ResolveHeadline()
        {
            switch (PanelType)
            {
                case MonitorType.CPU:
                case MonitorType.GPU:
                    if (Monitors.Length == 1)
                    {
                        HeadlineMetric = Monitors[0]?.HeadlineMetric;
                    }
                    break;

                case MonitorType.RAM:
                    StaticHeadlineText = ModernSystemInfo.GetMemoryHeadline();
                    break;

                case MonitorType.Fans:
                    StaticHeadlineText = Monitors.FirstOrDefault()?.Name;
                    break;

                case MonitorType.Network:
                    StaticHeadlineText = Monitors.OfType<NetworkMonitor>().Select(n => n.LinkSpeedText).FirstOrDefault(s => !string.IsNullOrEmpty(s));
                    break;

                case MonitorType.AIUsage:
                    StaticHeadlineText = Resources.UsageModernHeadline;
                    break;
            }
        }

        public static string GetModernIconPathData(MonitorType type)
        {
            switch (type)
            {
                case MonitorType.AIUsage:
                    return "M8 0l1.8 5.2L15 7l-5.2 1.8L8 14l-1.8-5.2L1 7l5.2-1.8z";
                case MonitorType.CPU:
                    return "M5 1h1v2h1V1h2v2h1V1h1v2h2v2h2v1h-2v1h2v2h-2v1h2v1h-2v2h-2v2h-1v-2h-1v2H7v-2H6v2H5v-2H3v-2H1v-1h2V9H1V7h2V6H1V5h2V3h2zm0 4v6h6V5z";
                case MonitorType.GPU:
                    return "M1 4h14v8H9v1H6v-1H1zm2 2v4h5V6zm7 0v1h3V6zm0 2v1h3V8z";
                case MonitorType.RAM:
                    return "M1 5h14v6h-1v2h-2v-2h-1v2H9v-2H7v2H5v-2H4v2H2v-2H1zm2 2v2h2V7zm4 0v2h2V7zm4 0v2h2V7z";
                case MonitorType.Fans:
                    return "M8 6.5a1.5 1.5 0 110 3 1.5 1.5 0 010-3zM8 1c3 0 3 3.5 1 5.2.6.5 1 .9 1.2 1.5C11.8 5 15 5 15 8s-3.5 3-5.2 1c-.5.6-.9 1-1.5 1.2C11 11.8 11 15 8 15s-3-3.5-1-5.2c-.6-.5-1-.9-1.2-1.5C4.2 11 1 11 1 8s3.5-3 5.2-1c.5-.6.9-1 1.5-1.2C5 4.2 5 1 8 1z";
                case MonitorType.HD:
                    return "M2 3h12v10H2zm2 6v2h3V9zm7 0a1 1 0 100 2 1 1 0 000-2z";
                case MonitorType.Network:
                    return "M7 1h2v4h4v3h-2v2h3v5H9v-5h1V8H6v2h1v5H2v-5h3V8H3V5h4z";
                case MonitorType.Devices:
                    return "M1 5h12v2h1v2h-1v2H1zm2 2v2h6V7z";
                case MonitorType.Motherboard:
                    return "M2 2h12v12H2zm2 2v8h8V4zm2 2h4v4H6z";
                case MonitorType.Battery:
                    return "M1 5h12v2h1v2h-1v2H1zm2 2v2h6V7z";
                default:
                    return "M8 2a6 6 0 100 12A6 6 0 008 2z";
            }
        }

        private static Geometry ParseModernIcon(MonitorType type)
        {
            try
            {
                Geometry g = Geometry.Parse(GetModernIconPathData(type));
                g.Freeze();
                return g;
            }
            catch
            {
                return null;
            }
        }

        public MonitorType PanelType { get; }

        public Geometry ModernIconGeometry { get; }

        public iMetric HeadlineMetric { get; private set; }

        public string StaticHeadlineText { get; private set; }

        public bool HasHeadlineMetric => HeadlineMetric != null;

        public bool HasStaticHeadline => HeadlineMetric == null && !string.IsNullOrEmpty(StaticHeadlineText);




        public void Dispose()

        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    foreach (iMonitor _monitor in Monitors)
                    {
                        _monitor.Dispose();
                    }

                    _monitors = null;
                    _iconPath = null;
                }

                _disposed = true;
            }
        }

        ~MonitorPanel()
        {
            Dispose(false);
        }

        public void NotifyPropertyChanged(string propertyName)
        {
            if (PropertyChanged == null)
            {
                return;
            }

            UiNotify.Post(this, propertyName, () =>
            {
                var _h = PropertyChanged;
                if (_h != null) _h(this, new PropertyChangedEventArgs(propertyName));
            });
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private Geometry _iconPath { get; set; }

        public Geometry IconPath
        {
            get
            {
                return _iconPath;
            }
            private set
            {
                _iconPath = value;

                NotifyPropertyChanged("IconPath");
            }
        }

        private string _title { get; set; }

        public string Title
        {
            get
            {
                return _title;
            }
            private set
            {
                _title = value;

                NotifyPropertyChanged("Title");
            }
        }

        private iMonitor[] _monitors { get; set; }

        public iMonitor[] Monitors
        {
            get
            {
                return _monitors;
            }
            private set
            {
                _monitors = value;

                NotifyPropertyChanged("Monitors");
            }
        }

        private bool _disposed { get; set; } = false;
    }
}
