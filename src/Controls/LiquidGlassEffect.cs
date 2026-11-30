using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace TahoeControlCenter.Controls;

public sealed class LiquidGlassEffect : ShaderEffect
{
    private static readonly PixelShader SharedShader = new()
    {
        UriSource = new Uri("pack://application:,,,/TahoeControlCenter;component/Shaders/LiquidGlass.ps", UriKind.Absolute)
    };

    public static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty("Input", typeof(LiquidGlassEffect), 0);

    public static readonly DependencyProperty CardWidthProperty =
        DependencyProperty.Register(nameof(CardWidth), typeof(double), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(160.0, PixelShaderConstantCallback(0)));

    public static readonly DependencyProperty CardHeightProperty =
        DependencyProperty.Register(nameof(CardHeight), typeof(double), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(74.0, PixelShaderConstantCallback(1)));

    public static readonly DependencyProperty CornerRadiusPxProperty =
        DependencyProperty.Register(nameof(CornerRadiusPx), typeof(double), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(37.0, PixelShaderConstantCallback(2)));

    public static readonly DependencyProperty RefractStrengthProperty =
        DependencyProperty.Register(nameof(RefractStrength), typeof(double), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(1.15, PixelShaderConstantCallback(3)));

    public static readonly DependencyProperty TintColorProperty =
        DependencyProperty.Register(nameof(TintColor), typeof(Color), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(Color.FromArgb(88, 255, 255, 255), PixelShaderConstantCallback(4)));

    public static readonly DependencyProperty RimColorProperty =
        DependencyProperty.Register(nameof(RimColor), typeof(Color), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(Color.FromArgb(185, 255, 255, 255), PixelShaderConstantCallback(5)));

    public static readonly DependencyProperty IsLightModeProperty =
        DependencyProperty.Register(nameof(IsLightMode), typeof(double), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(0.0, PixelShaderConstantCallback(6)));

    public LiquidGlassEffect()
    {
        PixelShader = SharedShader;
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(CardWidthProperty);
        UpdateShaderValue(CardHeightProperty);
        UpdateShaderValue(CornerRadiusPxProperty);
        UpdateShaderValue(RefractStrengthProperty);
        UpdateShaderValue(TintColorProperty);
        UpdateShaderValue(RimColorProperty);
        UpdateShaderValue(IsLightModeProperty);
    }

    public Brush Input
    {
        get => (Brush)GetValue(InputProperty);
        set => SetValue(InputProperty, value);
    }

    public double CardWidth
    {
        get => (double)GetValue(CardWidthProperty);
        set => SetValue(CardWidthProperty, value);
    }

    public double CardHeight
    {
        get => (double)GetValue(CardHeightProperty);
        set => SetValue(CardHeightProperty, value);
    }

    public double CornerRadiusPx
    {
        get => (double)GetValue(CornerRadiusPxProperty);
        set => SetValue(CornerRadiusPxProperty, value);
    }

    public double RefractStrength
    {
        get => (double)GetValue(RefractStrengthProperty);
        set => SetValue(RefractStrengthProperty, value);
    }

    public Color TintColor
    {
        get => (Color)GetValue(TintColorProperty);
        set => SetValue(TintColorProperty, value);
    }

    public Color RimColor
    {
        get => (Color)GetValue(RimColorProperty);
        set => SetValue(RimColorProperty, value);
    }

    public double IsLightMode
    {
        get => (double)GetValue(IsLightModeProperty);
        set => SetValue(IsLightModeProperty, value);
    }
}
