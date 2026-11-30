using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using TahoeControlCenter.Services;

namespace TahoeControlCenter;

public sealed class AppearanceSettingsWindow : Window
{
    private readonly double _initBlur;
    private readonly int _initSatPct;
    private readonly int _initLightOpPct;
    private readonly int _initDarkOpPct;

    private readonly Action<double, int, int, int> _onLiveChange;
    private readonly Action<bool?> _onPreviewThemeChange;
    private readonly Action<double, int, int, int> _onSave;

    private readonly Slider _blurSlider;
    private readonly Slider _satSlider;
    private readonly Slider _lightOpSlider;
    private readonly Slider _darkOpSlider;

    private readonly TextBlock _blurValText;
    private readonly TextBlock _satValText;
    private readonly TextBlock _lightOpValText;
    private readonly TextBlock _darkOpValText;

    private readonly Border _segAuto;
    private readonly Border _segLight;
    private readonly Border _segDark;
    private bool? _previewMode; // null = Auto, true = Light, false = Dark

    private bool _suppressCallbacks;
    private bool _saved;

    public AppearanceSettingsWindow(
        double initialBlur,
        int initialSaturationPercent,
        int initialLightOpacityPercent,
        int initialDarkOpacityPercent,
        Action<double, int, int, int> onLiveChange,
        Action<bool?> onPreviewThemeChange,
        Action<double, int, int, int> onSave)
    {
        _initBlur = Math.Clamp(initialBlur, 0.0, 100.0);
        _initSatPct = Math.Clamp(initialSaturationPercent, 0, 250);
        _initLightOpPct = Math.Clamp(initialLightOpacityPercent, 0, 100);
        _initDarkOpPct = Math.Clamp(initialDarkOpacityPercent, 0, 100);

        _onLiveChange = onLiveChange;
        _onPreviewThemeChange = onPreviewThemeChange;
        _onSave = onSave;

        Title = Loc.T("Personalizar Vidro e Blur", "Customize Glass & Blur");
        Width = 344;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        var outerWrap = new Grid { Margin = new Thickness(12) };

        var card = new Border
        {
            CornerRadius = new CornerRadius(22),
            Background = new SolidColorBrush(Color.FromArgb(236, 24, 28, 38)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 16, 18, 16),
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 22,
                ShadowDepth = 6,
                Direction = 270,
                Opacity = 0.48
            }
        };

        var rootStack = new StackPanel();

        // Header (draggable)
        var header = new Grid { Cursor = Cursors.SizeAll, Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        };

        var titleTb = new TextBlock
        {
            Text = Loc.T("Aparência · Vidro e Blur", "Appearance · Glass & Blur"),
            FontSize = 14.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(titleTb, 0);
        header.Children.Add(titleTb);

        var closeBtn = CreatePillButton("✕", Color.FromArgb(46, 255, 255, 255), Brushes.White, new Thickness(9, 3, 9, 3), CancelAndClose);
        closeBtn.Cursor = Cursors.Hand;
        Grid.SetColumn(closeBtn, 1);
        header.Children.Add(closeBtn);
        rootStack.Children.Add(header);

        // Theme preview selector
        var previewRow = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        previewRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        previewRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var previewLabel = new TextBlock
        {
            Text = Loc.T("Pré-visualizar tema:", "Preview theme:"),
            FontSize = 11.8,
            Foreground = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(previewLabel, 0);
        previewRow.Children.Add(previewLabel);

        var segWrap = new Border
        {
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
            Padding = new Thickness(3),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var segPanel = new StackPanel { Orientation = Orientation.Horizontal };
        _segAuto = CreateSegmentButton(Loc.T("Auto", "Auto"), () => SetPreviewMode(null));
        _segLight = CreateSegmentButton(Loc.T("Claro", "Light"), () => SetPreviewMode(true));
        _segDark = CreateSegmentButton(Loc.T("Escuro", "Dark"), () => SetPreviewMode(false));
        segPanel.Children.Add(_segAuto);
        segPanel.Children.Add(_segLight);
        segPanel.Children.Add(_segDark);
        segWrap.Child = segPanel;
        Grid.SetColumn(segWrap, 1);
        previewRow.Children.Add(segWrap);
        rootStack.Children.Add(previewRow);
        UpdateSegmentVisuals();

        // Sliders
        (_blurSlider, _blurValText) = AddSliderSection(
            rootStack,
            Loc.T("Desfoque (Blur)", "Blur Amount"),
            Loc.T("0 = padrão nítido · 30 = Acrylic · 100 = máximo", "0 = crisp default · 30 = Acrylic · 100 = max"),
            0, 100, 1, _initBlur,
            v => $"{v:0}");

        (_satSlider, _satValText) = AddSliderSection(
            rootStack,
            Loc.T("Saturação", "Saturation"),
            Loc.T("0% = P&B · 100% = natural · 200% = padrão", "0% = B&W · 100% = natural · 200% = default"),
            0, 250, 5, _initSatPct,
            v => $"{v:0}%");

        (_lightOpSlider, _lightOpValText) = AddSliderSection(
            rootStack,
            Loc.T("Opacidade · Modo Claro", "Opacity · Light Mode"),
            Loc.T("0% = transparente (padrão) · 100% = opaco", "0% = clear glass (default) · 100% = opaque"),
            0, 100, 1, _initLightOpPct,
            v => $"{v:0}%",
            onUserDragStart: () => SetPreviewMode(true));

        (_darkOpSlider, _darkOpValText) = AddSliderSection(
            rootStack,
            Loc.T("Opacidade · Modo Escuro", "Opacity · Dark Mode"),
            Loc.T("0% = transparente · 20% = padrão · 100% = opaco", "0% = clear · 20% = default · 100% = opaque"),
            0, 100, 1, _initDarkOpPct,
            v => $"{v:0}%",
            onUserDragStart: () => SetPreviewMode(false));

        // Footer buttons
        var footer = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var defaultBtn = CreatePillButton(Loc.T("Padrão", "Defaults"), Color.FromArgb(36, 255, 255, 255), Brushes.White, new Thickness(12, 6, 12, 6), () =>
        {
            _suppressCallbacks = true;
            _blurSlider.Value = 0.0;
            _satSlider.Value = 200.0;
            _lightOpSlider.Value = 0.0;
            _darkOpSlider.Value = 20.0;
            _suppressCallbacks = false;
            RefreshReadoutsAndEmit();
        });
        Grid.SetColumn(defaultBtn, 0);
        footer.Children.Add(defaultBtn);

        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancelBtn = CreatePillButton(Loc.T("Cancelar", "Cancel"), Color.FromArgb(36, 255, 255, 255), Brushes.White, new Thickness(12, 6, 12, 6), CancelAndClose);
        cancelBtn.Margin = new Thickness(0, 0, 8, 0);
        var saveBtn = CreatePillButton(Loc.T("Salvar", "Save"), Color.FromRgb(10, 132, 255), Brushes.White, new Thickness(15, 6, 15, 6), SaveAndClose);
        rightBtns.Children.Add(cancelBtn);
        rightBtns.Children.Add(saveBtn);
        Grid.SetColumn(rightBtns, 2);
        footer.Children.Add(rightBtns);

        rootStack.Children.Add(footer);
        card.Child = rootStack;
        outerWrap.Children.Add(card);
        Content = outerWrap;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CancelAndClose();
            }
        };

        Closing += (_, _) =>
        {
            if (!_saved)
                RevertValues();
            _onPreviewThemeChange(null);
        };
    }

    private void SetPreviewMode(bool? mode)
    {
        if (_previewMode == mode)
            return;
        _previewMode = mode;
        UpdateSegmentVisuals();
        _onPreviewThemeChange(mode);
    }

    private void UpdateSegmentVisuals()
    {
        SetSegActive(_segAuto, _previewMode == null);
        SetSegActive(_segLight, _previewMode == true);
        SetSegActive(_segDark, _previewMode == false);
    }

    private static void SetSegActive(Border seg, bool active)
    {
        seg.Background = active
            ? new SolidColorBrush(Color.FromRgb(10, 132, 255))
            : Brushes.Transparent;
    }

    private static Border CreateSegmentButton(string label, Action onClick)
    {
        var b = new Border
        {
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(9, 4, 9, 4),
            Cursor = Cursors.Hand,
            Child = new TextBlock
            {
                Text = label,
                FontSize = 11.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            }
        };
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; onClick(); };
        return b;
    }

    private static Border CreatePillButton(string text, Color bg, Brush fg, Thickness padding, Action onClick)
    {
        var b = new Border
        {
            CornerRadius = new CornerRadius(11),
            Background = new SolidColorBrush(bg),
            Padding = padding,
            Cursor = Cursors.Hand,
            Child = new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = fg
            }
        };
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; onClick(); };
        return b;
    }

    private (Slider Slider, TextBlock ValText) AddSliderSection(
        StackPanel parent,
        string label,
        string hint,
        double min,
        double max,
        double step,
        double initialValue,
        Func<double, string> format,
        Action? onUserDragStart = null)
    {
        var block = new StackPanel { Margin = new Thickness(0, 0, 0, 11) };

        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var lblTb = new TextBlock
        {
            Text = label,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White
        };
        var valTb = new TextBlock
        {
            Text = format(initialValue),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(110, 180, 255))
        };
        Grid.SetColumn(lblTb, 0);
        Grid.SetColumn(valTb, 1);
        top.Children.Add(lblTb);
        top.Children.Add(valTb);
        block.Children.Add(top);

        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            SmallChange = step,
            LargeChange = step * 5,
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            IsMoveToPointEnabled = true,
            Value = initialValue,
            Margin = new Thickness(0, 4, 0, 2),
            Cursor = Cursors.Hand
        };

        if (onUserDragStart != null)
        {
            slider.PreviewMouseLeftButtonDown += (_, _) => onUserDragStart();
            slider.GotKeyboardFocus += (_, _) => onUserDragStart();
        }

        slider.ValueChanged += (_, e) =>
        {
            valTb.Text = format(e.NewValue);
            if (!_suppressCallbacks)
                RefreshReadoutsAndEmit();
        };
        block.Children.Add(slider);

        block.Children.Add(new TextBlock
        {
            Text = hint,
            FontSize = 10.2,
            Foreground = new SolidColorBrush(Color.FromArgb(165, 255, 255, 255))
        });

        parent.Children.Add(block);
        return (slider, valTb);
    }

    private void RefreshReadoutsAndEmit()
    {
        double blur = Math.Round(_blurSlider.Value);
        int sat = (int)Math.Round(_satSlider.Value);
        int lightOp = (int)Math.Round(_lightOpSlider.Value);
        int darkOp = (int)Math.Round(_darkOpSlider.Value);

        _blurValText.Text = $"{blur:0}";
        _satValText.Text = $"{sat}%";
        _lightOpValText.Text = $"{lightOp}%";
        _darkOpValText.Text = $"{darkOp}%";

        _onLiveChange(blur, sat, lightOp, darkOp);
    }

    private void RevertValues()
    {
        _onLiveChange(_initBlur, _initSatPct, _initLightOpPct, _initDarkOpPct);
    }

    private void CancelAndClose()
    {
        _saved = false;
        Close();
    }

    private void SaveAndClose()
    {
        _saved = true;
        double blur = Math.Round(_blurSlider.Value);
        int sat = (int)Math.Round(_satSlider.Value);
        int lightOp = (int)Math.Round(_lightOpSlider.Value);
        int darkOp = (int)Math.Round(_darkOpSlider.Value);
        _onSave(blur, sat, lightOp, darkOp);
        Close();
    }
}
