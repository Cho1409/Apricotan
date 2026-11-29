using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using SidebarDiagnostics.Framework;

namespace SidebarDiagnostics
{
    public static class AppThemeManager
    {
        private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string AppsUseLightThemeValue = "AppsUseLightTheme";
        private const string PaletteMarkerKey = "AppThemePaletteMarker";
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int WM_SETTINGCHANGE = 0x001A;

        private enum PreferredAppMode
        {
            Default = 0,
            AllowDark = 1,
            ForceDark = 2,
            ForceLight = 3,
            Max = 4
        }

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("uxtheme.dll", EntryPoint = "#135", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern int SetPreferredAppMode(PreferredAppMode preferredAppMode);

        [DllImport("uxtheme.dll", EntryPoint = "#136", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern void FlushMenuThemes();

        private static readonly Uri LightPaletteUri = new Uri("pack://application:,,,/SideMon;component/SettingsPaletteLight.xaml", UriKind.Absolute);
        private static readonly Uri DarkPaletteUri = new Uri("pack://application:,,,/SideMon;component/SettingsPaletteDark.xaml", UriKind.Absolute);

        private static ResourceDictionary _lightPalette;
        private static ResourceDictionary _darkPalette;
        private static readonly List<WeakReference<Window>> _trackedWindows = new List<WeakReference<Window>>();
        private static bool _hasAppliedAppTheme = false;
        private static bool _isDarkActive = false;

        // Injectable seam for unit tests so System mode can be verified without modifying HKCU.
        internal static Func<bool> SystemDarkModeProviderForTests { get; set; }

        public static bool IsDarkActive => _isDarkActive;

        public static bool ReadWindowsAppsUseDarkTheme()
        {
            Func<bool> overrideProvider = SystemDarkModeProviderForTests;
            if (overrideProvider != null)
            {
                return overrideProvider();
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath, false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue(AppsUseLightThemeValue);
                        if (val is int intVal)
                        {
                            return intVal == 0;
                        }
                    }
                }
            }
            catch { }

            return false;
        }

        public static bool ResolveIsDark(AppTheme theme)
        {
            switch (theme)
            {
                case AppTheme.Dark:
                    return true;
                case AppTheme.Light:
                    return false;
                default:
                    return ReadWindowsAppsUseDarkTheme();
            }
        }

        public static ResourceDictionary GetPaletteDictionary(bool isDark)
        {
            if (isDark)
            {
                if (_darkPalette == null)
                {
                    _darkPalette = new ResourceDictionary { Source = DarkPaletteUri };
                }

                return _darkPalette;
            }
            else
            {
                if (_lightPalette == null)
                {
                    _lightPalette = new ResourceDictionary { Source = LightPaletteUri };
                }

                return _lightPalette;
            }
        }

        private static bool IsDirectPaletteDictionary(ResourceDictionary dict)
        {
            if (dict == null)
            {
                return false;
            }

            if (ReferenceEquals(dict, _lightPalette) || ReferenceEquals(dict, _darkPalette))
            {
                return true;
            }

            if (dict.Source != null)
            {
                string src = dict.Source.OriginalString;
                if (src.IndexOf("SettingsPaletteLight.xaml", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    src.IndexOf("SettingsPaletteDark.xaml", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        public static void ApplyPaletteToResources(ResourceDictionary resources, bool isDark)
        {
            if (resources == null)
            {
                return;
            }

            ResourceDictionary target = GetPaletteDictionary(isDark);
            string expectedMarker = isDark ? "Dark" : "Light";

            int existingIndex = -1;
            for (int i = 0; i < resources.MergedDictionaries.Count; i++)
            {
                ResourceDictionary dict = resources.MergedDictionaries[i];
                if (IsDirectPaletteDictionary(dict))
                {
                    if (string.Equals(dict[PaletteMarkerKey] as string, expectedMarker, StringComparison.Ordinal))
                    {
                        return;
                    }

                    existingIndex = i;
                    break;
                }
            }

            if (existingIndex >= 0)
            {
                resources.MergedDictionaries[existingIndex] = target;
            }
            else
            {
                resources.MergedDictionaries.Add(target);
            }
        }

        public static void ApplyPreferredNativeAppMode(AppTheme theme, bool isDark)
        {
            try
            {
                PreferredAppMode mode = theme == AppTheme.System
                    ? PreferredAppMode.AllowDark
                    : (isDark ? PreferredAppMode.ForceDark : PreferredAppMode.ForceLight);
                SetPreferredAppMode(mode);
                FlushMenuThemes();
            }
            catch
            {
                // Older Windows builds without uxtheme ordinal 135/136; ignore gracefully.
            }
        }

        public static void SetWindowDarkTitleBar(Window window, bool isDark)
        {
            if (window == null)
            {
                return;
            }

            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
            {
                EventHandler onSourceInitialized = null;
                onSourceInitialized = (s, e) =>
                {
                    window.SourceInitialized -= onSourceInitialized;
                    ApplyDarkTitleBarToHwnd(new WindowInteropHelper(window).Handle, ResolveWindowDarkState(window));
                };
                window.SourceInitialized += onSourceInitialized;
                return;
            }

            ApplyDarkTitleBarToHwnd(hwnd, isDark);
        }

        private static bool ResolveWindowDarkState(Window window)
        {
            if (window != null && window.Resources != null)
            {
                for (int i = 0; i < window.Resources.MergedDictionaries.Count; i++)
                {
                    ResourceDictionary d = window.Resources.MergedDictionaries[i];
                    if (IsDirectPaletteDictionary(d))
                    {
                        return string.Equals(d[PaletteMarkerKey] as string, "Dark", StringComparison.Ordinal);
                    }
                }
            }

            return _isDarkActive;
        }

        public static bool ApplyDarkTitleBarToHwnd(IntPtr hwnd, bool isDark)
        {
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }

            int useDark = isDark ? 1 : 0;
            try
            {
                int hr = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
                if (hr != 0)
                {
                    hr = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useDark, sizeof(int));
                }

                return hr == 0;
            }
            catch
            {
                return false;
            }
        }

        public static void ApplyToApplication(AppTheme theme)
        {
            bool isDark = ResolveIsDark(theme);
            _isDarkActive = isDark;
            _hasAppliedAppTheme = true;

            ApplyPreferredNativeAppMode(theme, isDark);

            if (Application.Current != null && Application.Current.Resources != null)
            {
                ApplyPaletteToResources(Application.Current.Resources, isDark);
            }

            RefreshTrackedWindows(isDark);
        }

        public static void ApplyToWindow(Window window, AppTheme? overrideTheme = null, bool applyLocalPalette = false)
        {
            if (window == null)
            {
                return;
            }

            AppTheme effectiveTheme = overrideTheme ?? Framework.Settings.Instance.AppTheme;
            bool isDark = ResolveIsDark(effectiveTheme);

            if (!_hasAppliedAppTheme && !overrideTheme.HasValue)
            {
                _isDarkActive = isDark;
            }

            if (applyLocalPalette || HasLocalPalette(window.Resources))
            {
                ApplyPaletteToResources(window.Resources, isDark);
            }

            SetWindowDarkTitleBar(window, isDark);
            TrackWindow(window);
        }

        private static bool HasLocalPalette(ResourceDictionary resources)
        {
            if (resources == null)
            {
                return false;
            }

            for (int i = 0; i < resources.MergedDictionaries.Count; i++)
            {
                ResourceDictionary dict = resources.MergedDictionaries[i];
                if (dict == null)
                {
                    continue;
                }

                if (dict.Contains(PaletteMarkerKey))
                {
                    return true;
                }

                if (dict.Source != null && dict.Source.OriginalString.IndexOf("SettingsTheme.xaml", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static void TrackWindow(Window window)
        {
            for (int i = _trackedWindows.Count - 1; i >= 0; i--)
            {
                if (!_trackedWindows[i].TryGetTarget(out Window existing))
                {
                    _trackedWindows.RemoveAt(i);
                }
                else if (ReferenceEquals(existing, window))
                {
                    return;
                }
            }

            _trackedWindows.Add(new WeakReference<Window>(window));
            window.Closed += TrackedWindow_Closed;
        }

        private static void TrackedWindow_Closed(object sender, EventArgs e)
        {
            if (sender is Window w)
            {
                w.Closed -= TrackedWindow_Closed;
                for (int i = _trackedWindows.Count - 1; i >= 0; i--)
                {
                    if (!_trackedWindows[i].TryGetTarget(out Window existing) || ReferenceEquals(existing, w))
                    {
                        _trackedWindows.RemoveAt(i);
                    }
                }
            }
        }

        private static void RefreshTrackedWindows(bool isDark)
        {
            for (int i = _trackedWindows.Count - 1; i >= 0; i--)
            {
                if (!_trackedWindows[i].TryGetTarget(out Window w))
                {
                    _trackedWindows.RemoveAt(i);
                    continue;
                }

                try
                {
                    if (HasLocalPalette(w.Resources))
                    {
                        ApplyPaletteToResources(w.Resources, isDark);
                    }

                    SetWindowDarkTitleBar(w, isDark);
                }
                catch { }
            }
        }

        public static bool IsImmersiveColorSetChange(IntPtr lParam)
        {
            if (lParam == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                string area = Marshal.PtrToStringUni(lParam);
                return string.Equals(area, "ImmersiveColorSet", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static void HandleSettingChange(IntPtr lParam)
        {
            if (!IsImmersiveColorSetChange(lParam))
            {
                return;
            }

            AppTheme configured = Framework.Settings.Instance.AppTheme;
            if (configured != AppTheme.System)
            {
                return;
            }

            bool isDark = ResolveIsDark(AppTheme.System);
            if (_hasAppliedAppTheme && isDark == _isDarkActive)
            {
                return;
            }

            ApplyToApplication(AppTheme.System);
        }
    }
}
