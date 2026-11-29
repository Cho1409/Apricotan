using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using SidebarDiagnostics.Devices;
using SidebarDiagnostics.Framework;
using SidebarDiagnostics.Windows;

namespace SidebarDiagnostics
{
    public partial class DevicePromptWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const long WS_EX_TOOLWINDOW = 0x00000080L;
        private const long WS_EX_NOACTIVATE = 0x08000000L;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;

        private static readonly TimeSpan AutoDismissDuration = TimeSpan.FromSeconds(20);

        private readonly DeviceBatteryReading _device;
        private DispatcherTimer _dismissTimer;
        private HwndSource _hwndSource;
        private bool _completed;

        public event EventHandler<DevicePromptAction> PromptCompleted;

        public DevicePromptWindow(DeviceBatteryReading device)
        {
            _device = device ?? throw new ArgumentNullException(nameof(device));

            InitializeComponent();
            AppThemeManager.ApplyToWindow(this, applyLocalPalette: true);

            KindIcon.Text = DeviceBatteryIdentity.GetGlyphForKind(_device.Kind);
            MessageText.Text = string.Format(Framework.Resources.DevicePromptMessage, _device.Name);
            BatteryBadge.Text = DeviceBatteryIdentity.FormatBatteryText(_device.Percent, _device.CoarseLevel) ?? string.Empty;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            // Apply WS_EX_NOACTIVATE + WS_EX_TOOLWINDOW before first Show() so the popup
            // never steals focus and never appears in Alt+Tab or the taskbar.
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            long style = NativeMethods.GetWindowLongPtr(hwnd, GWL_EXSTYLE);
            NativeMethods.SetWindowLongPtr(hwnd, GWL_EXSTYLE, style | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);

            _hwndSource = HwndSource.FromHwnd(hwnd);
            _hwndSource?.AddHook(WndProcHook);
        }

        private static IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // Keep focus on the user's active app/game even when clicking buttons on the popup.
            if (msg == WM_MOUSEACTIVATE)
            {
                handled = true;
                return new IntPtr(MA_NOACTIVATE);
            }

            return IntPtr.Zero;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            PositionNearSidebar();

            _dismissTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
            {
                Interval = AutoDismissDuration
            };
            _dismissTimer.Tick += DismissTimer_Tick;
            _dismissTimer.Start();
        }

        private void PositionNearSidebar()
        {
            try
            {
                Monitor monitor = Monitor.GetMonitorFromIndex(Framework.Settings.Instance.ScreenIndex);
                double workLeft = monitor.WorkArea.Left * monitor.InverseScaleX;
                double workTop = monitor.WorkArea.Top * monitor.InverseScaleY;
                double workRight = monitor.WorkArea.Right * monitor.InverseScaleX;
                double workBottom = monitor.WorkArea.Bottom * monitor.InverseScaleY;

                const double margin = 10d;
                double w = ActualWidth > 0 ? ActualWidth : Width;
                double h = ActualHeight > 0 ? ActualHeight : 108d;

                Sidebar sidebar = App.Current?.Sidebar;
                double left;
                if (Framework.Settings.Instance.DockEdge == DockEdge.Left)
                {
                    double sidebarRight = (sidebar != null && sidebar.Visibility == Visibility.Visible)
                        ? sidebar.Left + sidebar.ActualWidth
                        : workLeft;
                    left = sidebarRight + margin;
                }
                else
                {
                    double sidebarLeft = (sidebar != null && sidebar.Visibility == Visibility.Visible)
                        ? sidebar.Left
                        : workRight;
                    left = sidebarLeft - w - margin;
                }

                double top = workBottom - h - margin;

                Left = Math.Max(workLeft + margin, Math.Min(left, workRight - w - margin));
                Top = Math.Max(workTop + margin, Math.Min(top, workBottom - h - margin));
            }
            catch
            {
                Left = SystemParameters.WorkArea.Right - Width - 16;
                Top = SystemParameters.WorkArea.Bottom - 130;
            }
        }

        private void DismissTimer_Tick(object sender, EventArgs e)
        {
            Complete(DevicePromptAction.NotNow);
        }

        private void Monitor_Click(object sender, RoutedEventArgs e)
        {
            Complete(DevicePromptAction.Monitor);
        }

        private void NotNow_Click(object sender, RoutedEventArgs e)
        {
            Complete(DevicePromptAction.NotNow);
        }

        private void Never_Click(object sender, RoutedEventArgs e)
        {
            Complete(DevicePromptAction.Never);
        }

        private void Complete(DevicePromptAction action)
        {
            if (_completed)
            {
                return;
            }

            _completed = true;
            StopDismissTimer();

            try { Close(); } catch { }
            PromptCompleted?.Invoke(this, action);
        }

        private void StopDismissTimer()
        {
            if (_dismissTimer != null)
            {
                _dismissTimer.Stop();
                _dismissTimer.Tick -= DismissTimer_Tick;
                _dismissTimer = null;
            }
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            StopDismissTimer();
            _hwndSource?.RemoveHook(WndProcHook);
            _hwndSource = null;

            if (!_completed)
            {
                _completed = true;
                PromptCompleted?.Invoke(this, DevicePromptAction.NotNow);
            }
        }
    }
}
