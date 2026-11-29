using System;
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
using System.Windows.Threading;
using System.Windows.Media;
using LibreHardwareMonitor.Hardware;
using SidebarDiagnostics.Framework;

namespace SidebarDiagnostics.Monitoring
{
    public interface iMetric : INotifyPropertyChanged, IDisposable
    {
        MetricKey Key { get; }

        string FullName { get; }

        string Label { get; }

        double Value { get; }

        string Append { get; }

        double nValue { get; }

        string nAppend { get; }

        string Text { get; }

        bool IsAlert { get; }

        double AlertThreshold { get; }

        bool HasBar { get; }

        double BarPercent { get; }

        string ModernText { get; }

        bool IsNumeric { get; }

        bool IsVisible { get; }

        void Update();

        void Update(double value);
    }

    public class BaseMetric : iMetric
    {
        public BaseMetric(MetricKey key, DataType dataType, string label = null, bool round = false, double alertValue = 0, iConverter converter = null)
        {
            _converter = converter;
            _round = round;
            _alertValue = alertValue;

            Key = key;

            if (label == null)
            {
                FullName = key.GetFullName();
                Label = key.GetLabel();
            }
            else
            {
                FullName = Label = label;
            }

            nAppend = Append = converter == null ? dataType.GetAppend() : converter.TargetType.GetAppend();
        }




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
                    if (_blinking)
                    {
                        _blinking = false;
                        AlertBlinker.Unsubscribe(this);
                    }

                    _converter = null;
                }

                _disposed = true;
            }
        }

        ~BaseMetric()
        {
            Dispose(false);
        }

        public virtual void Update() { }

        public void Update(double value)
        {
            if (_hasRawValue && _lastRawValue == value) return;
            _hasRawValue = true;
            _lastRawValue = value;

            double _val = value;

            if (_converter == null)
            {
                nValue = _val;
            }
            else if (_converter.IsDynamic)
            {
                double _nVal;
                DataType _dataType;

                _converter.Convert(ref _val, out _nVal, out _dataType);

                nValue = _nVal;
                Append = _dataType.GetAppend();
            }
            else
            {
                _converter.Convert(ref _val);

                nValue = _val;
            }

            Value = _val;

            if (_alertValue > 0 && _alertValue <= nValue)
            {
                if (!IsAlert)
                {
                    IsAlert = true;
                }
            }
            else if (IsAlert)
            {
                IsAlert = false;
            }

            double rounded = _val.Round(_round);
            string append = Append ?? string.Empty;

            if (_text != null && _hasLastFormatted && _lastFormattedRounded == rounded && string.Equals(_lastFormattedAppend, append, StringComparison.Ordinal))
            {
                return;
            }

            _hasLastFormatted = true;
            _lastFormattedRounded = rounded;
            _lastFormattedAppend = append;

            Span<char> buffer = stackalloc char[64];
            if (rounded.TryFormat(buffer, out int written, "#,##0.##") && written + append.Length <= buffer.Length)
            {
                append.AsSpan().CopyTo(buffer.Slice(written));
                ReadOnlySpan<char> candidate = buffer.Slice(0, written + append.Length);
                if (_text != null && candidate.SequenceEqual(_text.AsSpan()))
                {
                    return;
                }

                Text = new string(candidate);
                return;
            }

            Text = string.Format(
                "{0:#,##0.##}{1}",
                rounded,
                append
                );
        }

        public void NotifyPropertyChanged(string propertyName)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler == null)
            {
                return;
            }

            UiNotify.PostPropertyChanged(this, handler, propertyName);
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private MetricKey _key { get; set; }

        public MetricKey Key
        {
            get
            {
                return _key;
            }
            protected set
            {
                _key = value;

                NotifyPropertyChanged("Key");
            }
        }

        private string _fullName { get; set; }

        public string FullName
        {
            get
            {
                return _fullName;
            }
            protected set
            {
                _fullName = value;

                NotifyPropertyChanged("FullName");
            }
        }

        private string _label { get; set; }

        public string Label
        {
            get
            {
                return _label;
            }
            protected set
            {
                _label = value;

                NotifyPropertyChanged("Label");
            }
        }

        private double _value { get; set; }

        public double Value
        {
            get
            {
                return _value;
            }
            protected set
            {
                if (_value == value)
                {
                    return;
                }

                _value = value;

                NotifyPropertyChanged("Value");
            }
        }

        private string _append { get; set; }

        public string Append
        {
            get
            {
                return _append;
            }
            protected set
            {
                if (string.Equals(_append, value, StringComparison.Ordinal))
                {
                    return;
                }

                _append = value;

                NotifyPropertyChanged("Append");
                NotifyPropertyChanged("HasBar");
            }
        }

        private double _nValue { get; set; }

        public double nValue
        {
            get
            {
                return _nValue;
            }
            set
            {
                if (_nValue == value)
                {
                    return;
                }

                _nValue = value;

                NotifyPropertyChanged("nValue");
                if (HasBar && !_barPercentOverride.HasValue)
                {
                    if (!_hasNotifiedBarPercent || Math.Abs(value - _lastNotifiedBarPercent) >= 0.05d)
                    {
                        _hasNotifiedBarPercent = true;
                        _lastNotifiedBarPercent = value;
                        NotifyPropertyChanged("BarPercent");
                    }
                }
            }
        }

        private string _nAppend { get; set; }

        public string nAppend
        {
            get
            {
                return _nAppend;
            }
            set
            {
                if (string.Equals(_nAppend, value, StringComparison.Ordinal))
                {
                    return;
                }

                _nAppend = value;

                NotifyPropertyChanged("nAppend");
            }
        }

        private string _text { get; set; }

        public string Text
        {
            get
            {
                return _text;
            }
            protected set
            {
                if (string.Equals(_text, value, StringComparison.Ordinal))
                {
                    return;
                }

                _text = value;

                NotifyPropertyChanged("Text");
                if (_modernTextOverride == null)
                {
                    NotifyPropertyChanged("ModernText");
                }
            }
        }

        private bool _isAlert { get; set; }

        public bool IsAlert
        {
            get
            {
                return _isAlert;
            }
            protected set
            {
                if (_isAlert == value)
                {
                    return;
                }

                _isAlert = value;

                NotifyPropertyChanged("IsAlert");

                if (value)
                {
                    if (Framework.Settings.Instance.AlertBlink && !_blinking)
                    {
                        _blinking = true;
                        AlertBlinker.Subscribe(this);
                    }
                }
                else if (_blinking)
                {
                    _blinking = false;
                    AlertBlinker.Unsubscribe(this);
                }
            }
        }

        public double AlertThreshold
        {
            get { return _alertValue; }
        }

        public virtual bool HasBar
        {
            get
            {
                if (_forceHasBar.HasValue)
                {
                    return _forceHasBar.Value;
                }

                return string.Equals(Append, "%", StringComparison.Ordinal) || string.Equals(Append, " %", StringComparison.Ordinal);
            }
        }

        public virtual double BarPercent
        {
            get { return _barPercentOverride ?? nValue; }
        }

        public virtual string ModernText
        {
            get { return _modernTextOverride ?? Text; }
        }

        public void SetModernDisplay(string modernText = null, bool? hasBar = null, double? barPercent = null)
        {
            bool textChanged = !string.Equals(_modernTextOverride, modernText, StringComparison.Ordinal);
            bool barChanged = _forceHasBar != hasBar;
            bool pctChanged = _barPercentOverride != barPercent;

            _modernTextOverride = modernText;
            _forceHasBar = hasBar;
            _barPercentOverride = barPercent;

            if (textChanged) NotifyPropertyChanged("ModernText");
            if (barChanged) NotifyPropertyChanged("HasBar");
            if (pctChanged) NotifyPropertyChanged("BarPercent");
        }

        protected bool? _forceHasBar;
        protected double? _barPercentOverride;
        protected string _modernTextOverride;

        public virtual bool IsNumeric
        {
            get { return true; }
        }

        private bool _isVisible { get; set; } = true;

        public bool IsVisible
        {
            get
            {
                return _isVisible;
            }
            protected set
            {
                if (_isVisible == value)
                {
                    return;
                }

                _isVisible = value;

                NotifyPropertyChanged("IsVisible");
            }
        }

        public string AlertColor
        {
            get
            {
                return AlertBlinker.Flag ? Framework.Settings.Instance.FontColor : Framework.Settings.Instance.AlertFontColor;
            }
        }

        internal void BlinkTick()
        {
            NotifyPropertyChanged("AlertColor");
        }

        public void RefreshAlertAppearance()
        {
            if (_isAlert)
            {
                if (Framework.Settings.Instance.AlertBlink && !_blinking)
                {
                    _blinking = true;
                    AlertBlinker.Subscribe(this);
                }
                else if (!Framework.Settings.Instance.AlertBlink && _blinking)
                {
                    _blinking = false;
                    AlertBlinker.Unsubscribe(this);
                }

                NotifyPropertyChanged("AlertColor");
            }
            else if (_blinking)
            {
                _blinking = false;
                AlertBlinker.Unsubscribe(this);
            }
        }

        private bool _blinking = false;

        private bool _hasRawValue;
        private double _lastRawValue;
        private bool _hasLastFormatted;
        private double _lastFormattedRounded;
        private string _lastFormattedAppend;
        private bool _hasNotifiedBarPercent;
        private double _lastNotifiedBarPercent;

        protected iConverter _converter { get; set; }

        protected bool _round { get; set; }

        protected double _alertValue { get; set; }

        private bool _disposed { get; set; } = false;
    }

    // One shared timer drives every blinking alert instead of one DispatcherTimer per
    // metric. Subscribe/Unsubscribe may be called from the polling thread.
    internal static class AlertBlinker
    {
        private static readonly object _lock = new object();

        private static readonly List<BaseMetric> _subscribers = new List<BaseMetric>();

        private static DispatcherTimer _timer;

        private static bool _paused;

        public static bool Flag { get; private set; }

        public static void SetPaused(bool paused)
        {
            bool changed;
            bool hasSubscribers;
            lock (_lock)
            {
                changed = _paused != paused;
                _paused = paused;
                hasSubscribers = _subscribers.Count > 0;
            }

            if (!changed)
            {
                return;
            }

            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
            {
                return;
            }

            if (paused)
            {
                dispatcher.BeginInvoke((Action)PauseTimer);
            }
            else if (hasSubscribers)
            {
                dispatcher.BeginInvoke((Action)EnsureTimer);
            }
        }

        public static void Subscribe(BaseMetric metric)
        {
            bool shouldStart;
            lock (_lock)
            {
                if (!_subscribers.Contains(metric))
                {
                    _subscribers.Add(metric);
                }

                shouldStart = !_paused;
            }

            if (shouldStart)
            {
                System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)EnsureTimer);
            }
        }

        public static void Unsubscribe(BaseMetric metric)
        {
            bool _empty;

            lock (_lock)
            {
                _subscribers.Remove(metric);
                _empty = _subscribers.Count == 0;
            }

            if (_empty)
            {
                System.Windows.Application.Current?.Dispatcher.BeginInvoke((Action)StopTimer);
            }
        }

        private static void EnsureTimer()
        {
            lock (_lock)
            {
                if (_paused || _timer != null || _subscribers.Count == 0)
                {
                    return;
                }
            }

            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null)
            {
                return;
            }

            _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
            _timer.Interval = TimeSpan.FromSeconds(0.5d);
            _timer.Tick += Timer_Tick;
            _timer.Start();
        }

        private static void PauseTimer()
        {
            if (_timer == null)
            {
                return;
            }

            _timer.Stop();
            _timer.Tick -= Timer_Tick;
            _timer = null;
            Flag = false;
        }

        private static void StopTimer()
        {
            lock (_lock)
            {
                if (_subscribers.Count > 0 || _timer == null)
                {
                    return;
                }
            }

            _timer.Stop();
            _timer.Tick -= Timer_Tick;
            _timer = null;
            Flag = false;
        }

        private static void Timer_Tick(object sender, EventArgs e)
        {
            Flag = !Flag;

            BaseMetric[] _current;

            lock (_lock)
            {
                _current = _subscribers.ToArray();
            }

            foreach (BaseMetric _metric in _current)
            {
                _metric.BlinkTick();
            }
        }
    }

    public class OHMMetric : BaseMetric
    {
        public OHMMetric(ISensor sensor, MetricKey key, DataType dataType, string label = null, bool round = false, double alertValue = 0, iConverter converter = null) : base(key, dataType, label, round, alertValue, converter)
        {
            _sensor = sensor;
        }

        public new void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (!_disposed)
            {
                if (disposing)
                {
                    _sensor = null;
                }

                _disposed = true;
            }
        }

        ~OHMMetric()
        {
            Dispose(false);
        }

        public override void Update()
        {
            if (_sensor.Value.HasValue)
            {
                Update(_sensor.Value.Value);
            }
            else
            {
                Text = "No Value";
            }
        }

        private ISensor _sensor { get; set; }

        private bool _disposed { get; set; } = false;
    }

    public class RAMUsedMetric : OHMMetric
    {
        public RAMUsedMetric(ISensor usedSensor, ISensor freeSensor, double fallbackTotalGB, MetricKey key, DataType dataType, string label = null, bool round = false, double alertValue = 0, iConverter converter = null)
            : base(usedSensor, key, dataType, label, round, alertValue, converter)
        {
            _freeSensor = freeSensor;
            _fallbackTotalGB = fallbackTotalGB;
        }

        public override void Update()
        {
            base.Update();

            double totalGB = _fallbackTotalGB;
            if (_freeSensor != null && _freeSensor.Value.HasValue && Value > 0d)
            {
                double freeGB = _freeSensor.Value.Value;
                if (freeGB > 1024d)
                {
                    freeGB /= 1073741824d;
                }

                double sumGB = Value + freeGB;
                if (sumGB > 0.5d && totalGB <= 0d)
                {
                    totalGB = Math.Round(sumGB);
                }
            }

            if (totalGB > 0d)
            {
                int roundedTotal = (int)Math.Round(totalGB);
                int usedTenth = (int)Math.Round(Value * 10d);
                double pct = Math.Max(0d, Math.Min(100d, (Value / totalGB) * 100d));
                int pctTenth = (int)Math.Round(pct * 10d);

                if (_hasModernCache && usedTenth == _lastUsedTenth && roundedTotal == _lastTotalRounded)
                {
                    if (pctTenth != _lastPctTenth)
                    {
                        _lastPctTenth = pctTenth;
                        SetModernDisplay(_cachedModernText, true, pct);
                    }
                    return;
                }

                _hasModernCache = true;
                _lastUsedTenth = usedTenth;
                _lastTotalRounded = roundedTotal;
                _lastPctTenth = pctTenth;
                _cachedModernText = string.Format("{0:0.0} / {1:0} GB", Value, roundedTotal);
                SetModernDisplay(_cachedModernText, true, pct);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _freeSensor = null;
            }
            base.Dispose(disposing);
        }

        private ISensor _freeSensor;
        private readonly double _fallbackTotalGB;
        private bool _hasModernCache;
        private int _lastUsedTenth;
        private int _lastTotalRounded;
        private int _lastPctTenth;
        private string _cachedModernText;
    }

    public class GPUVRAMMLoadMetric : BaseMetric
    {
        public GPUVRAMMLoadMetric(ISensor memoryUsedSensor, ISensor memoryTotalSensor, MetricKey key, DataType dataType, string label = null, bool round = false, double alertValue = 0, iConverter converter = null, bool showAsData = false) : base(key, dataType, label, round, alertValue, converter)
        {
            _memoryUsedSensor = memoryUsedSensor;
            _memoryTotalSensor = memoryTotalSensor;
            _showAsData = showAsData;
        }

        public new void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (!_disposed)
            {
                if (disposing)
                {
                    _memoryUsedSensor = null;
                    _memoryTotalSensor = null;
                }

                _disposed = true;
            }
        }

        ~GPUVRAMMLoadMetric()
        {
            Dispose(false);
        }

        public override bool HasBar
        {
            get { return true; }
        }

        public override void Update()
        {
            if (_memoryUsedSensor.Value.HasValue && _memoryTotalSensor.Value.HasValue)
            {
                float used = _memoryUsedSensor.Value.Value;
                float total = _memoryTotalSensor.Value.Value;

                if (_hasLastVram && _lastUsedRaw == used && _lastTotalRaw == total)
                {
                    return;
                }

                _hasLastVram = true;
                _lastUsedRaw = used;
                _lastTotalRaw = total;

                // LibreHardwareMonitor 0.9.7+ removed SensorType.SmallData and reports SensorType.Data in bytes.
                float usedMB = used / 1048576f;
                float totalMB = total / 1048576f;

                if (_showAsData)
                {
                    double pct = total > 0f ? (used / total) * 100d : 0d;

                    // Convert to GB if total is large enough.
                    if (totalMB >= 1000f)
                    {
                        float usedGB = usedMB / 1024f;
                        float totalGB = totalMB / 1024f;
                        int usedTenth = (int)Math.Round(usedGB * 10f);
                        int totalTenth = (int)Math.Round(totalGB * 10f);

                        if (!_hasFormattedVram || usedTenth != _lastFormattedUsed || totalTenth != _lastFormattedTotal)
                        {
                            _hasFormattedVram = true;
                            _lastFormattedUsed = usedTenth;
                            _lastFormattedTotal = totalTenth;
                            Text = string.Format("{0:0.0} GB / {1:0.0} GB", usedGB, totalGB);
                            double roundedTotal = Math.Round(totalGB);
                            string totalStr = Math.Abs(totalGB - roundedTotal) < 0.15d
                                ? string.Format("{0:0}", roundedTotal)
                                : string.Format("{0:0.0}", totalGB);
                            _cachedVramModern = string.Format("{0:0.0} / {1} GB", usedGB, totalStr);
                        }

                        SetModernDisplay(_cachedVramModern, true, pct);
                    }
                    else
                    {
                        int usedInt = (int)Math.Round(usedMB);
                        int totalInt = (int)Math.Round(totalMB);
                        if (!_hasFormattedVram || usedInt != _lastFormattedUsed || totalInt != _lastFormattedTotal)
                        {
                            _hasFormattedVram = true;
                            _lastFormattedUsed = usedInt;
                            _lastFormattedTotal = totalInt;
                            Text = string.Format("{0:0} MB / {1:0} MB", usedMB, totalMB);
                            _cachedVramModern = string.Format("{0:0} / {1:0} MB", usedMB, totalMB);
                        }

                        SetModernDisplay(_cachedVramModern, true, pct);
                    }
                    
                    // Keep updating percentage values for alerts and charts
                    nValue = pct;
                    Value = usedMB;
                }
                else
                {
                    float load = total > 0f ? (used / total) * 100f : 0f;
                    SetModernDisplay(null, true, null);
                    Update(load);
                }
            }
            else
            {
                _hasLastVram = false;
                Text = "No Value";
            }
        }

        private ISensor _memoryUsedSensor { get; set; }

        private ISensor _memoryTotalSensor { get; set; }

        private bool _showAsData { get; set; }

        private bool _hasLastVram;
        private float _lastUsedRaw;
        private float _lastTotalRaw;
        private bool _hasFormattedVram;
        private int _lastFormattedUsed;
        private int _lastFormattedTotal;
        private string _cachedVramModern;

        private bool _disposed { get; set; } = false;
    }

    public class IPMetric : BaseMetric
    {
        public IPMetric(string ipAddress, MetricKey key, DataType dataType, string label = null, bool round = false, double alertValue = 0, iConverter converter = null) : base(key, dataType, label, round, alertValue, converter)
        {
            Text = ipAddress;
        }

        public new void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        ~IPMetric()
        {
            Dispose(false);
        }

        public override bool IsNumeric
        {
            get { return false; }
        }
    }

    public class PCMetric : BaseMetric
    {
        public PCMetric(PerformanceCounter counter, MetricKey key, DataType dataType, string label = null, bool round = false, double alertValue = 0, iConverter converter = null) : base(key, dataType, label, round, alertValue, converter)
        {
            _counter = counter;
        }

        public new void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (!_disposed)
            {
                if (disposing)
                {
                    if (_counter != null)
                    {
                        _counter.Dispose();
                        _counter = null;
                    }
                }

                _disposed = true;
            }
        }

        ~PCMetric()
        {
            Dispose(false);
        }

        public override void Update()
        {
            try
            {
                Update(_counter.NextValue());
            }
            catch (Exception) { // the counter\'s instance (e.g. a drive letter) went away since the
                // counter was created; skip this tick rather than crash the reload
            }
        }

        private PerformanceCounter _counter { get; set; }

        private bool _disposed { get; set; } = false;
    }
}
