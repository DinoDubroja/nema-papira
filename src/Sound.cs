// Plays the alert. MP3s are decoded to WAV by the built-in decoder (NLayer) so playback never
// depends on which codecs Windows has. Volume is applied while decoding. WAVs play directly.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

static class Sound
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "mciSendStringW")]
    static extern int Mci(string cmd, StringBuilder ret, int len, IntPtr cb);
    [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "mciGetErrorStringW")]
    static extern bool MciError(int code, StringBuilder text, int len);

    static bool open;

    static byte[] Head(string file)
    {
        var b = new byte[12];
        using (var f = File.OpenRead(file)) { int n = f.Read(b, 0, 12); }
        return b;
    }
    static bool Has(byte[] h, int at, string s)
    {
        for (int i = 0; i < s.Length; i++) if (h[at + i] != (byte)s[i]) return false;
        return true;
    }

    // Decodes/copies the chosen sound to a ready-to-play WAV at the chosen volume. Returns the WAV path.
    // Non-MP3, non-WAV files are left as-is (handed to Windows' own player).
    public static string Prepare(string file, int volumePercent)
    {
        byte[] h = Head(file);
        string wav = Path.Combine(Path.GetDirectoryName(file), "play.wav");
        if (Has(h, 0, "RIFF") && Has(h, 8, "WAVE"))
        {
            if (volumePercent >= 100) return file;    // no change needed
            WavVolume(file, wav, volumePercent);
            return wav;
        }
        bool otherFormat = Has(h, 4, "ftyp") || Has(h, 0, "OggS") || Has(h, 0, "fLaC") || (h[0] == 0x30 && h[1] == 0x26 && h[2] == 0xB2);
        if (otherFormat) return file;
        double seconds = Mp3ToWav(file, wav, volumePercent);
        Diag.Log("decode", "prepared " + Path.GetFileName(file) + ": " + seconds.ToString("0.00") + " s at " + volumePercent + "%");
        return wav;
    }

    static float Gain(int percent) { return Math.Max(0, Math.Min(100, percent)) / 100f; }

    public static double Mp3ToWav(string mp3, string wav, int volumePercent)
    {
        float gain = Gain(volumePercent);
        using (var m = new NLayer.MpegFile(mp3))
        {
            int ch = m.Channels, rate = m.SampleRate;
            var f = new float[8192 * ch];
            var bytes = new byte[f.Length * 2];
            long total = 0, max = (long)rate * ch * 600;   // ten minutes is plenty for an alert
            using (var o = new BinaryWriter(File.Create(wav)))
            {
                o.Write(new byte[44]);
                int n;
                while (total < max && (n = m.ReadSamples(f, 0, f.Length)) > 0)
                {
                    for (int i = 0; i < n; i++)
                    {
                        int v = (int)Math.Round(f[i] * gain * 32767f);
                        if (v > 32767) v = 32767; else if (v < -32768) v = -32768;
                        bytes[2 * i] = (byte)v; bytes[2 * i + 1] = (byte)(v >> 8);
                    }
                    o.Write(bytes, 0, n * 2);
                    total += n;
                }
                if (total == 0) throw new InvalidDataException("There is no MP3 audio in it.");
                WriteWavHeader(o, (int)(total * 2), ch, rate);
            }
            return (double)total / ch / rate;
        }
    }

    // Scales an existing 16-bit WAV. Falls back to a straight copy for any other WAV shape.
    static void WavVolume(string src, string dst, int volumePercent)
    {
        float gain = Gain(volumePercent);
        byte[] d = File.ReadAllBytes(src);
        int p = 12, dataAt = -1, dataLen = 0; short bits = 16, ch = 2; int rate = 44100;
        while (p + 8 <= d.Length)
        {
            string id = Encoding.ASCII.GetString(d, p, 4);
            int len = BitConverter.ToInt32(d, p + 4);
            if (id == "fmt ") { ch = BitConverter.ToInt16(d, p + 10); rate = BitConverter.ToInt32(d, p + 12); bits = BitConverter.ToInt16(d, p + 22); }
            else if (id == "data") { dataAt = p + 8; dataLen = len; break; }
            p += 8 + len + (len & 1);
        }
        if (dataAt < 0 || bits != 16) { File.Copy(src, dst, true); return; }
        dataLen = Math.Min(dataLen, d.Length - dataAt);
        for (int i = dataAt; i + 1 < dataAt + dataLen; i += 2)
        {
            int v = (int)Math.Round((short)(d[i] | (d[i + 1] << 8)) * gain);
            if (v > 32767) v = 32767; else if (v < -32768) v = -32768;
            d[i] = (byte)v; d[i + 1] = (byte)(v >> 8);
        }
        using (var o = new BinaryWriter(File.Create(dst)))
        {
            o.Write(new byte[44]);
            o.Write(d, dataAt, dataLen);
            WriteWavHeader(o, dataLen, ch, rate);
        }
    }

    static void WriteWavHeader(BinaryWriter o, int dataBytes, int ch, int rate)
    {
        o.Seek(0, SeekOrigin.Begin);
        o.Write(Encoding.ASCII.GetBytes("RIFF")); o.Write(36 + dataBytes);
        o.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); o.Write(16); o.Write((short)1); o.Write((short)ch);
        o.Write(rate); o.Write(rate * ch * 2); o.Write((short)(ch * 2)); o.Write((short)16);
        o.Write(Encoding.ASCII.GetBytes("data")); o.Write(dataBytes);
    }

    public static void Stop()
    {
        try { if (open) { Mci("close np", null, 0, IntPtr.Zero); open = false; } }
        catch (Exception ex) { Diag.Log("stop", "stopping sound: " + ex.Message); }
    }

    // Returns null when it started playing, otherwise the reason it could not.
    public static string Play(string file)
    {
        Stop();
        string why;
        try
        {
            if (!File.Exists(file)) return "the sound file is missing";
            if (Mci("open \"" + file + "\" alias np", null, 0, IntPtr.Zero) == 0)
            {
                open = true;
                if (Mci("play np", null, 0, IntPtr.Zero) == 0) { Diag.Log("play", "playing " + Path.GetFileName(file)); return null; }
            }
            var sb = new StringBuilder(256);
            int e = Mci("status np mode", sb, sb.Capacity, IntPtr.Zero);   // force the last error out
            why = "Windows media player error";
        }
        catch (Exception ex) { why = ex.Message; }
        Stop();
        Diag.Log("play", "could not play " + Path.GetFileName(file) + ": " + why);
        return why;
    }
}
