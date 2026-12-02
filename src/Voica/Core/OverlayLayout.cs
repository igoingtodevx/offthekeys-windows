using System;

namespace Voica;

/// <summary>
/// Pure geometry/level math for the dictation overlay (spec §4.2). Kept out of the window class
/// so the self-test can cover it without any WPF/GUI init.
/// </summary>
public static class OverlayLayout
{
    /// <summary>Gap between the window and the bottom of the work area, in DIPs (the window
    /// carries a transparent margin for its shadow, so the capsule itself sits a bit higher).</summary>
    public const double BottomMargin = 40;

    /// <summary>Wave bar geometry (DIPs), matching the macOS HUD: 7 bars, 3 wide, 5 apart.</summary>
    public const double MinBarHeight = 3;
    public const double MaxBarHeight = 22;
    public const double BarWidth = 3;
    public const double BarGap = 5;

    /// <summary>Relative weights of the wave bars — the middle ones swing widest.</summary>
    public static readonly double[] BarWeights = { 0.45, 0.65, 0.85, 1.0, 0.85, 0.65, 0.45 };

    /// <summary>Horizontal position that centers a window of <paramref name="width"/> in the work area.</summary>
    public static double Left(double workLeft, double workWidth, double width) =>
        workLeft + (workWidth - width) / 2;

    /// <summary>Vertical position that pins a window of <paramref name="height"/> above the work area's bottom.</summary>
    public static double Top(double workTop, double workHeight, double height, double margin = BottomMargin) =>
        workTop + workHeight - height - margin;

    /// <summary>
    /// Maps a linear peak amplitude (0..1) to a 0..1 bar scale. Speech peaks sit low in the linear
    /// range, so a square-root curve with a little gain makes normal speech fill the wave.
    /// </summary>
    public static double BarScale(double linearPeak)
    {
        if (double.IsNaN(linearPeak) || linearPeak <= 0) return 0;
        return Math.Clamp(Math.Sqrt(Math.Min(linearPeak, 1.0)) * 1.3, 0, 1);
    }

    /// <summary>A press that moved less than this many units in both directions is a click, not a drag.</summary>
    public const double ClickSlop = 4;

    /// <summary>True when a mouse press on the bubble was a click rather than the start of a drag.</summary>
    public static bool IsClick(double dx, double dy) => Math.Abs(dx) < ClickSlop && Math.Abs(dy) < ClickSlop;

    /// <summary>
    /// Moves a window of the given size fully inside a work area (any unit, as long as all values share it):
    /// a bubble left on a monitor that is gone, or beyond a resolution that shrank, comes back into view.
    /// </summary>
    public static (double Left, double Top) Clamp(double left, double top, double width, double height,
        double areaLeft, double areaTop, double areaWidth, double areaHeight) =>
        (Math.Clamp(left, areaLeft, Math.Max(areaLeft, areaLeft + areaWidth - width)),
         Math.Clamp(top, areaTop, Math.Max(areaTop, areaTop + areaHeight - height)));

    /// <summary>
    /// Where the wider recording bar goes so that it grows out of the bubble: same bottom edge, same center.
    /// </summary>
    public static (double Left, double Top) AnchorBottomCenter(double bubbleLeft, double bubbleTop, double bubbleSize,
        double width, double height) =>
        (bubbleLeft + bubbleSize / 2 - width / 2, bubbleTop + bubbleSize - height);

    /// <summary>The same for a bubble that is not square (the pill, the slim bar).</summary>
    public static (double Left, double Top) AnchorBottomCenter(double bubbleLeft, double bubbleTop, double bubbleWidth,
        double bubbleHeight, double width, double height) =>
        (bubbleLeft + bubbleWidth / 2 - width / 2, bubbleTop + bubbleHeight - height);

    /// <summary>Height of one wave bar for the given scale (0..1) and bar weight.</summary>
    public static double BarHeight(double scale, double weight) =>
        MinBarHeight + (MaxBarHeight - MinBarHeight) * Math.Clamp(scale, 0, 1) * weight;
}
