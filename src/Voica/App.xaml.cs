using System;
using System.Threading;
using System.Windows;
using Voica.UI;

namespace Voica;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private TrayIconController? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Single instance: a named mutex keeps only one Voica running per user session.
        _singleInstance = new Mutex(initiallyOwned: true, name: "Offthekeys.SingleInstance.Mutex", out bool isNew);
        if (!isNew)
        {
            Shutdown();
            return;
        }

        // Renamed from Dictate Desktop (1.2.0): stop the old app, move its data and autostart — before anything
        // reads settings or writes the log.
        LegacyMigration.Run();
        Paths.EnsureCreated();
        if (LegacyMigration.Report is { } report) Log.Info(report);
        HotkeyBinding.GermanNames = Loc.IsGerman;

        // Before anything else can go missing: hold our unpacked native libraries against a temp
        // clean-up for the life of the process (see NativeLibs).
        NativeLibs.Pin();

        // ONNX Runtime (inside sherpa-onnx, used by the silence gate) has ETW telemetry switched on in its
        // official Windows builds. Off, once, before anything loads a model.
        if (OrtTelemetry.DisableProcessWide()) Log.Info("onnx runtime telemetry: off");

        // Audio retention cleanup on launch (spec §8).
        Retention.RunOnLaunch();

        _tray = new TrayIconController();
        _tray.Initialize();

        // Once the tray is up and nobody is waiting: the first dictation should not pay for the
        // clipboard's owner window (spec §5).
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(ClipboardKeeper.Warm));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
