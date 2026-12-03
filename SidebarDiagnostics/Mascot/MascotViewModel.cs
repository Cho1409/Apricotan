using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using SidebarDiagnostics.Monitoring;

namespace SidebarDiagnostics.Mascot
{
    public enum MascotPose
    {
        Neutral,
        // a quota query is running (not: an agent is working)
        Updating,
        NearLimit,
        Error
    }

    public abstract class MascotNotify : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void Set<T>(ref T field, T value, string name)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public sealed class MascotBarViewModel : MascotNotify
    {
        private string _label, _percentText, _resetText;
        private GridLength _fill, _rest;
        private Brush _brush;

        public string Label { get => _label; set => Set(ref _label, value, nameof(Label)); }
        public string PercentText { get => _percentText; set => Set(ref _percentText, value, nameof(PercentText)); }
        public string ResetText { get => _resetText; set => Set(ref _resetText, value, nameof(ResetText)); }
        public GridLength FillWidth { get => _fill; set => Set(ref _fill, value, nameof(FillWidth)); }
        public GridLength RestWidth { get => _rest; set => Set(ref _rest, value, nameof(RestWidth)); }
        public Brush BarBrush { get => _brush; set => Set(ref _brush, value, nameof(BarBrush)); }
    }

    public sealed class MascotProviderViewModel : MascotNotify
    {
        private string _statusText, _unavailableText, _reasonText;
        private bool _isStale, _hasBars;
        private Brush _statusBrush;

        public MascotProviderViewModel(string id, string name)
        {
            Id = id;
            Name = name;
        }

        public string Id { get; }

        public string Name { get; }

        public ObservableCollection<MascotBarViewModel> Bars { get; } = new ObservableCollection<MascotBarViewModel>();

        // right side of the header: "Desatualizado · 14:32", "atualizando…" or empty
        public string StatusText { get => _statusText; set => Set(ref _statusText, value, nameof(StatusText)); }
        public Brush StatusBrush { get => _statusBrush; set => Set(ref _statusBrush, value, nameof(StatusBrush)); }

        // shown instead of the bars when there is no reading at all
        public string UnavailableText { get => _unavailableText; set => Set(ref _unavailableText, value, nameof(UnavailableText)); }
        public string ReasonText { get => _reasonText; set => Set(ref _reasonText, value, nameof(ReasonText)); }

        public bool IsStale { get => _isStale; set => Set(ref _isStale, value, nameof(IsStale)); }
        public bool HasBars { get => _hasBars; set => Set(ref _hasBars, value, nameof(HasBars)); }
    }

    public sealed class MascotViewModel : MascotNotify
    {
        private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        private static readonly Brush Green = Frozen(0x3D, 0xDC, 0x84);
        private static readonly Brush Yellow = Frozen(0xF5, 0xC5, 0x42);
        private static readonly Brush Red = Frozen(0xFF, 0x4D, 0x6D);
        private static readonly Brush Muted = Frozen(0xA8, 0xA3, 0xB8);
        private static readonly Brush Gold = Frozen(0xF2, 0xC1, 0x4E);

        private readonly IMascotQuotaSource _source;
        private MascotPose _pose = MascotPose.Neutral;
        private bool _balloonOpen;
        private string _footerText;

        public MascotViewModel(IMascotQuotaSource source)
        {
            _source = source;

            foreach (var _p in MascotProviders.All)
            {
                Providers.Add(new MascotProviderViewModel(_p.Key, _p.Value));
            }
        }

        public ObservableCollection<MascotProviderViewModel> Providers { get; } = new ObservableCollection<MascotProviderViewModel>();

        public MascotPose Pose { get => _pose; private set => Set(ref _pose, value, nameof(Pose)); }

        public bool BalloonOpen { get => _balloonOpen; set => Set(ref _balloonOpen, value, nameof(BalloonOpen)); }

        public string FooterText { get => _footerText; private set => Set(ref _footerText, value, nameof(FooterText)); }

        public bool IsDemo => _source.IsDemo;

        public int AlertPercent => _source.IsDemo ? 80 : Framework.Settings.Instance.MascotAlertPercent;

        // Called by the window timer. Asks the shared registry to poll when due (it is a
        // no-op until the registry's own interval elapses) and re-reads the snapshots.
        public void Refresh()
        {
            bool _anyFetching = false, _anyError = false, _anyAlert = false;
            int _alert = AlertPercent;

            foreach (MascotProviderViewModel _vm in Providers)
            {
                _source.PollIfDue(_vm.Id);
                MascotProviderData _d = _source.Get(_vm.Id) ?? new MascotProviderData();

                Apply(_vm, _d, _alert);

                _anyFetching |= _d.Enabled && _d.Fetching;
                _anyError |= _d.Enabled && _d.HasAttempt && IsErrorStatus(_d.Status);
                _anyAlert |= SelectWindows(_vm.Id, _d.Windows).Any(w => w.UsedPercent.HasValue && w.UsedPercent.Value >= _alert);
            }

            Pose = _anyFetching ? MascotPose.Updating
                 : _anyAlert ? MascotPose.NearLimit
                 : _anyError ? MascotPose.Error
                 : MascotPose.Neutral;

            FooterText = _source.IsDemo
                ? "DEMO · dados fictícios · cenário " + (((DemoQuotaSource)_source).Scenario + 1) + "/4"
                : "Alerta a partir de " + _alert + "%";
        }

        private static bool IsErrorStatus(UsageStatus s)
        {
            return s == UsageStatus.Error || s == UsageStatus.AuthExpired || s == UsageStatus.RateLimited || s == UsageStatus.NotLoggedIn;
        }

        private void Apply(MascotProviderViewModel vm, MascotProviderData d, int alert)
        {
            List<UsageWindow> _windows = SelectWindows(vm.Id, d.Windows).ToList();

            if (!d.Enabled)
            {
                SetUnavailable(vm, "Ative em Configurações › AI CLI Usage");
                return;
            }

            if (_windows.Count == 0)
            {
                if (d.Fetching && !d.HasAttempt)
                {
                    vm.Bars.Clear();
                    vm.HasBars = false;
                    vm.UnavailableText = "Consultando…";
                    vm.ReasonText = null;
                    vm.StatusText = null;
                    vm.IsStale = false;
                    return;
                }

                SetUnavailable(vm, d.HasAttempt && d.Status != UsageStatus.Ok ? StatusReason(d.Status) : "Ainda sem leitura");
                return;
            }

            // a reading exists: fresh, or kept from before a failed poll (stale)
            bool _stale = d.Status != UsageStatus.Ok;
            vm.IsStale = _stale;
            vm.HasBars = true;
            vm.UnavailableText = null;
            vm.ReasonText = _stale ? StatusReason(d.Status) : null;

            if (d.Fetching)
            {
                vm.StatusText = "atualizando…";
                vm.StatusBrush = Gold;
            }
            else if (_stale)
            {
                vm.StatusText = "Desatualizado · " + FormatReadingTime(d.LastGoodAt);
                vm.StatusBrush = Yellow;
            }
            else
            {
                vm.StatusText = d.LastGoodAt.HasValue ? d.LastGoodAt.Value.ToLocalTime().ToString("HH:mm", PtBr) : null;
                vm.StatusBrush = Muted;
            }

            // reuse bar view models so the balloon does not flicker on every tick
            while (vm.Bars.Count > _windows.Count) vm.Bars.RemoveAt(vm.Bars.Count - 1);
            while (vm.Bars.Count < _windows.Count) vm.Bars.Add(new MascotBarViewModel());

            for (int i = 0; i < _windows.Count; i++)
            {
                UsageWindow _w = _windows[i];
                MascotBarViewModel _bar = vm.Bars[i];
                _bar.Label = KindLabel(_w.Kind);

                if (_w.UsedPercent.HasValue)
                {
                    double _p = Math.Max(0, Math.Min(100, _w.UsedPercent.Value));
                    _bar.PercentText = Math.Round(_p).ToString(PtBr) + "%";
                    _bar.FillWidth = new GridLength(_p, GridUnitType.Star);
                    _bar.RestWidth = new GridLength(100 - _p, GridUnitType.Star);
                    _bar.BarBrush = _p >= alert ? Red : _p >= Math.Max(0, alert - 20) ? Yellow : Green;
                }
                else
                {
                    // the provider gave only a note for this window: no number is invented
                    _bar.PercentText = "—";
                    _bar.FillWidth = new GridLength(0, GridUnitType.Star);
                    _bar.RestWidth = new GridLength(100, GridUnitType.Star);
                    _bar.BarBrush = Muted;
                }

                _bar.ResetText = FormatReset(_w.ResetsAt);
            }
        }

        private static void SetUnavailable(MascotProviderViewModel vm, string reason)
        {
            vm.Bars.Clear();
            vm.HasBars = false;
            vm.IsStale = false;
            vm.StatusText = null;
            vm.UnavailableText = "Indisponível";
            vm.ReasonText = reason;
        }

        // One bar per window kind (5h, week, month). Plain windows first; agy reports
        // quota pools ("grp:Gemini Models") when it has several, and the Gemini pool is
        // the one this row is about. Per-model bars are only used as a last resort.
        public static IEnumerable<UsageWindow> SelectWindows(string providerId, IReadOnlyList<UsageWindow> windows)
        {
            if (windows == null || windows.Count == 0)
            {
                yield break;
            }

            foreach (UsageKind _kind in new[] { UsageKind.FiveHour, UsageKind.Weekly, UsageKind.Monthly })
            {
                List<UsageWindow> _ofKind = windows.Where(w => w != null && w.Kind == _kind).ToList();
                if (_ofKind.Count == 0) continue;

                UsageWindow _pick = _ofKind.FirstOrDefault(w => w.Slot == null)
                    ?? _ofKind.FirstOrDefault(w => w.Slot.StartsWith("grp:", StringComparison.Ordinal) && w.Slot.IndexOf("Gemini", StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? _ofKind.FirstOrDefault(w => w.Slot.StartsWith("grp:", StringComparison.Ordinal))
                    ?? (providerId == MascotProviders.Agy ? _ofKind.FirstOrDefault(w => w.Slot.IndexOf("Gemini", StringComparison.OrdinalIgnoreCase) >= 0) : null)
                    ?? _ofKind[0];

                yield return _pick;
            }
        }

        private static string KindLabel(UsageKind kind)
        {
            switch (kind)
            {
                case UsageKind.FiveHour: return "5h";
                case UsageKind.Weekly: return "Semana";
                default: return "Mês";
            }
        }

        public static string FormatReset(DateTimeOffset? resetsAt)
        {
            if (!resetsAt.HasValue)
            {
                return "reset —";
            }

            DateTimeOffset _local = resetsAt.Value.ToLocalTime();
            DateTimeOffset _now = DateTimeOffset.Now;

            if (_local <= _now)
            {
                return "reset agora";
            }

            if (_local.Date == _now.Date)
            {
                return "reset " + _local.ToString("HH:mm", PtBr);
            }

            if (_local - _now < TimeSpan.FromDays(6))
            {
                // "reset sex 09:00"
                return "reset " + _local.ToString("ddd HH:mm", PtBr).Replace(".", string.Empty);
            }

            return "reset " + _local.ToString("dd/MM HH:mm", PtBr);
        }

        private static string FormatReadingTime(DateTimeOffset? at)
        {
            if (!at.HasValue) return "sem hora";
            DateTimeOffset _local = at.Value.ToLocalTime();
            return _local.Date == DateTimeOffset.Now.Date ? _local.ToString("HH:mm", PtBr) : _local.ToString("dd/MM HH:mm", PtBr);
        }

        private static string StatusReason(UsageStatus s)
        {
            switch (s)
            {
                case UsageStatus.NotInstalled: return "CLI não encontrada";
                case UsageStatus.NotLoggedIn: return "Sem login na CLI";
                case UsageStatus.AuthExpired: return "Login expirado: use a CLI uma vez";
                case UsageStatus.RateLimited: return "Limite de consultas, nova tentativa em breve";
                case UsageStatus.NoUsageApi: return "Sem fonte de cota somente leitura";
                case UsageStatus.NoPlan: return "Conta sem plano com cota";
                case UsageStatus.Cached: return "Valor do cache, consultando";
                case UsageStatus.Error: return "Falha na última consulta";
                default: return null;
            }
        }

        private static Brush Frozen(byte r, byte g, byte b)
        {
            var _b = new SolidColorBrush(Color.FromRgb(r, g, b));
            _b.Freeze();
            return _b;
        }
    }
}
