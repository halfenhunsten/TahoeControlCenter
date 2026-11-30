using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace TahoeControlCenter.Controls;

public enum GlassTone
{
    Neutral,
    BlueActive,
    WhiteBright
}

public sealed class LiquidGlassCard : ContentControl
{
    private readonly Grid _root;
    private readonly Border _shadowBorder;
    private readonly Border _previewGlassBorder;
    private readonly Rectangle _glassTintRect;
    private readonly Border _sheenBorder;
    private readonly Border _rimBorder;
    private readonly Border _hoverOverlay;
    private readonly Border _clickFlashOverlay;
    private readonly Border _editBorder;
    private readonly Rectangle _hitRect;
    private readonly ContentPresenter _presenter;
    private readonly ScaleTransform _scaleTransform;
    private readonly ImageBrush _previewBackdropBrush;

    private readonly SolidColorBrush _tintBrush = new(Color.FromArgb(104, 14, 18, 28));
    private readonly GradientStop _sheenTopStop = new(Color.FromArgb(24, 255, 255, 255), 0.0);
    private readonly GradientStop _sheenBottomStop = new(Color.FromArgb(4, 255, 255, 255), 1.0);
    private readonly GradientStop _rimTopLeftStop = new(Color.FromArgb(72, 255, 255, 255), 0.0);
    private readonly GradientStop _rimBottomRightStop = new(Color.FromArgb(20, 255, 255, 255), 1.0);

    private double _cornerRadius = 35;
    private GlassTone _tone = GlassTone.Neutral;
    private bool _isLightMode;
    private bool _isEditMode;
    private bool _isInteractiveTile = true;
    private bool _usePreviewFallback;

    public static byte LightGlassTintAlpha { get; set; } = 0;
    public static byte DarkGlassTintAlpha { get; set; } = 51;

    public string ModuleId { get; set; } = string.Empty;
    public string DragKind { get; set; } = string.Empty;

    public double CardCornerRadius
    {
        get => _cornerRadius;
        set
        {
            _cornerRadius = value;
            ApplyGeometry();
        }
    }

    public GlassTone Tone
    {
        get => _tone;
        set => SetTone(value, animate: false);
    }

    public void SetTone(GlassTone tone, bool animate)
    {
        _tone = tone;
        ApplyPalette(animate);
    }

    public bool IsInteractiveTile
    {
        get => _isInteractiveTile;
        set
        {
            _isInteractiveTile = value;
            Cursor = (_isEditMode || _isInteractiveTile) ? Cursors.Hand : Cursors.Arrow;
            if (!value)
            {
                _hoverOverlay.BeginAnimation(OpacityProperty, null);
                _hoverOverlay.Opacity = 0;
                _clickFlashOverlay.BeginAnimation(OpacityProperty, null);
                _clickFlashOverlay.Opacity = 0;
                _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _scaleTransform.ScaleX = 1.0;
                _scaleTransform.ScaleY = 1.0;
            }
        }
    }

    public bool IsEditMode
    {
        get => _isEditMode;
        set
        {
            _isEditMode = value;
            _editBorder.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            Cursor = value ? Cursors.SizeAll : (_isInteractiveTile ? Cursors.Hand : Cursors.Arrow);
        }
    }

    public LiquidGlassCard()
    {
        ClipToBounds = false;
        RenderTransformOrigin = new Point(0.5, 0.5);
        _scaleTransform = new ScaleTransform(1.0, 1.0);
        RenderTransform = _scaleTransform;

        _previewBackdropBrush = new ImageBrush
        {
            Stretch = Stretch.Fill,
            ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
            Viewbox = new Rect(0, 0, 1, 1)
        };

        _shadowBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(6, 0, 0, 0)),
            CornerRadius = new CornerRadius(_cornerRadius),
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 4,
                Direction = 270,
                Opacity = 0.24
            },
            IsHitTestVisible = false
        };

        _previewGlassBorder = new Border
        {
            CornerRadius = new CornerRadius(_cornerRadius),
            Background = _previewBackdropBrush,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };

        _glassTintRect = new Rectangle
        {
            Fill = _tintBrush,
            RadiusX = _cornerRadius,
            RadiusY = _cornerRadius,
            IsHitTestVisible = false
        };

        _sheenBorder = new Border
        {
            CornerRadius = new CornerRadius(_cornerRadius),
            Background = new LinearGradientBrush(
                new GradientStopCollection { _sheenTopStop, _sheenBottomStop },
                new Point(0, 0), new Point(0, 1)),
            IsHitTestVisible = false
        };

        _hoverOverlay = new Border
        {
            CornerRadius = new CornerRadius(_cornerRadius),
            Background = Brushes.White,
            Opacity = 0,
            IsHitTestVisible = false
        };

        _clickFlashOverlay = new Border
        {
            CornerRadius = new CornerRadius(_cornerRadius),
            Background = Brushes.White,
            Opacity = 0,
            IsHitTestVisible = false
        };

        _rimBorder = new Border
        {
            CornerRadius = new CornerRadius(_cornerRadius),
            BorderThickness = new Thickness(0.85),
            BorderBrush = new LinearGradientBrush(
                new GradientStopCollection { _rimTopLeftStop, _rimBottomRightStop },
                new Point(0, 0), new Point(1, 1)),
            IsHitTestVisible = false
        };

        _editBorder = new Border
        {
            CornerRadius = new CornerRadius(_cornerRadius),
            BorderThickness = new Thickness(1.6),
            BorderBrush = new SolidColorBrush(Color.FromArgb(200, 110, 190, 255)),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };

        _hitRect = new Rectangle
        {
            Fill = Brushes.Transparent,
            RadiusX = _cornerRadius,
            RadiusY = _cornerRadius,
            IsHitTestVisible = true
        };

        _presenter = new ContentPresenter
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };

        _root = new Grid { ClipToBounds = false };
        _root.Children.Add(_shadowBorder);
        _root.Children.Add(_previewGlassBorder);
        _root.Children.Add(_glassTintRect);
        _root.Children.Add(_sheenBorder);
        _root.Children.Add(_hoverOverlay);
        _root.Children.Add(_clickFlashOverlay);
        _root.Children.Add(_rimBorder);
        _root.Children.Add(_hitRect);
        _root.Children.Add(_presenter);
        _root.Children.Add(_editBorder);

        base.Content = _root;

        SizeChanged += (_, _) => ApplyGeometry();
        MouseEnter += (_, _) =>
        {
            if (_isInteractiveTile)
                AnimateHover(_isLightMode ? 0.16 : 0.11, 150);
        };
        MouseLeave += (_, _) =>
        {
            if (_isInteractiveTile)
            {
                AnimateHover(0.0, 200);
                AnimateScale(1.0, 140);
                AnimateFlash(0.0, 180);
            }
        };
        PreviewMouseLeftButtonDown += (_, _) =>
        {
            if (_isInteractiveTile && !_isEditMode)
            {
                AnimateScale(0.972, 75);
                AnimateFlash(0.24, 65);
            }
        };
        PreviewMouseLeftButtonUp += (_, _) =>
        {
            if (_isInteractiveTile && !_isEditMode)
            {
                AnimateScale(1.0, 140);
                AnimateFlash(0.0, 220);
            }
        };

        ApplyGeometry();
        ApplyPalette(animate: false);
    }

    public new object? Content
    {
        get => _presenter.Content;
        set => _presenter.Content = value;
    }

    public void CancelOuterClickPulse()
    {
        AnimateScale(1.0, 90);
        AnimateFlash(0.0, 100);
    }

    public void SetEditHighlight(bool highlighted)
    {
        _editBorder.BorderBrush = highlighted
            ? new SolidColorBrush(Color.FromArgb(255, 10, 132, 255))
            : new SolidColorBrush(Color.FromArgb(190, 255, 255, 255));
        _editBorder.Background = highlighted
            ? new SolidColorBrush(Color.FromArgb(40, 10, 132, 255))
            : Brushes.Transparent;
    }

    public void SetPreviewBackdrop(BitmapSource? fullBackdrop, FrameworkElement? relativeRoot, double captureWidthDip, double captureHeightDip)
    {
        if (fullBackdrop == null || relativeRoot == null || captureWidthDip < 2 || captureHeightDip < 2)
        {
            _usePreviewFallback = false;
            _previewGlassBorder.Visibility = Visibility.Collapsed;
            return;
        }

        _usePreviewFallback = true;
        _previewGlassBorder.Visibility = Visibility.Visible;
        if (!ReferenceEquals(_previewBackdropBrush.ImageSource, fullBackdrop))
            _previewBackdropBrush.ImageSource = fullBackdrop;

        if (!IsVisible || ActualWidth < 2 || ActualHeight < 2)
            return;

        try
        {
            Point topLeft = TranslatePoint(new Point(0, 0), relativeRoot);
            double x = Math.Clamp(topLeft.X / captureWidthDip, 0.0, 0.99);
            double y = Math.Clamp(topLeft.Y / captureHeightDip, 0.0, 0.99);
            double w = Math.Clamp(ActualWidth / captureWidthDip, 0.01, 1.0 - x);
            double h = Math.Clamp(ActualHeight / captureHeightDip, 0.01, 1.0 - y);
            _previewBackdropBrush.Viewbox = new Rect(x, y, w, h);
        }
        catch
        {
        }
    }

    public void ApplyTheme(bool isLightMode, bool animate = false)
    {
        _isLightMode = isLightMode;
        ApplyPalette(animate);
    }

    private void ApplyGeometry()
    {
        double w = ActualWidth > 2 ? ActualWidth : Width;
        double h = ActualHeight > 2 ? ActualHeight : Height;
        if (double.IsNaN(w) || w <= 0) w = 151;
        if (double.IsNaN(h) || h <= 0) h = 70;

        double r = Math.Min(_cornerRadius, Math.Min(w, h) * 0.5);
        _shadowBorder.CornerRadius = new CornerRadius(r);
        _previewGlassBorder.CornerRadius = new CornerRadius(r);
        _glassTintRect.RadiusX = r;
        _glassTintRect.RadiusY = r;
        _hitRect.RadiusX = r;
        _hitRect.RadiusY = r;
        _sheenBorder.CornerRadius = new CornerRadius(r);
        _hoverOverlay.CornerRadius = new CornerRadius(r);
        _clickFlashOverlay.CornerRadius = new CornerRadius(r);
        _rimBorder.CornerRadius = new CornerRadius(r);
        _editBorder.CornerRadius = new CornerRadius(r);
    }

    private void ApplyPalette(bool animate)
    {
        Color targetTint, targetSheenTop, targetSheenBot, targetRimTL, targetRimBR;

        if (_tone == GlassTone.BlueActive)
        {
            targetTint = Color.FromArgb(182, 10, 132, 255);
            targetSheenTop = Color.FromArgb(32, 255, 255, 255);
            targetSheenBot = Color.FromArgb(6, 255, 255, 255);
            targetRimTL = Color.FromArgb(115, 210, 238, 255);
            targetRimBR = Color.FromArgb(34, 120, 190, 255);
            _rimBorder.BorderThickness = new Thickness(0.85);
        }
        else if (_tone == GlassTone.WhiteBright)
        {
            targetTint = Color.FromArgb(245, 252, 253, 255);
            targetSheenTop = Color.FromArgb(0, 255, 255, 255);
            targetSheenBot = Color.FromArgb(0, 255, 255, 255);
            targetRimTL = Color.FromArgb(220, 255, 255, 255);
            targetRimBR = Color.FromArgb(140, 225, 232, 245);
            _rimBorder.BorderThickness = new Thickness(0.85);
        }
        else if (_isLightMode)
        {
            byte alpha = _usePreviewFallback ? (byte)Math.Min(255, LightGlassTintAlpha + 12) : LightGlassTintAlpha;
            targetTint = Color.FromArgb(alpha, 232, 240, 252);
            targetSheenTop = Color.FromArgb(38, 255, 255, 255);
            targetSheenBot = Color.FromArgb(10, 255, 255, 255);
            targetRimTL = Color.FromArgb(128, 255, 255, 255);
            targetRimBR = Color.FromArgb(38, 255, 255, 255);
            _rimBorder.BorderThickness = new Thickness(0.9);
        }
        else
        {
            byte alpha = _usePreviewFallback ? (byte)Math.Min(255, DarkGlassTintAlpha + 14) : DarkGlassTintAlpha;
            targetTint = Color.FromArgb(alpha, 14, 18, 28);
            targetSheenTop = Color.FromArgb(24, 255, 255, 255);
            targetSheenBot = Color.FromArgb(4, 255, 255, 255);
            targetRimTL = Color.FromArgb(72, 255, 255, 255);
            targetRimBR = Color.FromArgb(20, 255, 255, 255);
            _rimBorder.BorderThickness = new Thickness(0.85);
        }

        if (!animate)
        {
            _tintBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
            _sheenTopStop.BeginAnimation(GradientStop.ColorProperty, null);
            _sheenBottomStop.BeginAnimation(GradientStop.ColorProperty, null);
            _rimTopLeftStop.BeginAnimation(GradientStop.ColorProperty, null);
            _rimBottomRightStop.BeginAnimation(GradientStop.ColorProperty, null);

            _tintBrush.Color = targetTint;
            _sheenTopStop.Color = targetSheenTop;
            _sheenBottomStop.Color = targetSheenBot;
            _rimTopLeftStop.Color = targetRimTL;
            _rimBottomRightStop.Color = targetRimBR;
            return;
        }

        var dur = TimeSpan.FromMilliseconds(280);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        _tintBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(targetTint, dur) { EasingFunction = ease });
        _sheenTopStop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(targetSheenTop, dur) { EasingFunction = ease });
        _sheenBottomStop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(targetSheenBot, dur) { EasingFunction = ease });
        _rimTopLeftStop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(targetRimTL, dur) { EasingFunction = ease });
        _rimBottomRightStop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(targetRimBR, dur) { EasingFunction = ease });
    }

    private void AnimateHover(double targetOpacity, int durationMs)
    {
        var anim = new DoubleAnimation(targetOpacity, TimeSpan.FromMilliseconds(durationMs))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        _hoverOverlay.BeginAnimation(OpacityProperty, anim);
    }

    private void AnimateFlash(double targetOpacity, int durationMs)
    {
        var anim = new DoubleAnimation(targetOpacity, TimeSpan.FromMilliseconds(durationMs))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        _clickFlashOverlay.BeginAnimation(OpacityProperty, anim);
    }

    private void AnimateScale(double target, int durationMs)
    {
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        var ax = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease };
        var ay = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease };
        _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
        _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
    }
}
