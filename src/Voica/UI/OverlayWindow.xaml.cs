using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Diagnostics;

namespace Voica.UI;

/// <summary>
/// The dictation bubble: always on top, never takes focus. Shows the idle bubble (click to dictate, drag to
/// move), the recording state and the transcribing state in the look the person picked (<see cref="BubbleSkin"/>,
/// designs 1–6), animated every frame from the microphone level. Geometry lives in <see cref="OverlayLayout"/>.
/// </summary>
public partial class OverlayWindow : Window
{
    // Never activate: the bubble must not steal focus, otherwise the Ctrl+V insert (spec §5)
    // would land in the overlay instead of the field the user was typing in.
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private readonly Func<double> _level;
    private readonly Stopwatch _clock = new();
    private double _smoothedLevel;
    private bool _rendering;
    private IntPtr _monitor;
    private BubbleSkin _skin;
    private BubbleStyle _style;
    private Color _accent;
    private bool _elevated;

    /// <summary>Raised when the user discards the recording (× or right click).</summary>
    public event Action? Cancelled;
    /// <summary>Raised when the user finishes the recording (✓ or click).</summary>
    public event Action? Stopped;
    /// <summary>Raised when the idle bubble is clicked (not dragged) — start a dictation.</summary>
    public event Action? Clicked;
    /// <summary>Raised when the bubble was dragged somewhere new (top-left, physical pixels).</summary>
    public event Action<int, int>? BubbleMoved;

    /// <summary>The bubble stays on screen; the recording visual then grows out of it instead of the screen bottom.</summary>
    public bool BubbleMode { get; set; }

    private enum Mode { Hidden, Idle, Recording, Transcribing }
    private Mode _mode = Mode.Hidden;
    private (double Left, double Top, double W, double H)? _bubble;   // the idle bubble's window, physical pixels

    // Drag state (idle bubble only)
    private bool _pressed, _dragging;
    private (int X, int Y) _pressCursor;
    private (int Left, int Top) _pressWindow;

    /// <param name="inputLevel">Reads the current mic peak (0..1) for the recording animation.</param>
    public OverlayWindow(Func<double> inputLevel)
    {
        InitializeComponent();
        _level = inputLevel;
        _style = BubbleStyle.Orb;
        _accent = Colors.DeepSkyBlue;
        _skin = MakeSkin();
        SizeChanged += (_, _) => { if (_mode != Mode.Hidden) Reposition(); };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        int style = GetWindowLong(handle, GWL_EXSTYLE);
        SetWindowLong(handle, GWL_EXSTYLE, style | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
    }

    /// <summary>Switches the look (designs 1–6) and its colour; the current state is redrawn.</summary>
    public void ApplyStyle(BubbleStyle style, Color accent)
    {
        if (style == _style && accent == _accent) return;
        _style = style;
        _accent = accent;
        _skin = MakeSkin();
        switch (_mode)
        {
            case Mode.Idle: Host.Content = _skin.Idle(_elevated); break;
            case Mode.Recording: Host.Content = _skin.Recording(); break;
            case Mode.Transcribing: Host.Content = _skin.Transcribing(); break;
        }
    }

    private BubbleSkin MakeSkin()
    {
        var skin = BubbleSkin.Create(_style, _accent);
        skin.Finish = () => Stopped?.Invoke();
        skin.Cancel = () => Cancelled?.Invoke();
        return skin;
    }

    /// <summary>
    /// The window in front runs as administrator: the hotkey cannot reach it and pasting is blocked. The idle
    /// bubble turns amber and says so; a click still dictates and the text then waits in the clipboard.
    /// </summary>
    public void SetElevatedHint(bool elevated)
    {
        if (_elevated == elevated) return;
        _elevated = elevated;
        if (_mode == Mode.Idle) Show(Mode.Idle, _skin.Idle(elevated), IntPtr.Zero);
    }

    /// <summary>Shows the idle bubble where the user left it.</summary>
    public void ShowIdle()
    {
        if (_mode == Mode.Idle && IsVisible) return;
        Show(Mode.Idle, _skin.Idle(_elevated), IntPtr.Zero);
    }

    /// <summary>Shows the recording state.</summary>
    /// <param name="monitor">The dictation's monitor; <c>default</c> picks it here.</param>
    public void ShowRecording(IntPtr monitor = default) => Show(Mode.Recording, _skin.Recording(), monitor);

    /// <summary>Shows the transcribing state.</summary>
    public void ShowTranscribing(IntPtr monitor = default) => Show(Mode.Transcribing, _skin.Transcribing(), monitor);

    private void Show(Mode mode, FrameworkElement visual, IntPtr monitor)
    {
        _mode = mode;
        if (mode == Mode.Idle) ToolTip = _elevated ? S.BubbleElevatedTip : S.BubbleTip;
        else ToolTip = null;
        Host.Content = visual;
        _clock.Restart();
        _smoothedLevel = 0;
        _skin.Animate(0, 0);
        // The monitor is picked once per appearance, so alt-tabbing mid-dictation doesn't make the bar hop.
        if (!IsVisible) { _monitor = monitor == IntPtr.Zero ? ScreenPlacement.PickMonitor() : monitor; base.Show(); }
        UpdateLayout();
        Reposition();
        StartRendering();
    }

    /// <summary>Hides the bubble.</summary>
    public void HideOverlay()
    {
        _mode = Mode.Hidden;
        StopRendering();
        if (IsVisible) Hide();
    }

    /// <summary>Freezes one frame for the UI render check (CI): time and microphone level are fixed.</summary>
    internal void FreezeFrame(double t, double level)
    {
        StopRendering();
        _skin.Animate(t, level);
        UpdateLayout();
    }

    private void StartRendering()
    {
        if (_rendering) return;
        _rendering = true;
        CompositionTarget.Rendering += OnRendering;
    }

    private void StopRendering()
    {
        if (!_rendering) return;
        _rendering = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        double level = _mode == Mode.Recording ? _level() : 0;
        // Rise fast, fall slowly: the animation follows syllables without flickering.
        _smoothedLevel += (level - _smoothedLevel) * (level > _smoothedLevel ? 0.5 : 0.12);
        _skin.Animate(_clock.Elapsed.TotalSeconds, _smoothedLevel);
    }

    private void Reposition()
    {
        if (_mode == Mode.Idle) { PlaceBubble(); return; }
        if (BubbleMode && _bubble is { } bubble && AnchorToBubble(bubble)) return;
        if (ScreenPlacement.BottomCenter(this, _monitor, OverlayLayout.BottomMargin)) return;

        // No monitor info — fall back to the primary work area in WPF units.
        var area = SystemParameters.WorkArea;
        Left = OverlayLayout.Left(area.Left, area.Width, ActualWidth);
        Top = OverlayLayout.Top(area.Top, area.Height, ActualHeight);
    }

    /// <summary>Puts the idle bubble where the user left it (or bottom center), always fully on a screen.</summary>
    private void PlaceBubble()
    {
        if (!ScreenPlacement.WindowRectPx(this, out _, out _, out int w, out int h)) return;
        double x, y;
        if (Prefs.BubblePosition is { } saved)
        {
            (x, y) = (saved.Left, saved.Top);
        }
        else
        {
            var primary = ScreenPlacement.WorkAreaAt(0, 0);   // the primary monitor starts at (0,0)
            x = OverlayLayout.Left(primary.Left, primary.Width, w);
            y = OverlayLayout.Top(primary.Top, primary.Height, h, OverlayLayout.BottomMargin * ScreenPlacement.Scale(this));
        }
        var placed = ClampToScreen(x, y, w, h);
        ScreenPlacement.MoveTo(this, placed.Left, placed.Top);
        _bubble = (placed.Left, placed.Top, w, h);
    }

    /// <summary>The recording visual grows out of the bubble: same bottom edge, same center.</summary>
    private bool AnchorToBubble((double Left, double Top, double W, double H) bubble)
    {
        if (!ScreenPlacement.WindowRectPx(this, out _, out _, out int w, out int h)) return false;
        var p = OverlayLayout.AnchorBottomCenter(bubble.Left, bubble.Top, bubble.W, bubble.H, w, h);
        var placed = ClampToScreen(p.Left, p.Top, w, h);
        ScreenPlacement.MoveTo(this, placed.Left, placed.Top);
        return true;
    }

    private static (double Left, double Top) ClampToScreen(double x, double y, int w, int h)
    {
        var area = ScreenPlacement.WorkAreaAt((int)(x + w / 2.0), (int)(y + h / 2.0));
        return OverlayLayout.Clamp(x, y, w, h, area.Left, area.Top, area.Width, area.Height);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_mode != Mode.Idle) return;
        if (!ScreenPlacement.WindowRectPx(this, out int left, out int top, out _, out _)) return;
        _pressCursor = ScreenPlacement.CursorPx();
        _pressWindow = (left, top);
        _pressed = true;
        _dragging = false;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_pressed) return;
        var cursor = ScreenPlacement.CursorPx();
        double dx = cursor.X - _pressCursor.X, dy = cursor.Y - _pressCursor.Y;
        double scale = ScreenPlacement.Scale(this);
        if (!_dragging && OverlayLayout.IsClick(dx / scale, dy / scale)) return;
        _dragging = true;
        ScreenPlacement.MoveTo(this, _pressWindow.Left + dx, _pressWindow.Top + dy);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_pressed) return;
        _pressed = false;
        ReleaseMouseCapture();
        e.Handled = true;
        if (!_dragging)
        {
            Clicked?.Invoke();
            return;
        }
        _dragging = false;
        if (!ScreenPlacement.WindowRectPx(this, out int left, out int top, out int w, out int h)) return;
        var placed = ClampToScreen(left, top, w, h);
        ScreenPlacement.MoveTo(this, placed.Left, placed.Top);
        _bubble = (placed.Left, placed.Top, w, h);
        BubbleMoved?.Invoke((int)Math.Round(placed.Left), (int)Math.Round(placed.Top));
    }

}
