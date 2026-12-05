// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 REALTRBEX

using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Windows.Storage.Pickers;
using Ellipse = Microsoft.UI.Xaml.Shapes.Ellipse;
using Windows.Media.Core;
using Windows.Media.Editing;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.System;
using Windows.UI.Core;

namespace RealCaptureX;

/// <summary>
/// Recording Studio: a large preview with the editable zoom applied live, transport right under it, Export at a fixed
/// spot above a Trim / Zoom inspector, and the timeline. The source MP4 is only read; exports always go to a new file.
/// </summary>
internal sealed class StudioWindow : Window
{
    private readonly string path;
    private readonly MediaPlayerElement player = new()
    {
        AreTransportControlsEnabled = false, AutoPlay = false, Stretch = Stretch.Fill, IsHitTestVisible = false
    };
    private readonly CompositeTransform zoomView = new();
    private readonly Grid frame = new();
    private readonly Grid viewport = new();
    private readonly Grid targetRing = new()
    {
        Width = 34, Height = 34, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
        // Accent ring on a hairline of the opposite tone, so the target reads on light and dark video alike.
        Children =
        {
            new Ellipse { Stroke = Appearance.OnAccent, StrokeThickness = 4.5, Fill = Appearance.Tint },
            new Ellipse { Stroke = Appearance.Accent, StrokeThickness = 2, Margin = new Thickness(1.25) }
        }
    };
    private readonly StudioTimeline timeline = new();
    private readonly TextBlock clock = Appearance.Label("00:00.00 / 00:00.00", 13);
    private readonly TextBlock status = Appearance.Label("Opening recording…", 12, Appearance.Muted);
    private readonly Button export = Appearance.Action("Export MP4", icon: Glyph.Save, tone: ButtonTone.Primary);
    private readonly Button play = Appearance.Action("Play", tone: ButtonTone.Primary);
    private readonly Slider volume = new() { Maximum = 100, Value = 100, Width = 110, VerticalAlignment = VerticalAlignment.Center };
    private readonly Segments tabs = new("Inspector", "Trim", "Zoom");
    private readonly Grid trimPage = new();
    private readonly Grid zoomPage = new();
    private readonly NumberBox inBox = Field("In (s)");
    private readonly NumberBox outBox = Field("Out (s)");
    private readonly TextBlock selection = Appearance.Label("", 12, Appearance.Muted);
    private readonly ToggleSwitch zoomOn = new() { OnContent = null, OffContent = null, MinWidth = 0 };
    private readonly Slider strength = new()
    {
        Minimum = 1.1, Maximum = 3, StepFrequency = 0.05, SmallChange = 0.05, LargeChange = 0.25, VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock strengthText = Appearance.Label("1.60×", 12);
    private readonly Segments focus = new("Focus", "Follow clicks", "Manual");
    private readonly Segments easing = new("Easing", "Smooth", "Linear");
    private readonly NumberBox zoomStart = Field("Start (s)");
    private readonly NumberBox zoomEnd = Field("End (s)");
    private readonly NumberBox targetX = Field("Target X (%)", 0, 100, 1);
    private readonly NumberBox targetY = Field("Target Y (%)", 0, 100, 1);
    private readonly StackPanel manualFields = new() { Spacing = 8 };
    private readonly StackPanel zoomFields = new() { Spacing = 8 };
    private readonly TextBlock clickInfo = Appearance.Label("", 12, Appearance.Muted);
    private IReadOnlyList<ClickMark> clicks = [];
    private ZoomSegment zoom = new();
    private double duration;
    private double videoWidth = 16;
    private double videoHeight = 9;
    private double fps = 30;
    private bool syncing;
    private bool closed;
    private bool exporting;

    public StudioWindow(string path)
    {
        this.path = path;
        Title = "REAL Capture X — Studio";
        var root = new Grid { Background = Appearance.Surface, Padding = new Thickness(14, 4, 14, 14), RowSpacing = 12, ColumnSpacing = 14 };
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(288) });

        // Preview: the video sits in an aspect-fitted, clipped frame; zoom is a transform of the whole player.
        player.RequestedTheme = ElementTheme.Dark;
        player.RenderTransform = zoomView;
        frame.Children.Add(player);
        frame.Children.Add(targetRing);
        frame.Background = Appearance.Clear;
        frame.Tapped += (_, e) => PlaceTarget(e.GetPosition(frame));
        AutomationProperties.SetName(frame, "Preview. Click to place a manual zoom target.");
        viewport.Children.Add(frame);
        viewport.Margin = new Thickness(14, 14, 14, 4);
        viewport.SizeChanged += (_, _) => FitFrame();
        var preview = new Grid();
        preview.RowDefinitions.Add(new RowDefinition());
        preview.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        preview.Children.Add(viewport);
        var transport = Transport();
        Grid.SetRow(transport, 1);
        preview.Children.Add(transport);
        var stage = Panel(preview);
        stage.Background = Appearance.Canvas;
        root.Children.Add(stage);

        // Export keeps one place; status below it has a fixed height so progress text never moves the layout.
        var side = new Grid { RowSpacing = 8 };
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition());
        export.IsEnabled = false;
        export.Height = 36;
        export.HorizontalAlignment = HorizontalAlignment.Stretch;
        export.Click += async (_, _) => await ExportAsync();
        side.Children.Add(export);
        status.Height = 18;
        status.Margin = new Thickness(2, 0, 2, 4);
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        AutomationProperties.SetLiveSetting(status, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        Grid.SetRow(status, 1);
        side.Children.Add(status);
        var inspector = Appearance.Card(Inspector(), 12);
        Grid.SetRow(inspector, 2);
        side.Children.Add(inspector);
        Grid.SetColumn(side, 1);
        root.Children.Add(side);

        var track = Panel(timeline);
        track.Padding = new Thickness(0, 10, 4, 8);
        Grid.SetRow(track, 1);
        Grid.SetColumnSpan(track, 2);
        root.Children.Add(track);

        timeline.Seeked += seconds => Seek(seconds);
        timeline.Changed += () => Sync(fromTimeline: true);
        timeline.SelectionChanged += () => ShowPage(timeline.Selection);
        volume.ValueChanged += (_, args) =>
        {
            if (player.MediaPlayer is { } media) media.Volume = args.NewValue / 100;
        };
        root.KeyDown += (_, e) => e.Handled = Key(e.Key);

        Appearance.SetContent(this, root, caption: "Recording Studio");
        NativeWindow.Place(this, NativeWindow.CursorMonitor(), 1240, 800, 0.5, 0.45);
        CompositionTarget.Rendering += Tick;
        Closed += (_, _) =>
        {
            closed = true;
            CompositionTarget.Rendering -= Tick;
            var media = player.MediaPlayer;
            player.Source = null;
            media?.Dispose();
        };
    }

    public async Task LoadAsync()
    {
        var selected = await StorageFile.GetFileFromPathAsync(path);
        var clip = await MediaClip.CreateFromFileAsync(selected);
        if (closed) return;
        duration = clip.OriginalDuration.TotalSeconds;
        var video = clip.GetVideoEncodingProperties();
        if (video.Width > 0 && video.Height > 0) (videoWidth, videoHeight) = (video.Width, video.Height);
        if (video.FrameRate.Numerator > 0 && video.FrameRate.Denominator > 0) fps = (double)video.FrameRate.Numerator / video.FrameRate.Denominator;
        clicks = ClickSidecar.Load(path);
        zoom = ZoomSegment.Default(duration, clicks);
        var outPoint = Math.Floor(duration * 100) / 100;
        var audio = clip.EmbeddedAudioTracks.Count > 0;
        timeline.Load(duration, 0, outPoint, zoom, clicks, audio);
        player.Source = MediaSource.CreateFromStorageFile(selected);
        clickInfo.Text = clicks.Count switch
        {
            0 => "No click data. Click the preview to aim.",
            1 => "1 click. Click the preview to aim.",
            var n => $"{n} clicks. Click the preview to aim."
        };
        foreach (var box in new[] { inBox, outBox, zoomStart, zoomEnd }) box.Maximum = outPoint;
        Sync(fromTimeline: true);
        FitFrame();
        status.Text = $"{selected.Name}  ·  {StudioTimeline.Clock(duration)}";
        ToolTipService.SetToolTip(status, status.Text);
        export.IsEnabled = duration > 0;
        _ = LoadThumbnailsAsync(clip);
        if (audio) _ = LoadWaveformAsync();
    }

    private async Task LoadThumbnailsAsync(MediaClip clip)
    {
        try
        {
            var composition = new MediaComposition();
            composition.Clips.Add(clip);
            const int count = 10;
            var times = Enumerable.Range(0, count).Select(i => TimeSpan.FromSeconds(duration * (i + 0.5) / count));
            var thumbnails = await composition.GetThumbnailsAsync(times, 0, 96, VideoFramePrecision.NearestKeyFrame);
            var images = new List<ImageSource>();
            foreach (var stream in thumbnails)
            {
                var image = new BitmapImage();
                await image.SetSourceAsync(stream);
                images.Add(image);
            }
            if (!closed) timeline.SetThumbnails(images);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { } // decoration only: the timeline works without it
    }

    private async Task LoadWaveformAsync()
    {
        try
        {
            if (await StudioExport.PeaksAsync(path, 480, duration) is { } peaks && !closed) timeline.SetWaveform(peaks);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { } // the lane stays empty rather than failing the Studio
    }

    private FrameworkElement Transport()
    {
        var bar = new Grid { Padding = new Thickness(18, 6, 18, 12), ColumnSpacing = 6 };
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        AutomationProperties.SetAutomationId(clock, "StudioClock");
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(clock, FontNumeralAlignment.Tabular);
        bar.Children.Add(clock);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        controls.Children.Add(Appearance.IconButton(Glyph.Back, "Previous frame  ·  Left", () => Step(-1)));
        play.Width = 46;
        play.Padding = new Thickness(0);
        play.Click += (_, _) => TogglePlay();
        SetPlayGlyph(false);
        controls.Children.Add(play);
        controls.Children.Add(Appearance.IconButton(Glyph.Next, "Next frame  ·  Right", () => Step(1)));
        Grid.SetColumn(controls, 2);
        bar.Children.Add(controls);

        var sound = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        sound.Children.Add(Symbols.Draw(Glyph.Audio, 18, Appearance.Muted));
        AutomationProperties.SetName(volume, "Volume");
        sound.Children.Add(volume);
        Grid.SetColumn(sound, 4);
        bar.Children.Add(sound);
        return bar;
    }

    private Grid Inspector()
    {
        var panel = new Grid();
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition());
        tabs.Row.Margin = new Thickness(14, 14, 14, 4);
        tabs.Chosen += index => timeline.Select((StudioSelection)index);
        panel.Children.Add(tabs.Row);

        // Trim page.
        var trim = new StackPanel { Spacing = 12 };
        trim.Children.Add(Pair(inBox, outBox));
        trim.Children.Add(selection);
        trim.Children.Add(Pair(
            Appearance.Action("Set in  ·  I", SetIn, tone: ButtonTone.Raised),
            Appearance.Action("Set out  ·  O", SetOut, tone: ButtonTone.Raised)));
        trim.Children.Add(Hint("Drag the handles on the Screen track, or set the points at the playhead."));
        trimPage.Children.Add(trim);

        // Zoom page.
        var zoomPanel = new StackPanel { Spacing = 10 };
        var header = new Grid { MinHeight = 32 };
        var zoomTitle = Appearance.Label("Zoom segment", 13);
        AutomationProperties.SetAccessibilityView(zoomTitle, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        header.Children.Add(zoomTitle);
        zoomOn.HorizontalAlignment = HorizontalAlignment.Right;
        AutomationProperties.SetName(zoomOn, "Zoom segment");
        header.Children.Add(zoomOn);
        zoomPanel.Children.Add(header);
        // Title, slider and readout share one row so the Zoom page fits the card at the default window size.
        var strengthRow = new Grid { ColumnSpacing = 10 };
        strengthRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        strengthRow.ColumnDefinitions.Add(new ColumnDefinition());
        strengthRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        var strengthTitle = Appearance.Label("Strength", 13);
        strengthTitle.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAccessibilityView(strengthTitle, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        strengthRow.Children.Add(strengthTitle);
        AutomationProperties.SetName(strength, "Strength");
        Grid.SetColumn(strength, 1);
        strengthRow.Children.Add(strength);
        strengthText.HorizontalAlignment = HorizontalAlignment.Center;
        var readout = new Border
        {
            Child = strengthText, Height = 32, CornerRadius = new CornerRadius(8), Background = Appearance.Field,
            BorderBrush = Appearance.Line, BorderThickness = new Thickness(1)
        };
        Grid.SetColumn(readout, 2);
        strengthRow.Children.Add(readout);
        zoomFields.Children.Add(strengthRow);
        zoomFields.Children.Add(Section("Focus", focus.Row));
        manualFields.Children.Add(Pair(targetX, targetY));
        zoomFields.Children.Add(manualFields);
        zoomFields.Children.Add(Section("Easing", easing.Row));
        zoomFields.Children.Add(Pair(zoomStart, zoomEnd));
        clickInfo.TextWrapping = TextWrapping.Wrap;
        zoomFields.Children.Add(clickInfo);
        zoomPanel.Children.Add(zoomFields);
        zoomPage.Children.Add(zoomPanel);

        var pages = new Grid();
        pages.Children.Add(trimPage);
        pages.Children.Add(zoomPage);
        var scroll = new ScrollViewer { Content = pages, Padding = new Thickness(16, 8, 16, 12) };
        Grid.SetRow(scroll, 1);
        panel.Children.Add(scroll);
        ShowPage(StudioSelection.Trim, animate: false);

        foreach (var box in new[] { inBox, outBox, zoomStart, zoomEnd, targetX, targetY })
            box.ValueChanged += (_, _) => Sync(fromTimeline: false);
        strength.ValueChanged += (_, _) => Sync(fromTimeline: false);
        zoomOn.Toggled += (_, _) => Sync(fromTimeline: false);
        focus.Chosen += _ => Sync(fromTimeline: false);
        easing.Chosen += _ => Sync(fromTimeline: false);
        return panel;
    }

    /// <summary>Shows the inspector page for the timeline selection; the preview and timeline never move.</summary>
    private void ShowPage(StudioSelection page, bool animate = true)
    {
        tabs.Set((int)page);
        var (shown, hidden) = page == StudioSelection.Trim ? (trimPage, zoomPage) : (zoomPage, trimPage);
        hidden.Visibility = Visibility.Collapsed;
        if (shown.Visibility == Visibility.Visible) return;
        shown.Visibility = Visibility.Visible;
        if (animate) ProductMotion.Reveal(shown);
    }

    /// <summary>Copies the model into the fields (after a timeline drag) or the fields into the model, then redraws.</summary>
    private void Sync(bool fromTimeline)
    {
        if (syncing || duration <= 0) return;
        syncing = true;
        try
        {
            if (fromTimeline)
            {
                inBox.Value = Math.Round(timeline.In, 2);
                outBox.Value = Math.Round(timeline.Out, 2);
                zoomOn.IsOn = zoom.Enabled;
                strength.Value = zoom.Strength;
                focus.Set(zoom.FollowClicks ? 0 : 1);
                easing.Set((int)zoom.Easing);
                zoomStart.Value = Math.Round(zoom.Start, 2);
                zoomEnd.Value = Math.Round(zoom.End, 2);
                targetX.Value = Math.Round(zoom.TargetX * 100);
                targetY.Value = Math.Round(zoom.TargetY * 100);
            }
            else
            {
                // NumberBox reports NaN for an empty field: keep the previous value.
                var (inPoint, outPoint) = (Valid(inBox, timeline.In), Valid(outBox, timeline.Out));
                if (outPoint - inPoint >= TimelineEdit.MinTrim) timeline.SetTrim(Math.Max(0, inPoint), Math.Min(duration, outPoint));
                zoom.Enabled = zoomOn.IsOn;
                zoom.Strength = Math.Round(strength.Value, 2);
                zoom.FollowClicks = focus.Index == 0 && clicks.Count > 0;
                zoom.Easing = (ZoomEasing)Math.Max(0, easing.Index);
                var (start, end) = (Valid(zoomStart, zoom.Start), Valid(zoomEnd, zoom.End));
                if (end - start >= TimelineEdit.MinZoom) (zoom.Start, zoom.End) = (Math.Max(0, start), Math.Min(duration, end));
                zoom.TargetX = Valid(targetX, zoom.TargetX * 100) / 100;
                zoom.TargetY = Valid(targetY, zoom.TargetY * 100) / 100;
                timeline.Refresh();
            }
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            selection.Text = string.Create(invariant, $"{timeline.Out - timeline.In:0.00} s selected");
            strengthText.Text = string.Create(invariant, $"{zoom.Strength:0.00}×");
            manualFields.Visibility = zoom.FollowClicks ? Visibility.Collapsed : Visibility.Visible;
            foreach (var control in new Control[] { strength, zoomStart, zoomEnd, targetX, targetY }) control.IsEnabled = zoom.Enabled;
            focus.Enable(0, zoom.Enabled && clicks.Count > 0);
            focus.Enable(1, zoom.Enabled);
            easing.Enable(0, zoom.Enabled);
            easing.Enable(1, zoom.Enabled);
            zoomFields.Opacity = zoom.Enabled ? 1 : 0.6;
        }
        finally { syncing = false; }

        static double Valid(NumberBox box, double fallback) => double.IsFinite(box.Value) ? box.Value : fallback;
    }

    private double Position => player.MediaPlayer?.PlaybackSession.Position.TotalSeconds ?? 0;

    /// <summary>Runs every frame: playhead, clock, out-point stop and the zoom transform for the frame on screen.</summary>
    private void Tick(object? sender, object e)
    {
        if (closed || duration <= 0 || player.MediaPlayer is not { } media) return;
        var session = media.PlaybackSession;
        var playing = session.PlaybackState == MediaPlaybackState.Playing;
        var t = Position;
        if (playing && t >= timeline.Out)
        {
            media.Pause();
            session.Position = TimeSpan.FromSeconds(timeline.Out);
            t = timeline.Out;
        }
        SetPlayGlyph(playing);
        timeline.SetPosition(t);
        clock.Text = $"{StudioTimeline.Clock(t)} / {StudioTimeline.Clock(duration)}";
        ApplyZoom(t);
    }

    private void ApplyZoom(double t)
    {
        var (fw, fh) = (frame.ActualWidth, frame.ActualHeight);
        if (fw <= 0 || fh <= 0) return;
        var crop = ZoomMath.Crop(t, zoom, clicks, videoWidth, videoHeight);
        var scale = videoWidth / crop.Width;
        zoomView.ScaleX = zoomView.ScaleY = scale;
        zoomView.TranslateX = -crop.X * fw / videoWidth * scale;
        zoomView.TranslateY = -crop.Y * fh / videoHeight * scale;
        var manual = zoom.Enabled && !zoom.FollowClicks;
        targetRing.Visibility = manual ? Visibility.Visible : Visibility.Collapsed;
        if (!manual) return;
        targetRing.Margin = new Thickness(
            (zoom.TargetX * videoWidth - crop.X) / crop.Width * fw - targetRing.Width / 2,
            (zoom.TargetY * videoHeight - crop.Y) / crop.Height * fh - targetRing.Height / 2, 0, 0);
    }

    private void PlaceTarget(Windows.Foundation.Point point)
    {
        if (!zoom.Enabled || frame.ActualWidth <= 0) return;
        var crop = ZoomMath.Crop(Position, zoom, clicks, videoWidth, videoHeight);
        zoom.FollowClicks = false;
        zoom.TargetX = Math.Clamp((crop.X + point.X / frame.ActualWidth * crop.Width) / videoWidth, 0, 1);
        zoom.TargetY = Math.Clamp((crop.Y + point.Y / frame.ActualHeight * crop.Height) / videoHeight, 0, 1);
        timeline.Select(StudioSelection.Zoom);
        Sync(fromTimeline: true);
        timeline.Refresh();
    }

    private void FitFrame()
    {
        var (w, h) = (viewport.ActualWidth, viewport.ActualHeight);
        if (w <= 0 || h <= 0) return;
        var scale = Math.Min(w / videoWidth, h / videoHeight);
        frame.Width = videoWidth * scale;
        frame.Height = videoHeight * scale;
        frame.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, frame.Width, frame.Height) };
    }

    /// <summary>Transport keys anywhere in the window, except while a text field has focus.</summary>
    private bool Key(VirtualKey key)
    {
        if (duration <= 0 || FocusManager.GetFocusedElement(Content.XamlRoot) is TextBox) return false;
        var shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);
        switch (key)
        {
            case VirtualKey.Space: TogglePlay(); return true;
            case VirtualKey.Left when shift: Seek(Math.Max(0, Position - 1)); return true;
            case VirtualKey.Right when shift: Seek(Math.Min(duration, Position + 1)); return true;
            case VirtualKey.Left: Step(-1); return true;
            case VirtualKey.Right: Step(1); return true;
            case VirtualKey.Home: Seek(timeline.In); return true;
            case VirtualKey.End: Seek(timeline.Out); return true;
            case VirtualKey.I: SetIn(); return true;
            case VirtualKey.O: SetOut(); return true;
            default: return false;
        }
    }

    private void SetIn() => SetTrimAt(SpanEdge.Start);
    private void SetOut() => SetTrimAt(SpanEdge.End);

    private void SetTrimAt(SpanEdge edge)
    {
        if (duration <= 0) return;
        var from = edge == SpanEdge.Start ? timeline.In : timeline.Out;
        var (inPoint, outPoint) = TimelineEdit.Trim(timeline.In, timeline.Out, edge, Position - from, 0, duration, TimelineEdit.MinTrim);
        timeline.SetTrim(inPoint, outPoint);
        timeline.Select(StudioSelection.Trim);
        Sync(fromTimeline: true);
    }

    private void Seek(double seconds)
    {
        if (player.MediaPlayer is not { } media) return;
        if (media.PlaybackSession.PlaybackState == MediaPlaybackState.Playing) media.Pause();
        media.PlaybackSession.Position = TimeSpan.FromSeconds(seconds);
        timeline.SetPosition(seconds);
    }

    private void Step(int frames)
    {
        var t = Math.Clamp(Position + frames / fps, 0, duration);
        // Half a millisecond past the frame start: an exact boundary can round down to the previous frame.
        Seek(Math.Min(duration, Math.Round(t * fps) / fps + 0.0005));
    }

    private void TogglePlay()
    {
        if (player.MediaPlayer is not { } media) return;
        if (media.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
        {
            media.Pause();
            return;
        }
        if (Position >= timeline.Out - 0.02 || Position < timeline.In) media.PlaybackSession.Position = TimeSpan.FromSeconds(timeline.In);
        media.Play();
    }

    private bool? glyphPlaying;

    private void SetPlayGlyph(bool playing)
    {
        if (glyphPlaying == playing) return;
        glyphPlaying = playing;
        play.Content = Symbols.Draw(playing ? Glyph.Pause : Glyph.Play, 18, Appearance.OnAccent);
        AutomationProperties.SetName(play, playing ? "Pause" : "Play");
        ToolTipService.SetToolTip(play, playing ? "Pause  ·  Space" : "Play  ·  Space");
    }

    private async Task ExportAsync()
    {
        if (exporting || duration <= 0) return;
        var edit = new StudioEdit(timeline.In, timeline.Out, volume.Value / 100, zoom.Enabled ? zoom.Copy() : null, clicks);
        if (edit.Out - edit.In < TimelineEdit.MinTrim)
        {
            status.Text = "Choose an in-point and an out-point at least 0.1 seconds apart.";
            return;
        }
        exporting = true;
        export.IsEnabled = false;
        string? pending = null;
        try
        {
            var picker = new FileSavePicker(AppWindow.Id)
            {
                SuggestedFileName = Path.GetFileNameWithoutExtension(path) + " edited",
                SuggestedStartLocation = PickerLocationId.VideosLibrary, DefaultFileExtension = ".mp4"
            };
#if DEBUG
            if (QaMode.Profile)
            {
                picker.SuggestedFolder = Path.Combine(CaptureStore.Root, "Exports");
                Directory.CreateDirectory(picker.SuggestedFolder);
            }
#endif
            picker.FileTypeChoices.Add("MP4 video", [".mp4"]);
            var selected = await picker.PickSaveFileAsync();
            if (selected is null || closed) return;
            if (Path.GetFullPath(selected.Path).Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Choose a different file name to preserve the original recording.");
            pending = Path.Combine(Path.GetDirectoryName(selected.Path)!, $".realcapture-{Guid.NewGuid():N}.mp4");
            File.WriteAllBytes(pending, []);
            status.Text = "Exporting…";
            var progress = new Progress<double>(value =>
            {
                if (!closed) status.Text = $"Exporting… {value:0%}";
            });
            await StudioExport.RenderAsync(path, pending, edit, progress);
            File.Move(pending, selected.Path, overwrite: true);
            pending = null;
            status.Text = $"Exported {Path.GetFileName(selected.Path)}";
        }
        catch (Exception ex)
        {
            status.Text = string.IsNullOrWhiteSpace(ex.Message) ? $"MP4 export failed (0x{ex.HResult:X8})." : ex.Message;
        }
        finally
        {
            if (pending is not null) File.Delete(pending);
            exporting = false;
            if (!closed)
            {
                export.IsEnabled = true;
                ToolTipService.SetToolTip(status, status.Text);
            }
        }
    }

    /// <summary>Two-or-more-way choice in the app's shared segmented style (Selected and Raised tones).</summary>
    private sealed class Segments
    {
        private readonly List<Button> buttons = [];
        public Grid Row { get; } = new() { ColumnSpacing = 6 };
        public int Index { get; private set; } = -1;
        public event Action<int>? Chosen;

        public Segments(string name, params string[] labels)
        {
            AutomationProperties.SetName(Row, name);
            for (var i = 0; i < labels.Length; i++)
            {
                var index = i;
                Row.ColumnDefinitions.Add(new ColumnDefinition());
                var button = Appearance.Action(labels[i], tone: ButtonTone.Raised);
                button.Height = 32;
                button.CornerRadius = new CornerRadius(9);
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                button.Click += (_, _) =>
                {
                    Set(index);
                    Chosen?.Invoke(index);
                };
                Grid.SetColumn(button, i);
                Row.Children.Add(button);
                buttons.Add(button);
            }
            Set(0);
        }

        public void Set(int index)
        {
            Index = index;
            for (var i = 0; i < buttons.Count; i++)
            {
                Appearance.SetTone(buttons[i], i == index ? ButtonTone.Selected : ButtonTone.Raised);
                AutomationProperties.SetItemStatus(buttons[i], i == index ? "Selected" : "");
            }
        }

        public void Enable(int index, bool enabled) => buttons[index].IsEnabled = enabled;
    }

    private static Border Panel(UIElement child) => new()
    {
        Child = child, Background = Appearance.Panel, BorderBrush = Appearance.Line, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(12)
    };

    private static StackPanel Section(string title, FrameworkElement content)
    {
        var section = new StackPanel { Spacing = 6 };
        var label = Appearance.Label(title, 13);
        // The control below carries the same name; the visible title must not be announced twice.
        AutomationProperties.SetAccessibilityView(label, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        section.Children.Add(label);
        section.Children.Add(content);
        return section;
    }

    private static TextBlock Hint(string text)
    {
        var hint = Appearance.Label(text, 12, Appearance.Muted);
        hint.TextWrapping = TextWrapping.Wrap;
        return hint;
    }

    private static Grid Pair(FrameworkElement left, FrameworkElement right)
    {
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        left.HorizontalAlignment = right.HorizontalAlignment = HorizontalAlignment.Stretch;
        grid.Children.Add(left);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        return grid;
    }

    private static NumberBox Field(string header, double minimum = 0, double maximum = double.MaxValue, double step = 0.1) => new()
    {
        Header = header, Minimum = minimum, Maximum = maximum, SmallChange = step, LargeChange = step * 10,
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
        NumberFormatter = new Windows.Globalization.NumberFormatting.DecimalFormatter
        {
            FractionDigits = step < 1 ? 2 : 0,
            NumberRounder = new Windows.Globalization.NumberFormatting.IncrementNumberRounder { Increment = step < 1 ? 0.01 : 1 }
        }
    };
}
