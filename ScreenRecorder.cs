// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 REALTRBEX

using Microsoft.Graphics.Canvas;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;

namespace RealCaptureX;

internal static class ScreenRecorder
{
    private const int Fps = 30;

    /// <summary>
    /// Records a clean MP4. With <paramref name="clicks"/>, left clicks inside the area are logged with their video
    /// timestamp so the Studio can zoom on them; the zoom is never baked into the recording.
    /// </summary>
    public static Task RecordAsync(nint monitor, RectInt32 area, string path, bool cursor, List<ClickMark>? clicks,
        RecordingAudio? audio, RecordingCamera? camera, CancellationToken stop) => Task.Run(async () =>
    {
        using var feed = new GraphicsCapture.Feed(monitor, window: false, cursor);
        var bounds = NativeWindow.GetMonitor(monitor).Bounds;
        var ratio = Math.Min(1, Math.Min(3840.0 / area.Width, 2160.0 / area.Height));
        var width = Math.Max(2, (int)(area.Width * ratio) & ~1);
        var height = Math.Max(2, (int)(area.Height * ratio) & ~1);
        using var latest = new CanvasRenderTarget(feed.Device, width, height, 96);
        using var surface = new CanvasRenderTarget(feed.Device, width, height, 96);
        using (var startup = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(startup.Token, stop))
        using (var first = await feed.NextAsync(linked.Token))
            UpdateDesktop(first);

        var video = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, (uint)width, (uint)height);
        video.FrameRate.Numerator = Fps;
        video.FrameRate.Denominator = 1;
        // MF_MT_DEFAULT_STRIDE: the CPU pixels are top-down; without it Media Foundation flips RGB frames.
        video.Properties[new Guid("644B4E48-1E02-4516-B0EB-C01CA9D49AC6")] = (uint)(width * 4);
        var graphicsTrack = new VideoStreamDescriptor(video);
        var stream = audio is null
            ? new MediaStreamSource(graphicsTrack)
            : new MediaStreamSource(graphicsTrack,
                new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(RecordingAudio.Rate, RecordingAudio.Channels, 16)));
        stream.BufferTime = TimeSpan.Zero;
        stream.CanSeek = false;
        var clock = new Stopwatch();
        var videoIndex = 0L;
        var audioIndex = 0L;
        var pressed = false;
        Exception? sampleError = null;
        CanvasBitmap? cameraBitmap = null;
        var buffers = new ConcurrentBag<IBuffer>();

        stream.Starting += (_, args) =>
        {
            audio?.StartTimeline();
            if (!clock.IsRunning) clock.Start();
            args.Request.SetActualStartPosition(TimeSpan.Zero);
        };
        stream.SampleRequested += async (sender, args) =>
        {
            var request = args.Request;
            var deferral = request.GetDeferral();
            try
            {
                if (stop.IsCancellationRequested)
                {
                    request.Sample = null;
                    return;
                }
                if (!clock.IsRunning) clock.Start();
                if (request.StreamDescriptor is AudioStreamDescriptor)
                {
                    var audioTime = TimeSpan.FromMilliseconds(audioIndex++ * 20);
                    await WaitAsync(audioTime);
                    var sample = MediaStreamSample.CreateFromBuffer(audio!.ReadPacket(), audioTime);
                    sample.Duration = TimeSpan.FromMilliseconds(20);
                    request.Sample = sample;
                    return;
                }

                var timestamp = TimeSpan.FromTicks(videoIndex++ * TimeSpan.TicksPerSecond / Fps);
                await WaitAsync(timestamp);
                if (clicks is not null) LogClick(timestamp);
                using (var frame = feed.TryNext())
                    if (frame is not null) UpdateDesktop(frame);

                if (camera?.Latest(feed.Device) is { } recent)
                {
                    cameraBitmap?.Dispose();
                    cameraBitmap = recent;
                }
                using (var drawing = surface.CreateDrawingSession())
                {
                    drawing.Clear(Microsoft.UI.Colors.Black);
                    drawing.DrawImage(latest, surface.Bounds, latest.Bounds);
                    if (cameraBitmap is not null)
                    {
                        var w = Math.Max(2, width * 0.22);
                        var h = w * cameraBitmap.Size.Height / cameraBitmap.Size.Width;
                        h = Math.Min(h, height * 0.3);
                        var margin = Math.Min(width, height) * 0.026;
                        drawing.DrawImage(cameraBitmap, new Rect(width - w - margin, height - h - margin, w, h));
                    }
                }
                // CPU pixels, not CreateFromDirect3D11Surface: the hardware transcode path intermittently encoded
                // fully drawn D3D surfaces as black frames, worst while another app had the foreground.
                var pixels = buffers.TryTake(out var free) ? free : new byte[width * height * 4].AsBuffer();
                surface.GetPixelBytes(pixels);
                var media = MediaStreamSample.CreateFromBuffer(pixels, timestamp);
                media.Duration = TimeSpan.FromTicks(videoIndex * TimeSpan.TicksPerSecond / Fps) - timestamp;
                media.Processed += (_, _) => buffers.Add(pixels);
                request.Sample = media;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                request.Sample = null;
            }
            catch (Exception ex)
            {
                Interlocked.CompareExchange(ref sampleError, ex, null);
                sender.NotifyError(MediaStreamSourceErrorStatus.Other);
            }
            finally { deferral.Complete(); }
        };

        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            using var destination = await file.OpenAsync(FileAccessMode.ReadWrite);
            var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
            profile.Video.Width = (uint)width;
            profile.Video.Height = (uint)height;
            profile.Video.Bitrate = (uint)Math.Clamp((long)width * height * 4, 850_000, 28_000_000);
            profile.Video.FrameRate.Numerator = Fps;
            profile.Video.FrameRate.Denominator = 1;
            if (audio is null) profile.Audio = null;
            var encoder = new MediaTranscoder { HardwareAccelerationEnabled = true };
            var prepared = await encoder.PrepareMediaStreamSourceTranscodeAsync(stream, destination, profile);
            if (!prepared.CanTranscode)
                throw new InvalidOperationException($"Windows could not start MP4 encoding: {prepared.FailureReason}.");
            await prepared.TranscodeAsync();
            if (sampleError is not null) throw new InvalidOperationException("A recording frame could not be encoded.", sampleError);
            await destination.FlushAsync();
            if (videoIndex == 0) throw new InvalidOperationException("No video frames were recorded.");
        }
        catch (Exception) when (sampleError is not null)
        {
            throw new InvalidOperationException(sampleError.Message, sampleError);
        }
        finally
        {
            cameraBitmap?.Dispose();
        }

        void UpdateDesktop(Direct3D11CaptureFrame frame)
        {
            var size = frame.ContentSize;
            if (area.X + area.Width > size.Width || area.Y + area.Height > size.Height)
                throw new InvalidOperationException("The selected recording area changed size.");
            using var source = CanvasBitmap.CreateFromDirect3D11Surface(feed.Device, frame.Surface);
            using var drawing = latest.CreateDrawingSession();
            drawing.Clear(Microsoft.UI.Colors.Black);
            drawing.DrawImage(source, latest.Bounds, new Rect(area.X, area.Y, area.Width, area.Height));
        }

        async Task WaitAsync(TimeSpan timestamp)
        {
            var delay = timestamp - clock.Elapsed;
            if (delay > TimeSpan.Zero) await Task.Delay(delay, stop);
            stop.ThrowIfCancellationRequested();
        }

        // Polled once per video frame, so a click is stamped with the frame it lands on.
        void LogClick(TimeSpan timestamp)
        {
            var down = NativeWindow.LeftPointerPressed();
            if (down && !pressed && NativeWindow.GetCursorPos(out var point))
            {
                var x = point.X - bounds.Left - area.X;
                var y = point.Y - bounds.Top - area.Y;
                if (x >= 0 && x < area.Width && y >= 0 && y < area.Height)
                    lock (clicks!) clicks.Add(new ClickMark(timestamp.TotalSeconds, (double)x / area.Width, (double)y / area.Height));
            }
            pressed = down;
        }
    });
}
