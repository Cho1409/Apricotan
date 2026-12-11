using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SidebarDiagnostics.Mascot
{
    // Desktop companion: a transparent, borderless, draggable window with the
    // character and a quota balloon. It only reads the shared usage collection.
    public partial class MascotWindow : Window
    {
        private const int EdgeMargin = 12;

        private readonly IMascotQuotaSource _source;
        private readonly MascotViewModel _vm;
        private readonly DispatcherTimer _timer;
        private MascotPose? _shownPose;

        // demo mode never touches the real settings file
        private int? _demoX, _demoY;
        private bool _demoTop;

        public MascotWindow(IMascotQuotaSource source)
        {
            InitializeComponent();

            _source = source ?? throw new ArgumentNullException(nameof(source));
            _vm = new MascotViewModel(_source);
            DataContext = _vm;

            MissingSprite.ContextMenu = Sprite.ContextMenu;
            Topmost = _source.IsDemo ? false : Framework.Settings.Instance.MascotAlwaysTop;

            _vm.PropertyChanged += Vm_PropertyChanged;

            // diagnostics: start with the balloon open (screenshots without clicking)
            if (Array.Exists(Environment.GetCommandLineArgs(), a => string.Equals(a, "--mascot-balloon", StringComparison.OrdinalIgnoreCase)))
            {
                _vm.BalloonOpen = true;
            }

            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
            _timer.Tick += (s, e) => _vm.Refresh();

            SourceInitialized += (s, e) => RestorePosition();
            Loaded += (s, e) =>
            {
                _vm.Refresh();
                ApplyPose(_vm.Pose);
                _timer.Start();
            };
            DpiChanged += (s, e) => Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)EnsureOnScreen);
            SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;
            SystemEvents.SessionSwitch += SystemEvents_SessionSwitch;
        }

        // Windows locked: no quota queries until it is unlocked (like the sidebar). On unlock
        // the normal schedule resumes; a provider is queried right away only if it is due.
        private bool _pausedForLock;

        private void SystemEvents_SessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                if (e.Reason == SessionSwitchReason.SessionLock && !_pausedForLock)
                {
                    _pausedForLock = true;
                    _timer.Stop();
                    Utilities.ErrorLog.Write("Mascot: Windows locked, quota polling paused");
                }
                else if (e.Reason == SessionSwitchReason.SessionUnlock && _pausedForLock)
                {
                    _pausedForLock = false;
                    Utilities.ErrorLog.Write("Mascot: Windows unlocked, quota polling resumed");
                    _vm.Refresh();
                    _timer.Start();
                }
            }));
        }

        public static string SpriteFolderBundled => Path.Combine(AppContext.BaseDirectory, "Mascot", "sprites");

        // user override, survives app updates: %LOCALAPPDATA%\SideMon\mascot
        public static string SpriteFolderUser => Path.Combine(Utilities.Paths.LocalApp, "mascot");

        public static string SpriteFileName(MascotPose pose)
        {
            switch (pose)
            {
                case MascotPose.Updating: return "updating.png";
                case MascotPose.NearLimit: return "near_limit.png";
                case MascotPose.Error: return "error.png";
                default: return "neutral.png";
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _timer.Stop();
            SystemEvents.DisplaySettingsChanged -= SystemEvents_DisplaySettingsChanged;
            SystemEvents.SessionSwitch -= SystemEvents_SessionSwitch;
            _vm.PropertyChanged -= Vm_PropertyChanged;
            base.OnClosed(e);
        }

        private void Vm_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MascotViewModel.Pose))
            {
                ApplyPose(_vm.Pose);
            }
            else if (e.PropertyName == nameof(MascotViewModel.BalloonOpen))
            {
                UpdateCharacterLayout();
            }
        }

        // state busts (optional): leaning on the open balloon's top edge
        public static string BustFileName(MascotPose pose)
        {
            switch (pose)
            {
                case MascotPose.NearLimit: return "bust_warning.png";
                case MascotPose.Error: return "bust_outage.png";
                default: return "bust_operational.png";
            }
        }

        // balloon open + bust available: bust on the balloon, full-body character hidden.
        // Otherwise the classic layout (character beside the balloon, tail pointing at it).
        private void UpdateCharacterLayout()
        {
            bool _bust = _vm.BalloonOpen && Bust.Source != null;

            Bust.Visibility = _bust ? Visibility.Visible : Visibility.Collapsed;
            BalloonTail.Visibility = _bust ? Visibility.Collapsed : Visibility.Visible;
            CharacterHost.Visibility = _bust ? Visibility.Hidden : Visibility.Visible;

            bool _alert = _shownPose == MascotPose.NearLimit || _shownPose == MascotPose.Error;
            StateBadge.Visibility = (!_vm.BalloonOpen && _alert) ? Visibility.Visible : Visibility.Collapsed;
            if (_alert)
            {
                bool _error = _shownPose == MascotPose.Error;
                StateBadge.Background = new SolidColorBrush(_error ? Color.FromRgb(0xFF, 0x4D, 0x6D) : Color.FromRgb(0xFF, 0xC8, 0x3D));
                StateBadge.BorderBrush = new SolidColorBrush(_error ? Color.FromRgb(0xFF, 0xE0, 0xE6) : Color.FromRgb(0xFF, 0xF3, 0xC4));
                StateBadgeText.Text = _error ? "×" : "!";
                StateBadgeText.Foreground = new SolidColorBrush(_error ? Colors.White : Color.FromRgb(0x4A, 0x2E, 0x00));
            }
        }

        private void Bust_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            SpriteMenu.PlacementTarget = Bust;
            SpriteMenu.IsOpen = true;
        }

        // ---------------- sprites ----------------

        private void ApplyPose(MascotPose pose, bool force = false)
        {
            if (!force && _shownPose == pose)
            {
                return;
            }

            _shownPose = pose;
            string _name = SpriteFileName(pose);
            BitmapImage _img = LoadSprite(_name, SpriteFileName(MascotPose.Neutral));

            if (_img != null)
            {
                Sprite.Source = _img;
                Sprite.Visibility = Visibility.Visible;
                MissingSprite.Visibility = Visibility.Collapsed;
            }
            else
            {
                Sprite.Source = null;
                Sprite.Visibility = Visibility.Hidden;
                MissingText.Text = "Sprite ausente:\n" + _name;
                MissingSprite.Visibility = Visibility.Visible;
            }

            // a missing state bust falls back to the operational one, then to no bust at all
            Bust.Source = LoadSprite(BustFileName(pose), BustFileName(MascotPose.Neutral));
            UpdateCharacterLayout();
        }

        // folder first, then file: a user folder holding only neutral.png wins over the
        // bundled placeholders for every pose
        private static BitmapImage LoadSprite(params string[] fileNames)
        {
            foreach (string _dir in new[] { SpriteFolderUser, SpriteFolderBundled })
            foreach (string fileName in fileNames)
            {
                string _path = Path.Combine(_dir, fileName);
                if (!File.Exists(_path)) continue;

                try
                {
                    var _img = new BitmapImage();
                    _img.BeginInit();
                    // read fully and release the file, so it can be replaced while running
                    _img.CacheOption = BitmapCacheOption.OnLoad;
                    _img.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                    _img.UriSource = new Uri(_path, UriKind.Absolute);
                    _img.EndInit();
                    _img.Freeze();
                    return _img;
                }
                catch (Exception ex)
                {
                    Utilities.ErrorLog.Write(ex);
                }
            }

            return null;
        }

        // ---------------- click / drag ----------------

        private void Sprite_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (DragAndReport())
            {
                SavePosition();
            }
            else
            {
                _vm.BalloonOpen = !_vm.BalloonOpen;
            }
        }

        private void BalloonHeader_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (DragAndReport())
            {
                SavePosition();
            }
        }

        // DragMove blocks until the button is released; a click is a "drag" of under 4 px
        private bool DragAndReport()
        {
            NativeRect _before = GetRect();
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                return false;
            }

            NativeRect _after = GetRect();
            bool _moved = Math.Abs(_after.Left - _before.Left) + Math.Abs(_after.Top - _before.Top) >= 4;
            if (_moved)
            {
                EnsureOnScreen();
            }

            return _moved;
        }

        private void CloseBalloon_Click(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            _vm.BalloonOpen = false;
        }

        // ---------------- context menu ----------------

        private void SpriteMenu_Opened(object sender, RoutedEventArgs e)
        {
            MenuBalloon.Header = _vm.BalloonOpen ? "Ocultar cotas" : "Mostrar cotas";
            MenuTop.IsChecked = Topmost;
            MenuSidebar.Visibility = _source.IsDemo ? Visibility.Collapsed : Visibility.Visible;
            MenuSettings.Visibility = _source.IsDemo ? Visibility.Collapsed : Visibility.Visible;
            MenuExitDemo.Visibility = _source.IsDemo ? Visibility.Visible : Visibility.Collapsed;
        }

        private void MenuBalloon_Click(object sender, RoutedEventArgs e)
        {
            _vm.BalloonOpen = !_vm.BalloonOpen;
        }

        private void MenuTop_Click(object sender, RoutedEventArgs e)
        {
            SetAlwaysOnTop(MenuTop.IsChecked);
        }

        public void SetAlwaysOnTop(bool on)
        {
            Topmost = on;
            if (_source.IsDemo)
            {
                _demoTop = on; _ = _demoTop;
                return;
            }

            Framework.Settings.Instance.MascotAlwaysTop = on;
            Framework.Settings.Instance.Save();
        }

        private void MenuReloadSprites_Click(object sender, RoutedEventArgs e)
        {
            ApplyPose(_vm.Pose, true);
        }

        private void MenuResetPosition_Click(object sender, RoutedEventArgs e)
        {
            MoveToDefaultPosition();
            SavePosition();
        }

        private void MenuSidebar_Click(object sender, RoutedEventArgs e)
        {
            App.SetMascotMode(false);
        }

        private void MenuSettings_Click(object sender, RoutedEventArgs e)
        {
            App.Current.OpenSettings();
        }

        private void MenuExitDemo_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        // ---------------- position (physical pixels, DPI safe) ----------------

        private void RestorePosition()
        {
            int? _x = _source.IsDemo ? _demoX : Framework.Settings.Instance.MascotX;
            int? _y = _source.IsDemo ? _demoY : Framework.Settings.Instance.MascotY;

            if (_x.HasValue && _y.HasValue)
            {
                MoveTo(_x.Value, _y.Value);
                EnsureOnScreen();
            }
            else
            {
                MoveToDefaultPosition();
            }
        }

        // bottom-right corner of the primary monitor's work area, i.e. above the taskbar
        public void MoveToDefaultPosition()
        {
            IntPtr _mon = NativeMethods.MonitorFromPoint(new NativePoint(0, 0), NativeMethods.MONITOR_DEFAULTTOPRIMARY);
            if (!TryGetWorkArea(_mon, out NativeRect _work))
            {
                return;
            }

            NativeRect _r = GetRect();
            int _margin = ScalePx(EdgeMargin);
            MoveTo(_work.Right - _r.Width - _margin, _work.Bottom - _r.Height);
        }

        // Brings the window fully inside the work area of the monitor it is closest to.
        // Runs after a drag, a DPI change and whenever displays are added/removed/resized.
        public void EnsureOnScreen()
        {
            NativeRect _r = GetRect();
            if (_r.Width <= 0 || _r.Height <= 0)
            {
                return;
            }

            IntPtr _mon = NativeMethods.MonitorFromRect(ref _r, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (!TryGetWorkArea(_mon, out NativeRect _work))
            {
                return;
            }

            int _x = Math.Max(_work.Left, Math.Min(_r.Left, _work.Right - _r.Width));
            int _y = Math.Max(_work.Top, Math.Min(_r.Top, _work.Bottom - _r.Height));

            if (_x != _r.Left || _y != _r.Top)
            {
                MoveTo(_x, _y);
            }
        }

        private void SystemEvents_DisplaySettingsChanged(object sender, EventArgs e)
        {
            // the event arrives on a system thread; let the new layout settle first
            Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)EnsureOnScreen);
        }

        private void SavePosition()
        {
            NativeRect _r = GetRect();
            if (_source.IsDemo)
            {
                _demoX = _r.Left;
                _demoY = _r.Top;
                return;
            }

            Framework.Settings.Instance.MascotX = _r.Left;
            Framework.Settings.Instance.MascotY = _r.Top;
            Framework.Settings.Instance.Save();
        }

        private int ScalePx(int dip)
        {
            double _scale = VisualTreeHelperDpi();
            return (int)Math.Round(dip * _scale);
        }

        private double VisualTreeHelperDpi()
        {
            try { return System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX; }
            catch { return 1.0; }
        }

        private IntPtr Handle => new WindowInteropHelper(this).Handle;

        private NativeRect GetRect()
        {
            NativeMethods.GetWindowRect(Handle, out NativeRect _r);
            return _r;
        }

        private void MoveTo(int x, int y)
        {
            NativeMethods.SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0,
                NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
        }

        private static bool TryGetWorkArea(IntPtr monitor, out NativeRect work)
        {
            work = default;
            if (monitor == IntPtr.Zero) return false;

            var _info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
            if (!NativeMethods.GetMonitorInfo(monitor, ref _info)) return false;

            work = _info.rcWork;
            return true;
        }

        // ---------------- interop ----------------

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left, Top, Right, Bottom;
            public int Width => Right - Left;
            public int Height => Bottom - Top;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X, Y;
            public NativePoint(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int cbSize;
            public NativeRect rcMonitor;
            public NativeRect rcWork;
            public uint dwFlags;
        }

        private static class NativeMethods
        {
            public const uint MONITOR_DEFAULTTONEAREST = 2;
            public const uint MONITOR_DEFAULTTOPRIMARY = 1;
            public const uint SWP_NOSIZE = 0x0001;
            public const uint SWP_NOZORDER = 0x0004;
            public const uint SWP_NOACTIVATE = 0x0010;

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

            [DllImport("user32.dll")]
            public static extern IntPtr MonitorFromRect(ref NativeRect rect, uint flags);

            [DllImport("user32.dll")]
            public static extern IntPtr MonitorFromPoint(NativePoint pt, uint flags);

            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        }
    }
}
