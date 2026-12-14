using System.Runtime.InteropServices;

namespace DesktopTools.Native;

public sealed partial class AudioSessionService
{
    /// <summary>Returns endpoint activity, not a guarantee that a recording contains audio.</summary>
    public double ReadPeakLevel(bool microphone)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        using var meter = new PeakMeter(microphone);
        return meter.Read();
    }

    // Keep endpoint activation off the per-frame path. Rebind periodically so
    // Windows default-device changes and disconnected devices recover on their own.
    internal sealed class PeakMeter(bool microphone, string? endpointId = null) : IDisposable
    {
        private object? meter;
        private long nextBind;
        public double Read()
        {
            long now = Environment.TickCount64;
            if (now >= nextBind)
            {
                Dispose();
                nextBind = now + 2000;
                meter = OpenMeter(microphone, endpointId);
            }
            if (meter == null) return 0;
            int result = ((IAudioMeterInformation)meter).GetPeakValue(out float peak);
            if (result < 0) { Dispose(); Check(result); }
            return Math.Clamp(peak, 0, 1);
        }
        public void Dispose() { Release(meter); meter = null; }
    }

    private static object? OpenMeter(bool microphone, string? endpointId)
    {
        IMMDeviceEnumerator? devices = null; IMMDevice? device = null;
        try
        {
            devices = CreateEnumerator();
            int result = string.IsNullOrEmpty(endpointId)
                ? devices.GetDefaultAudioEndpoint(microphone ? 1 : 0, 1, out device)
                : devices.GetDevice(endpointId, out device);
            if (result == unchecked((int)0x80070490)) return null;
            Check(result);
            var iid = typeof(IAudioMeterInformation).GUID;
            Check(device.Activate(ref iid, 23, IntPtr.Zero, out var meterObject));
            return meterObject;
        }
        finally { Release(device); Release(devices); }
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
        [PreserveSig] int GetMeteringChannelCount(out uint count);
        [PreserveSig] int GetChannelsPeakValues(uint count, IntPtr peaks);
        [PreserveSig] int QueryHardwareSupport(out uint mask);
    }
}
