// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 REALTRBEX

using System.Text.Json;
using Windows.Foundation;

namespace RealCaptureX;

/// <summary>A left click during recording: source time in seconds, position as a fraction of the recorded area.</summary>
internal readonly record struct ClickMark(double Time, double X, double Y);

internal enum ZoomEasing { Smooth, Linear }

/// <summary>One editable zoom segment in source time. Preview and export both read it through <see cref="ZoomMath"/>.</summary>
internal sealed class ZoomSegment
{
    public bool Enabled { get; set; }
    public double Start { get; set; }
    public double End { get; set; }
    public double Strength { get; set; } = 1.6;
    public bool FollowClicks { get; set; }
    public double TargetX { get; set; } = 0.5;
    public double TargetY { get; set; } = 0.5;
    public ZoomEasing Easing { get; set; }

    public ZoomSegment Copy() => (ZoomSegment)MemberwiseClone();

    /// <summary>Starts on the first click when the recording has click data, otherwise disabled with a centred target.</summary>
    public static ZoomSegment Default(double duration, IReadOnlyList<ClickMark> clicks)
    {
        if (clicks.Count > 0)
        {
            var start = Math.Clamp(clicks[0].Time - 0.6, 0, Math.Max(0, duration - TimelineEdit.MinZoom));
            return new ZoomSegment
            {
                Enabled = true, FollowClicks = true, Start = start, End = Math.Min(duration, start + 3),
                TargetX = clicks[0].X, TargetY = clicks[0].Y
            };
        }
        var middle = Math.Max(0, duration * 0.3);
        return new ZoomSegment { Start = middle, End = Math.Min(duration, middle + Math.Max(TimelineEdit.MinZoom, duration * 0.3)) };
    }
}

/// <summary>Click data saved next to a recording, so the MP4 itself stays a clean, unzoomed source.</summary>
internal static class ClickSidecar
{
    public static string PathFor(string video) => Path.ChangeExtension(video, ".clicks.json");

    public static void Save(string video, IReadOnlyList<ClickMark> clicks) =>
        File.WriteAllText(PathFor(video), JsonSerializer.Serialize(clicks.Select(c => new[] { c.Time, c.X, c.Y })));

    /// <summary>Empty for older recordings and for a missing or damaged sidecar: those keep a manual target.</summary>
    public static IReadOnlyList<ClickMark> Load(string video)
    {
        try
        {
            var rows = JsonSerializer.Deserialize<double[][]>(File.ReadAllText(PathFor(video))) ?? [];
            return rows.Where(r => r.Length == 3 && r.All(double.IsFinite))
                .Select(r => new ClickMark(r[0], Math.Clamp(r[1], 0, 1), Math.Clamp(r[2], 0, 1)))
                .OrderBy(c => c.Time).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }
}

/// <summary>
/// The single definition of zoom timing and framing. Values between keys are evaluated the way keyframed
/// properties usually are (studied in storytold/effectcraft <c>crates/keyframe/src/lib.rs</c>, not copied):
/// hold the first value before the first key and the last after the last key, otherwise ease across the
/// segment that contains the time.
/// </summary>
internal static class ZoomMath
{
    public const double Ramp = 0.45;
    public const double Pan = 0.35;

    /// <summary>Source rectangle, in pixels of a <paramref name="width"/> × <paramref name="height"/> frame, to show at <paramref name="time"/>.</summary>
    public static Rect Crop(double time, ZoomSegment? zoom, IReadOnlyList<ClickMark> clicks, double width, double height)
    {
        var full = new Rect(0, 0, width, height);
        if (zoom is not { Enabled: true } || zoom.End - zoom.Start <= 0) return full;
        var scale = Amount(time, zoom);
        if (scale <= 1.0001) return full;
        var (fx, fy) = Focus(time, zoom, clicks);
        var w = width / scale;
        var h = height / scale;
        return new Rect(Math.Clamp(fx * width - w / 2, 0, width - w), Math.Clamp(fy * height - h / 2, 0, height - h), w, h);
    }

    public static double Amount(double time, ZoomSegment zoom) => Evaluate(Keys(zoom), time, zoom.Easing);

    /// <summary>The four scale keys of a segment: ramp in, hold, ramp out. The timeline curve draws these same keys.</summary>
    public static (double Time, double Value)[] Keys(ZoomSegment zoom)
    {
        var ramp = Math.Min(Ramp, (zoom.End - zoom.Start) / 2);
        var strength = Math.Clamp(zoom.Strength, 1, 4);
        return [(zoom.Start, 1), (zoom.Start + ramp, strength), (zoom.End - ramp, strength), (zoom.End, 1)];
    }

    /// <summary>Following clicks: aim at each click in the segment and pan to the next one when it happens.</summary>
    public static (double X, double Y) Focus(double time, ZoomSegment zoom, IReadOnlyList<ClickMark> clicks)
    {
        if (!zoom.FollowClicks) return (zoom.TargetX, zoom.TargetY);
        var inside = clicks.Where(c => c.Time >= zoom.Start && c.Time <= zoom.End).ToArray();
        if (inside.Length == 0)
        {
            var before = clicks.Where(c => c.Time < zoom.Start).ToArray();
            return before.Length == 0 ? (zoom.TargetX, zoom.TargetY) : (before[^1].X, before[^1].Y);
        }
        Span<(double Time, double Value)> xs = new (double, double)[inside.Length * 2 - 1];
        Span<(double Time, double Value)> ys = new (double, double)[inside.Length * 2 - 1];
        xs[0] = (inside[0].Time, inside[0].X);
        ys[0] = (inside[0].Time, inside[0].Y);
        for (var i = 1; i < inside.Length; i++)
        {
            // Hold the previous target until the click, then pan; keys stay in time order for close clicks.
            var at = Math.Max(inside[i].Time, xs[2 * i - 2].Time);
            var arrive = Math.Max(at, Math.Min(inside[i].Time + Pan, i + 1 < inside.Length ? inside[i + 1].Time : double.MaxValue));
            xs[2 * i - 1] = (at, inside[i - 1].X);
            ys[2 * i - 1] = (at, inside[i - 1].Y);
            xs[2 * i] = (arrive, inside[i].X);
            ys[2 * i] = (arrive, inside[i].Y);
        }
        return (Evaluate(xs, time, ZoomEasing.Smooth), Evaluate(ys, time, ZoomEasing.Smooth));
    }

    public static double Evaluate(ReadOnlySpan<(double Time, double Value)> keys, double time, ZoomEasing easing)
    {
        if (keys.Length == 0) return 0;
        if (keys.Length == 1 || time <= keys[0].Time) return keys[0].Value;
        if (time >= keys[^1].Time) return keys[^1].Value;
        var i = 0;
        while (i + 1 < keys.Length && keys[i + 1].Time <= time) i++;
        var (t0, v0) = keys[i];
        var (t1, v1) = keys[i + 1];
        var x = t1 > t0 ? Math.Clamp((time - t0) / (t1 - t0), 0, 1) : 1;
        if (easing == ZoomEasing.Smooth) x = x * x * x * (x * (x * 6 - 15) + 10);
        return v0 + (v1 - v0) * x;
    }
}

/// <summary>Peak levels of interleaved 16-bit PCM, bucketed over the recording's duration for the timeline.</summary>
internal static class Waveform
{
    public static void Add(Span<float> peaks, ReadOnlySpan<short> pcm, int channels, int rate, long startTicks, long durationTicks)
    {
        if (peaks.Length == 0 || channels <= 0 || rate <= 0 || durationTicks <= 0) return;
        for (var i = 0; i < pcm.Length; i++)
        {
            var ticks = startTicks + i / channels * TimeSpan.TicksPerSecond / rate;
            var bucket = (int)Math.Clamp(ticks * peaks.Length / durationTicks, 0, peaks.Length - 1);
            peaks[bucket] = Math.Max(peaks[bucket], Math.Abs(pcm[i] / 32768f));
        }
    }

    /// <summary>Scales to the loudest bucket so quiet narration stays visible; near silence stays flat.</summary>
    public static float[] Normalize(float[] peaks)
    {
        var top = Math.Max(0.05f, peaks.DefaultIfEmpty(0).Max());
        return peaks.Select(p => Math.Min(1, p / top)).ToArray();
    }
}

internal enum SpanEdge { Start, End }

/// <summary>
/// Trim and move clamps for the timeline. Adapted from storytold/filmcraft <c>crates/edit/src/captions.rs</c>
/// (<c>trim_caption</c>, <c>move_captions</c>) at commit d69e50cb1d2922ed787e5daa0e26cc4c21cd503a, MIT License,
/// Copyright (c) 2026 ArtCraft Team and the FilmCraft contributors. See THIRD-PARTY-NOTICES.md.
/// </summary>
internal static class TimelineEdit
{
    public const double MinTrim = 0.1;
    public const double MinZoom = 0.5;

    /// <summary>Moves one edge by <paramref name="delta"/> inside [<paramref name="low"/>, <paramref name="high"/>]; the edges never cross.</summary>
    public static (double Start, double End) Trim(double start, double end, SpanEdge edge, double delta,
        double low, double high, double minimum)
    {
        var length = end - start;
        // A span already shorter than the minimum cannot shrink further, and never grows past its bounds.
        return edge == SpanEdge.Start
            ? (start + Math.Clamp(delta, Math.Min(low - start, 0), Math.Max(length - minimum, 0)), end)
            : (start, end + Math.Clamp(delta, Math.Min(minimum - length, 0), Math.Max(high - end, 0)));
    }

    /// <summary>Moves the whole span, stopping at the bounds without changing its length.</summary>
    public static (double Start, double End) Move(double start, double end, double delta, double low, double high)
    {
        var shift = Math.Clamp(delta, Math.Min(low - start, 0), Math.Max(high - end, 0));
        return (start + shift, end + shift);
    }
}
