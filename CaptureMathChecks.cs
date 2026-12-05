// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 REALTRBEX

#if DEBUG
using Windows.Graphics;

namespace RealCaptureX;

internal static class CaptureMathChecks
{
    /// <summary>Runs every check; the exit code and stderr are what CI reads.</summary>
    public static int Report()
    {
        try
        {
            Run();
            Console.Out.WriteLine("Self-check passed.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Self-check failed: {ex}");
            return 1;
        }
    }

    public static void Run()
    {
        const int width = 96;
        const int height = 120;
        const int offset = 29;
        var source = new byte[width * (height + offset) * 4];
        new Random(78324).NextBytes(source);
        var input = new CaptureFrame(width, height + offset, source);
        var head = input.Crop(new RectInt32(0, 0, width, height));
        var next = input.Crop(new RectInt32(0, offset, width, height));
        var pixel = input.Crop(new RectInt32(17, 8, 1, 1));
        if (!pixel.Bgra.AsSpan().SequenceEqual(source.AsSpan((8 * width + 17) * 4, 4)))
            throw new InvalidOperationException("Cropping did not preserve the source pixel.");
        var stitch = new ScrollStitcher(head);
        if (stitch.Append(head) || !stitch.Append(next))
            throw new InvalidOperationException("Scrolling alignment did not distinguish stationary and shifted frames.");
        var stitched = stitch.Complete();
        if (stitched.Height != height + offset || !stitched.Bgra.AsSpan().SequenceEqual(source))
            throw new InvalidOperationException("Scrolling alignment did not preserve the source image.");
        var rotated = input.Transpose();
        if (rotated.Width != input.Height || rotated.Height != input.Width ||
            !rotated.Transpose().Bgra.AsSpan().SequenceEqual(source))
            throw new InvalidOperationException("Transposition changed the source image.");
        var shortcut = CaptureShortcut.ParseAll(["Ctrl+1", "Alt+F9", "Ctrl+Shift+R", "Ctrl+Alt+V", "Alt+Shift+F11"]);
        if (shortcut[1] != new CaptureShortcut(1, 0x78) || CaptureShortcut.TryParse("Ctrl+F12", out _))
            throw new InvalidOperationException("Shortcut validation accepted an incorrect virtual key.");
        SpringChecks();
        SearchChecks();
        StudioChecks();
    }

    /// <summary>Zoom timing/framing shared by preview and export, and the timeline clamps.</summary>
    private static void StudioChecks()
    {
        var zoom = new ZoomSegment { Enabled = true, Start = 2, End = 6, Strength = 2, TargetX = 0.25, TargetY = 0.25 };
        var none = Array.Empty<ClickMark>();
        if (ZoomMath.Crop(1.9, zoom, none, 1280, 720) != new Windows.Foundation.Rect(0, 0, 1280, 720) ||
            ZoomMath.Crop(4, zoom, none, 1280, 720) != new Windows.Foundation.Rect(0, 0, 640, 360) ||
            Math.Abs(ZoomMath.Amount(2 + ZoomMath.Ramp / 2, zoom) - 1.5) > 1e-9 || ZoomMath.Amount(6, zoom) != 1)
            throw new InvalidOperationException("Zoom timing or framing changed.");
        var centred = ZoomMath.Crop(4, new ZoomSegment { Enabled = true, Start = 2, End = 6, Strength = 2 }, none, 1280, 720);
        if (centred != new Windows.Foundation.Rect(320, 180, 640, 360))
            throw new InvalidOperationException("A centred zoom target was not centred.");
        ClickMark[] clicks = [new(3, 0.1, 0.2), new(4, 0.9, 0.8)];
        var follow = new ZoomSegment { Enabled = true, FollowClicks = true, Start = 2, End = 6, Strength = 2 };
        if (ZoomMath.Focus(2.5, follow, clicks) != (0.1, 0.2) || ZoomMath.Focus(3.9, follow, clicks) != (0.1, 0.2) ||
            ZoomMath.Focus(4 + ZoomMath.Pan, follow, clicks) != (0.9, 0.8))
            throw new InvalidOperationException("Click focus did not hold and pan between clicks.");
        if (TimelineEdit.Trim(1, 5, SpanEdge.Start, 10, 0, 8, 0.5) != (4.5, 5) ||
            TimelineEdit.Trim(1, 5, SpanEdge.End, 10, 0, 8, 0.5) != (1, 8) ||
            TimelineEdit.Trim(1, 5, SpanEdge.Start, -3, 0, 8, 0.5) != (0, 5) ||
            TimelineEdit.Move(1, 5, 10, 0, 8) != (4, 8) || TimelineEdit.Move(1, 5, -3, 0, 8) != (0, 4))
            throw new InvalidOperationException("Timeline clamps let an edge cross or leave the recording.");
        // The timeline curve draws ZoomMath.Keys; the preview and export evaluate the same keys.
        var shortZoom = new ZoomSegment { Enabled = true, Start = 1, End = 1.6, Strength = 2.5 };
        foreach (var (time, value) in ZoomMath.Keys(zoom).Concat(ZoomMath.Keys(shortZoom)))
            if (Math.Abs(ZoomMath.Amount(time, time < 2 ? shortZoom : zoom) - value) > 1e-9)
                throw new InvalidOperationException("The zoom curve keys do not match the zoom amount.");
        if (Math.Abs(ZoomMath.Keys(shortZoom)[1].Time - 1.3) > 1e-9 || Math.Abs(ZoomMath.Keys(shortZoom)[2].Time - 1.3) > 1e-9)
            throw new InvalidOperationException("A short zoom segment ramps past its middle.");
        var peaks = new float[4];
        // Stereo 4 Hz audio over 1 s: frame 1 lands in bucket 1, frame 3 (loudest) in bucket 3.
        Waveform.Add(peaks, [0, 0, 16384, -8192, 0, 0, -32768, 100], 2, 4, 0, TimeSpan.TicksPerSecond);
        if (peaks[0] != 0 || peaks[1] != 0.5f || peaks[2] != 0 || peaks[3] != 1 || Math.Abs(Waveform.Normalize([0.01f, 0.02f])[1] - 0.4f) > 1e-6)
            throw new InvalidOperationException("Waveform peaks landed in the wrong bucket or scaled wrongly.");
    }

    private static void SearchChecks()
    {
        var entry = new CaptureEntry("x.png", new DateTimeOffset(2026, 12, 4, 20, 0, 0, TimeSpan.Zero), "Window", 1280, 720);
        var text = HistoryWindow.SearchText(entry);
        if (!HistoryWindow.Matches(text, "") || !HistoryWindow.Matches(text, "  1280x720 ") ||
            !HistoryWindow.Matches(text, "WINDOW 2026-12") || HistoryWindow.Matches(text, "window 1920"))
            throw new InvalidOperationException("History search matched the wrong captures.");
    }

    /// <summary>The closed-form spring the whole motion system relies on for velocity hand-off.</summary>
    private static void SpringChecks()
    {
        foreach (var spec in new[] { new SpringSpec(.6f, .3f), new SpringSpec(1f, .3f), new SpringSpec(1.4f, .3f), SpringSpec.Indicator })
        {
            var (x, v) = SpringMath.Step(-120, 900, 40, spec, 0);
            if (Math.Abs(x + 120) > 1e-9 || Math.Abs(v - 900) > 1e-6)
                throw new InvalidOperationException("Spring does not start at its initial position and velocity.");
            // Frame-rate independence: one 50 ms step equals ten 5 ms steps (e.g. 20 Hz vs 200 Hz).
            var (x1, v1) = SpringMath.Step(-120, 900, 40, spec, .05);
            double xs = -120, vs = 900;
            for (var i = 0; i < 10; i++) (xs, vs) = SpringMath.Step(xs, vs, 40, spec, .005);
            if (Math.Abs(x1 - xs) > 1e-6 || Math.Abs(v1 - vs) > 1e-4)
                throw new InvalidOperationException("Spring result depends on the frame rate.");
            // Reported velocity is the true derivative of the position.
            const double h = 1e-5;
            var (a, _) = SpringMath.Step(-120, 900, 40, spec, .08 - h);
            var (b, vm) = SpringMath.Step(-120, 900, 40, spec, .08);
            var (c, _) = SpringMath.Step(-120, 900, 40, spec, .08 + h);
            if (Math.Abs((c - a) / (2 * h) - vm) > .05)
                throw new InvalidOperationException("Spring velocity is not the derivative of its position.");
            var (rest, restVelocity) = SpringMath.Step(-120, 900, 40, spec, 5);
            if (Math.Abs(rest - 40) > .01 || Math.Abs(restVelocity) > .01)
                throw new InvalidOperationException("Spring does not settle on its target.");
        }
        // A launch just under the critical limit never overshoots.
        var arrive = new SpringSpec(1f, .36f);
        var launch = ProductMotion.Launch(new System.Numerics.Vector2(-324, 0), arrive).X;
        for (var t = 0.0; t < 2; t += .002)
            if (SpringMath.Step(-324, launch, 0, arrive, t).Position > .001)
                throw new InvalidOperationException("Launched arrival overshot its target.");
        if (Math.Abs(SpringMath.Project(1000) - 499) > .01)
            throw new InvalidOperationException("Momentum projection does not match Apple's deceleration model.");
        if (SpringMath.Rubberband(100, 300) >= 100 || SpringMath.Rubberband(200, 300) <= SpringMath.Rubberband(100, 300))
            throw new InvalidOperationException("Rubber-banding is not progressive.");
    }
}
#endif
