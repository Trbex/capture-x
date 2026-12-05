// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 REALTRBEX

using Microsoft.UI.Dispatching;

namespace RealCaptureX;

/// <summary>Entry point (DISABLE_XAML_GENERATED_MAIN): installs the crash log first and runs checks without XAML.</summary>
public static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        CrashLog.Install();
#if DEBUG
        if (args.Contains("--self-check")) return CaptureMathChecks.Report();
        // QA: --studio-export <source> <target> <in> <out> [<zoom start> <zoom end> <strength> <x> <y>]
        if (args is ["--studio-export", var source, var target, var inPoint, var outPoint, .. var zoom])
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            var number = (string text) => double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
            var segment = zoom is [var a, var b, var s, var x, var y]
                ? new ZoomSegment { Enabled = true, Start = number(a), End = number(b), Strength = number(s), TargetX = number(x), TargetY = number(y) }
                : null;
            File.WriteAllBytes(target, []);
            StudioExport.RenderAsync(source, target, new StudioEdit(number(inPoint), number(outPoint), 1, segment,
                ClickSidecar.Load(source))).GetAwaiter().GetResult();
            return 0;
        }
#endif
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Microsoft.UI.Xaml.Application.Start(_ =>
        {
            SynchronizationContext.SetSynchronizationContext(new LoggedContext(DispatcherQueue.GetForCurrentThread()));
            new App();
        });
        return 0;
    }
}

/// <summary>
/// UI-thread context that records exceptions escaping async void continuations before the dispatcher fails fast.
/// Such exceptions never reach <c>Application.UnhandledException</c>: CsWinRT reports them straight to Windows.
/// shortcut: callbacks queued directly with DispatcherQueue.TryEnqueue bypass this; wrap them if crashes there go unlogged.
/// </summary>
internal sealed class LoggedContext(DispatcherQueue queue) : SynchronizationContext
{
    // Like DispatcherQueueSynchronizationContext, a post after the dispatcher shut down (app exit) is dropped.
    public override void Post(SendOrPostCallback callback, object? state) => queue.TryEnqueue(() =>
    {
        try { callback(state); }
        catch (Exception ex)
        {
            CrashLog.Write("Unhandled UI exception", ex);
            throw;
        }
    });

    public override void Send(SendOrPostCallback callback, object? state) =>
        throw new NotSupportedException("Synchronous dispatch to the UI thread is not supported.");

    public override SynchronizationContext CreateCopy() => new LoggedContext(queue);
}

/// <summary>
/// Always-on record of fatal errors in <c>crash.log</c> next to the user's captures. It only records: the process
/// still terminates as it would without it, so failures stay visible.
/// </summary>
internal static class CrashLog
{
    private const long Limit = 512 * 1024;
    private static readonly object gate = new();
    internal static string File => Path.Combine(CaptureStore.Root, "crash.log");

    internal static void Install()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write("Unhandled exception", e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => Write("Unobserved task exception", e.Exception);
    }

    internal static void Write(string kind, object? error)
    {
        try
        {
            lock (gate)
            {
                Directory.CreateDirectory(CaptureStore.Root);
                var current = new FileInfo(File);
                if (current.Exists && current.Length > Limit)
                    current.MoveTo(Path.ChangeExtension(File, ".old.log"), overwrite: true);
                var version = typeof(Program).Assembly.GetName().Version;
                System.IO.File.AppendAllText(File,
                    $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}  {kind}  REAL Capture X {version}  " +
                    $"Windows {Environment.OSVersion.Version}{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
