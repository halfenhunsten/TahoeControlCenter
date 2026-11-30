using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TahoeControlCenter.Controls;

public static class TahoeIcons
{
    public static readonly Geometry NetworkCable = Geometry.Parse(
        "M 4,4 L 20,4 C 21.1,4 22,4.9 22,6 L 22,15 C 22,16.1 21.1,17 20,17 L 15.5,17 L 15.5,19.5 L 18.5,19.5 L 18.5,21 L 5.5,21 L 5.5,19.5 L 8.5,19.5 L 8.5,17 L 4,17 C 2.9,17 2,16.1 2,15 L 2,6 C 2,4.9 2.9,4 4,4 Z M 4.5,6.5 L 4.5,14.5 L 19.5,14.5 L 19.5,6.5 Z M 7.5,8.5 L 9.5,8.5 L 9.5,11.5 L 7.5,11.5 Z M 11,8.5 L 13,8.5 L 13,11.5 L 11,11.5 Z M 14.5,8.5 L 16.5,8.5 L 16.5,11.5 L 14.5,11.5 Z");

    public static readonly Geometry Wifi = Geometry.Parse(
        "M 2.3,8.8 C 7.7,3.7 16.3,3.7 21.7,8.8 L 20.1,10.5 C 15.6,6.3 8.4,6.3 3.9,10.5 Z " +
        "M 5.6,12.2 C 9.1,9.0 14.9,9.0 18.4,12.2 L 16.8,13.9 C 14.1,11.5 9.9,11.5 7.2,13.9 Z " +
        "M 8.9,15.5 C 10.6,14.0 13.4,14.0 15.1,15.5 L 13.5,17.1 C 12.6,16.4 11.4,16.4 10.5,17.1 Z " +
        "M 12,18.4 A 1.5,1.5 0 1,1 11.99,18.4 Z");

    public static readonly Geometry Lock = Geometry.Parse(
        "M 7,10 L 7,7.5 A 5,5 0 0,1 17,7.5 L 17,10 L 18,10 C 19.1,10 20,10.9 20,12 L 20,19 C 20,20.1 19.1,21 18,21 L 6,21 C 4.9,21 4,20.1 4,19 L 4,12 C 4,10.9 4.9,10 6,10 Z M 9,10 L 15,10 L 15,7.5 A 3,3 0 0,0 9,7.5 Z M 12,13.5 A 1.5,1.5 0 0,0 11,16.2 L 11,18 L 13,18 L 13,16.2 A 1.5,1.5 0 0,0 12,13.5 Z");

    public static readonly Geometry Bluetooth = Geometry.Parse(
        "M 11.2,2.2 L 17.4,7.8 L 13.4,11.8 L 17.4,15.8 L 11.2,21.4 L 11.2,13.9 L 7.2,17.5 L 5.8,16 L 10.2,11.8 L 5.8,7.6 L 7.2,6.1 L 11.2,9.7 Z M 13,6.1 L 13,9.9 L 15.1,7.9 Z M 13,13.7 L 13,17.5 L 15.1,15.7 Z");

    public static readonly Geometry Moon = Geometry.Parse(
        "M 14.8,3.2 C 10.1,4.1 6.7,8.4 7.1,13.4 C 7.5,18.4 11.9,22.1 16.9,21.7 C 19.1,21.5 21.1,20.5 22.5,19 C 18.2,19.3 14.5,16.1 14.2,11.8 C 14,8.6 15.6,5.6 18.2,4 C 17.1,3.4 16,3.1 14.8,3.2 Z");

    public static readonly Geometry Projection = Geometry.Parse(
        "M 3,5.5 C 3,4.4 3.9,3.5 5,3.5 L 15,3.5 C 16.1,3.5 17,4.4 17,5.5 L 17,12.5 C 17,13.6 16.1,14.5 15,14.5 L 5,14.5 C 3.9,14.5 3,13.6 3,12.5 Z M 5,5.5 L 5,12.5 L 15,12.5 L 15,5.5 Z M 8.5,16 L 17.5,16 C 18.3,16 19,15.3 19,14.5 L 19,8.5 L 20.5,8.5 C 21.3,8.5 22,9.2 22,10 L 22,17.5 C 22,18.6 21.1,19.5 20,19.5 L 10,19.5 C 9.2,19.5 8.5,18.8 8.5,18 Z");

    public static readonly Geometry DarkMode = Geometry.Parse(
        "M 12,2 A 10,10 0 1,0 12,22 A 10,10 0 1,0 12,2 Z M 12,4.2 L 12,19.8 A 7.8,7.8 0 0,1 12,4.2 Z");

    public static readonly Geometry MonitorInput = Geometry.Parse(
        "M 4,4 L 20,4 C 21.1,4 22,4.9 22,6 L 22,16 C 22,17.1 21.1,18 20,18 L 13,18 L 13,20 L 16.5,20 L 16.5,21.5 L 7.5,21.5 L 7.5,20 L 11,20 L 11,18 L 4,18 C 2.9,18 2,17.1 2,16 L 2,6 C 2,4.9 2.9,4 4,4 Z M 4,6 L 4,16 L 20,16 L 20,6 Z M 11.2,8 L 11.2,12.2 L 9.4,10.4 L 8.2,11.6 L 12,15.4 L 15.8,11.6 L 14.6,10.4 L 12.8,12.2 L 12.8,8 Z");

    public static readonly Geometry Sun = Geometry.Parse(
        "M 12,7 A 5,5 0 1,0 12,17 A 5,5 0 1,0 12,7 Z M 11.2,2 L 12.8,2 L 12.8,4.6 L 11.2,4.6 Z M 11.2,19.4 L 12.8,19.4 L 12.8,22 L 11.2,22 Z M 2,11.2 L 4.6,11.2 L 4.6,12.8 L 2,12.8 Z M 19.4,11.2 L 22,11.2 L 22,12.8 L 19.4,12.8 Z M 4.4,5.5 L 5.5,4.4 L 7.4,6.3 L 6.3,7.4 Z M 16.6,17.7 L 17.7,16.6 L 19.6,18.5 L 18.5,19.6 Z M 18.5,4.4 L 19.6,5.5 L 17.7,7.4 L 16.6,6.3 Z M 6.3,16.6 L 7.4,17.7 L 5.5,19.6 L 4.4,18.5 Z");

    public static readonly Geometry SpeakerLow = Geometry.Parse(
        "M 4,9.5 L 8.2,9.5 L 13,5.2 L 13,18.8 L 8.2,14.5 L 4,14.5 Z");

    public static readonly Geometry SpeakerHigh = Geometry.Parse(
        "M 3,9.5 L 7.2,9.5 L 12,5.2 L 12,18.8 L 7.2,14.5 L 3,14.5 Z M 15.2,8.5 C 16.5,9.5 17.2,10.7 17.2,12 C 17.2,13.3 16.5,14.5 15.2,15.5 L 14,14.2 C 14.9,13.5 15.4,12.8 15.4,12 C 15.4,11.2 14.9,10.5 14,9.8 Z M 17.7,5.8 C 19.8,7.4 21,9.6 21,12 C 21,14.4 19.8,16.6 17.7,18.2 L 16.5,16.8 C 18.2,15.5 19.1,13.9 19.1,12 C 19.1,10.1 18.2,8.5 16.5,7.2 Z");

    public static readonly Geometry SpeakerMuted = Geometry.Parse(
        "M 3,9.5 L 7.2,9.5 L 12,5.2 L 12,18.8 L 7.2,14.5 L 3,14.5 Z M 15.2,8.8 L 18,11.6 L 20.8,8.8 L 22,10 L 19.2,12.8 L 22,15.6 L 20.8,16.8 L 18,14 L 15.2,16.8 L 14,15.6 L 16.8,12.8 L 14,10 Z");

    public static readonly Geometry Play = Geometry.Parse(
        "M 7.6,6.6 C 7.6,5.3 9.0,4.5 10.1,5.2 L 18.7,10.6 C 19.7,11.2 19.7,12.8 18.7,13.4 L 10.1,18.8 C 9.0,19.5 7.6,18.7 7.6,17.4 Z");
    public static readonly Geometry Pause = Geometry.Parse(
        "M 6.5,6.4 C 6.5,5.35 7.35,4.5 8.4,4.5 C 9.45,4.5 10.3,5.35 10.3,6.4 L 10.3,17.6 C 10.3,18.65 9.45,19.5 8.4,19.5 C 7.35,19.5 6.5,18.65 6.5,17.6 Z " +
        "M 13.7,6.4 C 13.7,5.35 14.55,4.5 15.6,4.5 C 16.65,4.5 17.5,5.35 17.5,6.4 L 17.5,17.6 C 17.5,18.65 16.65,19.5 15.6,19.5 C 14.55,19.5 13.7,18.65 13.7,17.6 Z");
    public static readonly Geometry Previous = Geometry.Parse(
        "M 3.2,11.15 L 10.3,6.75 C 11.25,6.15 12.5,6.85 12.5,7.95 L 12.5,16.05 C 12.5,17.15 11.25,17.85 10.3,17.25 L 3.2,12.85 C 2.55,12.45 2.55,11.55 3.2,11.15 Z " +
        "M 11.6,11.15 L 18.7,6.75 C 19.65,6.15 20.9,6.85 20.9,7.95 L 20.9,16.05 C 20.9,17.15 19.65,17.85 18.7,17.25 L 11.6,12.85 C 10.95,12.45 10.95,11.55 11.6,11.15 Z");
    public static readonly Geometry Next = Geometry.Parse(
        "M 20.8,11.15 L 13.7,6.75 C 12.75,6.15 11.5,6.85 11.5,7.95 L 11.5,16.05 C 11.5,17.15 12.75,17.85 13.7,17.25 L 20.8,12.85 C 21.45,12.45 21.45,11.55 20.8,11.15 Z " +
        "M 12.4,11.15 L 5.3,6.75 C 4.35,6.15 3.1,6.85 3.1,7.95 L 3.1,16.05 C 3.1,17.15 4.35,17.85 5.3,17.25 L 12.4,12.85 C 13.05,12.45 13.05,11.55 12.4,11.15 Z");

    public static readonly Geometry ChevronRight = Geometry.Parse("M 9,6 L 15,12 L 9,18");
    public static readonly Geometry ChevronLeft = Geometry.Parse("M 15,6 L 9,12 L 15,18");
    public static readonly Geometry Checkmark = Geometry.Parse("M 5,12.5 L 9.5,17 L 19,7.5");

    // Crisp iOS AirPlay Audio Route icon: 3 concentric stroked arcs + solid bottom triangle
    public static Viewbox CreateAirPlayAudioIcon(double size, Brush brush)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };

        const double cx = 12.0;
        const double cy = 12.4;
        foreach (double radius in new[] { 3.2, 6.2, 9.2 })
        {
            double a1 = 138.0 * Math.PI / 180.0;
            double a2 = 42.0 * Math.PI / 180.0;
            Point start = new(cx + radius * Math.Cos(a1), cy + radius * Math.Sin(a1));
            Point end = new(cx + radius * Math.Cos(a2), cy + radius * Math.Sin(a2));

            var fig = new PathFigure { StartPoint = start, IsClosed = false };
            fig.Segments.Add(new ArcSegment(end, new Size(radius, radius), 0, isLargeArc: true, SweepDirection.Clockwise, isStroked: true));
            var geom = new PathGeometry();
            geom.Figures.Add(fig);

            canvas.Children.Add(new Path
            {
                Data = geom,
                Stroke = brush,
                StrokeThickness = 1.85,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Tag = "stroke"
            });
        }

        canvas.Children.Add(new Path
        {
            Data = Geometry.Parse("M 12,14.6 L 16.2,20.2 L 7.8,20.2 Z"),
            Fill = brush,
            Tag = "fill"
        });

        return new Viewbox
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Child = canvas,
            IsHitTestVisible = false
        };
    }

    public static void SetAirPlayIconBrush(FrameworkElement? iconRoot, Brush brush)
    {
        if (iconRoot is not Viewbox vb || vb.Child is not Canvas canvas)
            return;
        foreach (UIElement child in canvas.Children)
        {
            if (child is Path p)
            {
                if (Equals(p.Tag, "stroke")) p.Stroke = brush;
                else if (Equals(p.Tag, "fill")) p.Fill = brush;
            }
        }
    }
}
