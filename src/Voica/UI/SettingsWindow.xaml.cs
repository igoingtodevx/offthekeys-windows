using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Voica.UI;

/// <summary>
/// Settings window (spec §3–§11). All settings apply immediately; the Groq API key applies only on
/// Save (spec §9). Also hosts "Delete all data" with random-phrase confirmation (spec §11).
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly Action _onHotkeyChanged;
    private bool _loaded;

    public SettingsWindow(Action onHotkeyChanged)
    {
        _onHotkeyChanged = onHotkeyChanged;
        InitializeComponent();
        // Never taller than the screen: the tabs scroll instead of being cut off (small laptop screens).
        MaxHeight = Math.Max(400, SystemParameters.WorkArea.Height - 24);
        LoadFromPrefs();
    }

    private void LoadFromPrefs()
    {
        _loaded = false;

        ModeCombo.ItemsSource = new[] { S.ModeHybrid, S.ModePtt, S.ModeToggle };
        ModeCombo.SelectedIndex = Prefs.Mode switch { DictationMode.Ptt => 1, DictationMode.Toggle => 2, _ => 0 };

        KeyCombo.ItemsSource = HotkeyBinding.Presets.Select(p => p.DisplayName()).ToList();
        RefreshHotkeyUi();

        OutputCombo.ItemsSource = new[] { S.OutputInsert, S.OutputWindow };
        OutputCombo.SelectedIndex = Prefs.Output == OutputMode.Insert ? 0 : 1;
        KeepClipboardCheck.IsChecked = Prefs.KeepTextInClipboard;
        ClipboardHistoryCheck.IsChecked = Prefs.ClipboardHistory;

        // Cloud STT model / language (spec §2); order matches GroqClient's arrays.
        DoubleTapCheck.IsChecked = Prefs.DoubleTapToStart;
        RefreshDoubleTapVisibility();
        OverlayCheck.IsChecked = Prefs.ShowOverlay;
        SttModelCombo.ItemsSource = new[] { S.SttTurbo, S.SttLarge };
        SttModelCombo.SelectedIndex = Array.IndexOf(GroqClient.SttModels, Prefs.SttModel);
        // Auto-detect first, then the languages sorted by their displayed name; selection goes by code.
        LanguageCombo.DisplayMemberPath = "Value";
        LanguageCombo.SelectedValuePath = "Key";
        LanguageCombo.ItemsSource = GroqClient.Languages.Take(1)
            .Concat(GroqClient.Languages.Skip(1).OrderBy(S.LanguageLabel, StringComparer.CurrentCultureIgnoreCase))
            .Select(code => new KeyValuePair<string, string>(code, S.LanguageLabel(code)))
            .ToList();
        LanguageCombo.SelectedValue = Prefs.Language;

        StoreHistoryCheck.IsChecked = Prefs.StoreHistory;
        StoreAudioCheck.IsChecked = Prefs.StoreAudio;
        StoreAudioCheck.IsEnabled = Prefs.StoreHistory;   // audio is kept only with its dictation
        SystemProxyCheck.IsChecked = Prefs.UseSystemProxy;
        RefreshProxyRoute();
        NotifyInsertCheck.IsChecked = Prefs.NotifyOnInsert;
        CheckUpdatesCheck.IsChecked = Prefs.CheckUpdatesOnLaunch;
        AboutVersionText.Text = string.Format(S.AboutVersionFmt, AppInfo.Version);
        RetentionBox.Text = Prefs.RetentionDays.ToString();
        VocabularyBox.Text = Prefs.Vocabulary;
        UpdateVocabCounter();
        // Rules that change words, each with its own switch (spec §6.2/§6.3/§6.4).
        BubbleCheck.IsChecked = Prefs.BubbleAlwaysVisible;
        BubbleStyleCombo.DisplayMemberPath = "Value";
        BubbleStyleCombo.SelectedValuePath = "Key";
        BubbleStyleCombo.ItemsSource = BubbleStyles.All
            .Select(st => new KeyValuePair<BubbleStyle, string>(st, S.BubbleStyleName(st))).ToList();
        BubbleStyleCombo.SelectedValue = Prefs.BubbleStyleChoice;
        RefreshBubbleLook();
        AutostartCheck.IsChecked = Autostart.IsEnabled();
        AppendSpaceCheck.IsChecked = Prefs.AppendSpace;
        SkipSilentCheck.IsChecked = Prefs.SkipSilentRecordings;
        TrimGapsCheck.IsChecked = Prefs.TrimSilentGaps;
        TermRulesCheck.IsChecked = Prefs.FixTermsByRules;
        LlmCheck.IsChecked = Prefs.LlmPostProcess;
        LlmStatusText.Text = "";
        ChatModelPanel.Visibility = Prefs.LlmPostProcess ? Visibility.Visible : Visibility.Collapsed;

        // Prefill the saved key (masked) so "Show" can reveal it, like the macOS app.
        KeyBox.Password = KeyStore.Load() ?? "";
        RefreshKeyStatus();
        _loaded = true;

        // Spec §6.1 UX: probe model availability when opening with the toggle already on.
        if (Prefs.LlmPostProcess)
            _ = ProbeChatModelAsync();
    }

    // --- Immediate-apply settings ---

    private void OnModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.Mode = ModeCombo.SelectedIndex switch { 1 => DictationMode.Ptt, 2 => DictationMode.Toggle, _ => DictationMode.Hybrid };
        RefreshDoubleTapVisibility();
        _onHotkeyChanged();
    }

    /// <summary>"Double tap to start" only exists in Toggle mode; in the default mode double tap is hands-free.</summary>
    private void RefreshDoubleTapVisibility()
    {
        var visibility = Prefs.Mode == DictationMode.Toggle ? Visibility.Visible : Visibility.Collapsed;
        DoubleTapCheck.Visibility = visibility;
        DoubleTapInfo.Visibility = visibility;
    }

    private void OnKeyChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded || KeyCombo.SelectedIndex < 0) return;
        Prefs.Hotkey = HotkeyBinding.Presets[KeyCombo.SelectedIndex];
        _onHotkeyChanged();
        RefreshHotkeyUi();
    }

    private void OnCustomKey(object sender, RoutedEventArgs e)
    {
        var dialog = new HotkeyCaptureDialog { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Result is { } binding)
        {
            Prefs.Hotkey = binding;
            _onHotkeyChanged();
            RefreshHotkeyUi();
        }
    }

    /// <summary>Reflects the current binding: selects the matching preset (or none) and shows its name.</summary>
    private void RefreshHotkeyUi()
    {
        var wasLoaded = _loaded;
        _loaded = false;   // avoid re-entering OnKeyChanged while we set the selection
        var current = Prefs.Hotkey;
        int index = HotkeyBinding.Presets.ToList().FindIndex(p => p == current);
        KeyCombo.SelectedIndex = index;   // -1 for a custom combo
        CurrentHotkeyText.Text = string.Format(S.HotkeyCurrentFmt, current.DisplayName());
        // A bare Left Alt takes the system's Alt+Shift layout switch with it (spec §4) — the key
        // stays on offer, but not silently.
        HotkeyLayoutWarning.Visibility = LayoutSwitch.ShouldWarn(current)
            ? Visibility.Visible
            : Visibility.Collapsed;
        _loaded = wasLoaded;
    }

    private void OnOutputChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.Output = OutputCombo.SelectedIndex == 0 ? OutputMode.Insert : OutputMode.Window;
    }

    private void OnClipboardHistoryChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.ClipboardHistory = ClipboardHistoryCheck.IsChecked == true;
    }

    private void OnKeepClipboardChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.KeepTextInClipboard = KeepClipboardCheck.IsChecked == true;
    }

    private void OnDoubleTapChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.DoubleTapToStart = DoubleTapCheck.IsChecked == true;
        _onHotkeyChanged();   // re-applies the hotkey settings live
    }

    private void OnOverlayChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.ShowOverlay = OverlayCheck.IsChecked == true;
        _onHotkeyChanged();   // the tray re-applies the indicator (capsule vs icon, spec §4.2)
    }

    private void OnSttModelChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded || SttModelCombo.SelectedIndex < 0) return;
        Prefs.SttModel = GroqClient.SttModels[SttModelCombo.SelectedIndex];
    }

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded || LanguageCombo.SelectedValue is not string code) return;
        Prefs.Language = code;
    }

    private void OnStoreHistoryChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.StoreHistory = StoreHistoryCheck.IsChecked == true;
        StoreAudioCheck.IsEnabled = Prefs.StoreHistory;
        if (!Prefs.StoreHistory) { Prefs.StoreAudio = false; StoreAudioCheck.IsChecked = false; }
    }

    private void OnStoreAudioChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.StoreAudio = StoreAudioCheck.IsChecked == true;
    }

    private void OnNotifyInsertChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.NotifyOnInsert = NotifyInsertCheck.IsChecked == true;
    }

    private void OnCheckUpdatesChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.CheckUpdatesOnLaunch = CheckUpdatesCheck.IsChecked == true;
    }

    private void OnRetentionChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        if (int.TryParse(RetentionBox.Text, out int days) && days >= 0)
            Prefs.RetentionDays = days;
        else
            RetentionBox.Text = Prefs.RetentionDays.ToString();   // revert invalid input
    }

    private void OnVocabularyChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.Vocabulary = VocabularyBox.Text;
    }

    private void OnVocabularyTextChanged(object sender, RoutedEventArgs e) => UpdateVocabCounter();

    /// <summary>Live counter "N / budget" (spec §11); warning color when over — only the tail is sent.</summary>
    private void UpdateVocabCounter()
    {
        int len = VocabularyBox.Text.Trim().Length;
        VocabCounter.Text = string.Format(S.VocabCounterFmt, len, GroqClient.PromptCharBudget);
        VocabCounter.Foreground = len > GroqClient.PromptCharBudget
            ? System.Windows.Media.Brushes.Firebrick
            : System.Windows.SystemColors.GrayTextBrush;
    }

    // --- AI term correction (spec §6.1) ---

    // --- Rules that change words (spec §6.2/§6.3/§6.4) ---

    private void OnAutostartChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        try
        {
            Autostart.Set(AutostartCheck.IsChecked == true);
            Log.Info($"autostart: {(AutostartCheck.IsChecked == true ? "on" : "off")}");
        }
        catch (Exception ex)
        {
            Log.Error("autostart change failed", ex);
            _loaded = false;
            AutostartCheck.IsChecked = Autostart.IsEnabled();
            _loaded = true;
        }
    }

    // --- Bubble look: style, colour, live preview ---

    private BubbleSkin? _previewIdle, _previewRecording, _previewTranscribing;
    private readonly Stopwatch _previewClock = Stopwatch.StartNew();
    private bool _previewRunning;

    private void OnBubbleStyleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded || BubbleStyleCombo.SelectedValue is not BubbleStyle style) return;
        Prefs.BubbleStyleChoice = style;
        RefreshBubbleLook();
        _onHotkeyChanged();   // re-applies settings to the running app: the bubble on screen changes too
    }

    private string CurrentAccentHex()
    {
        var style = Prefs.BubbleStyleChoice;
        var (r, g, b) = BubbleStyles.ParseAccent(Prefs.BubbleAccent, style);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    private void RefreshBubbleLook()
    {
        var style = Prefs.BubbleStyleChoice;
        string current = CurrentAccentHex();
        SwatchPanel.Children.Clear();
        foreach (var hex in BubbleStyles.Swatches.Append(BubbleStyles.DefaultAccent(BubbleStyle.Speech)).Distinct())
        {
            var (r, g, b) = BubbleStyles.ParseAccent(hex, style);
            bool selected = string.Equals(hex, current, StringComparison.OrdinalIgnoreCase);
            var swatch = new Border
            {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(Color.FromRgb(r, g, b)),
                BorderBrush = selected ? Brushes.Black : new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)),
                BorderThickness = new Thickness(selected ? 3 : 1),
                Cursor = System.Windows.Input.Cursors.Hand, ToolTip = hex,
            };
            string picked = hex;
            swatch.MouseLeftButtonUp += (_, _) =>
            {
                Prefs.BubbleAccent = picked;
                RefreshBubbleLook();
                _onHotkeyChanged();
            };
            SwatchPanel.Children.Add(swatch);
        }

        var (ar, ag, ab) = BubbleStyles.ParseAccent(Prefs.BubbleAccent, style);
        var accent = Color.FromRgb(ar, ag, ab);
        _previewIdle = BubbleSkin.Create(style, accent);
        _previewRecording = BubbleSkin.Create(style, accent);
        _previewTranscribing = BubbleSkin.Create(style, accent);
        PreviewIdle.Content = _previewIdle.Idle(false);
        PreviewRecording.Content = _previewRecording.Recording();
        PreviewTranscribing.Content = _previewTranscribing.Transcribing();
        AnimatePreview(_previewClock.Elapsed.TotalSeconds);

        if (!_previewRunning)
        {
            _previewRunning = true;
            CompositionTarget.Rendering += OnPreviewFrame;
            Closed += (_, _) => CompositionTarget.Rendering -= OnPreviewFrame;
        }
    }

    private void OnPreviewFrame(object? sender, EventArgs e) => AnimatePreview(_previewClock.Elapsed.TotalSeconds);

    private void AnimatePreview(double t)
    {
        // A simulated voice: syllables come and go so the preview shows how the bubble follows speaking.
        double level = 0.15 + 0.55 * BubbleMath.Pulse(t, 0.55) * BubbleMath.Pulse(t, 2.3);
        _previewIdle?.Animate(t, 0);
        _previewRecording?.Animate(t, level);
        _previewTranscribing?.Animate(t, 0);
    }

    private void OnAppendSpaceChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.AppendSpace = AppendSpaceCheck.IsChecked == true;
    }

    private void OnBubbleChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.BubbleAlwaysVisible = BubbleCheck.IsChecked == true;
        _onHotkeyChanged();   // re-applies settings to the running app, which shows or hides the bubble
    }

    private void OnSilenceChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.SkipSilentRecordings = SkipSilentCheck.IsChecked == true;
        Prefs.TrimSilentGaps = TrimGapsCheck.IsChecked == true;
    }

    private void OnTermRulesChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.FixTermsByRules = TermRulesCheck.IsChecked == true;
    }

    private void OnLlmChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.LlmPostProcess = LlmCheck.IsChecked == true;
        LlmStatusText.Text = "";
        ChatModelPanel.Visibility = Prefs.LlmPostProcess ? Visibility.Visible : Visibility.Collapsed;
        if (Prefs.LlmPostProcess)
            _ = ProbeChatModelAsync();
    }

    private void OnChatModelChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded || ChatModelCombo.SelectedIndex < 0) return;
        // Index 0 is "Recommended (automatic)"; the rest are live model ids.
        Prefs.ChatModel = ChatModelCombo.SelectedIndex == 0
            ? ChatModels.Auto
            : (string)ChatModelCombo.Items[ChatModelCombo.SelectedIndex];
        _ = ProbeChatModelAsync();
    }

    /// <summary>
    /// Refreshes the live model list, re-resolves (self-healing) and probes the resolved model
    /// (spec §6.1 UX). Never blocks the UI.
    /// </summary>
    private async System.Threading.Tasks.Task ProbeChatModelAsync()
    {
        var key = KeyStore.Load();
        if (key is null)
        {
            LlmStatusText.Text = string.Format(S.LlmUnavailableFmt, S.KeyNone);
            LlmStatusText.Foreground = System.Windows.Media.Brushes.Firebrick;
            return;
        }

        LlmStatusText.Text = S.LlmChecking;
        LlmStatusText.Foreground = System.Windows.SystemColors.GrayTextBrush;

        var check = await GroqClient.CheckChatModelAsync(key);
        if (check.Available)
        {
            LlmStatusText.Text = check.SteppedFrom is not null
                ? string.Format(S.LlmSteppedDownFmt, check.SteppedFrom, check.Model)
                : check.Switched
                    ? string.Format(S.LlmSwitchedFmt, check.Model)
                    : string.Format(S.LlmAvailableFmt, check.Model);
            LlmStatusText.Foreground = check.SteppedFrom is not null || check.Switched
                ? System.Windows.Media.Brushes.DarkOrange
                : System.Windows.Media.Brushes.Green;
        }
        else
        {
            LlmStatusText.Text = string.Format(S.LlmUnavailableFmt, check.Problem);
            LlmStatusText.Foreground = System.Windows.Media.Brushes.Firebrick;
        }

        await RefreshChatModelListAsync(key);
    }

    /// <summary>Fills the picker with "auto" + the live chat models, selecting the current choice.</summary>
    private async System.Threading.Tasks.Task RefreshChatModelListAsync(string key)
    {
        var ids = ChatModels.FilterChatModels(await GroqClient.ListModelsAsync(key)).OrderBy(x => x).ToList();
        var items = new List<string> { S.ChatModelAuto };
        items.AddRange(ids);

        var wasLoaded = _loaded;
        _loaded = false;
        ChatModelCombo.ItemsSource = items;
        var chosen = Prefs.ChatModel;
        ChatModelCombo.SelectedIndex = chosen == ChatModels.Auto ? 0 : Math.Max(0, items.IndexOf(chosen));
        _loaded = wasLoaded;
    }

    // --- Groq API key (Save-gated) ---

    /// <summary>The key currently typed, from whichever box (masked / shown) is visible.</summary>
    private string CurrentKey =>
        (ShowKeyCheck.IsChecked == true ? KeyBoxVisible.Text : KeyBox.Password).Trim();

    private void OnToggleShowKey(object sender, RoutedEventArgs e)
    {
        if (ShowKeyCheck.IsChecked == true)
        {
            KeyBoxVisible.Text = KeyBox.Password;
            KeyBoxVisible.Visibility = Visibility.Visible;
            KeyBox.Visibility = Visibility.Collapsed;
        }
        else
        {
            KeyBox.Password = KeyBoxVisible.Text;
            KeyBox.Visibility = Visibility.Visible;
            KeyBoxVisible.Visibility = Visibility.Collapsed;
        }
    }

    private void RefreshKeyStatus()
    {
        if (File.Exists(Paths.CredentialsFile))
            KeyStatusText.Text = S.KeySaved;
        else if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GROQ_API_KEY")))
            KeyStatusText.Text = S.KeyEnv;
        else
            KeyStatusText.Text = S.KeyNone;
        RefreshNoKeyHint();
    }

    /// <summary>
    /// The first run without a key must not read as a dead end (spec §11.3): the local engine needs
    /// neither key nor internet, and that is said right under the key field, where the cursor is on
    /// first launch. Shown only while the cloud engine is selected AND there is no key — with a key
    /// the cloud works, with the local engine the key is not needed.
    /// </summary>
    private void RefreshNoKeyHint()
    {
        bool hasKey = KeyStore.Load() is not null;
        NoKeyHint.Visibility = !hasKey ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnValidateKey(object sender, RoutedEventArgs e)
    {
        var key = CurrentKey;
        if (key.Length == 0) key = KeyStore.Load() ?? "";
        if (key.Length == 0)
        {
            KeyStatusText.Text = S.KeyEnterValidate;
            return;
        }

        ValidateButton.IsEnabled = false;
        SaveKeyButton.IsEnabled = false;
        KeyStatusText.Text = S.KeyValidating;
        try
        {
            var result = await GroqClient.ValidateKeyAsync(key);
            KeyStatusText.Text = result.Status == KeyStatus.Valid
                ? S.KeyValidOk
                : string.Format(S.KeyInvalidFmt, result.Message);
        }
        finally
        {
            ValidateButton.IsEnabled = true;
            SaveKeyButton.IsEnabled = true;
        }
    }

    private void OnSaveKey(object sender, RoutedEventArgs e)
    {
        var key = CurrentKey;
        if (key.Length == 0)
        {
            KeyStatusText.Text = S.KeyEnterSave;
            return;
        }

        KeyStore.Save(key);
        // Keep the key in the box so it can still be shown/edited (matches macOS).
        RefreshKeyStatus();
        KeyStatusText.Text = S.KeySavedNow;
        Log.Info("Groq key saved");
    }

    // --- Network tab: system proxy (spec §9.5/§11.4) ---

    /// <summary>
    /// Re-reads the route each time the tab comes up: the Windows proxy settings can change while
    /// this window stays open.
    ///
    /// ⚠️ <c>SelectionChanged</c> bubbles, so every ComboBox on every tab arrives here too — hence
    /// the check that the TabControl itself is the one that changed.
    /// </summary>
    private void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded || !ReferenceEquals(e.OriginalSource, Tabs)) return;
        RefreshProxyRoute();
    }

    private void OnSystemProxyChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Prefs.UseSystemProxy = SystemProxyCheck.IsChecked == true;
        // Net.Shared notices the change by itself and rebuilds; this line has to be told.
        RefreshProxyRoute();
        Log.Info($"network: system proxy {(Prefs.UseSystemProxy ? "on" : "off")}");
    }

    /// <summary>
    /// Says which way requests actually leave this PC. Deliberately not part of any error message
    /// (spec §9.5): errors name the proxy's ADDRESS, and where that address came from — Windows,
    /// this app, or nowhere — belongs here, in one language, next to the switch that changes it.
    /// </summary>
    private void RefreshProxyRoute()
    {
        // Groq is the busiest of the three destinations (§2, §2.5, §10); Windows can in principle
        // route them differently, but a PAC that splits them is not worth three lines of UI.
        var (source, address) = Net.Resolve(GroqClient.Endpoint);
        ProxyRouteText.Text = source switch
        {
            Net.ProxySource.Forced => string.Format(S.ProxyRouteForcedFmt,
                $"{address!.Host}:{address.Port}", Net.ProxyOverrideVariable),
            Net.ProxySource.System => string.Format(S.ProxyRouteSystemFmt, $"{address!.Host}:{address.Port}"),
            _ => Prefs.UseSystemProxy ? S.ProxyRouteDirect : S.ProxyRouteOff,
        };
    }

    // --- About tab: version, updates, links (spec §10/§12) ---

    /// <summary>Index of the About tab, for opening Settings straight at it from the tray menu.</summary>
    public const int AboutTabIndex = 5;

    /// <summary>Selects a tab by index (used by the tray's "About Voica" item).</summary>
    /// <summary>The selected tab's whole content, for the UI render check (independent of the screen height).</summary>
    internal FrameworkElement? CurrentTabContent() =>
        (Tabs.SelectedItem as TabItem)?.Content is ScrollViewer { Content: FrameworkElement inner } ? inner : null;

    /// <summary>Number of tabs (for the UI render check).</summary>
    public int TabCount => Tabs.Items.Count;

    public void SelectTab(int index)
    {
        if (index >= 0 && index < Tabs.Items.Count) Tabs.SelectedIndex = index;
    }

    private string? _updateUrl;

    private async void OnCheckUpdatesNow(object sender, RoutedEventArgs e)
    {
        CheckNowButton.IsEnabled = false;
        UpdateStatusText.Text = S.LlmChecking;
        try
        {
            var result = await Updater.CheckAsync();
            Prefs.LastUpdateCheck = DateTime.UtcNow;
            switch (result.Outcome)
            {
                case UpdateOutcome.Available:
                    _updateUrl = result.Url;
                    DownloadUpdateButton.Content = string.Format(S.BtnDownloadUpdateFmt, result.Version);
                    DownloadUpdateButton.Visibility = Visibility.Visible;
                    UpdateStatusText.Text = string.Format(S.UpdateAvailableAskFmt, result.Version);
                    break;
                case UpdateOutcome.UpToDate:
                    UpdateStatusText.Text = string.Format(S.UpdateUpToDateFmt, AppInfo.Version);
                    break;
                case UpdateOutcome.NoRelease:
                    UpdateStatusText.Text = S.UpdateNoReleases;
                    break;
                default:
                    UpdateStatusText.Text = string.Format(S.UpdateErrorFmt, result.Message);
                    break;
            }
        }
        finally
        {
            CheckNowButton.IsEnabled = true;
        }
    }

    private void OnOpenUpdatePage(object sender, RoutedEventArgs e)
    {
        if (_updateUrl is not null) OpenUrl(_updateUrl);
    }

    private void OnNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        OpenUrl(e.Uri.AbsoluteUri);
        e.Handled = true;
    }

    private static void OpenUrl(string url) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

    // --- Reset settings (spec §11): keeps key, history, audio, and vocabulary ---

    private void OnResetSettings(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(S.ResetMsg, S.ResetTitle,
            MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.OK) return;

        var vocab = Prefs.Vocabulary;   // vocabulary is user content, not a setting
        Prefs.Reset();
        Prefs.Vocabulary = vocab;
        _onHotkeyChanged();
        LoadFromPrefs();
        KeyStatusText.Text = S.ResetDone;
        Log.Info("settings reset to defaults (key/history/audio/vocabulary kept)");
    }

    // --- Delete all data (spec §11) ---

    private void OnDeleteAllData(object sender, RoutedEventArgs e)
    {
        var phrase = "delete-" + Guid.NewGuid().ToString("N")[..4];
        var dialog = new DeleteDataDialog(phrase) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        Store.Shared.DeleteAll();
        try { if (RetainedAudio.Find(Paths.DataDir) is { } kept) File.Delete(kept); } catch { /* best effort */ }
        try { if (File.Exists(Log.FilePath)) File.Delete(Log.FilePath); } catch { /* best effort */ }
        KeyStore.Delete();
        Prefs.Reset();
        _onHotkeyChanged();       // re-apply default hotkey/mode
        LoadFromPrefs();
        // ⚠️ Say so when a key survives this. The file is gone, but the §9 environment fallback can
        // still hand one over, and LoadFromPrefs fills the field back in from it — "all data
        // deleted" next to a filled key field looks like the deletion quietly failed.
        KeyStatusText.Text = KeyStore.HasKey ? $"{S.AllDeleted} {S.AllDeletedEnvKey}" : S.AllDeleted;
        Log.Info($"all data deleted and settings reset (env key still present: {KeyStore.HasKey})");
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
