// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 REALTRBEX

using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace RealCaptureX;

internal enum StudioSelection { Trim, Zoom }

/// <summary>
/// Ruler, playhead, a Screen lane with trim handles, a Zoom lane with one segment (optionally expanded into its scale
/// curve) and, when the recording has sound, an Audio lane. Edges and the segment follow the pointer 1:1 from where
/// they were grabbed; every drag goes through <see cref="TimelineEdit"/> clamps.
/// </summary>
internal sealed class StudioTimeline : Grid
{
    private const double LabelWidth = 138;
    private const double Pad = 12;
    private const double RulerHeight = 28;
    private const double Gap = 8;
    private const double ScreenTop = RulerHeight + 6;
    private const double ScreenHeight = 52;
    private const double ZoomTop = ScreenTop + ScreenHeight + Gap;
    private const double ZoomHeight = 40;
    private const double CurveHeight = 104;
    private const double AudioHeight = 34;
    private const double Grab = 9;

    private enum Drag { None, Seek, In, Out, ZoomMove, ZoomStart, ZoomEnd }

    private readonly Canvas area = new() { Background = Appearance.Clear };
    private readonly Canvas ticks = new() { IsHitTestVisible = false };
    private readonly Canvas marks = new() { IsHitTestVisible = false };
    private readonly Canvas keys = new() { IsHitTestVisible = false };
    private readonly StackPanel strip = new() { Orientation = Orientation.Horizontal };
    private readonly Border film;
    private readonly Border zoomLane = Lane();
    private readonly Border audioLane = Lane();
    private readonly Rectangle dimBefore = Dim();
    private readonly Rectangle dimAfter = Dim();
    private readonly Border trimFrame = new() { BorderThickness = new Thickness(0, 2, 0, 2), IsHitTestVisible = false };
    private readonly Border handleIn = Handle();
    private readonly Border handleOut = Handle();
    private readonly Border zoomBlock = new() { CornerRadius = new CornerRadius(7), IsHitTestVisible = false };
    private readonly Grid zoomRow = new() { Padding = new Thickness(12, 0, 12, 0) };
    private readonly TextBlock zoomLabel = Appearance.Label("Zoom", 12, Appearance.Text, strong: true);
    private readonly Polyline curve = new() { StrokeThickness = 1.75, Stroke = Appearance.Accent, IsHitTestVisible = false };
    private readonly TextBlock curveTop = Appearance.Label("", 10, Appearance.Muted);
    private readonly TextBlock curveBottom = Appearance.Label("1.0×", 10, Appearance.Muted);
    private readonly Polygon wave = new() { Fill = Appearance.Muted, Opacity = 0.75, IsHitTestVisible = false };
    private readonly Rectangle playLine = new() { Width = 2, Fill = Appearance.Accent, IsHitTestVisible = false };
    private readonly Border playHead = new()
    {
        Width = 12, Height = 12, CornerRadius = new CornerRadius(3, 3, 6, 6), Background = Appearance.Accent,
        IsHitTestVisible = false
    };
    private readonly Border focusRing = new()
    {
        BorderBrush = Appearance.Text, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10),
        IsHitTestVisible = false, Visibility = Visibility.Collapsed, Margin = new Thickness(-4)
    };
    private readonly Border zoomTitle;
    private readonly Border audioTitle;
    private readonly Button curveToggle;
    private IReadOnlyList<ClickMark> clicks = [];
    private float[]? peaks;
    private bool hasAudio;
    private Drag drag;
    private double grabOffset;
    private (double Start, double End) dragOrigin;

    public double Duration { get; private set; }
    public double In { get; private set; }
    public double Out { get; private set; }
    public double Position { get; private set; }
    public ZoomSegment Zoom { get; private set; } = new();
    public StudioSelection Selection { get; private set; } = StudioSelection.Trim;
    public bool CurveOpen { get; private set; }

    /// <summary>The user scrubbed or dragged an edge; the preview should show this source time.</summary>
    public event Action<double>? Seeked;
    /// <summary>Trim points or the zoom segment changed.</summary>
    public event Action? Changed;
    /// <summary>The user picked the trim range or the zoom segment on the timeline.</summary>
    public event Action? SelectionChanged;

    public StudioTimeline()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        ColumnDefinitions.Add(new ColumnDefinition());
        IsTabStop = true;
        AutomationProperties.SetName(this, "Timeline");
        AutomationProperties.SetAutomationId(this, "StudioTimeline");
        AutomationProperties.SetHelpText(this,
            "Left and Right step one frame, Shift moves one second, Home and End jump to the in and out points, I and O set them.");

        curveToggle = Appearance.IconButton(Glyph.ChevronDown, "Show zoom curve", () => SetCurve(!CurveOpen), 26);
        curveToggle.Content = Symbols.Draw(Glyph.ChevronDown, 14, Appearance.Muted);
        ((FrameworkElement)curveToggle.Content).RenderTransformOrigin = new Point(0.5, 0.5);
        ((FrameworkElement)curveToggle.Content).RenderTransform = new RotateTransform();
        Children.Add(LaneTitle("Screen", Glyph.Display, ScreenTop, ScreenHeight, null));
        zoomTitle = LaneTitle("Zoom", Glyph.Zoom, ZoomTop, ZoomHeight, curveToggle);
        audioTitle = LaneTitle("Audio", Glyph.Audio, 0, AudioHeight, null);
        audioTitle.Visibility = Visibility.Collapsed;
        Children.Add(zoomTitle);
        Children.Add(audioTitle);

        film = new Border { CornerRadius = new CornerRadius(7), Background = Appearance.Field, Child = strip, IsHitTestVisible = false };
        zoomRow.Children.Add(zoomLabel);
        zoomRow.Children.Add(Diamond(HorizontalAlignment.Left));
        zoomRow.Children.Add(Diamond(HorizontalAlignment.Right));
        zoomLabel.Margin = new Thickness(12, 0, 12, 0);
        zoomBlock.Child = zoomRow;
        audioLane.Visibility = Visibility.Collapsed;

        foreach (var element in new UIElement[]
                 {
                     ticks, film, dimBefore, dimAfter, trimFrame, handleIn, handleOut, zoomLane, zoomBlock, curve, curveTop,
                     curveBottom, keys, marks, audioLane, wave, playLine, playHead
                 })
            area.Children.Add(element);
        SetColumn(area, 1);
        Children.Add(area);
        SetColumnSpan(focusRing, 2);
        Children.Add(focusRing);

        area.SizeChanged += (_, _) => Arrange();
        area.PointerPressed += Pressed;
        area.PointerMoved += Moved;
        area.PointerReleased += Released;
        area.PointerCaptureLost += (_, _) => drag = Drag.None;
        GotFocus += (_, _) => focusRing.Visibility = FocusState == FocusState.Keyboard ? Visibility.Visible : Visibility.Collapsed;
        LostFocus += (_, _) => focusRing.Visibility = Visibility.Collapsed;
        Measure();
    }

    public void Load(double duration, double inPoint, double outPoint, ZoomSegment zoom, IReadOnlyList<ClickMark> clickMarks, bool audio)
    {
        Duration = duration;
        (In, Out) = (inPoint, outPoint);
        Zoom = zoom;
        clicks = clickMarks;
        hasAudio = audio;
        Measure();
        Arrange();
    }

    public void SetTrim(double inPoint, double outPoint)
    {
        (In, Out) = (inPoint, outPoint);
        Arrange();
    }

    public void SetPosition(double seconds)
    {
        Position = Math.Clamp(seconds, 0, Duration);
        PlaceHead();
    }

    public void Select(StudioSelection selection)
    {
        if (Selection == selection) return;
        Selection = selection;
        Arrange();
        SelectionChanged?.Invoke();
    }

    public void Refresh() => Arrange();

    public void SetThumbnails(IReadOnlyList<ImageSource> images)
    {
        strip.Children.Clear();
        foreach (var image in images)
            strip.Children.Add(new Image { Source = image, Stretch = Stretch.UniformToFill, Height = ScreenHeight });
        Arrange();
    }

    public void SetWaveform(float[] values)
    {
        peaks = values;
        Arrange();
    }

    private void SetCurve(bool open)
    {
        CurveOpen = open;
        var name = open ? "Hide zoom curve" : "Show zoom curve";
        AutomationProperties.SetName(curveToggle, name);
        ToolTipService.SetToolTip(curveToggle, name);
        ((RotateTransform)((FrameworkElement)curveToggle.Content).RenderTransform).Angle = open ? 180 : 0;
        Measure();
        Arrange();
    }

    private double ZoomLaneHeight => CurveOpen ? CurveHeight : ZoomHeight;
    private double AudioTop => ZoomTop + ZoomLaneHeight + Gap;
    private double Span => Math.Max(1, area.ActualWidth - 2 * Pad);
    private double X(double seconds) => Pad + (Duration > 0 ? seconds / Duration : 0) * Span;
    private double Seconds(double x) => Duration <= 0 ? 0 : Math.Clamp((x - Pad) / Span * Duration, 0, Duration);

    /// <summary>Lane heights only change on an explicit curve toggle or when a file with sound is opened.</summary>
    private void Measure()
    {
        zoomTitle.Height = ZoomLaneHeight;
        audioTitle.Visibility = audioLane.Visibility = hasAudio ? Visibility.Visible : Visibility.Collapsed;
        audioTitle.Margin = new Thickness(0, AudioTop, 10, 0);
        Height = (hasAudio ? AudioTop + AudioHeight : ZoomTop + ZoomLaneHeight) + 4;
    }

    private void Arrange()
    {
        if (Duration <= 0 || area.ActualWidth <= 0) return;
        DrawRuler();
        Place(film, X(0), ScreenTop, Span, ScreenHeight);
        film.Clip = new RectangleGeometry { Rect = new Rect(0, 0, Span, ScreenHeight) };
        if (strip.Children.Count > 0)
            foreach (var child in strip.Children.OfType<Image>()) child.Width = Span / strip.Children.Count;
        Place(dimBefore, X(0), ScreenTop, X(In) - X(0), ScreenHeight);
        Place(dimAfter, X(Out), ScreenTop, X(Duration) - X(Out), ScreenHeight);
        var trimSelected = Selection == StudioSelection.Trim;
        trimFrame.BorderBrush = handleIn.Background = handleOut.Background = trimSelected ? Appearance.Accent : Appearance.Muted;
        Place(trimFrame, X(In), ScreenTop, X(Out) - X(In), ScreenHeight);
        Place(handleIn, X(In) - 6, ScreenTop, 12, ScreenHeight);
        Place(handleOut, X(Out) - 6, ScreenTop, 12, ScreenHeight);

        var laneHeight = ZoomLaneHeight;
        Place(zoomLane, X(0), ZoomTop, Span, laneHeight);
        Place(zoomBlock, X(Zoom.Start), ZoomTop, Math.Max(14, X(Zoom.End) - X(Zoom.Start)), laneHeight);
        var zoomSelected = Selection == StudioSelection.Zoom;
        zoomBlock.Background = zoomSelected ? Appearance.SelectedFill : Appearance.Tint;
        zoomBlock.BorderBrush = zoomSelected ? Appearance.Accent : Appearance.SelectedRim;
        zoomBlock.BorderThickness = new Thickness(zoomSelected ? 1.5 : 1);
        zoomBlock.Opacity = Zoom.Enabled ? 1 : 0.55;
        zoomRow.Visibility = CurveOpen ? Visibility.Collapsed : Visibility.Visible;
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        zoomLabel.Text = Zoom.Enabled ? string.Create(invariant, $"Zoom  {Zoom.Strength:0.00}×") : "Zoom off";
        DrawCurve();
        DrawMarks();
        DrawWave();
        AutomationProperties.SetName(this, string.Create(invariant,
            $"Timeline, {Selection} selected, trim {In:0.00} to {Out:0.00} s, zoom {Zoom.Start:0.00} to {Zoom.End:0.00} s"));
        PlaceHead();
    }

    /// <summary>The expanded Zoom lane: <see cref="ZoomMath.Amount"/> sampled across the recording, with its four keys.</summary>
    private void DrawCurve()
    {
        keys.Children.Clear();
        var visible = CurveOpen ? Visibility.Visible : Visibility.Collapsed;
        curve.Visibility = curveTop.Visibility = curveBottom.Visibility = visible;
        if (!CurveOpen) return;
        var top = Math.Max(1.5, Zoom.Strength);
        var (y0, h) = (ZoomTop + 14, CurveHeight - 34); // room below the 1× line for the click marks
        double Y(double value) => y0 + (top - value) / (top - 1) * h;
        var points = new PointCollection();
        for (var x = X(0); x <= X(Duration) + 0.5; x += 2)
            points.Add(new Point(x, Y(ZoomMath.Amount(Seconds(x), Zoom))));
        curve.Points = points;
        curve.Opacity = Zoom.Enabled ? 1 : 0.45;
        curveTop.Text = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{top:0.0}×");
        Canvas.SetLeft(curveTop, X(0) + 6);
        Canvas.SetTop(curveTop, Y(top) - 14);
        Canvas.SetLeft(curveBottom, X(0) + 6);
        Canvas.SetTop(curveBottom, Y(1) - 14);
        foreach (var (time, value) in ZoomMath.Keys(Zoom))
        {
            var key = Diamond(HorizontalAlignment.Left);
            key.Margin = new Thickness(0);
            Canvas.SetLeft(key, X(time) - 4);
            Canvas.SetTop(key, Y(value) - 4);
            keys.Children.Add(key);
        }
    }

    /// <summary>Recorded clicks, only when the recording has a click sidecar.</summary>
    private void DrawMarks()
    {
        marks.Children.Clear();
        foreach (var click in clicks)
        {
            var dot = new Ellipse { Width = 5, Height = 5, Fill = Appearance.Muted };
            Canvas.SetLeft(dot, X(click.Time) - 2.5);
            Canvas.SetTop(dot, ZoomTop + ZoomLaneHeight - 9);
            marks.Children.Add(dot);
        }
    }

    private void DrawWave()
    {
        if (!hasAudio) return;
        Place(audioLane, X(0), AudioTop, Span, AudioHeight);
        if (peaks is not { Length: > 0 })
        {
            wave.Points = [];
            return;
        }
        var (middle, half) = (AudioTop + AudioHeight / 2, AudioHeight / 2 - 5);
        var points = new PointCollection();
        double At(int i) => X((i + 0.5) / peaks.Length * Duration);
        for (var i = 0; i < peaks.Length; i++) points.Add(new Point(At(i), middle - Math.Max(0.5, peaks[i] * half)));
        for (var i = peaks.Length - 1; i >= 0; i--) points.Add(new Point(At(i), middle + Math.Max(0.5, peaks[i] * half)));
        wave.Points = points;
    }

    private void PlaceHead()
    {
        if (Duration <= 0) return;
        var bottom = hasAudio ? AudioTop + AudioHeight : ZoomTop + ZoomLaneHeight;
        Place(playLine, X(Position) - 1, 6, 2, bottom - 6);
        Place(playHead, X(Position) - 6, 2, 12, 12);
    }

    private void DrawRuler()
    {
        ticks.Children.Clear();
        var step = new[] { 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600 }.FirstOrDefault(s => Duration / s <= Span / 90, 1200);
        var minor = step / 5;
        for (var i = 0; i * minor <= Duration + 1e-9; i++)
        {
            var major = i % 5 == 0;
            var tick = new Rectangle { Width = 1, Height = major ? 9 : 5, Fill = major ? Appearance.Muted : Appearance.Line };
            Place(tick, X(i * minor), RulerHeight - tick.Height - 2, 1, tick.Height);
            ticks.Children.Add(tick);
            if (!major) continue;
            var label = Appearance.Label(Clock(i * minor, step < 1), 11, Appearance.Muted);
            Canvas.SetLeft(label, X(i * minor) + 4);
            Canvas.SetTop(label, 2);
            ticks.Children.Add(label);
        }
    }

    internal static string Clock(double seconds, bool fraction = true) => fraction
        ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(int)(seconds / 60):00}:{seconds % 60:00.00}")
        : $"{(int)(seconds / 60):00}:{(int)(seconds % 60):00}";

    private Drag HitTest(Point point)
    {
        var (x, y) = (point.X, point.Y);
        if (y >= ScreenTop && y <= ScreenTop + ScreenHeight)
        {
            if (Math.Abs(x - X(In)) <= Grab) return Drag.In;
            if (Math.Abs(x - X(Out)) <= Grab) return Drag.Out;
        }
        if (y >= ZoomTop && y <= ZoomTop + ZoomLaneHeight)
        {
            if (Math.Abs(x - X(Zoom.Start)) <= Grab) return Drag.ZoomStart;
            if (Math.Abs(x - X(Zoom.End)) <= Grab) return Drag.ZoomEnd;
            if (x > X(Zoom.Start) && x < X(Zoom.End)) return Drag.ZoomMove;
        }
        return Drag.Seek;
    }

    private void Pressed(object sender, PointerRoutedEventArgs e)
    {
        if (Duration <= 0) return;
        Focus(FocusState.Pointer);
        var point = e.GetCurrentPoint(area).Position;
        drag = HitTest(point);
        if (point.Y >= ScreenTop && point.Y <= ScreenTop + ScreenHeight) Select(StudioSelection.Trim);
        else if (point.Y >= ZoomTop && point.Y <= ZoomTop + ZoomLaneHeight) Select(StudioSelection.Zoom);
        var t = Seconds(point.X);
        dragOrigin = drag is Drag.In or Drag.Out ? (In, Out) : (Zoom.Start, Zoom.End);
        // Keep the offset from where the edge or segment was grabbed, so it never jumps under the pointer.
        grabOffset = drag switch
        {
            Drag.In => t - In, Drag.Out => t - Out, Drag.ZoomStart or Drag.ZoomMove => t - Zoom.Start,
            Drag.ZoomEnd => t - Zoom.End, _ => 0
        };
        area.CapturePointer(e.Pointer);
        Apply(t);
        e.Handled = true;
    }

    private void Moved(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(area).Position;
        if (drag == Drag.None)
        {
            ProtectedCursor = InputSystemCursor.Create(HitTest(point) switch
            {
                Drag.In or Drag.Out or Drag.ZoomStart or Drag.ZoomEnd => InputSystemCursorShape.SizeWestEast,
                Drag.ZoomMove => InputSystemCursorShape.SizeAll,
                _ => InputSystemCursorShape.Arrow
            });
            return;
        }
        Apply(Seconds(point.X));
    }

    private void Released(object sender, PointerRoutedEventArgs e)
    {
        drag = Drag.None;
        area.ReleasePointerCapture(e.Pointer);
    }

    private void Apply(double t)
    {
        var target = t - grabOffset;
        switch (drag)
        {
            case Drag.Seek:
                Seek(t);
                return;
            case Drag.In or Drag.Out:
                var edge = drag == Drag.In ? SpanEdge.Start : SpanEdge.End;
                var from = edge == SpanEdge.Start ? dragOrigin.Start : dragOrigin.End;
                (In, Out) = TimelineEdit.Trim(dragOrigin.Start, dragOrigin.End, edge, target - from, 0, Duration, TimelineEdit.MinTrim);
                Seek(edge == SpanEdge.Start ? In : Out);
                break;
            case Drag.ZoomMove:
                (Zoom.Start, Zoom.End) = TimelineEdit.Move(dragOrigin.Start, dragOrigin.End, target - dragOrigin.Start, 0, Duration);
                break;
            case Drag.ZoomStart or Drag.ZoomEnd:
                var side = drag == Drag.ZoomStart ? SpanEdge.Start : SpanEdge.End;
                var origin = side == SpanEdge.Start ? dragOrigin.Start : dragOrigin.End;
                (Zoom.Start, Zoom.End) = TimelineEdit.Trim(dragOrigin.Start, dragOrigin.End, side, target - origin, 0, Duration, TimelineEdit.MinZoom);
                break;
            default:
                return;
        }
        Arrange();
        Changed?.Invoke();
    }

    private void Seek(double t)
    {
        SetPosition(t);
        Seeked?.Invoke(Position);
    }

    private static void Place(FrameworkElement element, double x, double y, double width, double height)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        element.Width = Math.Max(0, width);
        element.Height = Math.Max(0, height);
    }

    // The window's own canvas colour, so trimmed-away video recedes into the page in both themes.
    private static Rectangle Dim() => new() { Fill = Appearance.Canvas, Opacity = 0.72, IsHitTestVisible = false };

    private static Border Lane() => new()
    {
        Background = Appearance.Field, CornerRadius = new CornerRadius(7), IsHitTestVisible = false
    };

    private static Border Handle() => new()
    {
        CornerRadius = new CornerRadius(4), IsHitTestVisible = false,
        Child = new Rectangle
        {
            Width = 2, Height = 16, RadiusX = 1, RadiusY = 1, Fill = Appearance.Canvas,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        }
    };

    private static Border Diamond(HorizontalAlignment side) => new()
    {
        Width = 8, Height = 8, Background = Appearance.Text, HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(side == HorizontalAlignment.Left ? -8 : 0, 0, side == HorizontalAlignment.Right ? -8 : 0, 0),
        RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform { Angle = 45 }
    };

    private static Border LaneTitle(string text, Glyph glyph, double top, double height, Button? accessory)
    {
        // Fixed-height row pinned to the top: when the Zoom lane expands, its title stays where it was.
        var row = new Grid
        {
            Padding = new Thickness(14, 0, 6, 0), ColumnSpacing = 10, Height = height, VerticalAlignment = VerticalAlignment.Top
        };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(Symbols.Draw(glyph, 17, Appearance.Muted));
        var label = Appearance.Label(text, 13);
        SetColumn(label, 1);
        row.Children.Add(label);
        if (accessory is not null)
        {
            SetColumn(accessory, 2);
            row.Children.Add(accessory);
        }
        return new Border
        {
            Child = row, Height = height, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, top, 10, 0),
            Background = Appearance.Field, CornerRadius = new CornerRadius(8)
        };
    }
}
