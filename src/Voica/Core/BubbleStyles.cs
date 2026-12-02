using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Voica;

/// <summary>The six looks of the dictation bubble (designs 1–6, picked in Settings).</summary>
public enum BubbleStyle { Orb, Pill, Slim, Dot, Speech, Ring }

/// <summary>Names, storage and default colours of the bubble styles.</summary>
public static class BubbleStyles
{
    public static IReadOnlyList<BubbleStyle> All { get; } =
        new[] { BubbleStyle.Orb, BubbleStyle.Pill, BubbleStyle.Slim, BubbleStyle.Dot, BubbleStyle.Speech, BubbleStyle.Ring };

    /// <summary>Accent swatches offered in Settings.</summary>
    public static IReadOnlyList<string> Swatches { get; } =
        new[] { "#4FB3FF", "#30B7E6", "#8B7CFF", "#3DDC97", "#FF8A3D", "#F2F2F2" };

    public static string ToStorage(BubbleStyle style) => style.ToString().ToLowerInvariant();

    public static BubbleStyle Parse(string? value) =>
        All.FirstOrDefault(s => string.Equals(ToStorage(s), value, StringComparison.OrdinalIgnoreCase), BubbleStyle.Orb);

    /// <summary>The speech bubble wears Dictate's own blue; every other style starts with a calm sky blue.</summary>
    public static string DefaultAccent(BubbleStyle style) => style == BubbleStyle.Speech ? "#30B7E6" : "#4FB3FF";

    /// <summary>"#RRGGBB" → bytes; anything else falls back to the style's default accent.</summary>
    public static (byte R, byte G, byte B) ParseAccent(string? hex, BubbleStyle style)
    {
        if (TryHex(hex, out var rgb)) return rgb;
        TryHex(DefaultAccent(style), out rgb);
        return rgb;
    }

    private static bool TryHex(string? hex, out (byte R, byte G, byte B) rgb)
    {
        rgb = default;
        if (hex is null || hex.Length != 7 || hex[0] != '#') return false;
        if (!int.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v)) return false;
        rgb = ((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }
}

/// <summary>
/// Animation math for the bubble skins, kept free of WPF so it can be tested: everything is a function of the
/// time since the state started (seconds) and the smoothed microphone level (0..1).
/// </summary>
public static class BubbleMath
{
    /// <summary>A smooth 0..1..0 wave with the given period.</summary>
    public static double Pulse(double t, double period, double offset = 0) =>
        0.5 - 0.5 * Math.Cos(2 * Math.PI * (t / period + offset));

    /// <summary>Maps the microphone level onto a size between <paramref name="min"/> and <paramref name="max"/>.</summary>
    public static double LevelScale(double level, double min, double max) =>
        min + (max - min) * OverlayLayout.BarScale(level);

    /// <summary>
    /// Heights of a row of level bars: the voice sets how tall they get, a travelling wave keeps them alive, and a
    /// small idle wobble shows the recording runs even in silence.
    /// </summary>
    public static double[] Bars(double t, double level, int count, double min, double max)
    {
        double scale = OverlayLayout.BarScale(level);
        var heights = new double[count];
        for (int i = 0; i < count; i++)
        {
            double wave = 0.55 + 0.45 * Math.Sin(2 * Math.PI * (t * 1.6) + i * 0.9);
            double wobble = 0.10 + 0.08 * Math.Sin(2 * Math.PI * (t * 0.8) + i * 1.7);
            double v = Math.Clamp(scale * wave + wobble, 0, 1);
            heights[i] = min + (max - min) * v;
        }
        return heights;
    }

    /// <summary>Progress 0..1 of a repeating ripple (restarts every <paramref name="period"/>; offset in periods).</summary>
    public static double Ripple(double t, double period, double offset)
    {
        double p = t / period + offset;
        return p - Math.Floor(p);
    }

    /// <summary>Recording time as m:ss.</summary>
    public static string Elapsed(double seconds)
    {
        int s = Math.Max(0, (int)seconds);
        return $"{s / 60}:{s % 60:00}";
    }
}
