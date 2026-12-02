using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Voica;

/// <summary>
/// Custom entry point. The <c>--test-all</c> self-test (spec §12) runs here before any
/// WPF/GUI or network initialization, so it is safe to run headless in CI.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--test-all", StringComparer.OrdinalIgnoreCase))
        {
            // This is a GUI-subsystem (WinExe) app, so attach to the launching console
            // to make self-test output visible when run from a terminal / CI.
            AttachConsole(AttachParentProcess);
            return SelfTest.Run() ? 0 : 1;
        }

        // Rule-check tool (spec §6.2/§6.3/§6.4): run the text rules over a corpus of past
        // dictations and print only the lines they changed. Unit tests do not catch these defects —
        // on macOS 172 of them were green while a run over live dictations found five in a row — so
        // every threshold change has to be justified over the whole history first.
        int corpusArg = Array.FindIndex(args, a => a.Equals("--normalize-corpus", StringComparison.OrdinalIgnoreCase));
        if (corpusArg >= 0)
        {
            AttachConsole(AttachParentProcess);
            return NormalizeCorpus(corpusArg + 1 < args.Length ? args[corpusArg + 1] : null);
        }

        // Network diagnostic (spec §9.5, kept documented per §12): hit all three destinations —
        // recognition (§2), the model download (§2.5), the update check (§10) — and print what
        // each of them would tell the user. Behind scripts/fake-proxy.ps1 with VOICA_PROXY set,
        // this is the check that every one of them names the proxy; unit tests cannot see it,
        // and on macOS three of the four surfaces were wrong while the tests stayed green.
        // Clipboard diagnostic (spec §5, kept documented per §12): what is on the clipboard right
        // now, which of it can be saved, how long that takes — then one full loan and return, with a
        // byte-for-byte comparison. Copy the thing you doubt (an Excel range, a screenshot, files) and
        // run it: this is the answer to "will MY clipboard survive a dictation".
        if (args.Contains("--probe-clipboard", StringComparer.OrdinalIgnoreCase))
        {
            AttachConsole(AttachParentProcess);
            //   --leave-out "A;B"   try a different set of formats that are not put back ("" = none)
            int leaveOut = Array.FindIndex(args, a => a.Equals("--leave-out", StringComparison.OrdinalIgnoreCase));
            if (leaveOut >= 0 && leaveOut + 1 < args.Length)
                ClipboardKeeper.LeftOut = new System.Collections.Generic.HashSet<string>(
                    args[leaveOut + 1].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                    StringComparer.OrdinalIgnoreCase);
            return ProbeClipboard();
        }

        if (args.Contains("--probe-net", StringComparer.OrdinalIgnoreCase))
        {
            AttachConsole(AttachParentProcess);
            return ProbeNet().GetAwaiter().GetResult();
        }

        // Settings-window diagnostic (spec §11.4, kept documented per §12): the tab sizing rules —
        // the window grows AND shrinks, and a window opened straight at a tab is sized for THAT
        // tab — cannot be checked by reading XAML. Reading the height back is the check.
        //   --probe-settings all   cycle every tab, printing the window size
        //   --probe-settings <n>   open straight at tab n, the way the tray does, and hold it
        int probeArg = Array.FindIndex(args, a => a.Equals("--probe-settings", StringComparison.OrdinalIgnoreCase));
        if (probeArg >= 0)
        {
            AttachConsole(AttachParentProcess);
            return ProbeSettings(probeArg + 1 < args.Length ? args[probeArg + 1] : "all");
        }

        // --render-ui <dir> [de|en]: renders the Settings tabs and the bubble states to PNGs for a visual check
        // (CI uploads them). Picks the UI language first, before any string is read.
        int renderArg = Array.FindIndex(args, a => a.Equals("--render-ui", StringComparison.OrdinalIgnoreCase));
        if (renderArg >= 0 && renderArg + 1 < args.Length)
        {
            AttachConsole(AttachParentProcess);
            var lang = renderArg + 2 < args.Length ? args[renderArg + 2] : "de";
            System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = new System.Globalization.CultureInfo(lang == "en" ? "en-US" : "de-DE");
            System.Threading.Thread.CurrentThread.CurrentUICulture = System.Globalization.CultureInfo.DefaultThreadCurrentUICulture;
            HotkeyBinding.GermanNames = Loc.IsGerman;
            if (renderArg + 3 < args.Length && double.TryParse(args[renderArg + 3], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var scale) && scale is >= 1 and <= 4)
                _renderScale = scale;
            return RenderUi(args[renderArg + 1]);
        }

        if (args.Contains("--test-bubble", StringComparer.OrdinalIgnoreCase))
        {
            AttachConsole(AttachParentProcess);
            return UI.BubbleInteractionTest.Run();
        }
        if (args.Contains("--bubble-test-target", StringComparer.OrdinalIgnoreCase))
            return UI.BubbleInteractionTest.RunTarget();

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }

    private static int RenderUi(string dir)
    {
        Directory.CreateDirectory(dir);
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        InstallTheme(app);
        int exit = 0;
        app.Startup += async (_, _) =>
        {
            try
            {
                var settings = new UI.SettingsWindow(() => { });
                settings.Show();
                for (int i = 0; i < settings.TabCount; i++)
                {
                    settings.SelectTab(i);
                    await System.Threading.Tasks.Task.Delay(700);
                    SavePng(settings, Path.Combine(dir, $"settings-{i}.png"));
                    if (settings.CurrentTabContent() is { } tab) SaveElementPng(tab, settings.ActualWidth, Path.Combine(dir, $"settings-{i}-full.png"));
                }
                settings.Close();

                // Every bubble style in every state, one frozen frame each (level 0.55 = normal speech).
                foreach (var style in BubbleStyles.All)
                {
                    var overlay = new UI.OverlayWindow(() => 0.55) { BubbleMode = true };
                    var (r, g, b) = BubbleStyles.ParseAccent(null, style);
                    overlay.ApplyStyle(style, System.Windows.Media.Color.FromRgb(r, g, b));
                    string name = BubbleStyles.ToStorage(style);
                    overlay.ShowIdle();
                    overlay.FreezeFrame(0.8, 0);
                    await System.Threading.Tasks.Task.Delay(300);
                    SavePng(overlay, Path.Combine(dir, $"bubble-{name}-1-idle.png"));
                    overlay.SetElevatedHint(true);
                    overlay.FreezeFrame(0.8, 0);
                    await System.Threading.Tasks.Task.Delay(200);
                    SavePng(overlay, Path.Combine(dir, $"bubble-{name}-2-idle-admin.png"));
                    overlay.SetElevatedHint(false);
                    overlay.ShowRecording();
                    overlay.FreezeFrame(0.45, 0.55);
                    await System.Threading.Tasks.Task.Delay(300);
                    SavePng(overlay, Path.Combine(dir, $"bubble-{name}-3-recording.png"));
                    overlay.ShowTranscribing();
                    overlay.FreezeFrame(0.35, 0);
                    await System.Threading.Tasks.Task.Delay(300);
                    SavePng(overlay, Path.Combine(dir, $"bubble-{name}-4-transcribing.png"));
                    overlay.Close();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"render failed: {ex}");
                exit = 1;
            }
            app.Shutdown(exit);
        };
        return app.Run();
    }

    /// <summary>The same look as App.xaml for the diagnostic apps (render check, settings probe).</summary>
    private static void InstallTheme(System.Windows.Application app)
    {
        app.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ThemesDictionary { Theme = Wpf.Ui.Appearance.ApplicationTheme.Light });
        app.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ControlsDictionary());
    }

    private static double _renderScale = 1;

    /// <summary>Renders an element at its full desired height (a tab that scrolls on a small screen).</summary>
    private static void SaveElementPng(System.Windows.FrameworkElement element, double width, string path)
    {
        double scale = Math.Max(System.Windows.Media.VisualTreeHelper.GetDpi(element).DpiScaleX, _renderScale);
        element.Measure(new System.Windows.Size(width, double.PositiveInfinity));
        var size = element.DesiredSize;
        element.Arrange(new System.Windows.Rect(size));
        element.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(size.Width * scale)), Math.Max(1, (int)Math.Ceiling(size.Height * scale)),
            96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
        var visual = new System.Windows.Media.DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(System.Windows.Media.Brushes.White, null, new System.Windows.Rect(size));
            dc.DrawRectangle(new System.Windows.Media.VisualBrush(element), null, new System.Windows.Rect(size));
        }
        bitmap.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
        Console.WriteLine($"rendered {Path.GetFileName(path)} ({size.Width:F0}x{size.Height:F0})");
    }

    private static void SavePng(System.Windows.Window window, string path)
    {
        window.UpdateLayout();
        var content = (System.Windows.FrameworkElement)window.Content;
        double scale = Math.Max(System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX, _renderScale);
        // The whole window, so a content margin (the overlay's shadow room) is inside the picture.
        double w = Math.Max(window.ActualWidth, content.ActualWidth + content.Margin.Left + content.Margin.Right);
        double h = Math.Max(window.ActualHeight, content.ActualHeight + content.Margin.Top + content.Margin.Bottom);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(w * scale)), Math.Max(1, (int)Math.Ceiling(h * scale)),
            96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
        Console.WriteLine($"rendered {Path.GetFileName(path)} ({content.ActualWidth:F0}x{content.ActualHeight:F0})");
    }

    private static int NormalizeCorpus(string? path)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { /* no console attached */ }

        if (path is null || !File.Exists(path))
        {
            Console.WriteLine($"usage: Voica.exe --normalize-corpus <file>  (one dictation per line){(path is null ? "" : $"\nnot found: {path}")}");
            return 2;
        }

        var vocabulary = Prefs.Vocabulary;
        Console.WriteLine($"vocabulary: {vocabulary}");
        Console.WriteLine($"rules: terms={Prefs.FixTermsByRules}");
        int lines = 0, changed = 0;
        foreach (var line in File.ReadAllLines(path))
        {
            if (line.Length == 0) continue;
            lines++;
            // The whole rule chain in delivery order (spec §6.3 → §6.2 → §6.4), and it obeys the
            // switches (spec §6.5): a measurement that ignores them shows something other than what
            // the user actually gets.
            var fixedLine = line;
            if (Prefs.FixTermsByRules) fixedLine = TermFix.Apply(fixedLine, vocabulary);
            if (string.Equals(fixedLine, line, StringComparison.Ordinal)) continue;
            changed++;
            Console.WriteLine($"--- {line}");
            Console.WriteLine($"+++ {fixedLine}");
        }
        Console.WriteLine($"{lines} lines, {changed} changed");
        return 0;
    }

    /// <summary>
    /// Walks every network surface once and prints what each would say (spec §9.5). Needs the
    /// saved Groq key to reach the cloud ones; without one they fail on the key, which still
    /// exercises the wording. A real (short, silent) recognition request is sent.
    /// </summary>
    private static async System.Threading.Tasks.Task<int> ProbeNet()
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        var groq = GroqClient.Endpoint;
        var route = Net.Resolve(groq);
        Console.WriteLine($"route: {route.Source} {(route.Address is null ? "" : route.Address.Host + ":" + route.Address.Port)}");

        var key = KeyStore.Load() ?? "sk-probe-not-a-real-key";

        var validation = await GroqClient.ValidateKeyAsync(key);
        Console.WriteLine($"key check     : {validation.Message}");

        var chat = await GroqClient.CheckChatModelAsync(key);
        Console.WriteLine($"chat model    : {chat.Problem ?? (chat.SteppedFrom is null ? $"ok ({chat.Model})" : $"ok ({chat.SteppedFrom} refused → {chat.Model})")}");

        try
        {
            var result = await GroqClient.TranscribeAsync(SilenceWav(), key, null);
            Console.WriteLine($"dictation     : ok ({result.Text.Length} chars)");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"dictation     : {ex.Message}");
        }

        var update = await Updater.CheckAsync();
        Console.WriteLine($"update check  : {update.Message ?? update.Outcome.ToString()}");

        return 0;
    }

    /// <summary>
    /// Shows the Settings window on its own so its tabs can be measured and shot.
    ///
    /// ⚠️ The window is built inside <c>Startup</c>, not before <c>Run()</c>. Only once the
    /// dispatcher is running does the thread have WPF's synchronization context — and without it
    /// the async work the window starts in its constructor never comes back to the UI thread, so
    /// the chat-model check sits at "Checking model availability…" for ever and the shot is of a
    /// window that never finished loading. The probe has to behave like the app, or it measures
    /// itself.
    /// </summary>
    private static int ProbeSettings(string what)
    {
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        InstallTheme(app);

        app.Startup += (_, _) =>
        {
            var window = new UI.SettingsWindow(() => { });

            if (int.TryParse(what, out var only))
            {
                // The tray's order: the tab is chosen before the window is shown (spec §11.4).
                window.SelectTab(only);
                window.Show();
                Console.WriteLine($"tab {only}: {window.ActualWidth:F0}x{window.ActualHeight:F0} on first show");
                var hold = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
                hold.Tick += (_, _) =>
                {
                    Console.WriteLine($"tab {only}: {window.ActualWidth:F0}x{window.ActualHeight:F0} after settling");
                    app.Shutdown();
                };
                hold.Start();
            }
            else
            {
                window.Show();
                int i = 0;
                var cycle = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                cycle.Tick += (_, _) =>
                {
                    if (i > 0) Console.WriteLine($"tab {i - 1}: {window.ActualWidth:F0}x{window.ActualHeight:F0}");
                    if (i >= 6) { app.Shutdown(); return; }
                    window.SelectTab(i++);
                };
                cycle.Start();
            }
        };

        return app.Run();
    }

    private static int ProbeClipboard()
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        ClipboardKeeper.Warm();   // as the app does at start: the window is not part of what is measured
        var report = new System.Collections.Generic.List<ClipboardKeeper.FormatInfo>();
        var deciding = System.Diagnostics.Stopwatch.StartNew();
        var before = ClipboardKeeper.TryCapture(out var reason, report);
        deciding.Stop();
        foreach (var f in report)
            Console.WriteLine($"  {f.Status,-14} {f.Bytes,12:N0}  {f.Name}");
        if (before is null)
        {
            Console.WriteLine($"cannot be kept: {reason} (decided in {deciding.ElapsedMilliseconds} ms) — a dictation would leave its text in the clipboard");
            return 1;
        }
        Console.WriteLine($"saved {before.Formats} formats, {before.Bytes:N0} bytes; read in {before.Took.TotalMilliseconds:F0} ms"
            + $" (opening took {before.OpenTook.TotalMilliseconds:F0} ms, not counted)");
        if (before.Problem is not null)
            Console.WriteLine($"a dictation would NOT keep it: {before.Problem}");

        var sequence = ClipboardKeeper.SetTemporaryText("Voica clipboard probe");
        if (sequence == 0) { Console.WriteLine("could not write the clipboard"); return 1; }
        bool restored = ClipboardKeeper.Restore(before, sequence, out var why);
        if (!restored) { Console.WriteLine($"not restored: {why}"); return 1; }

        var after = ClipboardKeeper.TryCapture(out var afterReason, new System.Collections.Generic.List<ClipboardKeeper.FormatInfo>());
        bool same = after is not null && ClipboardKeeper.SameContents(before, after);
        Console.WriteLine(same ? "lent and returned: identical" : $"lent and returned: DIFFERENT ({afterReason ?? "contents differ"})");
        return same && before.Problem is null ? 0 : 1;
    }

    /// <summary>A second of silence as a WAV file, so the probe can post a real request.</summary>
    private static string SilenceWav()
    {
        var path = Path.Combine(Path.GetTempPath(), "voica-probe.wav");
        const int rate = 16000, seconds = 1;
        int data = rate * 2 * seconds;
        using var w = new BinaryWriter(File.Create(path));
        w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + data);
        w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(data);
        w.Write(new byte[data]);
        return path;
    }

    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);
}
