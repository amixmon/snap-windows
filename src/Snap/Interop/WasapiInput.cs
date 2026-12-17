using System;
using System.Runtime.InteropServices;
using static Snap.Interop.MediaFoundation;

namespace Snap.Interop;

/// <summary>One shared-mode WASAPI capture or playback loopback endpoint.
/// The recording thread owns the endpoint, all packets and COM references.
/// Vtable slots follow mmdeviceapi.h and audioclient.h in the Windows SDK.</summary>
internal sealed class WasapiInput : IDisposable
{
    internal delegate void Consume(long frame, ReadOnlySpan<short> samples);

    private const uint Loopback = 0x00020000;
    private const uint AutoConvertPcm = 0x80000000;
    private const uint DefaultSrcQuality = 0x08000000;
    private const uint Silent = 2;
    private const uint TimestampError = 4;
    private const int Rate = MediaFoundationWriter.AudioRate;
    private readonly string _name;
    private IntPtr _client;
    private IntPtr _capture;
    private bool _running;
    private long? _nextFrame;

    internal WasapiInput(bool loopback)
    {
        var enumeratorClass = new Guid("bcde0395-e52f-467c-8e3d-c4579291692e");
        var enumeratorId = new Guid("a95664d2-9614-4f35-a746-de8db63617e6");
        var audioId = new Guid("1cb9ad4c-dbfa-4c32-b178-c2f568a703b2");
        var captureId = new Guid("c8adbd64-e71e-48a0-a4de-185c395cd317");
        IntPtr enumerator = IntPtr.Zero;
        IntPtr device = IntPtr.Zero;
        _name = loopback ? "system audio" : "microphone";
        try
        {
            Check(CoCreateInstance(enumeratorClass, IntPtr.Zero, 1, enumeratorId, out enumerator), "Open Windows audio");
            Check(Method<DefaultEndpoint>(enumerator, 4)(enumerator, loopback ? 0 : 1, 0, out device), "Find default audio device");
            Check(Method<Activate>(device, 3)(device, audioId, 1, IntPtr.Zero, out _client), "Activate audio device");
            // Ask the shared Windows audio engine to map channels and convert
            // native sample rates into the same PCM16 format for both devices.
            var format = new WaveFormat { Tag = 1, Channels = 2, Rate = Rate, BytesPerSecond = Rate * 4, Align = 4, Bits = 16 };
            uint flags = AutoConvertPcm | DefaultSrcQuality | (loopback ? Loopback : 0);
            Check(Method<Initialize>(_client, 3)(_client, 0, flags, TimeSpan.TicksPerSecond / 2, 0, format, IntPtr.Zero),
                "Set audio capture format");
            Check(Method<GetService>(_client, 14)(_client, captureId, out _capture), "Get audio capture service");
        }
        catch (COMException error)
        {
            Dispose();
            string help = loopback ? "Check your default playback device." :
                "Check your default microphone and allow desktop apps to use it in Windows privacy settings.";
            throw new InvalidOperationException($"Could not open {_name}. {help} You can also turn audio off. {error.Message}", error);
        }
        finally
        {
            Release(ref device);
            Release(ref enumerator);
        }
    }

    internal void Start()
    {
        _nextFrame = null;
        Check(Method<SimpleMethod>(_client, 12)(_client), $"Reset {_name}");
        Check(Method<SimpleMethod>(_client, 10)(_client), $"Start {_name}");
        _running = true;
    }

    internal void Stop()
    {
        Check(Method<SimpleMethod>(_client, 11)(_client), $"Stop {_name}");
        _running = false;
    }

    internal unsafe void Read(long originTicks, long firstUnwritten, Consume consume)
    {
        var getBuffer = Method<GetBuffer>(_capture, 3);
        var releaseBuffer = Method<UInt32Method>(_capture, 4);
        while (true)
        {
            Check(getBuffer(_capture, out var data, out var frames, out var flags, out _, out var qpcTicks),
                "Read audio from the selected device");
            if (frames == 0)
                return;
            try
            {
                // WASAPI reports the packet start in 100 ns performance-counter
                // units. Ignore small timing jitter but realign after a gap.
                long start = (flags & TimestampError) != 0 || qpcTicks == 0
                    ? Math.Max(_nextFrame ?? 0, firstUnwritten)
                    : (qpcTicks - originTicks) * Rate / TimeSpan.TicksPerSecond;
                if (_nextFrame is long next && Math.Abs(start - next) <= Rate / 500)
                    start = next;
                // A backward clock correction can overlap already mixed PCM.
                // Trim the overlap instead of summing a device with itself.
                int skip = (int)Math.Clamp((_nextFrame ?? start) - start, 0, frames);
                if (skip == frames)
                    continue;
                _nextFrame = start + frames;
                if ((flags & Silent) == 0 && data != IntPtr.Zero)
                    consume(start + skip, new ReadOnlySpan<short>(data.ToPointer(), checked((int)frames * 2))[(skip * 2)..]);
            }
            finally { Check(releaseBuffer(_capture, frames), "Release audio packet"); }
        }
    }

    public void Dispose()
    {
        if (_running)
        {
            _ = Method<SimpleMethod>(_client, 11)(_client);
            _running = false;
        }
        Release(ref _capture);
        Release(ref _client);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint Rate, BytesPerSecond;
        public ushort Align, Bits, ExtraSize;
    }

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoCreateInstance(in Guid clsid, IntPtr outer, uint context, in Guid iid, out IntPtr result);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DefaultEndpoint(IntPtr self, int flow, int role, out IntPtr device);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int Activate(IntPtr self, in Guid iid, uint context, IntPtr parameters, out IntPtr audioClient);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int Initialize(IntPtr self, int shareMode, uint flags, long duration, long periodicity, in WaveFormat format, IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetService(IntPtr self, in Guid iid, out IntPtr service);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetBuffer(IntPtr self, out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out long qpcTicks);
}
