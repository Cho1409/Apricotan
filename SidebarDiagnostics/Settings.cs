using System;
using System.IO;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using SidebarDiagnostics.Utilities;
using SidebarDiagnostics.Monitoring;
using SidebarDiagnostics.Windows;

namespace SidebarDiagnostics.Framework
{
    public sealed class Settings : INotifyPropertyChanged
    {
        public Settings() { }

        internal static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions()
        {
            WriteIndented = true,
            IncludeFields = false
        };

        public void Save()
        {
            if (!Directory.Exists(Paths.LocalApp))
            {
                Directory.CreateDirectory(Paths.LocalApp);
            }

            string tempFile = Paths.SettingsFile + ".tmp";
            File.WriteAllText(tempFile, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(tempFile, Paths.SettingsFile, true);
        }

        public void Reload()
        {
            _instance = Load();
        }

        private static Settings Load()
        {
            return LoadFromFile(Paths.SettingsFile);
        }

        public static Settings LoadFromFile(string path)
        {
            Settings settings = null;
            bool fileExisted = File.Exists(path);
            // a corrupt or truncated settings file must never prevent startup
            try
            {
                if (fileExisted)
                {
                    string json = File.ReadAllText(path);
                    settings = JsonSerializer.Deserialize<Settings>(json, JsonOptions);
                    if (settings != null && !HasJsonProperty(json, "TextShadow"))
                    {
                        settings.TextShadow = DefaultTextShadowForStyle(settings.ThemeStyle);
                    }
                    if (settings != null && !HasJsonProperty(json, "AccentBarStyle"))
                    {
                        settings.AccentBarStyle = settings.ShowAccentBars ? AccentBarStyle.Left : AccentBarStyle.Off;
                    }
                }
            }
            catch (Exception e)
            {
                ErrorLog.Write(e);
                try
                {
                    File.Move(path, path + ".bak", true);
                }
                catch { }
            }

            if (settings == null)
            {
                settings = new Settings();
                if (!fileExisted)
                {
                    settings.ApplyNewInstallDefaults();
                }
            }

            settings.MonitorConfig = Monitoring.MonitorConfig.CheckConfig(settings.MonitorConfig);
            return settings;
        }

        public static bool DefaultTextShadowForStyle(ThemeStyle style)
        {
            return style == ThemeStyle.Transparent;
        }

        private static bool HasJsonProperty(string json, string propertyName)
        {
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(json))
                {
                    return doc.RootElement.ValueKind == JsonValueKind.Object
                        && doc.RootElement.TryGetProperty(propertyName, out _);
                }
            }
            catch
            {
                return false;
            }
        }

        public void ApplyNewInstallDefaults()
        {
            SidebarTheme = SidebarTheme.Modern;
            ThemeStyle = ThemeStyle.FrostedGlass;
            ApplyThemeStylePreset(ThemeStyle.FrostedGlass);
            SidebarWidth = 262;
        }

        public void ApplyThemeStylePreset(ThemeStyle style)
        {
            ThemeStyle = style;
            TextShadow = DefaultTextShadowForStyle(style);

            switch (style)
            {
                case ThemeStyle.FrostedGlass:
                    GlassBackground = true;
                    AutoBGColor = false;
                    BGColor = "#0E121A";
                    BGOpacity = 0.40d;
                    FontColor = "#F2F5F9";
                    UseCardStyle = true;
                    ShowAccentBars = true;
                    AlwaysTop = false;
                    break;

                case ThemeStyle.Solid:
                    GlassBackground = false;
                    AutoBGColor = false;
                    BGColor = "#111419";
                    BGOpacity = 1.00d;
                    FontColor = "#F2F5F9";
                    UseCardStyle = true;
                    ShowAccentBars = true;
                    break;

                case ThemeStyle.Transparent:
                    GlassBackground = false;
                    AutoBGColor = false;
                    BGColor = "#000000";
                    BGOpacity = 0.00d;
                    FontColor = "#F2F5F9";
                    UseCardStyle = false;
                    ShowAccentBars = true;
                    break;

                case ThemeStyle.Light:
                    GlassBackground = true;
                    AutoBGColor = false;
                    BGColor = "#F3F4F7";
                    BGOpacity = 0.85d;
                    FontColor = "#1A1E25";
                    UseCardStyle = true;
                    ShowAccentBars = true;
                    AlwaysTop = false;
                    break;
            }
        }

        public void NotifyPropertyChanged(string propertyName)
        {
            if (PropertyChanged != null)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private string _changeLog { get; set; } = null;

        public string ChangeLog
        {
            get
            {
                return _changeLog;
            }
            set
            {
                _changeLog = value;

                NotifyPropertyChanged("ChangeLog");
            }
        }

        private string _lastNotifiedUpdate { get; set; } = null;

        public string LastNotifiedUpdate
        {
            get
            {
                return _lastNotifiedUpdate;
            }
            set
            {
                _lastNotifiedUpdate = value;

                NotifyPropertyChanged("LastNotifiedUpdate");
            }
        }

        private bool _initialSetup { get; set; } = true;

        public bool InitialSetup
        {
            get
            {
                return _initialSetup;
            }
            set
            {
                _initialSetup = value;

                NotifyPropertyChanged("InitialSetup");
            }
        }

        private DockEdge _dockEdge { get; set; } = DockEdge.Right;

        public DockEdge DockEdge
        {
            get
            {
                return _dockEdge;
            }
            set
            {
                _dockEdge = value;

                NotifyPropertyChanged("DockEdge");
            }
        }

        private int _screenIndex { get; set; } = 0;

        public int ScreenIndex
        {
            get
            {
                return _screenIndex;
            }
            set
            {
                _screenIndex = value;

                NotifyPropertyChanged("ScreenIndex");
            }
        }

        private string _culture { get; set; } = Utilities.Culture.DEFAULT;

        public string Culture
        {
            get
            {
                return _culture;
            }
            set
            {
                _culture = value;

                NotifyPropertyChanged("Culture");
            }
        }

        private bool _useAppBar { get; set; } = true;
        
        public bool UseAppBar
        {
            get
            {
                return _useAppBar;
            }
            set
            {
                _useAppBar = value;

                NotifyPropertyChanged("UseAppBar");
            }
        }

        private bool _alwaysTop { get; set; } = true;

        public bool AlwaysTop
        {
            get
            {
                return _alwaysTop;
            }
            set
            {
                _alwaysTop = value;

                NotifyPropertyChanged("AlwaysTop");
            }
        }

        private bool _autoUpdate { get; set; } = true;

        public bool AutoUpdate
        {
            get
            {
                return _autoUpdate;
            }
            set
            {
                _autoUpdate = value;

                NotifyPropertyChanged("AutoUpdate");
            }
        }

        private bool _runAtStartup { get; set; } = true;

        public bool RunAtStartup
        {
            get
            {
                return _runAtStartup;
            }
            set
            {
                _runAtStartup = value;

                NotifyPropertyChanged("RunAtStartup");
            }
        }

        private double _uiScale { get; set; } = 1d;

        private bool _autoFitScale { get; set; } = true;

        // the scale the user chose (slider or "Fit to screen now"); auto-fit may lower the
        // effective UIScale below it when content grows and raises it back when content
        // shrinks, but never above it. 0 = not set yet (older settings file): use UIScale.
        private double _preferredUIScale { get; set; } = 0d;

        public double PreferredUIScale
        {
            get
            {
                return _preferredUIScale;
            }
            set
            {
                _preferredUIScale = value;

                NotifyPropertyChanged("PreferredUIScale");
            }
        }

        public bool AutoFitScale
        {
            get
            {
                return _autoFitScale;
            }
            set
            {
                _autoFitScale = value;

                NotifyPropertyChanged("AutoFitScale");
            }
        }

        public double UIScale
        {
            get
            {
                return _uiScale;
            }
            set
            {
                _uiScale = value;

                NotifyPropertyChanged("UIScale");
            }
        }

        // live cap on how far UI Scale can be raised, computed by the sidebar's
        // auto-fit check; not persisted, since it's derived from current content,
        // not a stored preference
        private double _maxUIScale { get; set; } = 3d;

        [JsonIgnore]
        public double MaxUIScale
        {
            get
            {
                return _maxUIScale;
            }
            set
            {
                _maxUIScale = value;

                NotifyPropertyChanged("MaxUIScale");
            }
        }

        private int _xOffset { get; set; } = 0;

        public int XOffset
        {
            get
            {
                return _xOffset;
            }
            set
            {
                _xOffset = value;

                NotifyPropertyChanged("XOffset");
            }
        }

        private int _yOffset { get; set; } = 0;

        public int YOffset
        {
            get
            {
                return _yOffset;
            }
            set
            {
                _yOffset = value;

                NotifyPropertyChanged("YOffset");
            }
        }

        private int _pollingInterval { get; set; } = 1000;

        public int PollingInterval
        {
            get
            {
                return _pollingInterval;
            }
            set
            {
                _pollingInterval = value;

                NotifyPropertyChanged("PollingInterval");
            }
        }

        private bool _clickThrough { get; set; } = false;

        public bool ClickThrough
        {
            get
            {
                return _clickThrough;
            }
            set
            {
                _clickThrough = value;

                NotifyPropertyChanged("ClickThrough");
            }
        }

        private bool _showTrayIcon { get; set; } = true;

        public bool ShowTrayIcon
        {
            get
            {
                return _showTrayIcon;
            }
            set
            {
                _showTrayIcon = value;

                NotifyPropertyChanged("ShowTrayIcon");
            }
        }

        private bool _collapseMenuBar { get; set; } = false;

        public bool CollapseMenuBar
        {
            get
            {
                return _collapseMenuBar;
            }
            set
            {
                _collapseMenuBar = value;

                NotifyPropertyChanged("CollapseMenuBar");
            }
        }

        private bool _initiallyHidden { get; set; } = false;

        public bool InitiallyHidden
        {
            get
            {
                return _initiallyHidden;
            }
            set
            {
                _initiallyHidden = value;
                
                NotifyPropertyChanged("InitiallyHidden");
            }
        }

        // ---- Mascot mode (desktop companion instead of the sidebar) ----

        private bool _mascotMode { get; set; } = false;

        public bool MascotMode
        {
            get { return _mascotMode; }
            set { _mascotMode = value; NotifyPropertyChanged("MascotMode"); }
        }

        private bool _mascotAlwaysTop { get; set; } = false;

        public bool MascotAlwaysTop
        {
            get { return _mascotAlwaysTop; }
            set { _mascotAlwaysTop = value; NotifyPropertyChanged("MascotAlwaysTop"); }
        }

        // saved window position in physical pixels (null = bottom-right of the primary work area)
        public int? MascotX { get; set; }

        public int? MascotY { get; set; }

        private int _mascotAlertPercent { get; set; } = 80;

        public int MascotAlertPercent
        {
            get { return _mascotAlertPercent; }
            set { _mascotAlertPercent = Math.Max(1, Math.Min(100, value)); NotifyPropertyChanged("MascotAlertPercent"); }
        }

        private int _sidebarWidth { get; set; } = 180;

        public int SidebarWidth
        {
            get
            {
                return _sidebarWidth;
            }
            set
            {
                _sidebarWidth = value;

                NotifyPropertyChanged("SidebarWidth");
            }
        }

        private bool _autoBGColor { get; set; } = false;

        public bool AutoBGColor
        {
            get
            {
                return _autoBGColor;
            }
            set
            {
                _autoBGColor = value;

                NotifyPropertyChanged("AutoBGColor");
            }
        }

        private bool _glassBackground { get; set; } = false;

        public bool GlassBackground
        {
            get
            {
                return _glassBackground;
            }
            set
            {
                _glassBackground = value;

                NotifyPropertyChanged("GlassBackground");
                NotifyPropertyChanged("CardBackgroundBrush");
                NotifyPropertyChanged("CardBorderBrush");
            }
        }

        private double _glassBlurAmount { get; set; } = 0.50d;

        public double GlassBlurAmount
        {
            get
            {
                return _glassBlurAmount;
            }
            set
            {
                _glassBlurAmount = Math.Max(0d, Math.Min(1d, value));

                NotifyPropertyChanged("GlassBlurAmount");
                NotifyPropertyChanged("CardBackgroundBrush");
                NotifyPropertyChanged("CardBorderBrush");
            }
        }

        private GlassScope _glassScope { get; set; } = GlassScope.WholeSidebar;

        [JsonPropertyName("GlassScope")]
        public GlassScope GlassScope
        {
            get
            {
                return _glassScope;
            }
            set
            {
                if (_glassScope == value)
                {
                    return;
                }

                _glassScope = value;

                NotifyPropertyChanged("GlassScope");
            }
        }

        private AppTheme _appTheme { get; set; } = AppTheme.System;

        [JsonPropertyName("AppTheme")]
        public AppTheme AppTheme
        {
            get
            {
                return _appTheme;
            }
            set
            {
                if (_appTheme == value)
                {
                    return;
                }

                _appTheme = value;

                NotifyPropertyChanged("AppTheme");
            }
        }

        private string _bgColor { get; set; } = "#000000";

        public string BGColor
        {
            get
            {
                return _bgColor;
            }
            set
            {
                _bgColor = value;

                NotifyPropertyChanged("BGColor");
                NotifyPropertyChanged("CardBackgroundBrush");
                NotifyPropertyChanged("CardBorderBrush");
            }
        }

        private double _bgOpacity { get; set; } = 0.85d;

        public double BGOpacity
        {
            get
            {
                return _bgOpacity;
            }
            set
            {
                _bgOpacity = value;

                NotifyPropertyChanged("BGOpacity");
                NotifyPropertyChanged("CardBackgroundBrush");
                NotifyPropertyChanged("CardBorderBrush");
            }
        }

        private string _blurAmount { get; set; } = "Standard";

        public string BlurAmount
        {
            get
            {
                return _blurAmount;
            }
            set
            {
                _blurAmount = value;

                NotifyPropertyChanged("BlurAmount");
            }
        }

        private double _blurStrength { get; set; } = 20.0d;

        public double BlurStrength
        {
            get
            {
                return _blurStrength;
            }
            set
            {
                _blurStrength = value;

                NotifyPropertyChanged("BlurStrength");
            }
        }

        private string _featherDirection { get; set; } = "Auto";

        public string FeatherDirection
        {
            get
            {
                return _featherDirection;
            }
            set
            {
                _featherDirection = value;

                NotifyPropertyChanged("FeatherDirection");
            }
        }

        private double _featherSize { get; set; } = 10.0d;

        public double FeatherSize
        {
            get
            {
                return _featherSize;
            }
            set
            {
                _featherSize = value;

                NotifyPropertyChanged("FeatherSize");
            }
        }


        private TextAlign _textAlign { get; set; } = TextAlign.Left;

        public TextAlign TextAlign
        {
            get
            {
                return _textAlign;
            }
            set
            {
                _textAlign = value;

                NotifyPropertyChanged("TextAlign");
            }
        }

        private System.Windows.VerticalAlignment _contentVerticalAlign { get; set; } = System.Windows.VerticalAlignment.Top;

        public System.Windows.VerticalAlignment ContentVerticalAlign
        {
            get
            {
                return _contentVerticalAlign;
            }
            set
            {
                _contentVerticalAlign = value;

                NotifyPropertyChanged("ContentVerticalAlign");
            }
        }

        private FontSetting _fontSetting { get; set; } = FontSetting.x14;

        public FontSetting FontSetting
        {
            get
            {
                return _fontSetting;
            }
            set
            {
                _fontSetting = value;

                NotifyPropertyChanged("FontSetting");
            }
        }

        private SidebarTheme _sidebarTheme { get; set; } = SidebarTheme.Classic;

        [JsonPropertyName("SidebarTheme")]
        public SidebarTheme SidebarTheme
        {
            get
            {
                return _sidebarTheme;
            }
            set
            {
                if (_sidebarTheme == value)
                {
                    return;
                }

                _sidebarTheme = value;

                NotifyPropertyChanged("SidebarTheme");
                NotifyModernThemeProperties();
            }
        }

        private ThemeStyle _themeStyle { get; set; } = ThemeStyle.FrostedGlass;

        [JsonPropertyName("ThemeStyle")]
        public ThemeStyle ThemeStyle
        {
            get
            {
                return _themeStyle;
            }
            set
            {
                if (_themeStyle == value)
                {
                    return;
                }

                _themeStyle = value;

                NotifyPropertyChanged("ThemeStyle");
                NotifyModernThemeProperties();
            }
        }

        private bool _textShadow { get; set; } = false;

        [JsonPropertyName("TextShadow")]
        public bool TextShadow
        {
            get
            {
                return _textShadow;
            }
            set
            {
                if (_textShadow == value)
                {
                    return;
                }

                _textShadow = value;

                NotifyPropertyChanged("TextShadow");
                NotifyPropertyChanged("TextShadowEffect");
                NotifyPropertyChanged("ModernTextEffect");
            }
        }

        private void NotifyModernThemeProperties()
        {
            NotifyPropertyChanged("IsModernTheme");
            NotifyPropertyChanged("IsModernLight");
            NotifyPropertyChanged("IsModernTransparent");
            NotifyPropertyChanged("ModernCardBackgroundBrush");
            NotifyPropertyChanged("ModernCardBorderBrush");
            NotifyPropertyChanged("ModernDividerBrush");
            NotifyPropertyChanged("ModernDimForegroundBrush");
            NotifyPropertyChanged("ModernBarTrackBrush");
            NotifyPropertyChanged("TextShadowEffect");
            NotifyPropertyChanged("ModernTextEffect");
            NotifyPropertyChanged("ModernEdgeBorderBrush");
        }

        [JsonIgnore]
        public bool IsModernTheme => _sidebarTheme == SidebarTheme.Modern;

        [JsonIgnore]
        public bool IsModernLight => _sidebarTheme == SidebarTheme.Modern && _themeStyle == ThemeStyle.Light;

        [JsonIgnore]
        public bool IsModernTransparent => _sidebarTheme == SidebarTheme.Modern && _themeStyle == ThemeStyle.Transparent;

        private static readonly System.Windows.Media.SolidColorBrush _modernDarkCardBg = CreateFrozenBrush(0x0D, 0xFF, 0xFF, 0xFF);
        private static readonly System.Windows.Media.SolidColorBrush _modernDarkCardBorder = CreateFrozenBrush(0x14, 0xFF, 0xFF, 0xFF);
        private static readonly System.Windows.Media.SolidColorBrush _modernLightCardBg = CreateFrozenBrush(0xB3, 0xFF, 0xFF, 0xFF);
        private static readonly System.Windows.Media.SolidColorBrush _modernLightCardBorder = CreateFrozenBrush(0x0F, 0x00, 0x00, 0x00);
        private static readonly System.Windows.Media.SolidColorBrush _modernDarkDim = CreateFrozenBrush(0xFF, 0xA8, 0xB1, 0xBD);
        // Transparent style sits directly on the wallpaper: dim labels need more contrast
        private static readonly System.Windows.Media.SolidColorBrush _modernTransparentDim = CreateFrozenBrush(0xFF, 0xDC, 0xE2, 0xEA);
        private static readonly System.Windows.Media.SolidColorBrush _modernLightDim = CreateFrozenBrush(0xFF, 0x5A, 0x63, 0x71);
        private static readonly System.Windows.Media.SolidColorBrush _modernDarkTrack = CreateFrozenBrush(0x1A, 0xFF, 0xFF, 0xFF);
        private static readonly System.Windows.Media.SolidColorBrush _modernLightTrack = CreateFrozenBrush(0x1A, 0x00, 0x00, 0x00);
        private static readonly System.Windows.Media.SolidColorBrush _modernSolidEdge = CreateFrozenBrush(0xFF, 0x00, 0x00, 0x00);
        private static readonly System.Windows.Media.Effects.DropShadowEffect _modernTransparentShadow = CreateFrozenShadow();

        private static System.Windows.Media.SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        private static System.Windows.Media.Effects.DropShadowEffect CreateFrozenShadow()
        {
            var fx = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 3d,
                ShadowDepth = 1d,
                Direction = 270d,
                Color = System.Windows.Media.Colors.Black,
                Opacity = 0.85d,
                RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality
            };
            fx.Freeze();
            return fx;
        }

        [JsonIgnore]
        public System.Windows.Media.Brush ModernCardBackgroundBrush
        {
            get
            {
                if (!UseCardStyle)
                {
                    return System.Windows.Media.Brushes.Transparent;
                }

                return IsModernLight ? _modernLightCardBg : _modernDarkCardBg;
            }
        }

        private string _cachedOutlineAccentHex;
        private System.Windows.Media.SolidColorBrush _cachedOutlineAccentBrush;

        private System.Windows.Media.Brush GetModernOutlineBorderBrush()
        {
            string hex = string.IsNullOrWhiteSpace(_accentColor) ? "#22D3EE" : _accentColor;
            if (_cachedOutlineAccentBrush != null && string.Equals(_cachedOutlineAccentHex, hex, StringComparison.Ordinal))
            {
                return _cachedOutlineAccentBrush;
            }

            System.Windows.Media.Color c;
            try
            {
                c = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            }
            catch
            {
                c = System.Windows.Media.Color.FromRgb(0x22, 0xD3, 0xEE);
            }

            byte alpha = (byte)Math.Round(c.A * 0.70d);
            var brush = CreateFrozenBrush(alpha, c.R, c.G, c.B);
            _cachedOutlineAccentHex = hex;
            _cachedOutlineAccentBrush = brush;
            return brush;
        }

        [JsonIgnore]
        public System.Windows.Media.Brush ModernCardBorderBrush
        {
            get
            {
                if (_accentBarStyle == AccentBarStyle.Outline)
                {
                    return GetModernOutlineBorderBrush();
                }

                if (!UseCardStyle)
                {
                    return System.Windows.Media.Brushes.Transparent;
                }

                return IsModernLight ? _modernLightCardBorder : _modernDarkCardBorder;
            }
        }

        [JsonIgnore]
        public System.Windows.Media.Brush ModernDividerBrush
        {
            get
            {
                return IsModernLight ? _modernLightCardBorder : _modernDarkCardBorder;
            }
        }

        [JsonIgnore]
        public System.Windows.Media.Brush ModernDimForegroundBrush
        {
            get
            {
                return IsModernLight ? _modernLightDim : (IsModernTransparent ? _modernTransparentDim : _modernDarkDim);
            }
        }

        [JsonIgnore]
        public System.Windows.Media.Brush ModernBarTrackBrush
        {
            get
            {
                return IsModernLight ? _modernLightTrack : _modernDarkTrack;
            }
        }

        [JsonIgnore]
        public System.Windows.Media.Effects.Effect TextShadowEffect
        {
            get
            {
                return _textShadow ? _modernTransparentShadow : null;
            }
        }

        [JsonIgnore]
        public System.Windows.Media.Effects.Effect ModernTextEffect
        {
            get
            {
                return TextShadowEffect;
            }
        }

        [JsonIgnore]
        public System.Windows.Media.Brush ModernEdgeBorderBrush
        {
            get
            {
                if (!IsModernTheme || IsModernTransparent || IsModernLight)
                {
                    return System.Windows.Media.Brushes.Transparent;
                }

                return _themeStyle == ThemeStyle.Solid ? _modernSolidEdge : _modernDarkCardBorder;
            }
        }

        private bool _useCardStyle { get; set; } = true;

        public bool UseCardStyle
        {
            get
            {
                return _useCardStyle;
            }
            set
            {
                _useCardStyle = value;

                NotifyPropertyChanged("UseCardStyle");
                NotifyPropertyChanged("CardBackgroundBrush");
                NotifyPropertyChanged("CardBorderBrush");
                NotifyPropertyChanged("ModernCardBackgroundBrush");
                NotifyPropertyChanged("ModernCardBorderBrush");
            }
        }

        [JsonIgnore]
        public System.Windows.Media.Brush CardBackgroundBrush
        {
            get
            {
                if (!UseCardStyle)
                {
                    return System.Windows.Media.Brushes.Transparent;
                }

                if (!GlassBackground)
                {
                    var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x4C, 0, 0, 0));
                    brush.Freeze();
                    return brush;
                }

                // Frosted glass card fill over the blurred desktop backdrop:
                // Slider GlassBlurAmount controls frost density from light translucent sheen to heavy frosted glass
                double blur = _glassBlurAmount;
                byte baseAlpha = (byte)Math.Clamp((int)Math.Round(25 + 160 * blur), 20, 220);
                byte topAlpha = (byte)Math.Clamp((int)Math.Round(baseAlpha * 1.35 + 20), 30, 255);

                System.Windows.Media.Color tint;
                try
                {
                    tint = AutoBGColor ? System.Windows.SystemParameters.WindowGlassColor : (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(BGColor);
                }
                catch
                {
                    tint = System.Windows.Media.Colors.Black;
                }

                // Blend subtle specular highlight at top with base frost at bottom
                System.Windows.Media.Color topColor = System.Windows.Media.Color.FromArgb(
                    topAlpha,
                    (byte)Math.Min(255, tint.R / 2 + 35),
                    (byte)Math.Min(255, tint.G / 2 + 40),
                    (byte)Math.Min(255, tint.B / 2 + 45));

                System.Windows.Media.Color bottomColor = System.Windows.Media.Color.FromArgb(
                    baseAlpha,
                    (byte)(tint.R / 3),
                    (byte)(tint.G / 3),
                    (byte)(tint.B / 3));

                var grad = new System.Windows.Media.LinearGradientBrush(
                    topColor,
                    bottomColor,
                    new System.Windows.Point(0, 0),
                    new System.Windows.Point(0, 1));
                grad.Freeze();
                return grad;
            }
        }

        [JsonIgnore]
        public System.Windows.Media.Brush CardBorderBrush
        {
            get
            {
                if (!UseCardStyle)
                {
                    return System.Windows.Media.Brushes.Transparent;
                }

                if (!GlassBackground)
                {
                    var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
                    brush.Freeze();
                    return brush;
                }

                // Frosted glass border rim: light refraction edge catching illumination from above
                double blur = _glassBlurAmount;
                byte topAlpha = (byte)Math.Clamp((int)Math.Round(45 + 110 * blur), 35, 220);
                byte bottomAlpha = (byte)Math.Clamp((int)Math.Round(18 + 45 * blur), 15, 120);

                var grad = new System.Windows.Media.LinearGradientBrush(
                    System.Windows.Media.Color.FromArgb(topAlpha, 255, 255, 255),
                    System.Windows.Media.Color.FromArgb(bottomAlpha, 255, 255, 255),
                    new System.Windows.Point(0, 0),
                    new System.Windows.Point(0, 1));
                grad.Freeze();
                return grad;
            }
        }

        private string _accentColor { get; set; } = "#22D3EE";

        // the slim load bars are independent of card panels; until the user chooses,
        // they follow the card setting so existing layouts do not change
        private bool? _showAccentBars { get; set; }

        public bool ShowAccentBars
        {
            get
            {
                return _showAccentBars ?? _useCardStyle;
            }
            set
            {
                bool changed = _showAccentBars != value;
                _showAccentBars = value;

                if (!value && _accentBarStyle != AccentBarStyle.Off)
                {
                    _accentBarStyle = AccentBarStyle.Off;
                    NotifyPropertyChanged("AccentBarStyle");
                    NotifyPropertyChanged("ModernCardBorderBrush");
                }
                else if (value && _accentBarStyle == AccentBarStyle.Off)
                {
                    _accentBarStyle = AccentBarStyle.Left;
                    NotifyPropertyChanged("AccentBarStyle");
                    NotifyPropertyChanged("ModernCardBorderBrush");
                }

                if (changed)
                {
                    NotifyPropertyChanged("ShowAccentBars");
                }
            }
        }

        private AccentBarStyle _accentBarStyle { get; set; } = AccentBarStyle.Left;

        [JsonPropertyName("AccentBarStyle")]
        public AccentBarStyle AccentBarStyle
        {
            get
            {
                return _accentBarStyle;
            }
            set
            {
                bool shouldShow = value != AccentBarStyle.Off;
                if (_accentBarStyle == value)
                {
                    if (_showAccentBars != shouldShow)
                    {
                        _showAccentBars = shouldShow;
                        NotifyPropertyChanged("ShowAccentBars");
                    }
                    return;
                }

                _accentBarStyle = value;

                if (_showAccentBars != shouldShow)
                {
                    _showAccentBars = shouldShow;
                    NotifyPropertyChanged("ShowAccentBars");
                }

                NotifyPropertyChanged("AccentBarStyle");
                NotifyPropertyChanged("ModernCardBorderBrush");
            }
        }

        public string AccentColor
        {
            get
            {
                return _accentColor;
            }
            set
            {
                _accentColor = value;

                NotifyPropertyChanged("AccentColor");
                NotifyPropertyChanged("ModernCardBorderBrush");
            }
        }

        private int _blurWidth { get; set; } = 180;

        public int BlurWidth
        {
            get
            {
                return _blurWidth;
            }
            set
            {
                _blurWidth = value;

                NotifyPropertyChanged("BlurWidth");
            }
        }

        private bool _showFpsOverlay { get; set; } = false;

        public bool ShowFpsOverlay
        {
            get
            {
                return _showFpsOverlay;
            }
            set
            {
                _showFpsOverlay = value;

                NotifyPropertyChanged("ShowFpsOverlay");
            }
        }

        private OverlayCorner _fpsOverlayCorner { get; set; } = OverlayCorner.BottomRight;

        public OverlayCorner FpsOverlayCorner
        {
            get
            {
                return _fpsOverlayCorner;
            }
            set
            {
                _fpsOverlayCorner = value;

                NotifyPropertyChanged("FpsOverlayCorner");
            }
        }

        private double _fpsOverlayOpacity { get; set; } = 1d;

        public double FpsOverlayOpacity
        {
            get
            {
                return _fpsOverlayOpacity;
            }
            set
            {
                _fpsOverlayOpacity = value;

                NotifyPropertyChanged("FpsOverlayOpacity");
            }
        }

        private bool _checkForUpdates { get; set; } = true;

        public bool CheckForUpdates
        {
            get
            {
                return _checkForUpdates;
            }
            set
            {
                _checkForUpdates = value;

                NotifyPropertyChanged("CheckForUpdates");
            }
        }

        private static readonly System.Windows.Media.FontFamily _modernDefaultTextFont = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI");
        private static readonly System.Windows.Media.FontFamily _modernDefaultClockFont = new System.Windows.Media.FontFamily("Segoe UI Variable Display, Segoe UI Light, Segoe UI");

        [JsonIgnore]
        public System.Windows.Media.FontFamily ModernFontFamily
        {
            get
            {
                if (string.IsNullOrWhiteSpace(_fontFamilyName) || string.Equals(_fontFamilyName, SidebarFonts.DefaultName, StringComparison.OrdinalIgnoreCase))
                {
                    return _modernDefaultTextFont;
                }

                return SidebarFonts.GetFamily(_fontFamilyName);
            }
        }

        [JsonIgnore]
        public System.Windows.Media.FontFamily ModernClockFontFamily
        {
            get
            {
                if (string.IsNullOrWhiteSpace(_fontFamilyName) || string.Equals(_fontFamilyName, SidebarFonts.DefaultName, StringComparison.OrdinalIgnoreCase))
                {
                    return _modernDefaultClockFont;
                }

                return SidebarFonts.GetFamily(_fontFamilyName);
            }
        }

        private string _fontFamilyName { get; set; } = SidebarFonts.DefaultName;

        public string FontFamilyName
        {
            get
            {
                return _fontFamilyName;
            }
            set
            {
                _fontFamilyName = value;

                NotifyPropertyChanged("FontFamilyName");
                NotifyPropertyChanged("ModernFontFamily");
                NotifyPropertyChanged("ModernClockFontFamily");
            }
        }

        private string _fontColor { get; set; } = "#FFFFFF";
        
        public string FontColor
        {
            get
            {
                return _fontColor;
            }
            set
            {
                _fontColor = value;

                NotifyPropertyChanged("FontColor");
            }
        }

        private string _alertFontColor { get; set; } = "#FF4136";

        public string AlertFontColor
        {
            get
            {
                return _alertFontColor;
            }
            set
            {
                _alertFontColor = value;

                NotifyPropertyChanged("AlertFontColor");
            }
        }

        private bool _alertBlink { get; set; } = true;

        public bool AlertBlink
        {
            get
            {
                return _alertBlink;
            }
            set
            {
                _alertBlink = value;

                NotifyPropertyChanged("AlertBlink");
            }
        }

        private bool _showMachineName { get; set; } = false;

        public bool ShowMachineName
        {
            get
            {
                return _showMachineName;
            }
            set
            {
                _showMachineName = value;

                NotifyPropertyChanged("ShowMachineName");
            }
        }

        private bool _showClock { get; set; } = true;

        public bool ShowClock
        {
            get
            {
                return _showClock;
            }
            set
            {
                _showClock = value;

                NotifyPropertyChanged("ShowClock");
            }
        }

        private bool _clock24HR { get; set; } = false;

        public bool Clock24HR
        {
            get
            {
                return _clock24HR;
            }
            set
            {
                _clock24HR = value;

                NotifyPropertyChanged("Clock24HR");
            }
        }

        private DateSetting _dateSetting { get; set; } = DateSetting.Short;

        public DateSetting DateSetting
        {
            get
            {
                return _dateSetting ?? DateSetting.Short;
            }
            set
            {
                _dateSetting = (value == null || string.IsNullOrEmpty(value.Format)) ? DateSetting.Short : value;

                NotifyPropertyChanged("DateSetting");
            }
        }

        private MonitorConfig[] _monitorConfig { get; set; } = null;

        public MonitorConfig[] MonitorConfig
        {
            get
            {
                return _monitorConfig;
            }
            set
            {
                _monitorConfig = value;

                NotifyPropertyChanged("MonitorConfig");
            }
        }

        private Hotkey[] _hotkeys { get; set; } = new Hotkey[0];

        public Hotkey[] Hotkeys
        {
            get
            {
                return _hotkeys;
            }
            set
            {
                _hotkeys = value;

                NotifyPropertyChanged("Hotkeys");
            }
        }

        private static Settings _instance { get; set; } = null;

        public static Settings Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Load();
                }

                return _instance;
            }
        }
    }

    public enum TextAlign : byte
    {
        Left,
        Right
    }

    public sealed class FontOption
    {
        private System.Windows.Media.FontFamily _family;
        private Func<System.Windows.Media.FontFamily> _familyFactory;

        public FontOption(string name, Func<System.Windows.Media.FontFamily> familyFactory)
        {
            Name = name;
            _familyFactory = familyFactory;
        }

        public string Name { get; private set; }

        public System.Windows.Media.FontFamily Family 
        { 
            get
            {
                if (_family == null && _familyFactory != null)
                {
                    _family = _familyFactory();
                }
                return _family;
            }
        }
    }

    public static class SidebarFonts
    {
        public const string DefaultName = "Segoe UI";

        private static FontOption[] _all;

        public static FontOption[] All
        {
            get
            {
                if (_all == null)
                {
                    Uri _packUri = null;
                    try { _packUri = new Uri("pack://application:,,,/"); } catch { }

                    _all = new FontOption[]
                    {
                        new FontOption(DefaultName, () => new System.Windows.Media.FontFamily(DefaultName)),
                        new FontOption("Titillium Web", () => _packUri != null ? new System.Windows.Media.FontFamily(_packUri, "./Fonts/#Titillium Web") : new System.Windows.Media.FontFamily(DefaultName)),
                        new FontOption("Rajdhani", () => _packUri != null ? new System.Windows.Media.FontFamily(_packUri, "./Fonts/#Rajdhani") : new System.Windows.Media.FontFamily(DefaultName)),
                        new FontOption("Chakra Petch", () => _packUri != null ? new System.Windows.Media.FontFamily(_packUri, "./Fonts/#Chakra Petch") : new System.Windows.Media.FontFamily(DefaultName)),
                        new FontOption("Share Tech Mono", () => _packUri != null ? new System.Windows.Media.FontFamily(_packUri, "./Fonts/#Share Tech Mono") : new System.Windows.Media.FontFamily(DefaultName)),
                        new FontOption("Barlow Condensed", () => _packUri != null ? new System.Windows.Media.FontFamily(_packUri, "./Fonts/#Barlow Condensed") : new System.Windows.Media.FontFamily(DefaultName)),
                        new FontOption("Exo 2", () => _packUri != null ? new System.Windows.Media.FontFamily(_packUri, "./Fonts/#Exo 2") : new System.Windows.Media.FontFamily(DefaultName)),
                        new FontOption("Inter", () => _packUri != null ? new System.Windows.Media.FontFamily(_packUri, "./Fonts/#Inter") : new System.Windows.Media.FontFamily(DefaultName)),
                        new FontOption("JetBrains Mono", () => _packUri != null ? new System.Windows.Media.FontFamily(_packUri, "./Fonts/#JetBrains Mono") : new System.Windows.Media.FontFamily(DefaultName)),
                        new FontOption("Oxanium", () => _packUri != null ? new System.Windows.Media.FontFamily(_packUri, "./Fonts/#Oxanium") : new System.Windows.Media.FontFamily(DefaultName))
                    };
                }

                return _all;
            }
        }

        public static System.Windows.Media.FontFamily GetFamily(string name)
        {
            foreach (FontOption _option in All)
            {
                if (string.Equals(_option.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return _option.Family;
                }
            }

            return All[0].Family;
        }
    }

    public sealed class FontSetting
    {
        public FontSetting() { }

        private FontSetting(int fontSize)
        {
            FontSize = fontSize;
        }

        public override bool Equals(object obj)
        {
            FontSetting _that = obj as FontSetting;

            if (_that == null)
            {
                return false;
            }

            return this.FontSize == _that.FontSize;
        }

        public override int GetHashCode()
        {
            return base.GetHashCode();
        }

        public static FontSetting x10
        {
            get
            {
                return new FontSetting(10);
            }
        }

        public static FontSetting x12
        {
            get
            {
                return new FontSetting(12);
            }
        }

        public static FontSetting x14
        {
            get
            {
                return new FontSetting(14);
            }
        }

        public static FontSetting x16
        {
            get
            {
                return new FontSetting(16);
            }
        }

        public static FontSetting x18
        {
            get
            {
                return new FontSetting(18);
            }
        }

        public int FontSize { get; set; }

        [JsonIgnore]
        public int TitleFontSize
        {
            get
            {
                return FontSize + 2;
            }
        }

        [JsonIgnore]
        public int SmallFontSize
        {
            get
            {
                return FontSize - 2;
            }
        }

        [JsonIgnore]
        public int IconSize
        {
            get
            {
                switch (FontSize)
                {
                    case 10:
                        return 18;

                    case 12:
                        return 22;

                    case 14:
                    default:
                        return 24;

                    case 16:
                        return 28;

                    case 18:
                        return 32;
                }
            }
        }

        [JsonIgnore]
        public int BarHeight
        {
            get
            {
                return FontSize - 3;
            }
        }

        [JsonIgnore]
        public int BarWidth
        {
            get
            {
                return BarHeight * 6;
            }
        }

        [JsonIgnore]
        public int BarWidthWide
        {
            get
            {
                return BarHeight * 8;
            }
        }

        [JsonIgnore]
        public double ModernFontScale
        {
            get
            {
                return FontSize > 0 ? FontSize / 14d : 1d;
            }
        }

        [JsonIgnore]
        public double ModernBodyFontSize => Math.Round(12d * ModernFontScale, 1);

        [JsonIgnore]
        public double ModernSmallFontSize => Math.Round(11d * ModernFontScale, 1);

        [JsonIgnore]
        public double ModernSubFontSize => Math.Round(10.5d * ModernFontScale, 1);

        [JsonIgnore]
        public double ModernClockFontSize => Math.Round(34d * ModernFontScale, 1);

        [JsonIgnore]
        public double ModernHeaderIconSize => Math.Round(14d * ModernFontScale, 1);

        [JsonIgnore]
        public double ModernDeviceIconSize => Math.Round(15d * ModernFontScale, 1);
    }

    public sealed class DateSetting
    {
        public DateSetting() { }

        public DateSetting(string format)
        {
            Format = format;
        }

        public string Format { get; set; }

        [JsonIgnore]
        public string Display
        {
            get
            {
                return GetDisplay(DateTime.Today, null, null);
            }
        }

        public string GetDisplay(DateTime sampleDate, System.Globalization.CultureInfo uiCulture = null, System.Globalization.CultureInfo systemCulture = null)
        {
            if (string.Equals(Format, Disabled.Format, StringComparison.Ordinal))
            {
                return Resources.SettingsDateFormatDisabled;
            }

            if (string.Equals(Format, Custom.Format, StringComparison.Ordinal))
            {
                return Resources.SettingsDateFormatCustom;
            }

            if (string.Equals(Format, Normal.Format, StringComparison.Ordinal))
            {
                return TryFormatDate(sampleDate, Format, out string preview, uiCulture, systemCulture)
                    ? $"{Resources.SettingsDateFormatSystemShort} — {preview}"
                    : Resources.SettingsDateFormatSystemShort;
            }

            if (string.Equals(Format, Long.Format, StringComparison.Ordinal))
            {
                return TryFormatDate(sampleDate, Format, out string preview, uiCulture, systemCulture)
                    ? $"{Resources.SettingsDateFormatSystemLong} — {preview}"
                    : Resources.SettingsDateFormatSystemLong;
            }

            return TryFormatDate(sampleDate, Format, out string formatted, uiCulture, systemCulture)
                ? formatted
                : (Format ?? string.Empty);
        }

        public static bool TryFormatDate(
            DateTime date,
            string format,
            out string formatted,
            System.Globalization.CultureInfo uiCulture = null,
            System.Globalization.CultureInfo systemCulture = null)
        {
            formatted = null;

            if (string.IsNullOrWhiteSpace(format)
                || string.Equals(format, Disabled.Format, StringComparison.Ordinal)
                || string.Equals(format, Custom.Format, StringComparison.Ordinal))
            {
                return false;
            }

            System.Globalization.CultureInfo ui = uiCulture ?? Culture.CultureInfo;
            System.Globalization.CultureInfo sys = systemCulture ?? Culture.SystemCulture;

            string effectivePattern = format;
            if (string.Equals(format, Normal.Format, StringComparison.Ordinal))
            {
                effectivePattern = sys.DateTimeFormat.ShortDatePattern;
            }
            else if (string.Equals(format, Long.Format, StringComparison.Ordinal))
            {
                effectivePattern = sys.DateTimeFormat.LongDatePattern;
            }

            try
            {
                string result = date.ToString(effectivePattern, ui);
                if (string.IsNullOrWhiteSpace(result))
                {
                    return false;
                }

                formatted = result;
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        public string FormatDate(DateTime date, System.Globalization.CultureInfo uiCulture = null, System.Globalization.CultureInfo systemCulture = null)
        {
            if (string.Equals(Format, Disabled.Format, StringComparison.Ordinal))
            {
                return string.Empty;
            }

            if (TryFormatDate(date, Format, out string formatted, uiCulture, systemCulture))
            {
                return formatted;
            }

            return TryFormatDate(date, Normal.Format, out string fallback, uiCulture, systemCulture)
                ? fallback
                : string.Empty;
        }

        public override bool Equals(object obj)
        {
            DateSetting _that = obj as DateSetting;

            if (_that == null)
            {
                return false;
            }

            return string.Equals(this.Format, _that.Format, StringComparison.Ordinal);
        }

        public override int GetHashCode()
        {
            return Format != null ? StringComparer.Ordinal.GetHashCode(Format) : 0;
        }

        // Existing presets (do not rename or alter Format strings)
        public static readonly DateSetting Disabled = new DateSetting("Disabled");
        public static readonly DateSetting Short = new DateSetting("M");
        public static readonly DateSetting Normal = new DateSetting("d");
        public static readonly DateSetting Long = new DateSetting("D");

        // Appended worldwide & system presets
        public static readonly DateSetting SystemShort = Normal;
        public static readonly DateSetting SystemLong = Long;

        public static readonly DateSetting DayFirstFull = new DateSetting("dddd, d MMMM yyyy");
        public static readonly DateSetting DayFirstShort = new DateSetting("ddd d MMM");
        public static readonly DateSetting DayFirstLong = new DateSetting("d MMMM yyyy");
        public static readonly DateSetting DayFirstSlash = new DateSetting("dd/MM/yyyy");
        public static readonly DateSetting DayFirstDot = new DateSetting("dd.MM.yyyy");
        public static readonly DateSetting DayFirstDash = new DateSetting("dd-MM-yyyy");
        public static readonly DateSetting DayFirstMedium = new DateSetting("d MMM yyyy");

        public static readonly DateSetting MonthFirstFull = new DateSetting("dddd, MMMM d, yyyy");
        public static readonly DateSetting MonthFirstShort = new DateSetting("ddd, MMM d");
        public static readonly DateSetting MonthFirstLong = new DateSetting("MMMM d, yyyy");
        public static readonly DateSetting MonthFirstSlash = new DateSetting("MM/dd/yyyy");
        public static readonly DateSetting MonthFirstMedium = new DateSetting("MMM d, yyyy");

        public static readonly DateSetting YearFirstDash = new DateSetting("yyyy-MM-dd");
        public static readonly DateSetting YearFirstSlash = new DateSetting("yyyy/MM/dd");

        public static readonly DateSetting Custom = new DateSetting("__Custom__");

        public static readonly DateSetting[] DropdownPresets = new DateSetting[]
        {
            Disabled,
            SystemShort,
            SystemLong,
            Short,
            DayFirstFull,
            DayFirstShort,
            DayFirstLong,
            DayFirstSlash,
            DayFirstDot,
            DayFirstDash,
            DayFirstMedium,
            MonthFirstFull,
            MonthFirstShort,
            MonthFirstLong,
            MonthFirstSlash,
            MonthFirstMedium,
            YearFirstDash,
            YearFirstSlash,
            Custom
        };

        public static DateSetting[] GetDropdownItems()
        {
            return (DateSetting[])DropdownPresets.Clone();
        }

        public static bool IsBuiltInPreset(string format)
        {
            if (string.IsNullOrEmpty(format) || string.Equals(format, Custom.Format, StringComparison.Ordinal))
            {
                return false;
            }

            for (int i = 0; i < DropdownPresets.Length; i++)
            {
                DateSetting preset = DropdownPresets[i];
                if (!ReferenceEquals(preset, Custom) && string.Equals(preset.Format, format, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }

    [Serializable]
    public enum SidebarTheme : byte
    {
        Classic = 0,
        Modern = 1
    }

    [Serializable]
    public enum ThemeStyle : byte
    {
        FrostedGlass = 0,
        Solid = 1,
        Transparent = 2,
        Light = 3
    }

    [Serializable]
    public enum AccentBarStyle : byte
    {
        Left = 0,
        Right = 1,
        Outline = 2,
        Off = 3
    }

    [Serializable]
    public enum GlassScope : byte
    {
        WholeSidebar = 0,
        CardsOnly = 1
    }

    [Serializable]
    public enum AppTheme : byte
    {
        System = 0,
        Light = 1,
        Dark = 2
    }

    [Serializable]
    public enum OverlayCorner : byte
    {
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight
    }
}
