// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 REALTRBEX

using Microsoft.Graphics.Canvas;
using NAudio.MediaFoundation;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.Media.Core;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace RealCaptureX;

/// <summary>Everything an export needs, in source time. The source file itself is only read.</summary>
internal sealed record StudioEdit(double In, double Out, double Volume, ZoomSegment? Zoom, IReadOnlyList<ClickMark> Clicks);

internal static class StudioExport
{
    /// <summary>Renders <paramref name="edit"/> of <paramref name="source"/> into the existing file <paramref name="target"/>.</summary>
    public static async Task RenderAsync(string source, string target, StudioEdit edit, IProgress<double>? progress = null)
    {
        var input = await StorageFile.GetFileFromPathAsync(source);
        var output = await StorageFile.GetFileFromPathAsync(target);
        var profile = await MediaEncodingProfile.CreateFromFileAsync(input);
        if (edit.Zoom is { Enabled: true }) await RenderZoomedAsync(input, output, profile, edit, progress);
        else await TrimAsync(input, output, profile, edit, progress);
    }

    /// <summary>Trim only: the Windows composition path, unchanged from earlier releases.</summary>
    private static async Task TrimAsync(StorageFile input, StorageFile output, MediaEncodingProfile profile, StudioEdit edit,
        IProgress<double>? progress)
    {
        var clip = await MediaClip.CreateFromFileAsync(input);
        clip.TrimTimeFromStart = TimeSpan.FromSeconds(edit.In);
        clip.TrimTimeFromEnd = clip.OriginalDuration - TimeSpan.FromSeconds(edit.Out);
        clip.Volume = edit.Volume;
        var composition = new MediaComposition();
        composition.Clips.Add(clip);
        var render = composition.RenderToFileAsync(output, MediaTrimmingPreference.Precise, profile);
        render.Progress = (_, percent) => progress?.Report(percent / 100);
        var outcome = await render;
        if (outcome != TranscodeFailureReason.None)
            throw new InvalidOperationException($"Windows could not export the video: {outcome}.");
    }

    /// <summary>
    /// Zoom: decode every source frame, draw the <see cref="ZoomMath.Crop"/> of its own timestamp (the same call the
    /// preview makes) and encode the result, so export framing and timing follow the source frames exactly.
    /// </summary>
    private static async Task RenderZoomedAsync(StorageFile input, StorageFile output, MediaEncodingProfile profile,
        StudioEdit edit, IProgress<double>? progress)
    {
        var width = (int)profile.Video.Width;
        var height = (int)profile.Video.Height;
        var rate = profile.Video.FrameRate;
        if (rate.Numerator == 0 || rate.Denominator == 0) (rate.Numerator, rate.Denominator) = (30, 1);
        var frameTicks = TimeSpan.TicksPerSecond * rate.Denominator / rate.Numerator;
        var inTicks = TimeSpan.FromSeconds(edit.In).Ticks;
        var outTicks = TimeSpan.FromSeconds(edit.Out).Ticks;
        var zoom = edit.Zoom!.Copy();
        var clicks = edit.Clicks.ToArray();

        using var frames = await Task.Run(() => new SourceFrames(input.Path, inTicks, profile.Audio is not null));
        using var device = new CanvasDevice();
        using var surface = new CanvasRenderTarget(device, width, height, 96);
        var video = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, (uint)width, (uint)height);
        video.FrameRate.Numerator = rate.Numerator;
        video.FrameRate.Denominator = rate.Denominator;
        // MF_MT_DEFAULT_STRIDE: the CPU pixels are top-down; without it Media Foundation flips RGB frames.
        video.Properties[new Guid("644B4E48-1E02-4516-B0EB-C01CA9D49AC6")] = (uint)(width * 4);
        var stream = frames.HasAudio
            ? new MediaStreamSource(new VideoStreamDescriptor(video),
                new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(frames.Rate, frames.Channels, 16)))
            : new MediaStreamSource(new VideoStreamDescriptor(video));
        stream.BufferTime = TimeSpan.Zero;
        stream.CanSeek = false;
        Exception? failure = null;
        var buffers = new ConcurrentBag<Windows.Storage.Streams.IBuffer>();

        stream.Starting += (_, args) => args.Request.SetActualStartPosition(TimeSpan.Zero);
        stream.SampleRequested += (sender, args) =>
        {
            var request = args.Request;
            try
            {
                request.Sample = request.StreamDescriptor is AudioStreamDescriptor ? NextAudio() : NextVideo();
            }
            catch (Exception ex)
            {
                Interlocked.CompareExchange(ref failure, ex, null);
                request.Sample = null;
                sender.NotifyError(MediaStreamSourceErrorStatus.Other);
            }
        };

        try
        {
            if (!frames.HasAudio) profile.Audio = null;
            using var destination = await output.OpenAsync(FileAccessMode.ReadWrite);
            var encoder = new MediaTranscoder { HardwareAccelerationEnabled = true };
            var prepared = await encoder.PrepareMediaStreamSourceTranscodeAsync(stream, destination, profile);
            if (!prepared.CanTranscode)
                throw new InvalidOperationException($"Windows could not start MP4 encoding: {prepared.FailureReason}.");
            await prepared.TranscodeAsync();
            if (failure is not null) throw new InvalidOperationException("A video frame could not be exported.", failure);
            await destination.FlushAsync();
        }
        catch (Exception) when (failure is not null)
        {
            throw new InvalidOperationException(failure.Message, failure);
        }

        MediaStreamSample? NextVideo()
        {
            long time;
            do
            {
                if (!frames.ReadVideo(out time) || time >= outTicks) return null;
            } while (time + frameTicks / 2 < inTicks); // pre-roll from the key frame before the in-point
            using (var bitmap = CanvasBitmap.CreateFromBytes(device, frames.Frame, frames.Width, frames.Height,
                       DirectXPixelFormat.B8G8R8A8UIntNormalized, 96, CanvasAlphaMode.Ignore))
            using (var drawing = surface.CreateDrawingSession())
            {
                drawing.Clear(Microsoft.UI.Colors.Black);
                var crop = ZoomMath.Crop(TimeSpan.FromTicks(time).TotalSeconds, zoom, clicks, width, height);
                drawing.DrawImage(bitmap, new Rect(0, 0, width, height), crop, 1, CanvasImageInterpolation.HighQualityCubic);
            }
            // CPU pixels, not CreateFromDirect3D11Surface: like the recorder, the hardware transcode path encoded
            // fully drawn D3D surfaces as black frames while another app had the foreground.
            var pixels = buffers.TryTake(out var free) ? free : new byte[width * height * 4].AsBuffer();
            surface.GetPixelBytes(pixels);
            var sample = MediaStreamSample.CreateFromBuffer(pixels, TimeSpan.FromTicks(Math.Max(0, time - inTicks)));
            sample.Duration = TimeSpan.FromTicks(frameTicks);
            sample.Processed += (_, _) => buffers.Add(pixels);
            progress?.Report(Math.Clamp((double)(time - inTicks) / Math.Max(1, outTicks - inTicks), 0, 1));
            return sample;
        }

        MediaStreamSample? NextAudio()
        {
            var block = (int)frames.Channels * 2;
            while (frames.ReadAudio(out var time, out var length))
            {
                var count = length / block;
                var end = time + count * TimeSpan.TicksPerSecond / frames.Rate;
                if (end <= inTicks) continue;
                if (time >= outTicks) return null;
                var skip = time < inTicks ? (int)((inTicks - time) * frames.Rate / TimeSpan.TicksPerSecond) : 0;
                var keep = end > outTicks ? (int)((outTicks - time) * frames.Rate / TimeSpan.TicksPerSecond) : count;
                if (keep <= skip) continue;
                var pcm = new byte[(keep - skip) * block];
                Buffer.BlockCopy(frames.Audio, skip * block, pcm, 0, pcm.Length);
                if (edit.Volume < 0.999 || edit.Volume > 1.001)
                {
                    var values = MemoryMarshal.Cast<byte, short>(pcm.AsSpan());
                    for (var i = 0; i < values.Length; i++)
                        values[i] = (short)Math.Clamp(values[i] * edit.Volume, short.MinValue, short.MaxValue);
                }
                var start = time + skip * TimeSpan.TicksPerSecond / frames.Rate;
                var sample = MediaStreamSample.CreateFromBuffer(pcm.AsBuffer(), TimeSpan.FromTicks(start - inTicks));
                sample.Duration = TimeSpan.FromTicks((keep - skip) * TimeSpan.TicksPerSecond / frames.Rate);
                return sample;
            }
            return null;
        }
    }

    /// <summary>Waveform for the timeline, decoded from the media itself; null when the recording has no audio.</summary>
    public static Task<float[]?> PeaksAsync(string source, int count, double seconds) =>
        Task.Run(() => SourceFrames.Peaks(source, count, TimeSpan.FromSeconds(seconds).Ticks));

    /// <summary>Media Foundation source readers (through NAudio's interop): BGRA frames and 16-bit PCM in decode order.</summary>
    private sealed class SourceFrames : IDisposable
    {
        private const int AllStreams = unchecked((int)0xFFFFFFFE);
        private const int FirstVideo = unchecked((int)0xFFFFFFFC);
        private const int FirstAudio = unchecked((int)0xFFFFFFFD);
        private static readonly Guid VideoProcessing = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
        private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        private static readonly Guid Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        private static readonly Guid VideoMedia = new("73646976-0000-0010-8000-00aa00389b71");
        private static readonly Guid AudioMedia = new("73647561-0000-0010-8000-00aa00389b71");
        private static readonly Guid Rgb32 = new("00000016-0000-0010-8000-00aa00389b71");
        private static readonly Guid Pcm = new("00000001-0000-0010-8000-00aa00389b71");
        private static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
        private static readonly Guid DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        private static readonly Guid BitsPerSample = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
        private static readonly Guid SampleRate = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        private static readonly Guid ChannelCount = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");

        private readonly IMFSourceReader video;
        private readonly IMFSourceReader? audio;
        private readonly int stride;
        public int Width { get; }
        public int Height { get; }
        public byte[] Frame { get; }
        public byte[] Audio { get; private set; } = [];
        public bool HasAudio => audio is not null;
        public uint Rate { get; }
        public uint Channels { get; }

        public SourceFrames(string path, long start, bool withAudio)
        {
            MediaFoundationApi.Startup();
            video = Open(path, FirstVideo, VideoMedia, Rgb32, processing: true);
            video.GetCurrentMediaType(FirstVideo, out var type);
            try
            {
                type.GetUINT64(FrameSize, out var size);
                Width = (int)(size >> 32);
                Height = (int)(size & 0xFFFFFFFF);
                try { type.GetUINT32(DefaultStride, out stride); }
                catch (COMException) { stride = Width * 4; }
            }
            finally { Marshal.ReleaseComObject(type); }
            Frame = new byte[Width * Height * 4];
            Seek(video, start);
            if (!withAudio) return;
            audio = Open(path, FirstAudio, AudioMedia, Pcm, processing: false);
            audio.GetCurrentMediaType(FirstAudio, out var sound);
            try
            {
                sound.GetUINT32(SampleRate, out var rate);
                sound.GetUINT32(ChannelCount, out var channels);
                (Rate, Channels) = ((uint)rate, (uint)channels);
            }
            finally { Marshal.ReleaseComObject(sound); }
            Seek(audio, start);
        }

        /// <summary>Normalized peaks of the first audio track, or null when the file has none.</summary>
        public static float[]? Peaks(string path, int count, long durationTicks)
        {
            MediaFoundationApi.Startup();
            IMFSourceReader reader;
            try { reader = Open(path, FirstAudio, AudioMedia, Pcm, processing: false); }
            catch (COMException) { return null; } // no audio stream
            try
            {
                reader.GetCurrentMediaType(FirstAudio, out var type);
                int rate, channels;
                try
                {
                    type.GetUINT32(SampleRate, out rate);
                    type.GetUINT32(ChannelCount, out channels);
                }
                finally { Marshal.ReleaseComObject(type); }
                var peaks = new float[count];
                var pcm = Array.Empty<short>();
                var samples = 0;
                while (Read(reader, FirstAudio, out var time, (pointer, length) =>
                       {
                           samples = length / 2;
                           if (pcm.Length < samples) pcm = new short[samples];
                           Marshal.Copy(pointer, pcm, 0, samples);
                       }))
                    Waveform.Add(peaks, pcm.AsSpan(0, samples), channels, rate, time, durationTicks);
                return Waveform.Normalize(peaks);
            }
            finally { Marshal.ReleaseComObject(reader); }
        }

        private static IMFSourceReader Open(string path, int stream, Guid major, Guid subtype, bool processing)
        {
            var attributes = MediaFoundationApi.CreateAttributes(1);
            IMFSourceReader reader;
            try
            {
                if (processing) attributes.SetUINT32(VideoProcessing, 1);
                MediaFoundationInterop.MFCreateSourceReaderFromURL(path, attributes, out reader);
            }
            finally { Marshal.ReleaseComObject(attributes); }
            var type = MediaFoundationApi.CreateMediaType();
            try
            {
                reader.SetStreamSelection(AllStreams, false);
                reader.SetStreamSelection(stream, true);
                type.SetGUID(MajorType, major);
                type.SetGUID(Subtype, subtype);
                if (major == AudioMedia) type.SetUINT32(BitsPerSample, 16);
                reader.SetCurrentMediaType(stream, IntPtr.Zero, type);
                return reader;
            }
            catch
            {
                Marshal.ReleaseComObject(reader);
                throw;
            }
            finally { Marshal.ReleaseComObject(type); }
        }

        private static void Seek(IMFSourceReader reader, long ticks)
        {
            var position = Marshal.AllocHGlobal(24);
            try
            {
                for (var i = 0; i < 24; i += 8) Marshal.WriteInt64(position, i, 0);
                Marshal.WriteInt16(position, 0, 20); // VT_I8 PROPVARIANT, 100 ns units
                Marshal.WriteInt64(position, 8, ticks);
                reader.SetCurrentPosition(Guid.Empty, position);
            }
            finally { Marshal.FreeHGlobal(position); }
        }

        public bool ReadVideo(out long time)
        {
            var row = Width * 4;
            var copied = Read(video, FirstVideo, out time, (pointer, length) =>
            {
                var pitch = Math.Abs(stride);
                if ((long)pitch * Height > length || pitch < row) throw new InvalidOperationException("Unexpected video frame layout.");
                // A negative stride is a bottom-up image: its top row is the last one in memory.
                for (var y = 0; y < Height; y++)
                    Marshal.Copy(pointer + (stride < 0 ? Height - 1 - y : y) * pitch, Frame, y * row, row);
            });
            return copied;
        }

        public bool ReadAudio(out long time, out int length)
        {
            var size = 0;
            var read = Read(audio!, FirstAudio, out time, (pointer, count) =>
            {
                if (Audio.Length < count) Audio = new byte[count];
                Marshal.Copy(pointer, Audio, 0, count);
                size = count;
            });
            length = size;
            return read;
        }

        private static bool Read(IMFSourceReader reader, int stream, out long time, Action<IntPtr, int> copy)
        {
            while (true)
            {
                reader.ReadSample(stream, 0, out _, out var flags, out var stamp, out var sample);
                if (sample is null)
                {
                    time = 0;
                    if ((flags & MF_SOURCE_READER_FLAG.MF_SOURCE_READERF_ENDOFSTREAM) != 0) return false;
                    continue;
                }
                try
                {
                    sample.ConvertToContiguousBuffer(out var buffer);
                    try
                    {
                        buffer.Lock(out var pointer, out _, out var length);
                        try { copy(pointer, length); }
                        finally { buffer.Unlock(); }
                    }
                    finally { Marshal.ReleaseComObject(buffer); }
                }
                finally { Marshal.ReleaseComObject(sample); }
                time = (long)stamp;
                return true;
            }
        }

        public void Dispose()
        {
            Marshal.ReleaseComObject(video);
            if (audio is not null) Marshal.ReleaseComObject(audio);
        }
    }
}
