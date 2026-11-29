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
        private bool _hasInitialValue;
        private double _lastFraction = -1d;

        public ModernBar()
        {
            Focusable = false;
            IsHitTestVisible = false;
            SnapsToDevicePixels = true;

            // Default lightweight template so ModernBar works even without an external style dictionary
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
            Template = template;
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            _track = GetTemplateChild("PART_Track") as Border;
            _fill = GetTemplateChild("PART_Fill") as Border;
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
            if (clamped >= redThreshold)
            {
                _fill.Background = CritBrush;
            }
            else if (clamped >= 70d)
            {
                _fill.Background = HotBrush;
            }
            else
            {
                _fill.Background = AccentBrush ?? Brushes.DeepSkyBlue;
            }

            bool shouldAnimate = animate && Animate && AnimationsEnabled && IsVisible && _lastFraction >= 0d && Math.Abs(fraction - _lastFraction) > 0.002d;

            if (shouldAnimate)
            {
                var anim = new DoubleAnimation(fraction, TimeSpan.FromMilliseconds(900))
                {
                    EasingFunction = BarEase
                };
                Timeline.SetDesiredFrameRate(anim, 30);
                _scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            }
            else
            {
                _scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _scale.ScaleX = fraction;
            }

            _lastFraction = fraction;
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

        private string GetDisplayText()
        {
            string s = Text ?? string.Empty;
            return IsUppercase ? s.ToUpper(CultureInfo.CurrentCulture) : s;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            string s = GetDisplayText();
            if (s.Length == 0)
            {
                return new Size(0, 0);
            }

            double fontSize = FontSize;
            double tracking = fontSize * LetterSpacingEm;
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var typeface = new Typeface(FontFamily ?? SystemFonts.MessageFontFamily, FontStyles.Normal, FontWeight, FontStretches.Normal);
            Brush fg = Foreground ?? Brushes.White;

            double totalWidth = 0d;
            double maxHeight = 0d;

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

            return new Size(Math.Min(availableSize.Width, totalWidth), maxHeight);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            string s = GetDisplayText();
            if (s.Length == 0)
            {
                return;
            }

            double fontSize = FontSize;
            double tracking = fontSize * LetterSpacingEm;
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var typeface = new Typeface(FontFamily ?? SystemFonts.MessageFontFamily, FontStyles.Normal, FontWeight, FontStretches.Normal);
            Brush fg = Foreground ?? Brushes.White;

            double x = 0d;
            double maxWidth = ActualWidth;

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

                if (maxWidth > 0 && x + ft.WidthIncludingTrailingWhitespace > maxWidth + 0.5)
                {
                    break;
                }

                drawingContext.DrawText(ft, new Point(x, 0d));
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

            double inline = width - lw - rw - Gap * 2;
            _stacked = inline < MinBarWidth;
            bar.Measure(new Size(_stacked ? width : Math.Max(0, inline), double.PositiveInfinity));
            double h = _stacked ? textH + BarRowGap + bar.DesiredSize.Height + 1 : Math.Max(textH, bar.DesiredSize.Height);
            return new Size(width, h);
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
}
