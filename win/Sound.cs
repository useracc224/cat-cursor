using System.Runtime.InteropServices;
using System.Text;

namespace CatCursor;

static class Meow
{
    /// Builds the meow in code: a buzzy voice through two moving resonances ("mi-a-u"). Same as Sound.swift.
    public static MemoryStream Sound()
    {
        const double rate = 44100; const int n = (int)(rate * 0.75);
        var samples = new double[n]; double phase = 0;
        static double Curve((double X, double Y)[] keys, double u)
        {
            for (var i = 1; i < keys.Length; i++) if (u <= keys[i].X) return keys[i - 1].Y + (keys[i].Y - keys[i - 1].Y) * (u - keys[i - 1].X) / (keys[i].X - keys[i - 1].X);
            return keys[^1].Y;
        }
        double[] y1 = [0, 0], y2 = [0, 0];
        (double, double)[] pitches = [(0, 480), (0.3, 720), (0.6, 660), (1, 400)], lows = [(0, 420), (0.35, 1050), (0.65, 950), (1, 480)], highs = [(0, 2500), (0.35, 1900), (1, 1000)], loud = [(0, 0), (0.1, 0.5), (0.3, 1), (0.65, 0.8), (1, 0)];
        for (var i = 0; i < n; i++)
        {
            var u = (double)i / n;
            phase += Curve(pitches, u) * (1 + 0.012 * Math.Sin(u * 45)) / rate;
            var voice = 2 * (phase - Math.Floor(phase)) - 1 + Rand.In(-0.06, 0.06);
            double Resonate(double[] y, double f, double width)
            {
                var r = Math.Exp(-Math.PI * width / rate); var o = (1 - r) * voice + 2 * r * Math.Cos(2 * Math.PI * f / rate) * y[0] - r * r * y[1];
                y[1] = y[0]; y[0] = o; return o;
            }
            samples[i] = (Resonate(y1, Curve(lows, u), 140) + 0.6 * Resonate(y2, Curve(highs, u), 220)) * Curve(loud, u);
        }
        var peak = samples.Max(Math.Abs);
        var wav = new MemoryStream();
        using (var w = new BinaryWriter(wav, Encoding.ASCII, true))
        {
            w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write((int)rate); w.Write((int)rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data"u8); w.Write(n * 2);
            foreach (var s in samples) w.Write((short)(s / peak * 0.5 * 32767));
        }
        wav.Position = 0;
        return wav;
    }
}

/// Tells when the output volume or mute changes, but not when another device takes over.
sealed class VolumeWatcher
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator { void Skip(); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice? device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        [PreserveSig] int Activate(in Guid id, int context, nint options, [MarshalAs(UnmanagedType.IUnknown)] out object? made);
        void Skip();
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        void Skip1(); void Skip2(); void Skip3(); void Skip4(); void Skip5(); void Skip6();
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        void Skip7(); void Skip8(); void Skip9(); void Skip10(); void Skip11();
        [PreserveSig] int GetMute(out int mute);
    }

    readonly IEnumerator devices = (IEnumerator)new Enumerator();
    (string Id, float Level, int Mute)? last;

    /// Call it a few times a second.
    public bool Changed()
    {
        var now = Read(); var changed = now is { } n && last is { } l && n.Id == l.Id && n != l;
        last = now; return changed;
    }

    (string Id, float Level, int Mute)? Read()
    {
        if (devices.GetDefaultAudioEndpoint(0, 1, out var device) != 0 || device == null) return null; // no speakers
        object? made = null;
        try
        {
            device.GetId(out var id);
            if (device.Activate(typeof(IVolume).GUID, 23, 0, out made) != 0 || made is not IVolume v) return null;
            v.GetMasterVolumeLevelScalar(out var level); v.GetMute(out var mute);
            return (id, level, mute);
        }
        finally { if (made != null) Marshal.ReleaseComObject(made); Marshal.ReleaseComObject(device); }
    }
}
