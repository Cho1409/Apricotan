using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SidebarDiagnostics
{
    // Slim 4px rounded progress bar for the Modern theme:
    // - Track: white @ 10% (Light: black @ 10%)
    // - Fill: AccentColor; turns amber #FFB02E at >= 70% and red #FF4D4F at >= 85% (or custom AlertThreshold)
    // - Smooth 0.9s ease ScaleX animation when value changes, disabled when sidebar is hidden/paused
    public sealed class ModernBar : Control
    {
        public static bool AnimationsEnabled { get; set; } = true;

        private static readonly SolidColorBrush HotBrush = CreateFrozen(0xFF, 0xFF, 0xB0, 0x2E);
        private static readonly SolidColorBrush CritBrush = CreateFrozen(0xFF, 0xFF, 0x4D, 0x4F);
        private static readonly CubicEase BarEase = CreateFrozenEase();
        private static readonly ControlTemplate SharedTemplate = CreateSharedTemplate();
        private static readonly Duration BarAnimDuration = new Duration(TimeSpan.FromMilliseconds(240));

        private static SolidColorBrush CreateFrozen(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        private static CubicEase CreateFrozenEase()
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ease.Freeze();
            return ease;
        }

        private static ControlTemplate CreateSharedTemplate()
        {
            var template = new ControlTemplate(typeof(ModernBar));
            var trackFactory = new FrameworkElementFactory(typeof(Border), "PART_Track");
            trackFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            trackFactory.SetValue(UIElement.ClipToBoundsProperty, true);
            trackFactory.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(TrackBrush)) { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            trackFactory.SetBinding(FrameworkElement.HeightProperty, new System.Windows.Data.Binding(nameof(BarHeight)) { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });

            var fillFactory = new FrameworkElementFactory(typeof(Border), "PART_Fill");
            fillFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            fillFactory.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            fillFactory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Stretch);
            fillFactory.SetValue(UIElement.RenderTransformOriginProperty, new Point(0, 0.5));
            trackFactory.AppendChild(fillFactory);

            template.VisualTree = trackFactory;
            template.Seal();
            return template;
        }

        static ModernBar()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(ModernBar), new FrameworkPropertyMetadata(typeof(ModernBar)));
        }

        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
            nameof(Value), typeof(double), typeof(ModernBar),
            new FrameworkPropertyMetadata(0d, OnBarPropertyChanged));

        public static readonly DependencyProperty AlertThresholdProperty = DependencyProperty.Register(
            nameof(AlertThreshold), typeof(double), typeof(ModernBar),
            new FrameworkPropertyMetadata(0d, OnBarPropertyChanged));

        public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
            nameof(TrackBrush), typeof(Brush), typeof(ModernBar),
            new FrameworkPropertyMetadata(null));

        public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
            nameof(AccentBrush), typeof(Brush), typeof(ModernBar),
            new FrameworkPropertyMetadata(null, OnBarPropertyChanged));

        public static readonly DependencyProperty BarHeightProperty = DependencyProperty.Register(
            nameof(BarHeight), typeof(double), typeof(ModernBar),
            new FrameworkPropertyMetadata(4d));

        public static readonly DependencyProperty AnimateProperty = DependencyProperty.Register(
            nameof(Animate), typeof(bool), typeof(ModernBar),
            new FrameworkPropertyMetadata(true));

        public double Value
        {
            get { return (double)GetValue(ValueProperty); }
            set { SetValue(ValueProperty, value); }
        }

        public double AlertThreshold
        {
            get { return (double)GetValue(AlertThresholdProperty); }
            set { SetValue(AlertThresholdProperty, value); }
        }

        public Brush TrackBrush
        {
            get { return (Brush)GetValue(TrackBrushProperty); }
            set { SetValue(TrackBrushProperty, value); }
        }

        public Brush AccentBrush
        {
            get { return (Brush)GetValue(AccentBrushProperty); }
            set { SetValue(AccentBrushProperty, value); }
        }

        public double BarHeight
        {
            get { return (double)GetValue(BarHeightProperty); }
            set { SetValue(BarHeightProperty, value); }
        }

        public bool Animate
        {
            get { return (bool)GetValue(AnimateProperty); }
            set { SetValue(AnimateProperty, value); }
        }

        private Border _track;
        private Border _fill;
        private ScaleTransform _scale;
        private Brush _lastFillBrush;
        private DoubleAnimation _anim;
        private AnimationClock _activeClock;
        private bool _isAnimating;
        private bool _hasInitialValue;
        private double _lastFraction = -1d;

        public ModernBar()
        {
            Focusable = false;
            IsHitTestVisible = false;
            SnapsToDevicePixels = true;
            Template = SharedTemplate;
            Unloaded += OnUnloaded;
            IsVisibleChanged += OnIsVisibleChanged;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            StopActiveAnimation(snapToLast: false);
        }

        private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!(bool)e.NewValue)
            {
                StopActiveAnimation(snapToLast: true);
            }
        }

        private void StopActiveAnimation(bool snapToLast)
        {
            if (_activeClock != null)
            {
                _activeClock.Completed -= OnAnimationCompleted;
                _activeClock = null;
            }

            if (_isAnimating && _scale != null)
            {
                _isAnimating = false;
                _scale.ApplyAnimationClock(ScaleTransform.ScaleXProperty, null);
                if (snapToLast && _lastFraction >= 0d)
                {
                    _scale.ScaleX = _lastFraction;
                }
            }
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            StopActiveAnimation(snapToLast: false);
            _track = GetTemplateChild("PART_Track") as Border;
            _fill = GetTemplateChild("PART_Fill") as Border;
            _lastFillBrush = null;
            if (_fill != null)
            {
                _scale = new ScaleTransform(0d, 1d);
                _fill.RenderTransform = _scale;
            }
            _hasInitialValue = false;
            UpdateVisual(animate: false);
        }

        private static void OnBarPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var bar = (ModernBar)d;
            bool isValue = e.Property == ValueProperty;
            bar.UpdateVisual(animate: isValue && bar._hasInitialValue);
        }

        private void OnAnimationCompleted(object sender, EventArgs e)
        {
            if (!ReferenceEquals(sender, _activeClock) || _scale == null)
            {
                return;
            }

            StopActiveAnimation(snapToLast: true);
        }

        private void UpdateVisual(bool animate)
        {
            if (_fill == null || _scale == null)
            {
                return;
            }

            double val = Value;
            if (double.IsNaN(val) || double.IsInfinity(val))
            {
                val = 0d;
            }

            double clamped = Math.Max(0d, Math.Min(100d, val));
            double fraction = clamped / 100d;

            // Colour thresholds: red >= AlertThreshold (or 85%), amber >= 70%, otherwise accent
            double redThreshold = AlertThreshold > 0d ? AlertThreshold : 85d;
            Brush targetBrush;
            if (clamped >= redThreshold)
            {
                targetBrush = CritBrush;
            }
            else if (clamped >= 70d)
            {
                targetBrush = HotBrush;
            }
            else
            {
                targetBrush = AccentBrush ?? Brushes.DeepSkyBlue;
            }

            if (!ReferenceEquals(_lastFillBrush, targetBrush))
            {
                _lastFillBrush = targetBrush;
                _fill.Background = targetBrush;
            }

            double delta = _lastFraction >= 0d ? Math.Abs(fraction - _lastFraction) : 1d;
            if (_hasInitialValue && delta < 0.0005d)
            {
                return;
            }

            // Animate only meaningful visual steps (>= 1% = ~2px) with a short 240 ms / 24 fps
            // ease that releases its clock on completion so WPF goes completely idle between ticks.
            bool shouldAnimate = animate && Animate && AnimationsEnabled && IsVisible && _lastFraction >= 0d && delta >= 0.01d;

            if (shouldAnimate)
            {
                double startFraction = _scale.ScaleX;
                if (_activeClock != null)
                {
                    _activeClock.Completed -= OnAnimationCompleted;
                    _activeClock = null;
                }

                if (_anim == null)
                {
                    _anim = new DoubleAnimation
                    {
                        Duration = BarAnimDuration,
                        EasingFunction = BarEase
                    };
                    Timeline.SetDesiredFrameRate(_anim, 24);
                }

                _anim.From = startFraction;
                _anim.To = fraction;
                _lastFraction = fraction;

                AnimationClock clock = _anim.CreateClock();
                clock.Completed += OnAnimationCompleted;
                _activeClock = clock;
                _isAnimating = true;
                _scale.ApplyAnimationClock(ScaleTransform.ScaleXProperty, clock);
            }
            else
            {
                StopActiveAnimation(snapToLast: false);
                _scale.ScaleX = fraction;
                _lastFraction = fraction;
            }

            _hasInitialValue = true;
        }
    }

    // Crisp letter-spaced text element for Modern uppercase section headers (~0.06em tracking).
    public sealed class SpacedTextBlock : FrameworkElement
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
            nameof(Text), typeof(string), typeof(SpacedTextBlock),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty IsUppercaseProperty = DependencyProperty.Register(
            nameof(IsUppercase), typeof(bool), typeof(SpacedTextBlock),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty LetterSpacingEmProperty = DependencyProperty.Register(
            nameof(LetterSpacingEm), typeof(double), typeof(SpacedTextBlock),
            new FrameworkPropertyMetadata(0.06d, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(
            typeof(SpacedTextBlock),
            new FrameworkPropertyMetadata(SystemFonts.MessageFontFamily, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

        public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(
            typeof(SpacedTextBlock),
            new FrameworkPropertyMetadata(12d, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

        public static readonly DependencyProperty FontWeightProperty = TextElement.FontWeightProperty.AddOwner(
            typeof(SpacedTextBlock),
            new FrameworkPropertyMetadata(FontWeights.SemiBold, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

        public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
            typeof(SpacedTextBlock),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

        public string Text
        {
            get { return (string)GetValue(TextProperty); }
            set { SetValue(TextProperty, value); }
        }

        public bool IsUppercase
        {
            get { return (bool)GetValue(IsUppercaseProperty); }
            set { SetValue(IsUppercaseProperty, value); }
        }

        public double LetterSpacingEm
        {
            get { return (double)GetValue(LetterSpacingEmProperty); }
            set { SetValue(LetterSpacingEmProperty, value); }
        }

        public FontFamily FontFamily
        {
            get { return (FontFamily)GetValue(FontFamilyProperty); }
            set { SetValue(FontFamilyProperty, value); }
        }

        public double FontSize
        {
            get { return (double)GetValue(FontSizeProperty); }
            set { SetValue(FontSizeProperty, value); }
        }

        public FontWeight FontWeight
        {
            get { return (FontWeight)GetValue(FontWeightProperty); }
            set { SetValue(FontWeightProperty, value); }
        }

        public Brush Foreground
        {
            get { return (Brush)GetValue(ForegroundProperty); }
            set { SetValue(ForegroundProperty, value); }
        }

        private string _cachedDisplayText;
        private FontFamily _cachedFontFamily;
        private double _cachedFontSize;
        private FontWeight _cachedFontWeight;
        private Brush _cachedForeground;
        private double _cachedDpi;
        private FormattedText[] _cachedGlyphs;
        private double _cachedTotalWidth;
        private double _cachedMaxHeight;
        private double _cachedTracking;

        private string GetDisplayText()
        {
            string s = Text ?? string.Empty;
            return IsUppercase ? s.ToUpper(CultureInfo.CurrentCulture) : s;
        }

        private FormattedText[] EnsureGlyphCache(double dpi, out double tracking, out double totalWidth, out double maxHeight)
        {
            string s = GetDisplayText();
            double fontSize = FontSize;
            tracking = fontSize * LetterSpacingEm;
            FontFamily ff = FontFamily ?? SystemFonts.MessageFontFamily;
            FontWeight fw = FontWeight;
            Brush fg = Foreground ?? Brushes.White;

            if (_cachedGlyphs != null &&
                string.Equals(_cachedDisplayText, s, StringComparison.Ordinal) &&
                ReferenceEquals(_cachedFontFamily, ff) &&
                _cachedFontSize == fontSize &&
                _cachedFontWeight == fw &&
                ReferenceEquals(_cachedForeground, fg) &&
                _cachedDpi == dpi &&
                _cachedTracking == tracking)
            {
                totalWidth = _cachedTotalWidth;
                maxHeight = _cachedMaxHeight;
                return _cachedGlyphs;
            }

            if (s.Length == 0)
            {
                _cachedDisplayText = s;
                _cachedFontFamily = ff;
                _cachedFontSize = fontSize;
                _cachedFontWeight = fw;
                _cachedForeground = fg;
                _cachedDpi = dpi;
                _cachedTracking = tracking;
                _cachedGlyphs = Array.Empty<FormattedText>();
                _cachedTotalWidth = 0d;
                _cachedMaxHeight = 0d;
                totalWidth = 0d;
                maxHeight = 0d;
                return _cachedGlyphs;
            }

            var typeface = new Typeface(ff, FontStyles.Normal, fw, FontStretches.Normal);
            var glyphs = new FormattedText[s.Length];
            totalWidth = 0d;
            maxHeight = 0d;

            for (int i = 0; i < s.Length; i++)
            {
                var ft = new FormattedText(
                    s[i].ToString(),
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    fontSize,
                    fg,
                    dpi);

                glyphs[i] = ft;
                totalWidth += ft.WidthIncludingTrailingWhitespace;
                if (i < s.Length - 1)
                {
                    totalWidth += tracking;
                }
                if (ft.Height > maxHeight)
                {
                    maxHeight = ft.Height;
                }
            }

            _cachedDisplayText = s;
            _cachedFontFamily = ff;
            _cachedFontSize = fontSize;
            _cachedFontWeight = fw;
            _cachedForeground = fg;
            _cachedDpi = dpi;
            _cachedTracking = tracking;
            _cachedGlyphs = glyphs;
            _cachedTotalWidth = totalWidth;
            _cachedMaxHeight = maxHeight;
            return glyphs;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            FormattedText[] glyphs = EnsureGlyphCache(dpi, out _, out double totalWidth, out double maxHeight);
            if (glyphs.Length == 0)
            {
                return new Size(0, 0);
            }

            return new Size(Math.Min(availableSize.Width, totalWidth), maxHeight);
        }

        private void GetEffectivePixelTransform(DpiScale dpi, out double scaleX, out double scaleY, out double originX, out double originY)
        {
            double dpiX = dpi.DpiScaleX > 0d ? dpi.DpiScaleX : 1d;
            double dpiY = dpi.DpiScaleY > 0d ? dpi.DpiScaleY : 1d;
            scaleX = dpiX;
            scaleY = dpiY;
            originX = 0d;
            originY = 0d;

            Visual root = PresentationSource.FromVisual(this)?.RootVisual;
            if (root == null)
            {
                DependencyObject cur = this;
                while (cur != null)
                {
                    DependencyObject parent = VisualTreeHelper.GetParent(cur);
                    if (parent == null)
                    {
                        root = cur as Visual;
                        break;
                    }
                    cur = parent;
                }
            }

            if (root != null && root != this)
            {
                try
                {
                    GeneralTransform gt = TransformToAncestor(root);
                    Point p0 = gt.Transform(new Point(0d, 0d));
                    Point px = gt.Transform(new Point(1d, 0d));
                    Point py = gt.Transform(new Point(0d, 1d));

                    double sx = Math.Sqrt((px.X - p0.X) * (px.X - p0.X) + (px.Y - p0.Y) * (px.Y - p0.Y));
                    double sy = Math.Sqrt((py.X - p0.X) * (py.X - p0.X) + (py.Y - p0.Y) * (py.Y - p0.Y));
                    if (sx > 0.01d && !double.IsNaN(sx) && !double.IsInfinity(sx))
                    {
                        scaleX = sx * dpiX;
                        originX = p0.X * dpiX;
                    }
                    if (sy > 0.01d && !double.IsNaN(sy) && !double.IsInfinity(sy))
                    {
                        scaleY = sy * dpiY;
                        originY = p0.Y * dpiY;
                    }
                }
                catch
                {
                    // Fall back to monitor DPI scale when not connected to a visual root
                }
            }
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            DpiScale dpiScale = VisualTreeHelper.GetDpi(this);
            double dpi = dpiScale.PixelsPerDip;
            FormattedText[] glyphs = EnsureGlyphCache(dpi, out double tracking, out _, out _);
            if (glyphs.Length == 0)
            {
                return;
            }

            GetEffectivePixelTransform(dpiScale, out double effScaleX, out double effScaleY, out double originX, out double originY);
            double snappedY = (Math.Round(originY) - originY) / effScaleY;

            double x = 0d;
            double maxWidth = ActualWidth;

            for (int i = 0; i < glyphs.Length; i++)
            {
                FormattedText ft = glyphs[i];

                if (maxWidth > 0 && x + ft.WidthIncludingTrailingWhitespace > maxWidth + 0.5)
                {
                    break;
                }

                double snappedX = (Math.Round(originX + x * effScaleX) - originX) / effScaleX;
                drawingContext.DrawText(ft, new Point(snappedX, snappedY));
                x += ft.WidthIncludingTrailingWhitespace + tracking;
            }
        }
    }

    // Selects between the untouched Classic DataTemplate and the new Modern DataTemplate.
    // AI quota row: label | bar | reset countdown on one line, like the website mockup.
    // The label and countdown take only the width they need, so the bar gets all the rest.
    // If the sidebar is too narrow for a useful bar (< MinBarWidth), the bar moves to its own
    // full-width line under the label and countdown instead of shrinking to a stub.
    // Children order: [0] label, [1] bar, [2] reset text.
    public sealed class QuotaRowPanel : Panel
    {
        public double Gap { get; set; } = 6;
        public double MinBarWidth { get; set; } = 64;
        public double MaxLabelWidth { get; set; } = 56;
        public double BarRowGap { get; set; } = 2;
        public bool AlwaysStacked { get; set; } = true;

        private bool _stacked;

        protected override Size MeasureOverride(Size available)
        {
            if (InternalChildren.Count < 3) return new Size(0, 0);
            UIElement label = InternalChildren[0], bar = InternalChildren[1], reset = InternalChildren[2];
            double width = double.IsInfinity(available.Width) ? 200 : available.Width;

            label.Measure(new Size(MaxLabelWidth, double.PositiveInfinity));
            reset.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double lw = Math.Min(label.DesiredSize.Width, MaxLabelWidth);
            double rw = reset.DesiredSize.Width;
            double textH = Math.Max(label.DesiredSize.Height, reset.DesiredSize.Height);

            // Owner: AI quota bars are always full width (like Classic), never a short inline bar.
            // Skip ResetReserve FormattedText allocation completely when AlwaysStacked is true.
            double inline = 0d;
            if (AlwaysStacked)
            {
                _stacked = true;
            }
            else
            {
                inline = width - MaxLabelWidth - ResetReserve(reset) - Gap * 2;
                _stacked = inline < MinBarWidth;
            }
            bar.Measure(new Size(_stacked ? width : Math.Max(0, inline), double.PositiveInfinity));
            double h = _stacked ? textH + BarRowGap + bar.DesiredSize.Height + 1 : Math.Max(textH, bar.DesiredSize.Height);
            return new Size(width, h);
        }

        private static double ResetReserve(UIElement reset)
        {
            if (reset is TextBlock tb)
            {
                var ft = new FormattedText("88d 88h", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, Brushes.Black,
                    VisualTreeHelper.GetDpi(tb).PixelsPerDip);
                return Math.Max(ft.WidthIncludingTrailingWhitespace, reset.DesiredSize.Width);
            }
            return reset.DesiredSize.Width;
        }

        protected override Size ArrangeOverride(Size final)
        {
            if (InternalChildren.Count < 3) return final;
            UIElement label = InternalChildren[0], bar = InternalChildren[1], reset = InternalChildren[2];
            double lw = Math.Min(label.DesiredSize.Width, MaxLabelWidth);
            double rw = reset.DesiredSize.Width;
            double textH = Math.Max(label.DesiredSize.Height, reset.DesiredSize.Height);
            double bh = bar.DesiredSize.Height;

            if (_stacked)
            {
                label.Arrange(new Rect(0, 0, Math.Max(0, final.Width - rw - Gap), textH));
                reset.Arrange(new Rect(Math.Max(0, final.Width - rw), 0, rw, textH));
                bar.Arrange(new Rect(0, textH + BarRowGap, final.Width, bh));
            }
            else
            {
                double rowH = final.Height;
                label.Arrange(new Rect(0, 0, lw, rowH));
                double bx = lw + Gap, bw = Math.Max(0, final.Width - lw - rw - Gap * 2);
                bar.Arrange(new Rect(bx, (rowH - bh) / 2, bw, bh));
                reset.Arrange(new Rect(final.Width - rw, 0, rw, rowH));
            }
            return final;
        }
    }

    public sealed class SidebarThemeTemplateSelector : DataTemplateSelector
    {
        public DataTemplate ClassicTemplate { get; set; }
        public DataTemplate ModernTemplate { get; set; }

        public override DataTemplate SelectTemplate(object item, DependencyObject container)
        {
            return Framework.Settings.Instance.SidebarTheme == Framework.SidebarTheme.Modern
                ? ModernTemplate ?? ClassicTemplate
                : ClassicTemplate;
        }
    }

    // One shared animated LinearGradientBrush for all skeleton placeholders during startup.
    // Runs at low FPS (24 fps) ONLY while skeletons are visible; Stop() clears the animation
    // immediately as soon as real sensor data arrives or the sidebar is hidden/paused.
    public sealed class SkeletonShimmer : System.ComponentModel.INotifyPropertyChanged
    {
        public static SkeletonShimmer Instance { get; } = new SkeletonShimmer();

        private readonly TranslateTransform _transform = new TranslateTransform();
        private LinearGradientBrush _brush;
        private bool _isRunning;
        private bool _isLight;
        private bool _isTransparent;

        private SkeletonShimmer()
        {
            BuildBrush(false, false);
        }

        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

        public Brush Brush => _brush;

        public bool IsRunning => _isRunning;

        public void UpdateTheme(bool isLight, bool isTransparent)
        {
            if (_brush != null && _isLight == isLight && _isTransparent == isTransparent)
            {
                return;
            }

            _isLight = isLight;
            _isTransparent = isTransparent;
            BuildBrush(isLight, isTransparent);
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Brush)));
        }

        private void BuildBrush(bool isLight, bool isTransparent)
        {
            Color baseColor;
            Color highlightColor;

            if (isLight)
            {
                baseColor = Color.FromArgb(0x16, 0x1A, 0x1E, 0x25);
                highlightColor = Color.FromArgb(0x2E, 0x1A, 0x1E, 0x25);
            }
            else if (isTransparent)
            {
                baseColor = Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF);
                highlightColor = Color.FromArgb(0x4C, 0xFF, 0xFF, 0xFF);
            }
            else
            {
                baseColor = Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF);
                highlightColor = Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF);
            }

            var stops = new GradientStopCollection
            {
                new GradientStop(baseColor, 0.0),
                new GradientStop(highlightColor, 0.5),
                new GradientStop(baseColor, 1.0)
            };

            _brush = new LinearGradientBrush(stops, new Point(0, 0.5), new Point(1, 0.5))
            {
                SpreadMethod = GradientSpreadMethod.Pad,
                RelativeTransform = _transform
            };
        }

        public void Start()
        {
            if (_isRunning)
            {
                return;
            }

            if (!SystemParameters.ClientAreaAnimation || !ModernBar.AnimationsEnabled)
            {
                _transform.BeginAnimation(TranslateTransform.XProperty, null);
                _transform.X = 0d;
                _isRunning = false;
                return;
            }

            var anim = new DoubleAnimation(-1.0d, 2.0d, TimeSpan.FromMilliseconds(1400))
            {
                RepeatBehavior = RepeatBehavior.Forever
            };
            Timeline.SetDesiredFrameRate(anim, 24);
            _transform.BeginAnimation(TranslateTransform.XProperty, anim);
            _isRunning = true;
        }

        public void Stop()
        {
            if (!_isRunning && _transform.X == 0d)
            {
                return;
            }

            _transform.BeginAnimation(TranslateTransform.XProperty, null);
            _transform.X = 0d;
            _isRunning = false;
        }
    }

    // Attached behaviors for smooth 150 ms section value fade-in and empty-section height collapse.
    // Respects Windows "reduce motion" (SystemParameters.ClientAreaAnimation) and AnimationsEnabled.
    public static class SectionTransition
    {
        private static readonly CubicEase FadeEase = CreateFrozenEase(EasingMode.EaseOut);
        private static readonly CubicEase CollapseEase = CreateFrozenEase(EasingMode.EaseInOut);

        private static CubicEase CreateFrozenEase(EasingMode mode)
        {
            var ease = new CubicEase { EasingMode = mode };
            ease.Freeze();
            return ease;
        }

        public static readonly DependencyProperty FadeInTokenProperty = DependencyProperty.RegisterAttached(
            "FadeInToken",
            typeof(int),
            typeof(SectionTransition),
            new PropertyMetadata(0, OnFadeInTokenChanged));

        public static int GetFadeInToken(DependencyObject obj) => (int)obj.GetValue(FadeInTokenProperty);

        public static void SetFadeInToken(DependencyObject obj, int value) => obj.SetValue(FadeInTokenProperty, value);

        public static readonly DependencyProperty IsCollapsingProperty = DependencyProperty.RegisterAttached(
            "IsCollapsing",
            typeof(bool),
            typeof(SectionTransition),
            new PropertyMetadata(false, OnIsCollapsingChanged));

        public static bool GetIsCollapsing(DependencyObject obj) => (bool)obj.GetValue(IsCollapsingProperty);

        public static void SetIsCollapsing(DependencyObject obj, bool value) => obj.SetValue(IsCollapsingProperty, value);

        private static void OnFadeInTokenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is FrameworkElement element))
            {
                return;
            }

            int token = (int)e.NewValue;
            if (token <= 0)
            {
                return;
            }

            if (!SystemParameters.ClientAreaAnimation || !ModernBar.AnimationsEnabled)
            {
                element.BeginAnimation(UIElement.OpacityProperty, null);
                element.Opacity = 1d;
                return;
            }

            element.Opacity = 0d;
            var anim = new DoubleAnimation(0d, 1d, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = FadeEase
            };
            Timeline.SetDesiredFrameRate(anim, 30);
            anim.Completed += (s, args) =>
            {
                element.BeginAnimation(UIElement.OpacityProperty, null);
                element.Opacity = 1d;
            };
            element.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        private static void OnIsCollapsingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is FrameworkElement element) || !(bool)e.NewValue)
            {
                return;
            }

            var panel = element.DataContext as Monitoring.MonitorPanel;
            double currentHeight = element.ActualHeight;

            if (!SystemParameters.ClientAreaAnimation || !ModernBar.AnimationsEnabled || currentHeight <= 1d)
            {
                panel?.CompleteCollapse();
                return;
            }

            element.ClipToBounds = true;
            element.Height = currentHeight;

            var heightAnim = new DoubleAnimation(currentHeight, 0d, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = CollapseEase
            };
            Timeline.SetDesiredFrameRate(heightAnim, 30);

            var opacityAnim = new DoubleAnimation(element.Opacity, 0d, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = CollapseEase
            };
            Timeline.SetDesiredFrameRate(opacityAnim, 30);

            heightAnim.Completed += (s, args) =>
            {
                element.BeginAnimation(FrameworkElement.HeightProperty, null);
                element.BeginAnimation(UIElement.OpacityProperty, null);
                element.Height = double.NaN;
                element.Opacity = 1d;
                element.ClipToBounds = false;
                panel?.CompleteCollapse();
            };

            element.BeginAnimation(FrameworkElement.HeightProperty, heightAnim);
            element.BeginAnimation(UIElement.OpacityProperty, opacityAnim);
        }
    }
}
