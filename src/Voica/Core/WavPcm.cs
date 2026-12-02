using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Voica;

/// <summary>
/// Minimal PCM WAV I/O for the silence gate: reads the recorder's 16 kHz mono 16-bit files as floats and
/// writes chosen sample ranges back out (Dictate's <c>AudioWav.write</c> with ranges).
/// </summary>
public static class WavPcm
{
    public const int SampleRate = 16000;

    /// <summary>Reads a 16 kHz mono 16-bit PCM WAV into floats in [-1, 1). Throws on any other format.</summary>
    public static float[] ReadMono16k(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "RIFF") throw new InvalidDataException("not a RIFF file");
        reader.ReadInt32();
        if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "WAVE") throw new InvalidDataException("not a WAVE file");

        bool formatOk = false;
        while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
        {
            var id = Encoding.ASCII.GetString(reader.ReadBytes(4));
            int size = reader.ReadInt32();
            if (id == "fmt ")
            {
                var fmt = reader.ReadBytes(size);
                short format = BitConverter.ToInt16(fmt, 0), channels = BitConverter.ToInt16(fmt, 2), bits = BitConverter.ToInt16(fmt, 14);
                int rate = BitConverter.ToInt32(fmt, 4);
                if (format != 1 || channels != 1 || bits != 16 || rate != SampleRate)
                    throw new InvalidDataException($"expected 16 kHz mono 16-bit PCM, got {rate} Hz, {channels} ch, {bits} bit, format {format}");
                formatOk = true;
            }
            else if (id == "data")
            {
                if (!formatOk) throw new InvalidDataException("data chunk before fmt chunk");
                long available = reader.BaseStream.Length - reader.BaseStream.Position;
                int bytes = (int)Math.Min(size < 0 ? available : size, available);
                var raw = reader.ReadBytes(bytes - bytes % 2);
                var samples = new float[raw.Length / 2];
                for (int i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(raw, i * 2) / 32768f;
                return samples;
            }
            else
            {
                reader.BaseStream.Seek(size + (size & 1), SeekOrigin.Current);
            }
        }
        throw new InvalidDataException("no data chunk");
    }

    /// <summary>Writes the given [Start, End) sample ranges, in order, as one 16-bit mono PCM WAV.</summary>
    public static void WriteRanges(float[] samples, int sampleRate, IReadOnlyList<(int Start, int End)> ranges, string outPath)
    {
        long count = 0;
        foreach (var (s, e) in ranges) count += Math.Max(0, e - s);
        long dataBytes = count * 2;

        using var w = new BinaryWriter(File.Create(outPath));
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write((int)(36 + dataBytes)); w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(sampleRate); w.Write(sampleRate * 2); w.Write((short)2); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write((int)dataBytes);
        foreach (var (s, e) in ranges)
            for (int i = Math.Max(0, s); i < Math.Min(e, samples.Length); i++)
                w.Write((short)Math.Clamp((int)Math.Round(samples[i] * 32768f), short.MinValue, short.MaxValue));
    }
}
