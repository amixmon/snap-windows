using System;
using System.Diagnostics;
using Snap.Interop;

namespace Snap.Capture;

/// <summary>
/// Mixes the selected endpoints on the recording thread. Packet timestamps use
/// the same performance counter as the video clock. Missing audio, including a
/// quiet loopback device that sends no packets, leaves silence in the timeline.
/// </summary>
internal sealed class RecordingAudio : IDisposable
{
    private const int Rate = MediaFoundationWriter.AudioRate;
    private readonly WasapiInput? _microphone;
    private readonly WasapiInput? _playback;
    private readonly int _divisor;
    private readonly short[] _mix = new short[Rate * 2]; // One second of stereo PCM.
    private long _origin;
    private long _written;
    private bool _running;

    internal RecordingAudio(AudioSource source)
    {
        _divisor = source == AudioSource.Both ? 2 : 1;
        try
        {
            if (source is AudioSource.Microphone or AudioSource.Both)
                _microphone = new WasapiInput(loopback: false);
            if (source is AudioSource.SystemAudio or AudioSource.Both)
                _playback = new WasapiInput(loopback: true);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void Start(long elapsedTicks)
    {
        _origin = Stopwatch.GetElapsedTime(0).Ticks - elapsedTicks;
        _microphone?.Start();
        _playback?.Start();
        _running = true;
    }

    internal void Update(MediaFoundationWriter writer, long elapsedTicks)
    {
        // Wait 100 ms for both devices before committing a block. If video
        // capture stalls, retain only the part still in the endpoint buffers.
        long frame = ToFrames(elapsedTicks);
        Flush(writer, frame - Rate / 2);
        ReadPackets();
        Flush(writer, frame - Rate / 10);
    }

    internal void EndSegment(MediaFoundationWriter writer, long elapsedTicks, bool drain)
    {
        if (!_running)
            return;
        _microphone?.Stop();
        _playback?.Stop();
        if (drain)
            ReadPackets();
        else
            Array.Clear(_mix);
        Flush(writer, ToFrames(elapsedTicks));
        // Drop any device packet beyond the exact time the user paused.
        Array.Clear(_mix);
        _running = false;
    }

    private void ReadPackets()
    {
        _microphone?.Read(_origin, _written, Mix);
        _playback?.Read(_origin, _written, Mix);
    }

    private void Mix(long frame, ReadOnlySpan<short> samples)
    {
        long from = Math.Max(frame, _written);
        long to = Math.Min(frame + samples.Length / 2, _written + Rate);
        for (long i = from; i < to; i++)
        {
            int source = (int)(i - frame) * 2;
            int dest = (int)(i % Rate) * 2;
            _mix[dest] += (short)(samples[source] / _divisor);
            _mix[dest + 1] += (short)(samples[source + 1] / _divisor);
        }
    }

    private void Flush(MediaFoundationWriter writer, long untilFrame)
    {
        while (_written < untilFrame)
        {
            int offset = (int)(_written % Rate);
            int count = (int)Math.Min(untilFrame - _written, Rate - offset);
            var samples = _mix.AsSpan(offset * 2, count * 2);
            writer.WriteAudio(samples, _written);
            samples.Clear();
            _written += count;
        }
    }

    private static long ToFrames(long ticks) => ticks * Rate / TimeSpan.TicksPerSecond;

    public void Dispose()
    {
        _microphone?.Dispose();
        _playback?.Dispose();
    }
}
