using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Snap.Interop;

namespace Snap.Capture;

internal enum VideoQuality { Balanced, Compact, High }
internal enum AudioSource { Off, Microphone, SystemAudio, Both }

/// <summary>
/// Records a physical screen rectangle to H.264 MP4 with optional AAC using Windows Media
/// Foundation. Await StopAsync before using the file: MP4 needs finalization.
/// </summary>
public sealed class ScreenRecorder : IDisposable
{
    private const int FramesPerSecond = 30;
    private readonly object _gate = new();
    private readonly Func<CaptureRect, bool, Bitmap> _frameProvider;
    private Session? _session;
    private bool _disposed;

    public ScreenRecorder() : this(DesktopCapture.CaptureBitmap) { }

    internal ScreenRecorder(Func<CaptureRect, bool, Bitmap> frameProvider) =>
        _frameProvider = frameProvider ?? throw new ArgumentNullException(nameof(frameProvider));

    /// <summary>Raised on the recording worker after cleanup. UI subscribers must dispatch to their UI thread.</summary>
    public event EventHandler<Exception>? Failed;

    public bool IsRecording
    {
        get { lock (_gate) return _session is { } session && Volatile.Read(ref session.Recording) != 0; }
    }

    public TimeSpan Elapsed
    {
        get { lock (_gate) return _session?.Elapsed ?? TimeSpan.Zero; }
    }

    internal bool IsPaused
    {
        get { lock (_gate) return _session?.IsPaused == true; }
    }

    internal void SetPaused(bool paused)
    {
        lock (_gate)
            _session?.SetPaused(paused);
    }

    // Target bits/sec for 30 fps. Keep text at the captured resolution and scale
    // the budget by area, with floors for small regions and caps for large desktops.
    internal static int Bitrate(int width, int height, VideoQuality quality)
    {
        var (fullHd, min, max) = quality switch
        {
            VideoQuality.Compact => (2_500_000, 300_000, 9_000_000),
            VideoQuality.High => (9_000_000, 800_000, 32_000_000),
            _ => (5_000_000, 500_000, 16_000_000)
        };
        return (int)Math.Clamp((double)width * height * fullHd / (1920 * 1080), min, max);
    }

    /// <summary>
    /// Completes after the first frame is accepted by the encoder. Odd dimensions
    /// are cropped by one pixel at the right or bottom to satisfy H.264.
    /// </summary>
    public Task StartAsync(CaptureRect bounds, bool includePointer, string outputPath) =>
        StartAsync(bounds, includePointer, outputPath, VideoQuality.Balanced, AudioSource.Off);

    internal Task StartAsync(CaptureRect bounds, bool includePointer, string outputPath, VideoQuality quality, AudioSource audio)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        if (!Enum.IsDefined(audio))
            throw new ArgumentOutOfRangeException(nameof(audio));
        if (bounds.Width < 2 || bounds.Height < 2)
            throw new ArgumentOutOfRangeException(nameof(bounds), "A recording area must be at least 2 × 2 pixels.");
        // Check the buffer allocation without silently overflowing on an invalid rectangle.
        _ = checked(bounds.Width * bounds.Height * 4);
        var evenBounds = new CaptureRect(bounds.X, bounds.Y, bounds.Width & ~1, bounds.Height & ~1);
        var path = Path.GetFullPath(outputPath);
        if (!string.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The recording filename must end in .mp4.", nameof(outputPath));

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_session is { } previous && !previous.Completion.Task.IsCompleted)
                throw new InvalidOperationException("A recording is already starting, recording, or saving.");
            if (File.Exists(path))
                throw new IOException("A file already exists at the recording destination.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            var session = new Session();
            session.Worker = new Thread(() => Record(session, evenBounds, includePointer, path, quality, audio))
            {
                IsBackground = true,
                Name = "Snap screen recorder"
            };
            session.Worker.SetApartmentState(ApartmentState.MTA);
            _session = session;
            try
            {
                session.Worker.Start();
            }
            catch (Exception error)
            {
                session.Started.TrySetException(error);
                session.Completion.TrySetException(error);
            }
            return session.Started.Task;
        }
    }

    /// <summary>Stops capture, flushes the encoder, and finalizes the MP4. Encoding errors are rethrown.</summary>
    public Task StopAsync()
    {
        lock (_gate)
        {
            if (_session is not { } session)
                return Task.CompletedTask;
            session.RequestStop();
            return session.Completion.Task;
        }
    }

    private void Record(Session session, CaptureRect bounds, bool includePointer, string path, VideoQuality quality, AudioSource audio)
    {
        bool comInitialized = false;
        bool mediaInitialized = false;
        MediaFoundationWriter? writer = null;
        Exception? failure = null;
        try
        {
            MediaFoundation.Check(MediaFoundation.CoInitializeEx(IntPtr.Zero, 0), "Initialize recording COM thread");
            comInitialized = true;
            MediaFoundation.Check(MediaFoundation.MFStartup(MediaFoundation.Version, 0), "Initialize Windows Media Foundation");
            mediaInitialized = true;
            using var sound = audio == AudioSource.Off ? null : new RecordingAudio(audio);
            writer = new MediaFoundationWriter(path, bounds.Width, bounds.Height, FramesPerSecond,
                Bitrate(bounds.Width, bounds.Height, quality), sound != null);
            session.BeginTiming();
            sound?.Start(0);
            long nextFrame = 0;
            int revision = 0;
            while (true)
            {
                var state = session.WaitForFrame(nextFrame, revision);
                if (state.Revision != revision || state.Stopped)
                {
                    // A rapid pause and resume can both arrive during one slow
                    // capture. Never encode pending packets across that boundary.
                    sound?.EndSegment(writer, state.Ticks, state.Revision - revision <= 1);
                    if (state.Stopped)
                        break;
                    if (!state.Paused)
                        sound?.Start(session.Elapsed.Ticks);
                    revision = state.Revision;
                    continue;
                }
                // Timestamps stay on a 30 fps grid. When capture/encoding runs
                // slowly, skip missed slots instead of speeding up playback.
                var frame = nextFrame == 0 ? 0 : Math.Max(nextFrame, state.Ticks * FramesPerSecond / TimeSpan.TicksPerSecond);
                var timestamp = frame * TimeSpan.TicksPerSecond / FramesPerSecond;
                var duration = (frame + 1) * TimeSpan.TicksPerSecond / FramesPerSecond - timestamp;
                using var bitmap = _frameProvider(bounds, includePointer);
                if (session.Revision != revision)
                    continue;
                writer.WriteFrame(bitmap, timestamp, duration);
                sound?.Update(writer, state.Ticks);
                Volatile.Write(ref session.Recording, 1);
                session.Started.TrySetResult();
                nextFrame = frame + 1;
            }
        }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            session.EndTiming();
            Volatile.Write(ref session.Recording, 0);
            try
            {
                // Even on capture failure, try to preserve all frames already written.
                writer?.Complete();
            }
            catch (Exception error)
            {
                failure = Combine(failure, error);
            }
            writer?.Dispose();
            if (mediaInitialized)
            {
                try { MediaFoundation.Check(MediaFoundation.MFShutdown(), "Shut down Windows Media Foundation"); }
                catch (Exception error) { failure = Combine(failure, error); }
            }
            if (comInitialized)
                MediaFoundation.CoUninitialize();

            if (failure is null)
            {
                session.Started.TrySetResult();
                session.Completion.TrySetResult();
            }
            else
            {
                session.Started.TrySetException(failure);
                session.Completion.TrySetException(failure);
                NotifyFailure(failure);
            }
        }
    }

    private static Exception Combine(Exception? first, Exception second) =>
        first is null ? second : new AggregateException("Recording failed and could not be fully finalized.", first, second);

    private void NotifyFailure(Exception failure)
    {
        if (Failed is not { } handlers)
            return;
        foreach (EventHandler<Exception> handler in handlers.GetInvocationList())
        {
            // A UI subscriber cannot be allowed to terminate the native worker.
            try { handler(this, failure); }
            catch { }
        }
    }

    /// <summary>Stops and finalizes any current recording. Prefer StopAsync for reporting failures.</summary>
    public void Dispose()
    {
        Session? session;
        lock (_gate)
        {
            if (_disposed)
                return;
            _disposed = true;
            session = _session;
            session?.RequestStop();
        }
        if (session is not null && Thread.CurrentThread != session.Worker)
        {
            // Failures are available from StopAsync and Failed; disposal still
            // guarantees native resources have been released before returning.
            try { session.Completion.Task.GetAwaiter().GetResult(); }
            catch { }
        }
    }

    private sealed class Session
    {
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Thread? Worker;
        internal int Recording;
        private readonly Stopwatch _clock = new();
        private readonly object _signal = new();
        private bool _stopRequested;
        private bool _paused;
        private int _revision;

        internal bool IsPaused { get { lock (_signal) return _paused; } }
        internal int Revision { get { lock (_signal) return _revision; } }
        internal TimeSpan Elapsed { get { lock (_signal) return _clock.Elapsed; } }

        internal void SetPaused(bool paused)
        {
            lock (_signal)
            {
                if (_stopRequested || _paused == paused || Volatile.Read(ref Recording) == 0)
                    return;
                _paused = paused;
                _revision++;
                if (paused) _clock.Stop();
                else _clock.Start();
                Monitor.PulseAll(_signal);
            }
        }

        internal void RequestStop()
        {
            lock (_signal)
            {
                _stopRequested = true;
                _clock.Stop();
                Monitor.PulseAll(_signal);
            }
        }

        internal void BeginTiming() { lock (_signal) _clock.Start(); }
        internal void EndTiming()
        {
            lock (_signal)
            {
                _clock.Stop();
                _paused = false;
                _stopRequested = true;
            }
        }

        internal (long Ticks, int Revision, bool Paused, bool Stopped) WaitForFrame(long frame, int revision)
        {
            lock (_signal)
            {
                if (frame == 0)
                    return (0, _revision, false, false);
                long due = frame * TimeSpan.TicksPerSecond / FramesPerSecond;
                while (!_stopRequested && revision == _revision)
                {
                    long remaining = due - _clock.Elapsed.Ticks;
                    if (!_paused && remaining <= 0)
                        break;
                    Monitor.Wait(_signal, _paused ? Timeout.Infinite :
                        (int)Math.Ceiling(remaining / (double)TimeSpan.TicksPerMillisecond));
                }
                return (_clock.Elapsed.Ticks, _revision, _paused, _stopRequested);
            }
        }
    }
}
