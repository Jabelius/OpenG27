using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using OpenG27.App.Logic;
using OpenG27.Core;

namespace OpenG27.App;

public partial class MainWindow : Window
{
    private const int ReportLength = 12;
    private const double FadeDurationMs = 800.0;
    private const double BarMaxWidth = 300.0;

    private static readonly Color HighlightColor = Colors.Yellow;
    private static readonly Color NormalColor = Color.FromRgb(0xE8, 0xE8, 0xE8);

    private readonly G27Device _device = new();
    private readonly DispatcherTimer _uiTimer;

    // ---- GitHub-release auto-updater ----------------------------------------
    //
    // On launch we ask GitHub (via the injectable IReleaseFetcher) whether a
    // newer release exists; if so the non-modal UpdateBanner offers a one-click
    // "Install & restart". The download is verified by SHA-256 (when the release
    // asset carries a digest), extracted, then a detached helper .cmd swaps the
    // files after this process exits and relaunches — since a running exe can't
    // overwrite itself. All failures are caught and fall back to the browser.
    private readonly IReleaseFetcher _releaseFetcher = new GitHubReleaseFetcher();
    private static readonly HttpClient UpdateDownloadClient = CreateUpdateDownloadClient();
    private UpdateInfo? _pendingUpdate;

    private const string ReleasesPageUrl = "https://github.com/Jabelius/OpenG27/releases/latest";

    // ---- Instant (live) apply of Settings-tab values ------------------------
    //
    // Every wheel setting applies to the connected wheel immediately on
    // change (see the *_ValueChanged handlers in the Settings panel region
    // below); persistence to disk is debounced behind this timer so a fast
    // slider drag doesn't hit the filesystem on every tick.
    private readonly DispatcherTimer _persistDebounceTimer;

    // Tracks what has actually been pushed to the wheel (as opposed to what
    // is merely configured in _config), so the sticky "currently applied"
    // readout stays correct even while a per-game profile override
    // is active. Gain has no wheel-side HID command (it only scales the FFB
    // test panel's constant-force output), so it is read straight from
    // _config instead of tracked separately.
    private int _appliedRotationDeg;
    private int _appliedAutocenterStrength;
    private int _appliedDamperStrength;
    private int _appliedFrictionStrength;
    private int _appliedRpmLedPercent;

    // Last LED bitmask actually written to the wheel, so the axis-driven LED
    // loop (see UiTimer_Tick) only sends a HID report when the bar level
    // changes rather than every ~30 Hz tick. -1 = "unknown", forces the next write.
    private int _lastLedMask = -1;

    // Rev-LED "at 100%" blink: whenever the shown level hits 100% — from ANY
    // source (full throttle/brake/clutch, full steering lock, the manual slider
    // at 100%, or the telemetry RPM redline) — the solid cumulative bar is
    // replaced by all 5 LEDs blinking as a hard "maxed / shift now" cue. The
    // phase flips on a time-based interval (DeviceConfig.LedBlinkIntervalMs per
    // on/off phase), not a tick count, so the rate honors the configured ms
    // regardless of the ~30 Hz tick. _ledBlinkOn starts true (and is reset to
    // true below 100%) so entering 100% always flashes on first.
    private bool _ledBlinkOn = true;
    private DateTime _ledBlinkPhaseStartUtc = DateTime.UtcNow;

    // ---- Wreckfest 2 UDP telemetry ---------------------------------------
    //
    // The listener runs its receive loop on a background thread; each Main
    // packet is stashed under _telemetryLock (no UI touch) and consumed by the
    // ~30 Hz UiTimer_Tick, mirroring how raw wheel reports are handed off. This
    // keeps every wheel write on the UI thread and avoids racing the game-FFB
    // WheelOutput between threads.
    private TelemetryListener? _telemetry;
    private bool _telemetryRunning;

    private readonly object _telemetryLock = new();
    private Wf2Telemetry _latestTelemetry;
    private bool _haveTelemetry;
    private DateTime _lastTelemetryUtc;

    // Opt-in Game-FFB: streams the game's own ffbForce to the wheel as constant
    // force, routed through Core's WheelOutput for clamp/slew/watchdog safety.
    private WheelOutput? _gameFfbOutput;

    // ---- Telemetry-driven auto-range ------------------------------------
    //
    // When DeviceConfig.AutoRangeFromGame is on, the wheel's rotation range
    // follows the current car's steeringWheelLockToLock from telemetry (a live
    // override; the manual _config.RotationDeg is never overwritten). We only
    // write SetRange on a *change* in the game value (tracked by
    // _lastAutoRangeDeg) so we don't spam the wheel every ~30 Hz tick, and we
    // track whether auto-range was active last tick (_autoRangeWasActive) so
    // the manual range is re-applied exactly once when the feature turns
    // off / telemetry goes stale / the wheel disconnects — not every tick.
    private const int WheelMinRangeDeg = 40;
    private const int WheelMaxRangeDeg = 900;
    private int _lastAutoRangeDeg = -1;
    private bool _autoRangeWasActive;

    // Game-FFB safety tuning. A moderate slew still lets collision jolts come
    // through quickly (full deflection in ~3 ticks at 30 Hz) but can never snap
    // instantly to full reverse; the watchdog centers the wheel if updates stop.
    private const double GameFfbMaxSlew = 0.35;
    private const int GameFfbWatchdogMs = 250;

    // Telemetry older than this is treated as "no signal" (game paused/closed),
    // so the LEDs blank and the game force ramps back to center.
    private const double TelemetryStaleMs = 500.0;

    // Bounds for the rev-LED blink interval (per on/off phase), used to clamp
    // DeviceConfig.LedBlinkIntervalMs at runtime; mirrors the Settings slider.
    private const int LedBlinkIntervalMinMs = 30;
    private const int LedBlinkIntervalMaxMs = 1000;

    // ---- Per-game profiles / auto-detection ------------------------------
    private List<GameProfile> _gameProfiles = GameProfileStore.Load();
    private readonly GameDetector _gameDetector;
    private GameProfile? _activeGameProfile;

    // Raw byte cell UI, indexed 0..11.
    private readonly System.Windows.Controls.TextBlock[] _byteHexLabels = new System.Windows.Controls.TextBlock[ReportLength];
    private readonly System.Windows.Controls.TextBlock[] _byteAgeLabels = new System.Windows.Controls.TextBlock[ReportLength];
    private readonly SolidColorBrush[] _byteCellBrushes = new SolidColorBrush[ReportLength];
    private readonly DateTime[] _lastChangedUtc = new DateTime[ReportLength];
    private readonly int[] _changeCounts = new int[ReportLength];

    // Bit grid, [byteIndex, bitFromMsb0..7].
    private readonly Rectangle[,] _bitRects = new Rectangle[ReportLength, 8];

    // Latest data handed off from the background read thread.
    private readonly object _rawLock = new();
    private byte[]? _latestRaw;
    private DateTime _lastReadUtc;
    private long _readCount;

    private byte[]? _previousDisplayed;

    // Calibration/settings config, and the latest parsed (but not yet
    // calibrated) axis state, used to drive the calibration panel's live
    // readouts and capture buttons.
    private DeviceConfig _config = ConfigStore.Load();
    private G27RawState? _latestParsedState;

    // ---- Self-paced calibration wizard ---------------------------------
    //
    // The user drives every transition by clicking a button — there are no
    // timers. Each step feeds the existing live-state pipeline (parsed by
    // _uiTimer at ~30 Hz) into a RangeTracker/Averager for as long as the
    // step is active, with a live readout, so the user can take as long as
    // they need before advancing.
    private enum WizardKind { None, Steering, Pedals }

    // Steering: 1 = CENTER step, 2 = RANGE step.
    // Pedals:   1 = REST step,   2 = PRESS step.
    private WizardKind _activeWizard = WizardKind.None;
    private int _wizardPhase;

    // Rolling window (not a full-session cumulative mean): in a self-paced
    // flow the user may sit in a "hold still" step for an arbitrary time
    // before capturing, so only the most recent samples should count.
    private const int CenterRestAverageWindow = 15;

    private readonly Averager _steeringCenterAverager = new(maxSamples: CenterRestAverageWindow);
    private readonly RangeTracker _steeringRangeTracker = new();
    private AxisCalibration? _steeringBackup;

    // Index 0/1/2 = Throttle/Brake/Clutch (G27RawState.Throttle/Brake/Clutch,
    // i.e. Pedal2/Pedal1/Pedal0 — hardware-confirmed idx8/idx7/idx6).
    private readonly Averager[] _pedalRestAveragers =
    {
        new(maxSamples: CenterRestAverageWindow),
        new(maxSamples: CenterRestAverageWindow),
        new(maxSamples: CenterRestAverageWindow)
    };
    private readonly RangeTracker[] _pedalRangeTrackers = { new(), new(), new() };
    private (PedalCalibration Throttle, PedalCalibration Brake, PedalCalibration Clutch)? _pedalsBackup;

    public MainWindow()
    {
        InitializeComponent();

        // The debounced-save timer must exist before ApplyConfigToUi(): setting
        // slider values there fires the live-apply ValueChanged handlers (which
        // call SchedulePersist()), and IsInitialized is already true by now so
        // their !IsInitialized guard does not stop them.
        _persistDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _persistDebounceTimer.Tick += PersistDebounceTimer_Tick;

        BuildRawBytePanel();
        BuildBitGrid();
        InitPedalRoleCombos();
        ApplyConfigToUi();
        RefreshGameProfilesUi();

        // ApplyConfigToUi() just wrote the freshly-loaded config back through the
        // live-apply handlers, arming a pointless save of unchanged values. Cancel it.
        _persistDebounceTimer.Stop();

        _device.InputReportReceived += OnInputReportReceived;
        _device.StatusChanged += (_, msg) => Dispatcher.Invoke(() => StatusText.Text = msg);
        _device.ReadError += (_, ex) => Dispatcher.Invoke(() => StatusText.Text = $"Read loop stopped: {ex.Message}");

        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) }; // ~30 Hz
        _uiTimer.Tick += UiTimer_Tick;
        _uiTimer.Start();

        _gameDetector = new GameDetector(_gameProfiles);
        _gameDetector.GameActivated += (_, profile) => Dispatcher.Invoke(() => OnGameActivated(profile));
        _gameDetector.GameDeactivated += (_, profile) => Dispatcher.Invoke(() => OnGameDeactivated(profile));
        _gameDetector.Start();

        // Telemetry is no longer started globally here — its lifecycle is tied
        // to the active game profile (see OnGameActivated/OnGameDeactivated).

        // Populate the manual device picker up front so a wheel that the
        // PID-filtered auto-detect misses is visible (and a detected G27 is
        // pre-selected) before the user touches anything.
        RefreshDeviceList();

        // Single version source: the About tab reads AppInfo.Version rather
        // than a hardcoded string, so bumping the const is all a release needs.
        VersionText.Text = $"v{AppInfo.Version}";

        if (_config.AutoConnectOnStartup)
            _ = AutoConnectOnStartupAsync();

        // Kick off the update check once the window is up. It runs on a
        // background task and never blocks startup or the wheel connect.
        Loaded += MainWindow_Loaded;
    }

    private static HttpClient CreateUpdateDownloadClient()
    {
        // Downloads (browser_download_url) need the same User-Agent GitHub
        // expects; no timeout since a release zip can be tens of MB.
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OpenG27-Updater");
        return client;
    }

    /// <summary>
    /// Fire-and-forget best-effort connect attempt on startup (when enabled
    /// via <see cref="DeviceConfig.AutoConnectOnStartup"/>), so per-game
    /// profile detection can apply settings hands-off without the user
    /// having to click Connect first. Any failure (wheel not plugged in,
    /// etc.) is reported to the status line, not thrown/crashed on.
    /// </summary>
    private async Task AutoConnectOnStartupAsync()
    {
        StatusText.Text = "Auto-connecting...";
        try
        {
            await Task.Run(() => _device.Connect());
            StatusText.Text = $"Connected (maxIn={_device.InputReportLength})";
            ConnectButton.IsEnabled = false;
            DisconnectButton.IsEnabled = true;
            SetFfbControlsEnabled(true);

            ApplyAllPersistentSettingsOnConnect();
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Auto-connect failed: {ex.Message} (click Connect to retry manually)";
        }
    }

    private void BuildRawBytePanel()
    {
        for (int i = 0; i < ReportLength; i++)
        {
            var brush = new SolidColorBrush(NormalColor);
            _byteCellBrushes[i] = brush;

            var hexLabel = new System.Windows.Controls.TextBlock
            {
                Text = "--",
                FontWeight = FontWeights.Bold,
                FontSize = 18,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var ageLabel = new System.Windows.Controls.TextBlock
            {
                Text = "-",
                FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _byteHexLabels[i] = hexLabel;
            _byteAgeLabels[i] = ageLabel;

            var cellStack = new System.Windows.Controls.StackPanel { Margin = new Thickness(2) };
            cellStack.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = $"idx{i}",
                FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = Brushes.Gray
            });
            cellStack.Children.Add(hexLabel);
            cellStack.Children.Add(ageLabel);

            var border = new System.Windows.Controls.Border
            {
                BorderBrush = Brushes.DarkGray,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4),
                Margin = new Thickness(2),
                Width = 68,
                Background = brush,
                Child = cellStack
            };

            RawBytesPanel.Children.Add(border);
        }
    }

    private void BuildBitGrid()
    {
        for (int i = 0; i < ReportLength; i++)
        {
            var row = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 1) };
            row.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = $"idx{i,2}",
                Width = 40,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            });
            for (int b = 0; b < 8; b++)
            {
                var rect = new Rectangle
                {
                    Width = 18,
                    Height = 18,
                    Margin = new Thickness(1),
                    Fill = Brushes.LightGray,
                    Stroke = Brushes.DarkGray,
                    StrokeThickness = 0.5
                };
                _bitRects[i, b] = rect;
                row.Children.Add(rect);
            }
            BitGridHost.Children.Add(row);
        }
    }

    // Runs on the G27Device background read thread — keep it cheap, no UI access.
    private void OnInputReportReceived(object? sender, byte[] report)
    {
        lock (_rawLock)
        {
            _latestRaw = report;
            _lastReadUtc = DateTime.UtcNow;
        }
        Interlocked.Increment(ref _readCount);
    }

    private void UiTimer_Tick(object? sender, EventArgs e)
    {
        byte[]? raw;
        DateTime lastRead;
        lock (_rawLock)
        {
            raw = _latestRaw;
            lastRead = _lastReadUtc;
        }

        ReadsLabel.Text = $"reads: {Interlocked.Read(ref _readCount)}";
        var now = DateTime.UtcNow;
        if (raw is null)
        {
            LastReadAgoLabel.Text = string.Empty;
            return;
        }

        LastReadAgoLabel.Text = $"last read {(now - lastRead).TotalMilliseconds:F0} ms ago";

        // ≤12 indices, so a direct list membership check is cheaper than
        // allocating a HashSet every ~30 Hz tick.
        IReadOnlyList<int> changed = ByteChangeTracker.GetChangedIndices(_previousDisplayed, raw);

        for (int i = 0; i < ReportLength; i++)
        {
            byte value = i < raw.Length ? raw[i] : (byte)0;
            _byteHexLabels[i].Text = value.ToString("X2");

            if (changed.Contains(i))
            {
                _lastChangedUtc[i] = now;
                _changeCounts[i]++;
            }

            if (_lastChangedUtc[i] == default)
            {
                _byteCellBrushes[i].Color = NormalColor;
                _byteAgeLabels[i].Text = "-";
            }
            else
            {
                double elapsedMs = (now - _lastChangedUtc[i]).TotalMilliseconds;
                double t = Math.Clamp(elapsedMs / FadeDurationMs, 0.0, 1.0);
                _byteCellBrushes[i].Color = Lerp(HighlightColor, NormalColor, t);
                _byteAgeLabels[i].Text = $"{elapsedMs / 1000.0:F1}s (x{_changeCounts[i]})";
            }

            for (int b = 0; b < 8; b++)
            {
                bool set = ((value >> (7 - b)) & 1) != 0;
                _bitRects[i, b].Fill = set ? Brushes.LimeGreen : Brushes.LightGray;
            }
        }

        _previousDisplayed = raw;

        G27RawState? state = null;
        if (raw.Length >= G27ReportParser.MinLength)
        {
            G27RawState s = G27ReportParser.Parse(raw);
            state = s;
            _latestParsedState = s;

            // Pedal raw bytes go through the user-configurable role->channel
            // remap (PedalRoles) before calibration/sensitivity, so Monitor,
            // Calibration and the wizard all agree on whichever physical
            // pedal is currently assigned to each game role.
            byte throttleRaw = s.GetChannelRaw(_config.PedalRoles.Throttle);
            byte brakeRaw = s.GetChannelRaw(_config.PedalRoles.Brake);
            byte clutchRaw = s.GetChannelRaw(_config.PedalRoles.Clutch);

            double steer = _config.Steering.Normalize(s.Steering, _config.Deadzone);
            double throttle = _config.Throttle.Normalize(throttleRaw);
            double brake = _config.Brake.Normalize(brakeRaw);
            double clutch = _config.Clutch.Normalize(clutchRaw);

            // Decoded panel bars, now driven by calibration instead of raw scaling.
            SteeringValueLabel.Text = steer.ToString("F3");
            SteeringBarFill.Width = (steer + 1.0) / 2.0 * BarMaxWidth;
            ThrottleFill.Width = throttle * BarMaxWidth;
            BrakeFill.Width = brake * BarMaxWidth;
            ClutchFill.Width = clutch * BarMaxWidth;
            ThrottleBarValueLabel.Text = throttle.ToString("F2");
            BrakeBarValueLabel.Text = brake.ToString("F2");
            ClutchBarValueLabel.Text = clutch.ToString("F2");

            // Calibration panel live readouts.
            SteeringLiveRawLabel.Text = s.Steering.ToString("X4");
            SteeringNormalizedLabel.Text = steer.ToString("F3");
            ThrottleLiveRawLabel.Text = throttleRaw.ToString("X2");
            ThrottleNormalizedLabel.Text = throttle.ToString("F3");
            BrakeLiveRawLabel.Text = brakeRaw.ToString("X2");
            BrakeNormalizedLabel.Text = brake.ToString("F3");
            ClutchLiveRawLabel.Text = clutchRaw.ToString("X2");
            ClutchNormalizedLabel.Text = clutch.ToString("F3");

            // Global (non-telemetry) rev LEDs, pumped every tick so the shared
            // renderer can blink at 100% for whichever source is active. An axis
            // source maps that input's live value onto the bar so the lights work
            // as a meter even in games that don't drive the LEDs (steering uses
            // its absolute deflection: center = off, full lock = all lit); Manual
            // renders the slider's static value without touching its editable box.
            // Skipped when the active profile drives the LEDs from RPM (handled in
            // ProcessTelemetryTick() from live game RPM), so the profile's shift
            // indicator wins while its game is running.
            if (_activeGameProfile?.LedsFromTelemetryRpm != true)
            {
                switch (_config.RpmLedSource)
                {
                    case RpmLedSource.Throttle: ApplyAxisLeds(throttle); break;
                    case RpmLedSource.Brake: ApplyAxisLeds(brake); break;
                    case RpmLedSource.Clutch: ApplyAxisLeds(clutch); break;
                    case RpmLedSource.Steering: ApplyAxisLeds(Math.Abs(steer)); break;
                    case RpmLedSource.Manual: ApplyLedLevel(_config.RpmLedPercent); break;
                }
            }
        }

        // Drive telemetry-based LEDs, game FFB and the status readout every
        // tick, independent of whether a wheel input report arrived.
        ProcessTelemetryTick();

        if (_activeWizard != WizardKind.None && state is { } wizardState)
            FeedWizardSample(wizardState);
    }

    private static Color Lerp(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return Color.FromArgb(
            (byte)(a.A + (b.A - a.A) * t),
            (byte)(a.R + (b.R - a.R) * t),
            (byte)(a.G + (b.G - a.G) * t),
            (byte)(a.B + (b.B - a.B) * t));
    }

    private async void ConnectButton_Click(object sender, RoutedEventArgs e)
    {
        ConnectButton.IsEnabled = false;

        // Read the picker on the UI thread before going async. A detected G27
        // (or the explicit "Auto-detect" item) takes the normal auto path
        // (including the compat→native switch); any other specific device is
        // force-connected by its DevicePath so the user can still reach a wheel
        // the PID-filtered auto-detect misses.
        HidDeviceInfo? chosen = (DeviceCombo.SelectedItem as DeviceComboItem)?.Info;
        bool useAuto = chosen is null || chosen.IsG27;

        StatusText.Text = useAuto
            ? "Connecting (native-mode switch, waiting ~3s for USB re-enumeration)..."
            : $"Connecting to {chosen!.Name}...";
        try
        {
            if (useAuto)
                await Task.Run(() => _device.Connect());
            else
                await Task.Run(() => _device.Connect(chosen!.DevicePath));
            StatusText.Text = $"Connected (maxIn={_device.InputReportLength})";
            DisconnectButton.IsEnabled = true;
            SetFfbControlsEnabled(true);
            _previousDisplayed = null;
            Array.Clear(_lastChangedUtc);
            Array.Clear(_changeCounts);

            ApplyAllPersistentSettingsOnConnect();
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Connect failed: {ex.Message}";
            ConnectButton.IsEnabled = true;
        }
    }

    private void RefreshDevicesButton_Click(object sender, RoutedEventArgs e) => RefreshDeviceList();

    /// <summary>
    /// (Re)populates the manual device picker from <see cref="G27Device.ListDevices"/>.
    /// Logitech devices are sorted to the top (after the "Auto-detect" item) so
    /// the wheel is easy to spot. Selection is preserved by DevicePath across a
    /// refresh; otherwise a detected G27 is pre-selected so normal users never
    /// have to touch the dropdown, falling back to "Auto-detect" when no G27 is
    /// present. Called once on startup and on every Refresh click.
    /// </summary>
    private void RefreshDeviceList()
    {
        string? previousPath = (DeviceCombo.SelectedItem as DeviceComboItem)?.Info?.DevicePath;

        var devices = G27Device.ListDevices()
            .OrderByDescending(d => d.IsLogitech) // Logitech (the wheel) first
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        DeviceCombo.Items.Clear();
        var autoItem = new DeviceComboItem(null, "Auto-detect (G27)");
        DeviceCombo.Items.Add(autoItem);

        DeviceComboItem? firstG27 = null;
        foreach (var info in devices)
        {
            var item = new DeviceComboItem(info, info.ToDisplayString());
            DeviceCombo.Items.Add(item);
            if (firstG27 is null && info.IsG27)
                firstG27 = item;
        }

        DeviceComboItem? toSelect = null;
        if (previousPath is not null)
            toSelect = DeviceCombo.Items.OfType<DeviceComboItem>()
                .FirstOrDefault(i => i.Info?.DevicePath == previousPath);
        toSelect ??= firstG27 ?? autoItem;
        DeviceCombo.SelectedItem = toSelect;

        StatusText.Text = $"{devices.Count} HID devices found";
    }

    /// <summary>
    /// One row of the device picker. <see cref="Info"/> is null for the
    /// "Auto-detect (G27)" item; the combo renders items via <see cref="ToString"/>.
    /// </summary>
    private sealed class DeviceComboItem
    {
        public HidDeviceInfo? Info { get; }
        private readonly string _display;

        public DeviceComboItem(HidDeviceInfo? info, string display)
        {
            Info = info;
            _display = display;
        }

        public override string ToString() => _display;
    }

    private void DisconnectButton_Click(object sender, RoutedEventArgs e)
    {
        // Tear down game-FFB output while the transport is still valid (its
        // Dispose writes a Stop + center to the wheel).
        DisposeGameFfbOutput();
        _device.Disconnect();
        StatusText.Text = "Disconnected";
        ConnectButton.IsEnabled = true;
        DisconnectButton.IsEnabled = false;
        SetFfbControlsEnabled(false);
    }

    private void SetFfbControlsEnabled(bool enabled)
    {
        ForceSlider.IsEnabled = enabled;
        ReleaseForceButton.IsEnabled = enabled;
        SpringToggle.IsEnabled = enabled;
        SpringStrengthSlider.IsEnabled = enabled;
        PanicButton.IsEnabled = enabled;
    }

    private void ForceSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        int pct = (int)Math.Round(e.NewValue);
        ForceValueLabel.Text = pct.ToString();
        if (_device.Transport is { } t)
            SafeWrite(t, Lg4ffReports.ConstantForce(ForceScaling.SliderToForceByte(pct, _config.MasterGain)));
    }

    private void ReleaseForceButton_Click(object sender, RoutedEventArgs e)
    {
        ForceSlider.Value = 0;
        if (_device.Transport is { } t)
            SafeWrite(t, Lg4ffReports.Stop());
    }

    private void SpringToggle_Checked(object sender, RoutedEventArgs e) => ApplySpring();

    private void SpringToggle_Unchecked(object sender, RoutedEventArgs e)
    {
        if (_device.Transport is { } t)
            SafeWrite(t, Lg4ffReports.SpringOff());
    }

    private void SpringStrengthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        SpringStrengthLabel.Text = ((int)Math.Round(e.NewValue)).ToString();
        if (SpringToggle.IsChecked == true)
            ApplySpring();
    }

    private void ApplySpring()
    {
        if (_device.Transport is not { } t)
            return;
        byte strength = (byte)Math.Clamp((int)Math.Round(SpringStrengthSlider.Value / 100.0 * 255.0), 0, 255);
        SafeWrite(t, Lg4ffReports.SpringSet(strength, strength));
        SafeWrite(t, Lg4ffReports.SpringEnable());
    }

    private void PanicButton_Click(object sender, RoutedEventArgs e)
    {
        ForceSlider.Value = 0;
        SpringToggle.IsChecked = false;
        if (_device.Transport is { } t)
        {
            SafeWrite(t, Lg4ffReports.Stop());
            SafeWrite(t, Lg4ffReports.ConstantForce(0x80));
        }
    }

    // ---- Calibration panel: self-paced wizard ------------------------------
    //
    // Steering: Idle -> [Calibrate Steering] -> CENTER step -> [Set Center]
    //           -> RANGE step -> [Done] -> Idle (saved).
    // Pedals:   Idle -> [Calibrate Pedals]   -> REST step   -> [Set Rest]
    //           -> PRESS step  -> [Done] -> Idle (saved).
    // [Cancel] is available during any non-Idle step and restores the prior
    // config without saving. No step ever advances on its own — only a
    // button click moves the wizard forward.

    private void CalibrateSteeringButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeWizard != WizardKind.None) return;

        _steeringBackup = _config.Steering;
        _steeringCenterAverager.Reset();
        _steeringRangeTracker.Reset();

        _activeWizard = WizardKind.Steering;
        _wizardPhase = 1;
        CalibrationStatusLabel.Text = "Let the wheel sit centered, then click Set Center.";
        SetWizardControlsEnabled(running: true);
    }

    private void CalibratePedalsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeWizard != WizardKind.None) return;

        _pedalsBackup = (_config.Throttle, _config.Brake, _config.Clutch);
        foreach (var a in _pedalRestAveragers) a.Reset();
        foreach (var r in _pedalRangeTrackers) r.Reset();

        _activeWizard = WizardKind.Pedals;
        _wizardPhase = 1;
        CalibrationStatusLabel.Text = "Keep feet OFF all pedals, then click Set Rest.";
        SetWizardControlsEnabled(running: true);
    }

    private void SteeringSetCenterButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeWizard != WizardKind.Steering || _wizardPhase != 1) return;

        if (!_steeringCenterAverager.HasData)
        {
            CalibrationStatusLabel.Text = "No steering samples yet — connect the wheel and try again.";
            return;
        }

        _config.Steering = _config.Steering with { Center = (int)Math.Round(_steeringCenterAverager.Mean) };
        SteeringCenterCapturedLabel.Text = _config.Steering.Center.ToString("X4");

        _wizardPhase = 2;
        _steeringRangeTracker.Reset();
        CalibrationStatusLabel.Text = "Turn the wheel FULL LEFT and FULL RIGHT (take your time), then click Done.";
        UpdateWizardStepUi();
    }

    private void SteeringDoneButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeWizard != WizardKind.Steering || _wizardPhase != 2) return;

        if (!_steeringRangeTracker.HasData)
        {
            CalibrationStatusLabel.Text = "No steering range captured yet — turn the wheel left/right and try again.";
            return;
        }

        _config.Steering = _config.Steering with
        {
            Left = _steeringRangeTracker.Min,
            Right = _steeringRangeTracker.Max
        };

        CompleteWizard("Steering calibration complete.");
    }

    private void PedalsSetRestButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeWizard != WizardKind.Pedals || _wizardPhase != 1) return;

        if (!_pedalRestAveragers[0].HasData)
        {
            CalibrationStatusLabel.Text = "No pedal samples yet — connect the wheel and try again.";
            return;
        }

        (_config.Throttle, _config.Brake, _config.Clutch) = PedalCalibrationCapture.BuildRestFromCapture(
            _config.Throttle, _pedalRestAveragers[0],
            _config.Brake, _pedalRestAveragers[1],
            _config.Clutch, _pedalRestAveragers[2]);

        ThrottleRestCapturedLabel.Text = _config.Throttle.Rest.ToString("X2");
        BrakeRestCapturedLabel.Text = _config.Brake.Rest.ToString("X2");
        ClutchRestCapturedLabel.Text = _config.Clutch.Rest.ToString("X2");

        _wizardPhase = 2;
        foreach (var r in _pedalRangeTrackers) r.Reset();
        CalibrationStatusLabel.Text = "Press each pedal (throttle, brake, clutch) fully — take your time — then click Done.";
        UpdateWizardStepUi();
    }

    private void PedalsDoneButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeWizard != WizardKind.Pedals || _wizardPhase != 2) return;

        if (!_pedalRangeTrackers[0].HasData)
        {
            CalibrationStatusLabel.Text = "No pedal presses captured yet — press the pedals and try again.";
            return;
        }

        (_config.Throttle, _config.Brake, _config.Clutch) = PedalCalibrationCapture.BuildFromCapture(
            _config.Throttle, _pedalRangeTrackers[0],
            _config.Brake, _pedalRangeTrackers[1],
            _config.Clutch, _pedalRangeTrackers[2]);

        CompleteWizard("Pedal calibration complete.");
    }

    private void CalibrationCancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeWizard == WizardKind.None) return;

        if (_activeWizard == WizardKind.Steering && _steeringBackup is { } steeringBackup)
        {
            _config.Steering = steeringBackup;
        }
        else if (_activeWizard == WizardKind.Pedals && _pedalsBackup is { } pedalsBackup)
        {
            _config.Throttle = pedalsBackup.Throttle;
            _config.Brake = pedalsBackup.Brake;
            _config.Clutch = pedalsBackup.Clutch;
        }

        _activeWizard = WizardKind.None;
        _wizardPhase = 0;
        CalibrationStatusLabel.Text = "Calibration cancelled — previous values restored.";
        ApplyConfigToUi();
        SetWizardControlsEnabled(running: false);
    }

    private void SetWizardControlsEnabled(bool running)
    {
        CalibrateSteeringButton.IsEnabled = !running;
        CalibratePedalsButton.IsEnabled = !running;
        CalibrationCancelButton.IsEnabled = running;
        UpdateWizardStepUi();
    }

    /// <summary>Shows/hides the step-specific action buttons and step badge for whichever wizard step is active.</summary>
    private void UpdateWizardStepUi()
    {
        SteeringSetCenterButton.Visibility = _activeWizard == WizardKind.Steering && _wizardPhase == 1
            ? Visibility.Visible : Visibility.Collapsed;
        SteeringDoneButton.Visibility = _activeWizard == WizardKind.Steering && _wizardPhase == 2
            ? Visibility.Visible : Visibility.Collapsed;
        PedalsSetRestButton.Visibility = _activeWizard == WizardKind.Pedals && _wizardPhase == 1
            ? Visibility.Visible : Visibility.Collapsed;
        PedalsDoneButton.Visibility = _activeWizard == WizardKind.Pedals && _wizardPhase == 2
            ? Visibility.Visible : Visibility.Collapsed;

        CalibrationStepLabel.Text = _activeWizard switch
        {
            WizardKind.Steering => $"Step {_wizardPhase}/2",
            WizardKind.Pedals => $"Step {_wizardPhase}/2",
            _ => string.Empty
        };
    }

    /// <summary>
    /// Feeds one live-state sample (from the ~30 Hz UI timer) into whichever
    /// wizard step is currently active, updating its live readout. Never
    /// advances a step on its own — only a button click does that.
    /// </summary>
    private void FeedWizardSample(G27RawState state)
    {
        switch (_activeWizard)
        {
            case WizardKind.Steering:
                FeedSteeringWizard(state);
                break;
            case WizardKind.Pedals:
                FeedPedalsWizard(state);
                break;
        }
    }

    private void FeedSteeringWizard(G27RawState s)
    {
        if (_wizardPhase == 1)
        {
            _steeringCenterAverager.Add(s.Steering);
            SteeringCenterCapturedLabel.Text = ((int)Math.Round(_steeringCenterAverager.Mean)).ToString("X4");
        }
        else if (_wizardPhase == 2)
        {
            _steeringRangeTracker.Add(s.Steering);
            SteeringLeftCapturedLabel.Text = _steeringRangeTracker.Min.ToString("X4");
            SteeringRightCapturedLabel.Text = _steeringRangeTracker.Max.ToString("X4");
        }
    }

    private void FeedPedalsWizard(G27RawState s)
    {
        // Goes through the same PedalRoles remap as the live Monitor/Calibration
        // readouts, so the wizard always calibrates whichever physical pedal
        // channel is currently assigned to each role.
        byte[] raws =
        {
            s.GetChannelRaw(_config.PedalRoles.Throttle),
            s.GetChannelRaw(_config.PedalRoles.Brake),
            s.GetChannelRaw(_config.PedalRoles.Clutch)
        };

        if (_wizardPhase == 1)
        {
            for (int i = 0; i < 3; i++)
                _pedalRestAveragers[i].Add(raws[i]);

            ThrottleRestCapturedLabel.Text = ((int)Math.Round(_pedalRestAveragers[0].Mean)).ToString("X2");
            BrakeRestCapturedLabel.Text = ((int)Math.Round(_pedalRestAveragers[1].Mean)).ToString("X2");
            ClutchRestCapturedLabel.Text = ((int)Math.Round(_pedalRestAveragers[2].Mean)).ToString("X2");
        }
        else if (_wizardPhase == 2)
        {
            for (int i = 0; i < 3; i++)
                _pedalRangeTrackers[i].Add(raws[i]);

            ThrottleFullCapturedLabel.Text = PedalCalibrationCapture.FarthestFromRest(_pedalRangeTrackers[0], _config.Throttle.Rest).ToString("X2");
            BrakeFullCapturedLabel.Text = PedalCalibrationCapture.FarthestFromRest(_pedalRangeTrackers[1], _config.Brake.Rest).ToString("X2");
            ClutchFullCapturedLabel.Text = PedalCalibrationCapture.FarthestFromRest(_pedalRangeTrackers[2], _config.Clutch.Rest).ToString("X2");
        }
    }

    private void CompleteWizard(string message)
    {
        _activeWizard = WizardKind.None;
        _wizardPhase = 0;
        CalibrationStatusLabel.Text = message;
        SetWizardControlsEnabled(running: false);

        try
        {
            ConfigStore.Save(_config);
            StatusText.Text = $"Config saved to {ConfigStore.DefaultPath}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Save config failed: {ex.Message}";
        }
    }

    // ---- Settings panel: instant (live) apply --------------------------------
    //
    // Every handler below updates _config immediately, pushes the change to
    // the wheel right away if connected (ShowLiveApplied gives the user a
    // small "applied" confirmation), and schedules a debounced disk save via
    // SchedulePersist so a fast slider drag doesn't hit the filesystem on
    // every tick. If the wheel isn't connected, the value is still saved —
    // it takes effect on the next Connect via ApplyAllPersistentSettingsOnConnect.

    private void RotationSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        int deg = (int)Math.Round(e.NewValue);
        RotationValueLabel.Text = deg.ToString();
        _config.RotationDeg = deg;

        if (_device.Transport is { } t)
        {
            SafeWrite(t, Lg4ffReports.SetRange(deg));
            _appliedRotationDeg = deg;
            RefreshAppliedSettingsReadout();
            ShowLiveApplied($"Rotation {deg}° applied");
        }
        else
        {
            ShowLiveApplied($"Rotation {deg}° saved (applies on connect)");
        }

        SchedulePersist();
    }

    private void ApplyRotationButton_Click(object sender, RoutedEventArgs e)
    {
        if (_device.Transport is { } t)
        {
            SafeWrite(t, Lg4ffReports.SetRange(_config.RotationDeg));
            _appliedRotationDeg = _config.RotationDeg;
            RefreshAppliedSettingsReadout();
        }
        else
        {
            StatusText.Text = "Not connected — rotation will apply on next connect.";
        }
    }

    private void MasterGainSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        MasterGainValueLabel.Text = $"{e.NewValue:F0}%";
        _config.MasterGain = e.NewValue / 100.0;

        // Gain has no dedicated wheel HID command — it scales whatever
        // constant force the FFB test panel is currently outputting, so a
        // change is felt immediately if a test force is already applied.
        if (_device.Transport is { } t && ForceSlider.Value != 0)
            SafeWrite(t, Lg4ffReports.ConstantForce(ForceScaling.SliderToForceByte((int)Math.Round(ForceSlider.Value), _config.MasterGain)));

        RefreshAppliedSettingsReadout();
        ShowLiveApplied($"Gain {e.NewValue:F0}% applied");
        SchedulePersist();
    }

    private void DeadzoneSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        DeadzoneValueLabel.Text = $"{e.NewValue:F0}%";
        _config.Deadzone = e.NewValue / 100.0;

        // No wheel HID command for deadzone either — it reshapes the
        // steering readout computed fresh from _config every UI tick, so it
        // is already "live" the instant _config changes.
        ShowLiveApplied($"Deadzone {e.NewValue:F0}% applied");
        SchedulePersist();
    }

    private void AutocenterStrengthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        ApplyFfbStrengthSlider(e.NewValue, AutocenterStrengthValueLabel, "Autocenter", pct => _config.AutocenterStrength = pct);
    }

    private void DamperStrengthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        ApplyFfbStrengthSlider(e.NewValue, DamperStrengthValueLabel, "Damper", pct => _config.DamperStrength = pct);
    }

    /// <summary>
    /// Friction is a separate lg4ff effect from the damper (different opcode
    /// and a full-byte coefficient rather than a 4-bit nibble — see
    /// <see cref="Lg4ffReports.Friction"/>), but follows the exact same
    /// live-apply/persist/status pattern as autocenter and damper above.
    /// </summary>
    private void FrictionStrengthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        ApplyFfbStrengthSlider(e.NewValue, FrictionStrengthValueLabel, "Friction", pct => _config.FrictionStrength = pct);
    }

    /// <summary>
    /// Shared live-apply for the autocenter/damper/friction strength sliders,
    /// which are identical apart from their value box, <see cref="_config"/>
    /// field and effect name: round to an integer percent, show it, store it,
    /// push all persistent FFB settings to the wheel (a no-op when
    /// disconnected), then confirm and debounce-persist. The confirmation text
    /// matches whether the wheel is connected ("applied") or not ("saved").
    /// </summary>
    private void ApplyFfbStrengthSlider(double newValue, TextBox valueBox, string effectName, Action<int> setConfig)
    {
        int pct = (int)Math.Round(newValue);
        valueBox.Text = $"{pct}%";
        setConfig(pct);
        ApplyPersistentFfbSettings();
        ShowLiveApplied(_device.Transport is not null ? $"{effectName} {pct}% applied" : $"{effectName} {pct}% saved (applies on connect)");
        SchedulePersist();
    }

    /// <summary>
    /// Independent per-pedal deadzone (see <see cref="PedalCalibration.Deadzone"/>).
    /// No wheel HID command — like steering deadzone, it reshapes the pedal
    /// readout computed fresh from <see cref="_config"/> every UI tick, so
    /// it is already "live" the instant <see cref="_config"/> changes.
    /// </summary>
    private void ThrottleDeadzoneSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        ApplyPedalDeadzoneSlider(e.NewValue, ThrottleDeadzoneValueLabel, "Throttle", () => _config.Throttle, c => _config.Throttle = c);
    }

    private void BrakeDeadzoneSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        ApplyPedalDeadzoneSlider(e.NewValue, BrakeDeadzoneValueLabel, "Brake", () => _config.Brake, c => _config.Brake = c);
    }

    private void ClutchDeadzoneSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        ApplyPedalDeadzoneSlider(e.NewValue, ClutchDeadzoneValueLabel, "Clutch", () => _config.Clutch, c => _config.Clutch = c);
    }

    /// <summary>
    /// Shared live-apply for the three per-pedal deadzone sliders, identical
    /// apart from their value box, pedal name and which <see cref="PedalCalibration"/>
    /// they update. Like the steering deadzone there is no wheel HID command —
    /// the value reshapes the pedal readout computed fresh from <see cref="_config"/>
    /// every UI tick, so it is already "live" the instant <see cref="_config"/>
    /// changes; only the debounced disk save is scheduled.
    /// </summary>
    private void ApplyPedalDeadzoneSlider(double newValue, TextBox valueBox, string pedalName, Func<PedalCalibration> get, Action<PedalCalibration> set)
    {
        valueBox.Text = $"{newValue:F0}%";
        set(get() with { Deadzone = newValue / 100.0 });
        ShowLiveApplied($"{pedalName} deadzone {newValue:F0}% applied");
        SchedulePersist();
    }

    /// <summary>
    /// Manual RPM/shift-LED bar test slider (see <see cref="DeviceConfig.RpmLedPercent"/>
    /// and <see cref="Lg4ffReports.LedBarForPercent"/> for why this is manual
    /// rather than telemetry-driven). Applies live like every other Settings
    /// control, with the same "saved (applies on connect)" fallback when
    /// disconnected.
    /// </summary>
    private void RpmLedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        int pct = (int)Math.Round(e.NewValue);
        RpmLedValueLabel.Text = $"{pct}%";
        _config.RpmLedPercent = pct;

        // Render immediately through the shared, change-guarded LED path (a no-op
        // when disconnected); the ~30 Hz UI pump keeps it live afterwards and
        // blinks it while pct == 100.
        ApplyLedLevel(pct);
        ShowLiveApplied(_device.Transport is not null
            ? $"RPM LEDs {pct}% applied"
            : $"RPM LEDs {pct}% saved (applies on connect)");

        SchedulePersist();
    }

    /// <summary>
    /// Sets how fast the rev/shift LEDs blink once any source hits 100% (the
    /// duration each on/off phase is shown; a full cycle is twice this). It only
    /// changes the timing of the shared blink in <see cref="ApplyLedLevel"/>, so
    /// there is no wheel HID command — it applies live the instant
    /// <see cref="_config"/> changes; only the debounced disk save is scheduled.
    /// </summary>
    private void LedBlinkIntervalSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        int ms = (int)Math.Round(e.NewValue);
        LedBlinkIntervalValueLabel.Text = $"{ms} ms";
        _config.LedBlinkIntervalMs = ms;
        ShowLiveApplied($"LED blink interval {ms} ms applied");
        SchedulePersist();
    }

    /// <summary>Manual "all off" shortcut for the RPM LED test control — also resets the slider so the UI stays in sync.</summary>
    private void RpmLedAllOffButton_Click(object sender, RoutedEventArgs e)
    {
        RpmLedSlider.Value = 0; // triggers RpmLedSlider_ValueChanged, which writes SetLeds(0) when connected

        if (_device.Transport is { } t)
        {
            SafeWrite(t, Lg4ffReports.LedsOff());
            _appliedRpmLedPercent = 0;
            RefreshAppliedSettingsReadout();
            ShowLiveApplied("RPM LEDs off");
        }
        else
        {
            ShowLiveApplied("RPM LEDs off (saved; applies on connect)");
        }
    }

    /// <summary>
    /// Chooses what drives the rev-LED bar: Manual (the slider) or a live input
    /// axis. Switching to an axis hands LED updates to <see cref="UiTimer_Tick"/>;
    /// switching back to Manual re-applies the slider value immediately.
    /// </summary>
    private void RpmLedSourceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized) return; // fires during XAML load / ApplyConfigToUi before elements exist
        if (RpmLedSourceCombo.SelectedItem is not RpmLedSource source) return;

        _config.RpmLedSource = source;
        _lastLedMask = -1; // force the next LED write regardless of prior state
        UpdateRpmLedManualEnabled();

        if (source == RpmLedSource.Manual)
        {
            // Restore the manual test value to the wheel; axis modes stop updating.
            int pct = _config.RpmLedPercent;
            if (_device.Transport is { } t)
            {
                SafeWrite(t, Lg4ffReports.SetLeds(Lg4ffReports.LedBarForPercent(pct)));
                _appliedRpmLedPercent = pct;
                RefreshAppliedSettingsReadout();
            }
            ShowLiveApplied("LED source: Manual");
        }
        else
        {
            // Live axis modes take effect on the next UiTimer_Tick from input.
            ShowLiveApplied($"LED source: {source}");
        }

        SchedulePersist();
    }

    /// <summary>Manual LED controls are only usable in Manual mode; in axis mode the value box becomes a live read-only meter.</summary>
    private void UpdateRpmLedManualEnabled()
    {
        bool manual = _config.RpmLedSource == RpmLedSource.Manual;
        RpmLedSlider.IsEnabled = manual;
        RpmLedAllOffButton.IsEnabled = manual;
        RpmLedValueLabel.IsReadOnly = !manual;
    }

    /// <summary>
    /// Maps a normalized input value (0..1) onto the rev-LED bar for the
    /// axis-driven LED source. Updates the value box as a live meter and only
    /// sends a HID report when the discrete bar level actually changes (guarded
    /// by <see cref="_lastLedMask"/>), so it won't spam the wheel every tick.
    /// </summary>
    private void ApplyAxisLeds(double value01)
    {
        int pct = (int)Math.Round(Math.Clamp(value01, 0.0, 1.0) * 100);
        RpmLedValueLabel.Text = $"{pct}%";
        ApplyLedLevel(pct);
    }

    /// <summary>
    /// Shared rev-LED renderer for every source (manual slider, the live axis
    /// meters, and the telemetry RPM shift indicator): below 100% it draws the
    /// cumulative bar; at 100% it blinks all five LEDs (full bar &lt;-&gt; off) as
    /// a hard "maxed / shift now" cue. The blink phase flips on a time-based
    /// interval (<see cref="DeviceConfig.LedBlinkIntervalMs"/> per on/off phase)
    /// so the rate honors the configured milliseconds regardless of the ~30 Hz
    /// UI tick. Rides the <see cref="_lastLedMask"/> change-guard, so a HID
    /// report is only sent when the shown mask actually flips; dropping below
    /// 100% resets the blink so re-entering flashes on first. Does not touch the
    /// value box — callers own that (so Manual's editable box isn't clobbered).
    /// </summary>
    private void ApplyLedLevel(int pct)
    {
        if (pct >= 100)
        {
            DateTime nowUtc = DateTime.UtcNow;
            int intervalMs = Math.Clamp(_config.LedBlinkIntervalMs, LedBlinkIntervalMinMs, LedBlinkIntervalMaxMs);
            if ((nowUtc - _ledBlinkPhaseStartUtc).TotalMilliseconds >= intervalMs)
            {
                _ledBlinkOn = !_ledBlinkOn;
                _ledBlinkPhaseStartUtc = nowUtc;
            }

            byte mask = _ledBlinkOn ? Lg4ffReports.LedBarForPercent(100) : (byte)0x00;
            WriteLedMask(mask, 100);
        }
        else
        {
            ResetLedBlink();
            WriteLedMask(Lg4ffReports.LedBarForPercent(pct), pct);
        }
    }

    /// <summary>
    /// Writes an explicit LED bitmask to the wheel, guarded by
    /// <see cref="_lastLedMask"/> so a HID report is only sent when the shown
    /// mask actually changes (no per-tick spam). No-op when disconnected.
    /// <paramref name="pct"/> is recorded for the applied-settings readout only.
    /// </summary>
    private void WriteLedMask(byte mask, int pct)
    {
        if (_device.Transport is not { } t) return;
        if (mask == _lastLedMask) return;

        SafeWrite(t, Lg4ffReports.SetLeds(mask));
        _lastLedMask = mask;
        _appliedRpmLedPercent = pct;
        RefreshAppliedSettingsReadout();
    }

    /// <summary>Resets the blink to the "on" phase so re-entering 100% flashes on first.</summary>
    private void ResetLedBlink()
    {
        _ledBlinkOn = true;
        _ledBlinkPhaseStartUtc = DateTime.UtcNow;
    }

    // ---- Wreckfest 2 telemetry: lifecycle + per-tick consumption ------------

    /// <summary>
    /// Starts the UDP telemetry listener on <paramref name="port"/>. Called from
    /// <see cref="OnGameActivated"/> when the detected profile's
    /// <see cref="GameProfile.TelemetryFormat"/> is not None (port derived via
    /// <see cref="TelemetryFormats.PortFor"/>). A bind failure (e.g. port
    /// already in use) is surfaced to the status line via the listener's own
    /// StatusChanged event rather than thrown, so the app keeps running.
    /// </summary>
    private void StartTelemetry(int port)
    {
        StopTelemetry();

        _telemetry = new TelemetryListener(port);
        _telemetry.MainReceived += OnTelemetryMainReceived; // background thread
        _telemetry.StatusChanged += msg => Dispatcher.Invoke(() => StatusText.Text = msg);
        _telemetry.Start();
        _telemetryRunning = _telemetry.IsRunning;
    }

    /// <summary>Stops and disposes the telemetry listener (and the game-FFB output it feeds). Safe to call repeatedly.</summary>
    private void StopTelemetry()
    {
        // Game FFB is only meaningful while telemetry is running.
        DisposeGameFfbOutput();

        if (_telemetry is { } t)
        {
            t.MainReceived -= OnTelemetryMainReceived;
            t.Stop();
            t.Dispose();
        }
        _telemetry = null;
        _telemetryRunning = false;

        lock (_telemetryLock)
        {
            _haveTelemetry = false;
        }
    }

    /// <summary>Runs on the listener's background receive thread — stash only, no UI access.</summary>
    private void OnTelemetryMainReceived(Wf2Telemetry data)
    {
        lock (_telemetryLock)
        {
            _latestTelemetry = data;
            _haveTelemetry = true;
            _lastTelemetryUtc = DateTime.UtcNow;
        }
    }

    /// <summary>
    /// Per-UI-tick consumption of the latest telemetry: refreshes the Monitor
    /// status readout, drives the rev-LEDs from RPM when the active profile has
    /// <see cref="GameProfile.LedsFromTelemetryRpm"/>, and streams the game
    /// force to the wheel when the active profile has
    /// <see cref="GameProfile.GameFfbEnabled"/>. All telemetry behavior keys off
    /// the ACTIVE game profile (not global config); with no active profile there
    /// is nothing to do. All wheel writes happen here on the UI thread.
    /// </summary>
    private void ProcessTelemetryTick()
    {
        EnsureGameFfbOutput();

        Wf2Telemetry data;
        bool have;
        DateTime lastUtc;
        long packetCount = _telemetry?.PacketCount ?? 0;
        long mainCount = _telemetry?.MainPacketCount ?? 0;
        lock (_telemetryLock)
        {
            data = _latestTelemetry;
            have = _haveTelemetry;
            lastUtc = _lastTelemetryUtc;
        }

        double ageMs = have ? (DateTime.UtcNow - lastUtc).TotalMilliseconds : double.MaxValue;
        bool fresh = have && ageMs < TelemetryStaleMs;

        GameProfile? profile = _activeGameProfile;

        UpdateTelemetryStatusReadout(data, have, fresh, packetCount, mainCount);

        // Auto-range: match the wheel's rotation range to the current car.
        ApplyAutoRangeTick(data, fresh);

        // Rev-LEDs from real engine RPM (shift indicator) — profile-driven.
        if (profile?.LedsFromTelemetryRpm == true)
        {
            if (fresh)
            {
                // Map idle..redline onto 0..100%. At/above the car's redline the
                // value saturates to 1.0, so the shared renderer (ApplyAxisLeds ->
                // ApplyLedLevel) blinks all LEDs as the shift cue; below it shows
                // the cumulative bar.
                double span = Math.Max(1, data.RpmRedline - data.RpmIdle);
                double v = Math.Clamp((data.Rpm - data.RpmIdle) / span, 0.0, 1.0);
                ApplyAxisLeds(v);
            }
            else
            {
                ResetLedBlink();
                RpmLedValueLabel.Text = "--"; // no signal
            }
        }

        // Opt-in Game-FFB: feed the WheelOutput every tick. Only stream the
        // game's force while the human is ACTUALLY DRIVING — CONTROL_PLAYER
        // (not the AI) AND PHYSICS_RUNNING (WF2: "in race and not paused").
        // Every other state (paused, menus, pre-race, finished, or the AI
        // driving on the leaderboard) commands center (0), so the slew limiter
        // ramps the wheel back to center and holds it quiet instead of leaving
        // a stale constant force that walks the wheel to a lock. Fixes both the
        // post-race AI wander and the "pause while turned -> wheel drifts to the
        // opposite extreme" bug.
        bool gameFfbEnabled = profile?.GameFfbEnabled == true;
        if (_gameFfbOutput is { } ffb)
        {
            bool driving = fresh && gameFfbEnabled && data.PlayerInControl && data.PhysicsRunning;
            double target = driving ? MapGameFfbForce(data) : 0.0;
            try { ffb.SetForce(target); }
            catch (Exception ex) { StatusText.Text = $"Game FFB write failed: {ex.Message}"; }
            TelemetryStatusLabel.Text += $"\nGame FFB: on — force {target:+0.00;-0.00;0.00}";
        }
        else if (gameFfbEnabled)
        {
            TelemetryStatusLabel.Text += "\nGame FFB: enabled, waiting for wheel connection + telemetry";
        }
    }

    /// <summary>
    /// Telemetry-driven auto-range: when <see cref="DeviceConfig.AutoRangeFromGame"/>
    /// is on, telemetry is fresh and the wheel is connected, sets the wheel's
    /// rotation range to the current car's <c>steeringWheelLockToLock</c>
    /// (clamped to the wheel's 40..900 range) via the SAME path the manual
    /// Rotation slider uses. This is a live override only — it never overwrites
    /// <see cref="_config"/>.RotationDeg. We write only when the game value
    /// changes (guarded by <see cref="_lastAutoRangeDeg"/>) so we don't spam
    /// SetRange every tick. When the feature turns off, telemetry goes stale,
    /// or the wheel disconnects, the manual <see cref="_config"/>.RotationDeg is
    /// re-applied exactly once (guarded by <see cref="_autoRangeWasActive"/>).
    ///
    /// Manual-vs-auto interaction: the Rotation slider stays enabled while
    /// auto-range is on and its value is informational; if the user drags it,
    /// their write takes effect immediately but auto-range simply re-asserts
    /// the car's value on the next *new* telemetry lock-to-lock (the simplest
    /// contract — we don't fight the slider mid-value).
    /// </summary>
    private void ApplyAutoRangeTick(Wf2Telemetry data, bool fresh)
    {
        // "Engaged" = the feature is on for the active profile and the wheel is
        // connected. Deliberately NOT gated on telemetry freshness: once we've
        // matched the car's lock-to-lock we HOLD that range through pauses,
        // leaderboards and race-end. We only revert to the base rotation when
        // the feature is actually turned off or the game closes (profile
        // deactivates) — not on a stale-telemetry blip, which was making the
        // range flip-flop ("(from game)" <-> "(base restored)") every race end.
        bool engaged = _activeGameProfile?.AutoRangeFromGame == true && _device.Transport is not null;

        if (engaged && _device.Transport is { } t)
        {
            // Apply the car's steering lock only on a FRESH, valid, changed
            // value (0/negative = no car loaded yet; stale = paused/leaderboard,
            // so we hold the current range rather than touch it).
            if (fresh && data.SteeringLockToLock > 0)
            {
                int deg = Math.Clamp(data.SteeringLockToLock, WheelMinRangeDeg, WheelMaxRangeDeg);
                if (deg != _lastAutoRangeDeg)
                {
                    SafeWrite(t, Lg4ffReports.SetRange(deg));
                    _appliedRotationDeg = deg;
                    _lastAutoRangeDeg = deg;
                    RefreshAppliedSettingsReadout();
                    ShowLiveApplied($"Rotation {deg}° (from game)");
                }
            }
            _autoRangeWasActive = true;
            return;
        }

        // Auto-range is no longer engaged (feature turned off, or the game
        // closed so the profile deactivated). If it WAS engaged, restore the
        // base rotation once, then reset state. This no longer fires on a mere
        // telemetry pause, so it doesn't churn at race end.
        if (_autoRangeWasActive)
        {
            // Base rotation: the active profile's if one is still applied,
            // otherwise the app's manual setting.
            int restoreDeg = _activeGameProfile?.RotationDeg ?? _config.RotationDeg;
            if (_device.Transport is { } t2)
            {
                SafeWrite(t2, Lg4ffReports.SetRange(restoreDeg));
                _appliedRotationDeg = restoreDeg;
                RefreshAppliedSettingsReadout();
                ShowLiveApplied($"Rotation {restoreDeg}° (base restored)");
            }
            _autoRangeWasActive = false;
            _lastAutoRangeDeg = -1;
        }
    }

    /// <summary>
    /// Maps the signed, normalized game force to the [-1,1] torque the
    /// <see cref="WheelOutput"/> expects: optional sign invert, then Game-FFB
    /// gain and master gain. <see cref="WheelOutput.SetForce"/> clamps and
    /// converts to the constant-force byte (128 = center).
    /// </summary>
    private double MapGameFfbForce(Wf2Telemetry data)
    {
        double f = data.FfbForce;
        GameProfile? profile = _activeGameProfile;
        if (profile?.GameFfbInvert == true) f = -f;
        int gain = profile?.GameFfbGain ?? 100;
        return f * (gain / 100.0) * _config.MasterGain;
    }

    /// <summary>
    /// Creates the game-FFB <see cref="WheelOutput"/> when it should be active
    /// (enabled + telemetry running + wheel connected) and disposes it when it
    /// shouldn't. Intentionally does NOT call <see cref="WheelOutput.Init"/> —
    /// rotation/spring are managed by the app's own Settings path.
    /// </summary>
    private void EnsureGameFfbOutput()
    {
        GameProfile? profile = _activeGameProfile;
        bool shouldRun = profile?.GameFfbEnabled == true && _telemetryRunning && _device.Transport is not null;

        if (shouldRun && _gameFfbOutput is null && _device.Transport is { } t)
        {
            _gameFfbOutput = new WheelOutput(t, new WheelOutputOptions(GameFfbMaxSlew, GameFfbWatchdogMs, profile!.RotationDeg));
        }
        else if (!shouldRun && _gameFfbOutput is not null)
        {
            DisposeGameFfbOutput();
        }
    }

    /// <summary>
    /// Disposes the game-FFB output (which stops effects and ramps the constant
    /// force back to center), then re-applies the persistent autocenter/damper/
    /// friction the Stop() cleared — so turning Game-FFB off leaves the wheel in
    /// the state the Settings tab expects, not dead.
    /// </summary>
    private void DisposeGameFfbOutput()
    {
        WheelOutput? ffb = _gameFfbOutput;
        _gameFfbOutput = null;
        if (ffb is null) return;

        try { ffb.Dispose(); } catch { /* transport may already be gone on disconnect */ }
        ApplyPersistentFfbSettings(); // no-op if disconnected
    }

    /// <summary>Compact WF2 telemetry status shown on the Profiles tab — reflects whatever the active profile is doing.</summary>
    private void UpdateTelemetryStatusReadout(Wf2Telemetry data, bool have, bool fresh, long packetCount, long mainCount)
    {
        GameProfile? profile = _activeGameProfile;

        if (profile is null)
        {
            TelemetryStatusLabel.Text = "No active game profile — telemetry idle. Telemetry is per-profile (Profiles tab).";
            return;
        }

        if (profile.TelemetryFormat == TelemetryFormat.None)
        {
            TelemetryStatusLabel.Text = $"{profile.Name}: no telemetry for this profile (generic game — set a telemetry format in the Profiles tab if supported).";
            return;
        }

        int port = TelemetryFormats.PortFor(profile.TelemetryFormat);

        if (!_telemetryRunning)
        {
            TelemetryStatusLabel.Text = $"{profile.Name}: telemetry NOT listening (UDP {port} — bind failed?).";
            return;
        }

        string signal = fresh ? "receiving" : (have ? "stale (game paused/closed?)" : "waiting for game...");
        string live = have
            ? $"rpm {data.Rpm} / max {data.RpmMax} / redline {data.RpmRedline} | ffbForce {data.FfbForce:F3} | game FFB {(data.FfbEnabled ? "on" : "off")} | car lock-to-lock: {data.SteeringLockToLock}°"
            : "no data yet";

        TelemetryStatusLabel.Text =
            $"{profile.Name} — {TelemetryFormats.DisplayName(profile.TelemetryFormat)} UDP {port} — {signal}  |  packets {packetCount} (main {mainCount})  |  {live}";
    }

    /// <summary>
    /// One global "Pedal sensitivity" slider drives all three pedals'
    /// <see cref="PedalCalibration.Sensitivity"/> gamma exponent — the fix
    /// for G27 pedals that reach full electrical signal with only moderate
    /// physical travel. Applied live via <see cref="PedalCalibration.Normalize"/>
    /// (no separate wiring needed — the Monitor/Calibration readouts read
    /// <see cref="_config"/> fresh every UI tick) and now auto-persisted
    /// (debounced) instead of requiring a manual Save Config click.
    /// </summary>
    private void PedalSensitivitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        double sensitivity = e.NewValue;
        PedalSensitivityValueLabel.Text = sensitivity.ToString("F2");
        _config.Throttle = _config.Throttle with { Sensitivity = sensitivity };
        _config.Brake = _config.Brake with { Sensitivity = sensitivity };
        _config.Clutch = _config.Clutch with { Sensitivity = sensitivity };

        ShowLiveApplied($"Pedal sensitivity {sensitivity:F2} applied");
        SchedulePersist();
    }

    private void ThrottleChannelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized || ThrottleChannelCombo.SelectedItem is not PedalChannel channel) return;
        _config.PedalRoles.Throttle = channel;
        RefreshPedalChannelLabels();
        ShowLiveApplied($"Throttle -> idx{(int)channel} applied");
        SchedulePersist();
    }

    private void BrakeChannelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized || BrakeChannelCombo.SelectedItem is not PedalChannel channel) return;
        _config.PedalRoles.Brake = channel;
        RefreshPedalChannelLabels();
        ShowLiveApplied($"Brake -> idx{(int)channel} applied");
        SchedulePersist();
    }

    private void ClutchChannelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized || ClutchChannelCombo.SelectedItem is not PedalChannel channel) return;
        _config.PedalRoles.Clutch = channel;
        RefreshPedalChannelLabels();
        ShowLiveApplied($"Clutch -> idx{(int)channel} applied");
        SchedulePersist();
    }

    /// <summary>Populates the three pedal-role dropdowns with the available physical channels.</summary>
    private void InitPedalRoleCombos()
    {
        var channels = Enum.GetValues<PedalChannel>();
        ThrottleChannelCombo.ItemsSource = channels;
        BrakeChannelCombo.ItemsSource = channels;
        ClutchChannelCombo.ItemsSource = channels;

        RpmLedSourceCombo.ItemsSource = Enum.GetValues<RpmLedSource>();
    }

    /// <summary>
    /// Shows a small transient "applied" confirmation in the always-visible
    /// connection bar, satisfying the "instant apply, with feedback"
    /// requirement without needing per-control status labels.
    /// </summary>
    private void ShowLiveApplied(string message) => LiveApplyStatusLabel.Text = $"{message} ✓";

    /// <summary>Opens an About-tab hyperlink in the default browser.</summary>
    private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { StatusText.Text = $"Couldn't open link: {ex.Message}"; }
        e.Handled = true;
    }

    // ---- GitHub-release auto-updater ---------------------------------------

    /// <summary>
    /// On-launch update check: runs the GitHub lookup off the UI thread (so it
    /// never delays startup or the wheel connect) and, if a newer release is
    /// found, reveals the non-modal update banner. Runs once — unhooks itself.
    /// </summary>
    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= MainWindow_Loaded;

        UpdateInfo? info = await UpdateChecker.CheckForUpdateAsync(_releaseFetcher, AppInfo.Version).ConfigureAwait(true);
        if (info is not null)
            ShowUpdateAvailable(info);
    }

    /// <summary>
    /// Manual "Check for updates" (About tab). Unlike the launch path this
    /// distinguishes the three outcomes the user cares about — up to date,
    /// update available, or couldn't reach GitHub — by fetching the JSON then
    /// parsing it locally.
    /// </summary>
    private async void CheckUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        UpdateCheckResultLabel.Text = "Checking...";
        try
        {
            string? json = await _releaseFetcher.FetchLatestReleaseJsonAsync().ConfigureAwait(true);
            if (json is null)
            {
                UpdateCheckResultLabel.Text = "Couldn't check (offline?)";
                return;
            }

            UpdateInfo? info = UpdateChecker.ParseRelease(json, AppInfo.Version);
            if (info is not null)
            {
                UpdateCheckResultLabel.Text = $"Update {info.Version} available.";
                ShowUpdateAvailable(info);
            }
            else
            {
                UpdateCheckResultLabel.Text = "You're up to date.";
            }
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    /// <summary>Records the pending update and reveals the non-modal install banner.</summary>
    private void ShowUpdateAvailable(UpdateInfo info)
    {
        _pendingUpdate = info;
        UpdateBannerText.Text = $"Update {info.Version} available. Install and restart now?";
        UpdateInstallButton.IsEnabled = true;
        UpdateLaterButton.IsEnabled = true;
        UpdateBanner.Visibility = Visibility.Visible;
    }

    /// <summary>"Later" — dismiss the banner; the update is still reachable via the About tab.</summary>
    private void UpdateLaterButton_Click(object sender, RoutedEventArgs e)
    {
        UpdateBanner.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// One-click "Install &amp; restart": download → verify → extract → spawn a
    /// detached helper that swaps the files after we exit → shut down. Any
    /// failure is caught and surfaced in the status bar (with a browser
    /// fallback for the non-writable / robocopy cases).
    /// </summary>
    private async void UpdateInstallButton_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is not { } info)
            return;

        UpdateInstallButton.IsEnabled = false;
        UpdateLaterButton.IsEnabled = false;
        try
        {
            await ApplyUpdateAsync(info).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Update failed: {ex.Message} — opening the release page instead.";
            OpenReleasePage();
            UpdateInstallButton.IsEnabled = true;
            UpdateLaterButton.IsEnabled = true;
        }
    }

    /// <summary>
    /// Downloads the release zip to <c>%TEMP%\OpenG27Update</c>, verifies it by
    /// SHA-256 (or a size sanity-check when no digest was published), extracts
    /// it, writes and launches a detached <c>apply-update.cmd</c> helper, then
    /// shuts the app down so the helper can replace the running files and
    /// relaunch. Returns early (leaving the banner usable) on a verification
    /// mismatch or a non-writable app directory.
    /// </summary>
    private async Task ApplyUpdateAsync(UpdateInfo info)
    {
        string tempRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "OpenG27Update");
        string extractDir = System.IO.Path.Combine(tempRoot, "extracted");
        string zipPath = System.IO.Path.Combine(tempRoot, $"OpenG27-{info.Version}.zip");

        // Start from a clean temp folder (also clears any earlier failed run).
        try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { /* best effort */ }
        Directory.CreateDirectory(tempRoot);

        StatusText.Text = $"Downloading update {info.Version}...";
        await DownloadFileAsync(info.DownloadUrl, zipPath, info.Size).ConfigureAwait(true);

        // Verify: SHA-256 when the release asset carries a digest, else a size
        // sanity-check. A mismatch aborts and deletes the file — never applied.
        if (!string.IsNullOrWhiteSpace(info.Sha256))
        {
            StatusText.Text = "Verifying download (SHA-256)...";
            string actual = await ComputeSha256Async(zipPath).ConfigureAwait(true);
            if (!string.Equals(actual, info.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(zipPath); } catch { /* best effort */ }
                StatusText.Text = "Update aborted: checksum mismatch (download corrupted). Nothing was changed.";
                UpdateInstallButton.IsEnabled = true;
                UpdateLaterButton.IsEnabled = true;
                return;
            }
        }
        else
        {
            var fi = new FileInfo(zipPath);
            if (info.Size > 0 && fi.Length != info.Size)
            {
                try { File.Delete(zipPath); } catch { /* best effort */ }
                StatusText.Text = "Update aborted: downloaded size didn't match. Nothing was changed.";
                UpdateInstallButton.IsEnabled = true;
                UpdateLaterButton.IsEnabled = true;
                return;
            }
        }

        StatusText.Text = "Extracting update...";
        await Task.Run(() => ZipFile.ExtractToDirectory(zipPath, extractDir)).ConfigureAwait(true);

        // The release zip contains a top-level OpenG27\ folder.
        string extractedAppDir = System.IO.Path.Combine(extractDir, "OpenG27");
        if (!Directory.Exists(extractedAppDir))
            throw new DirectoryNotFoundException("Update package layout was unexpected (no OpenG27 folder).");

        string appBaseDir = AppContext.BaseDirectory.TrimEnd('\\', '/');

        // A running exe can't overwrite itself, but if the app folder itself
        // isn't writable (e.g. Program Files without elevation) the helper's
        // robocopy would fail — fall back to the browser instead of pretending.
        if (!IsDirectoryWritable(appBaseDir))
        {
            StatusText.Text = "Can't update in place (app folder isn't writable). Opening the release page...";
            OpenReleasePage();
            UpdateInstallButton.IsEnabled = true;
            UpdateLaterButton.IsEnabled = true;
            return;
        }

        string exePath = System.IO.Path.Combine(appBaseDir, "OpenG27.App.exe");
        string scriptPath = System.IO.Path.Combine(tempRoot, "apply-update.cmd");
        File.WriteAllText(scriptPath, BuildApplyUpdateScript(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        // Launch the helper detached and hidden, passing PID + paths as args.
        int pid = Environment.ProcessId;
        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c \"\"{scriptPath}\" {pid} \"{extractedAppDir}\" \"{appBaseDir}\" \"{exePath}\" \"{tempRoot}\"\"",
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = System.IO.Path.GetTempPath()
        };
        Process.Start(psi);

        StatusText.Text = "Update ready — restarting...";

        // Cleanly shut down so the helper can replace the files and relaunch.
        Application.Current.Shutdown();
    }

    /// <summary>
    /// The detached helper. Waits for THIS process (PID = %1) to exit, mirrors
    /// the extracted OpenG27 folder (%2) over the app dir (%3) with robocopy,
    /// relaunches the exe (%4), then removes the temp files (%5). Written once
    /// per install; args are quoted so paths with spaces survive.
    /// </summary>
    private static string BuildApplyUpdateScript() =>
        "@echo off\r\n" +
        "setlocal\r\n" +
        "set \"PID=%~1\"\r\n" +
        "set \"SRC=%~2\"\r\n" +
        "set \"DEST=%~3\"\r\n" +
        "set \"EXE=%~4\"\r\n" +
        "set \"TMP=%~5\"\r\n" +
        "\r\n" +
        ":waitloop\r\n" +
        "tasklist /FI \"PID eq %PID%\" 2>nul | find \"%PID%\" >nul\r\n" +
        "if not errorlevel 1 (\r\n" +
        "    timeout /t 1 /nobreak >nul\r\n" +
        "    goto waitloop\r\n" +
        ")\r\n" +
        "\r\n" +
        "robocopy \"%SRC%\" \"%DEST%\" /E /R:3 /W:1 >nul\r\n" +
        "start \"\" \"%EXE%\"\r\n" +
        "timeout /t 2 /nobreak >nul\r\n" +
        "rmdir /s /q \"%TMP%\" >nul 2>&1\r\n";

    /// <summary>Downloads <paramref name="url"/> to <paramref name="destPath"/>, streaming with a % progress readout in the status bar.</summary>
    private async Task DownloadFileAsync(string url, string destPath, long expectedSize)
    {
        using HttpResponseMessage response =
            await UpdateDownloadClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(true);
        response.EnsureSuccessStatusCode();

        long total = response.Content.Headers.ContentLength ?? expectedSize;
        await using Stream src = await response.Content.ReadAsStreamAsync().ConfigureAwait(true);
        await using var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None);

        var buffer = new byte[81920];
        long readTotal = 0;
        int lastPct = -1;
        int n;
        while ((n = await src.ReadAsync(buffer).ConfigureAwait(true)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, n)).ConfigureAwait(true);
            readTotal += n;
            if (total > 0)
            {
                int pct = (int)(readTotal * 100 / total);
                if (pct != lastPct)
                {
                    lastPct = pct;
                    StatusText.Text = $"Downloading update... {pct}% ({readTotal / 1024 / 1024} / {total / 1024 / 1024} MB)";
                }
            }
        }
    }

    /// <summary>Computes the SHA-256 of a file as an uppercase hex string.</summary>
    private static async Task<string> ComputeSha256Async(string path)
    {
        await using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        byte[] hash = await sha.ComputeHashAsync(stream).ConfigureAwait(false);
        return Convert.ToHexString(hash);
    }

    /// <summary>Probes whether the app directory can be written to (so the in-place helper swap can succeed).</summary>
    private static bool IsDirectoryWritable(string dir)
    {
        try
        {
            string probe = System.IO.Path.Combine(dir, $".og27_write_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Opens the GitHub releases page in the default browser (the fallback when an in-place update can't proceed).</summary>
    private void OpenReleasePage()
    {
        try { Process.Start(new ProcessStartInfo(ReleasesPageUrl) { UseShellExecute = true }); }
        catch (Exception ex) { StatusText.Text = $"Couldn't open release page: {ex.Message}"; }
    }

    // --- Editable value boxes ---------------------------------------------
    // Each settings slider has a companion TextBox (its Tag bound to the
    // slider) so a user can type an exact value (e.g. 360°) instead of only
    // dragging. Committing sets slider.Value, which fires the slider's own
    // ValueChanged handler — the single source of truth for live-apply,
    // persistence, and re-formatting the box text.

    /// <summary>Selects all text when a value box gains focus so typing replaces it cleanly.</summary>
    private void ValueBox_GotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox tb) tb.SelectAll();
    }

    /// <summary>Enter commits the typed value and drops focus (which re-syncs the display).</summary>
    private void ValueBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox tb)
        {
            CommitValueBox(tb);
            // Move focus off the box so a second Enter doesn't re-commit; also
            // gives clear visual feedback that the value was accepted.
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    /// <summary>Focus-loss commits whatever is currently typed.</summary>
    private void ValueBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox tb) CommitValueBox(tb);
    }

    /// <summary>
    /// Parses the box text (tolerating a trailing unit like "%"), clamps it to
    /// the linked slider's range, and applies it. Setting <c>slider.Value</c>
    /// runs the slider's ValueChanged handler, which live-applies + persists +
    /// reformats the text. We always re-sync the text afterwards so an invalid
    /// or unchanged entry snaps back to the authoritative value.
    /// </summary>
    private void CommitValueBox(TextBox tb)
    {
        if (tb.Tag is not Slider slider) return;

        string raw = tb.Text ?? string.Empty;
        var cleaned = new string(raw.Where(c => char.IsDigit(c) || c is '.' or ',' or '-').ToArray())
            .Replace(',', '.');

        if (double.TryParse(cleaned, NumberStyles.Any, CultureInfo.InvariantCulture, out double v))
            slider.Value = Math.Clamp(v, slider.Minimum, slider.Maximum);

        // Re-sync unconditionally: covers a failed parse and the case where the
        // value was unchanged (so ValueChanged didn't fire to reformat the box).
        tb.Text = FormatSliderValue(slider);
    }

    /// <summary>
    /// Formats a slider's current value exactly as its ValueChanged handler
    /// does, so a typed-in value re-displays consistently. Rotation is a bare
    /// integer, pedal sensitivity is two decimals, everything else is an
    /// integer percent.
    /// </summary>
    private string FormatSliderValue(Slider slider)
    {
        if (ReferenceEquals(slider, RotationSlider))
            return ((int)Math.Round(slider.Value)).ToString();
        if (ReferenceEquals(slider, PedalSensitivitySlider))
            return slider.Value.ToString("F2", CultureInfo.InvariantCulture);
        if (ReferenceEquals(slider, LedBlinkIntervalSlider))
            return $"{(int)Math.Round(slider.Value)} ms";
        return $"{(int)Math.Round(slider.Value)}%";
    }

    /// <summary>Restarts the debounce window; the pending save fires <see cref="PersistDebounceTimer_Tick"/> once changes settle.</summary>
    private void SchedulePersist()
    {
        _persistDebounceTimer.Stop();
        _persistDebounceTimer.Start();
    }

    private void PersistDebounceTimer_Tick(object? sender, EventArgs e)
    {
        _persistDebounceTimer.Stop();
        try
        {
            ConfigStore.Save(_config);
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Auto-save failed: {ex.Message}";
        }
    }

    /// <summary>
    /// Pushes every persistent wheel setting (rotation, autocenter, damper,
    /// friction, RPM LED test value) from <see cref="_config"/> to the wheel
    /// — called once right after a successful Connect/auto-connect, since
    /// normal use afterwards relies on each Settings control applying live
    /// on its own.
    /// </summary>
    private void ApplyAllPersistentSettingsOnConnect()
    {
        if (_device.Transport is not { } t)
            return;

        SafeWrite(t, Lg4ffReports.SetRange(_config.RotationDeg));
        _appliedRotationDeg = _config.RotationDeg;
        ApplyPersistentFfbSettings();

        SafeWrite(t, Lg4ffReports.SetLeds(Lg4ffReports.LedBarForPercent(_config.RpmLedPercent)));
        _appliedRpmLedPercent = _config.RpmLedPercent;
        RefreshAppliedSettingsReadout();
    }

    /// <summary>
    /// Pushes the persisted autocenter/damper/friction strengths (from
    /// <see cref="_config"/>) to the wheel and updates the "currently
    /// applied" tracking fields. Applied on connect and whenever the user
    /// changes the Autocenter/Damper/Friction sliders or saves config. No-op
    /// when disconnected.
    /// </summary>
    private void ApplyPersistentFfbSettings()
    {
        if (_device.Transport is not { } t)
            return;

        ApplyAutocenterAndDamper(t, _config.AutocenterStrength, _config.DamperStrength);
        _appliedAutocenterStrength = _config.AutocenterStrength;
        _appliedDamperStrength = _config.DamperStrength;

        ApplyFriction(t, _config.FrictionStrength);
        _appliedFrictionStrength = _config.FrictionStrength;

        RefreshAppliedSettingsReadout();
    }

    /// <summary>
    /// Maps a friction strength percentage (0..100) to the raw coefficient
    /// byte and pushes it to the wheel, mirroring <see cref="ApplyAutocenterAndDamper"/>'s
    /// pattern: strength &gt; 0 loads <see cref="Lg4ffReports.Friction"/> at
    /// max clip, 0 sends <see cref="Lg4ffReports.FrictionOff"/>.
    /// </summary>
    private void ApplyFriction(IWheelTransport t, int frictionStrengthPct)
    {
        if (frictionStrengthPct > 0)
        {
            byte coeff = MapFrictionStrength(frictionStrengthPct);
            SafeWrite(t, Lg4ffReports.Friction(coeff, 0xFF));
        }
        else
        {
            SafeWrite(t, Lg4ffReports.FrictionOff());
        }
    }

    /// <summary>
    /// Maps an autocenter/damper strength percentage (0..100) to the raw
    /// slope/clip and damper-coefficient bytes and pushes them to the wheel.
    /// This is the single shared mapping used by the Settings-tab sliders
    /// (<see cref="ApplyPersistentFfbSettings"/>) and automatic per-game
    /// profile application (<see cref="OnGameActivated"/>/<see cref="OnGameDeactivated"/>),
    /// so both paths always compute identical wheel commands for the same
    /// strength values.
    /// </summary>
    private void ApplyAutocenterAndDamper(IWheelTransport t, int autocenterStrengthPct, int damperStrengthPct)
    {
        if (autocenterStrengthPct > 0)
        {
            (byte slope, byte clip) = MapAutocenterStrength(autocenterStrengthPct);
            SafeWrite(t, Lg4ffReports.SpringSet(slope, clip));
            SafeWrite(t, Lg4ffReports.SpringEnable());
        }
        else
        {
            SafeWrite(t, Lg4ffReports.SpringOff());
        }

        if (damperStrengthPct > 0)
        {
            byte coeff = MapDamperStrength(damperStrengthPct);
            SafeWrite(t, Lg4ffReports.Damper(coeff, 0xFF));
        }
        else
        {
            SafeWrite(t, Lg4ffReports.DamperOff());
        }
    }

    private static (byte Slope, byte Clip) MapAutocenterStrength(int strengthPct)
    {
        double pct = strengthPct / 100.0;
        byte slope = (byte)Math.Clamp((int)Math.Round(pct * 15.0), 0, 15);
        byte clip = (byte)Math.Clamp((int)Math.Round(pct * 255.0), 0, 255);
        return (slope, clip);
    }

    private static byte MapDamperStrength(int strengthPct)
    {
        double pct = strengthPct / 100.0;
        return (byte)Math.Clamp((int)Math.Round(pct * 15.0), 0, 15);
    }

    /// <summary>
    /// Unlike <see cref="MapDamperStrength"/>'s 4-bit nibble, friction's
    /// coefficient is a full byte (see <see cref="Lg4ffReports.Friction"/>),
    /// so this scales 0..100% across the full 0..255 range.
    /// </summary>
    private static byte MapFrictionStrength(int strengthPct)
    {
        double pct = strengthPct / 100.0;
        return (byte)Math.Clamp((int)Math.Round(pct * 255.0), 0, 255);
    }

    // ---- Per-game profile auto-apply ----------------------------------------
    //
    // GameDetector polls in the background (its own timer thread) and raises
    // GameActivated/GameDeactivated only on transitions. Both handlers are
    // marshaled onto the UI thread via Dispatcher.Invoke (see the
    // subscriptions in the constructor) before touching any UI element.

    /// <summary>
    /// Applies a detected game's profile to the wheel: rotation range, then
    /// autocenter/damper via the same mapping the Settings tab uses. If the
    /// wheel isn't connected, logs and does nothing further (no crash).
    /// </summary>
    private void OnGameActivated(GameProfile profile)
    {
        _activeGameProfile = profile;
        RefreshGameProfilesUi();

        // Telemetry lifecycle is tied to the active profile: start the listener
        // (on the port derived statically from the profile's telemetry format)
        // only if this profile is telemetry-capable; otherwise make sure nothing
        // is left listening from before.
        if (profile.TelemetryFormat != TelemetryFormat.None)
            StartTelemetry(TelemetryFormats.PortFor(profile.TelemetryFormat));
        else
            StopTelemetry();

        // Force the next LED write regardless of prior state, so a profile that
        // drives LEDs from RPM takes over cleanly.
        _lastLedMask = -1;

        if (_device.Transport is not { } t)
        {
            StatusText.Text = $"{profile.Name} detected — game running but wheel not connected.";
            return;
        }

        SafeWrite(t, Lg4ffReports.SetRange(profile.RotationDeg));
        ApplyAutocenterAndDamper(t, profile.AutocenterStrength, profile.DamperStrength);
        _appliedRotationDeg = profile.RotationDeg;
        _appliedAutocenterStrength = profile.AutocenterStrength;
        _appliedDamperStrength = profile.DamperStrength;
        RefreshAppliedSettingsReadout();

        StatusText.Text = $"{profile.Name} detected — applied {profile.RotationDeg}°, autocenter {profile.AutocenterStrength}%, damper {profile.DamperStrength}%"
            + (profile.TelemetryFormat != TelemetryFormat.None
                ? $" | telemetry on ({TelemetryFormats.DisplayName(profile.TelemetryFormat)}, UDP {TelemetryFormats.PortFor(profile.TelemetryFormat)})"
                : string.Empty);
    }

    /// <summary>
    /// Reverts the wheel to the app's own Settings-tab values when a
    /// detected game's process is no longer running, and stops the profile's
    /// telemetry listener + game-FFB and restores the global LED source.
    /// </summary>
    private void OnGameDeactivated(GameProfile profile)
    {
        _activeGameProfile = null;
        RefreshGameProfilesUi();

        // Stop the listener (and the game-FFB WheelOutput it feeds — its Dispose
        // ramps the wheel back to center) now that the profile is gone.
        StopTelemetry();

        // Restore the user's global LED behavior: force the next write and
        // re-push the manual LED value if that is the selected source (axis
        // sources resume on their own from the next UI tick).
        _lastLedMask = -1;
        RestoreGlobalLedsAfterProfile();

        if (_device.Transport is not { } t)
        {
            StatusText.Text = $"{profile.Name} closed — wheel not connected.";
            return;
        }

        SafeWrite(t, Lg4ffReports.SetRange(_config.RotationDeg));
        ApplyAutocenterAndDamper(t, _config.AutocenterStrength, _config.DamperStrength);
        _appliedRotationDeg = _config.RotationDeg;
        _appliedAutocenterStrength = _config.AutocenterStrength;
        _appliedDamperStrength = _config.DamperStrength;
        RefreshAppliedSettingsReadout();

        StatusText.Text = $"{profile.Name} closed — reverted to app settings ({_config.RotationDeg}°, autocenter {_config.AutocenterStrength}%, damper {_config.DamperStrength}%)";
    }

    /// <summary>
    /// After a profile that drove the LEDs from RPM deactivates, re-establish
    /// the global <see cref="DeviceConfig.RpmLedSource"/>: Manual re-pushes the
    /// slider's test value immediately; axis sources resume from the next
    /// <see cref="UiTimer_Tick"/>. No-op when disconnected.
    /// </summary>
    private void RestoreGlobalLedsAfterProfile()
    {
        if (_config.RpmLedSource != RpmLedSource.Manual)
            return;

        if (_device.Transport is { } t)
        {
            SafeWrite(t, Lg4ffReports.SetLeds(Lg4ffReports.LedBarForPercent(_config.RpmLedPercent)));
            _appliedRpmLedPercent = _config.RpmLedPercent;
            RefreshAppliedSettingsReadout();
        }
    }

    private void AutoConnectOnStartupCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        _config.AutoConnectOnStartup = AutoConnectOnStartupCheckBox.IsChecked == true;
    }

    // ---- Settings: WF2 telemetry + Game-FFB moved to per-game profiles -------
    //
    // The telemetry / Game-FFB / auto-range / RPM-LED settings that used to live
    // on the Settings tab are now per-game-profile (see GameProfile and the
    // GameProfileEditorWindow), because they are game-specific. Their handlers
    // and the DeviceConfig fields they wrote were removed with them.

    private void SaveConfigButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ConfigStore.Save(_config);
            StatusText.Text = $"Config saved to {ConfigStore.DefaultPath}";
            ApplyPersistentFfbSettings();
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Save config failed: {ex.Message}";
        }
    }

    private void LoadConfigButton_Click(object sender, RoutedEventArgs e)
    {
        _config = ConfigStore.Load();
        ApplyConfigToUi();
        StatusText.Text = "Config loaded.";
    }

    private void ResetConfigButton_Click(object sender, RoutedEventArgs e)
    {
        _config = new DeviceConfig();
        ApplyConfigToUi();
        StatusText.Text = "Config reset to defaults.";
    }

    /// <summary>Pushes the current <see cref="_config"/> values into the settings/calibration controls.</summary>
    private void ApplyConfigToUi()
    {
        RotationSlider.Value = _config.RotationDeg;
        MasterGainSlider.Value = _config.MasterGain * 100.0;
        DeadzoneSlider.Value = _config.Deadzone * 100.0;
        AutocenterStrengthSlider.Value = _config.AutocenterStrength;
        DamperStrengthSlider.Value = _config.DamperStrength;
        FrictionStrengthSlider.Value = _config.FrictionStrength;
        PedalSensitivitySlider.Value = _config.Throttle.Sensitivity;
        ThrottleDeadzoneSlider.Value = _config.Throttle.Deadzone * 100.0;
        BrakeDeadzoneSlider.Value = _config.Brake.Deadzone * 100.0;
        ClutchDeadzoneSlider.Value = _config.Clutch.Deadzone * 100.0;
        RpmLedSlider.Value = _config.RpmLedPercent;
        LedBlinkIntervalSlider.Value = Math.Clamp(_config.LedBlinkIntervalMs, LedBlinkIntervalMinMs, LedBlinkIntervalMaxMs);
        AutoConnectOnStartupCheckBox.IsChecked = _config.AutoConnectOnStartup;

        SteeringCenterCapturedLabel.Text = _config.Steering.Center.ToString("X4");
        SteeringLeftCapturedLabel.Text = _config.Steering.Left.ToString("X4");
        SteeringRightCapturedLabel.Text = _config.Steering.Right.ToString("X4");

        ThrottleRestCapturedLabel.Text = _config.Throttle.Rest.ToString("X2");
        ThrottleFullCapturedLabel.Text = _config.Throttle.Pressed.ToString("X2");
        BrakeRestCapturedLabel.Text = _config.Brake.Rest.ToString("X2");
        BrakeFullCapturedLabel.Text = _config.Brake.Pressed.ToString("X2");
        ClutchRestCapturedLabel.Text = _config.Clutch.Rest.ToString("X2");
        ClutchFullCapturedLabel.Text = _config.Clutch.Pressed.ToString("X2");

        ThrottleChannelCombo.SelectedItem = _config.PedalRoles.Throttle;
        BrakeChannelCombo.SelectedItem = _config.PedalRoles.Brake;
        ClutchChannelCombo.SelectedItem = _config.PedalRoles.Clutch;
        RefreshPedalChannelLabels();

        RpmLedSourceCombo.SelectedItem = _config.RpmLedSource;
        UpdateRpmLedManualEnabled();

        // What we'll (re-)push to the wheel on next connect; kept in sync
        // with actual wheel writes afterwards by every live-apply handler.
        _appliedRotationDeg = _config.RotationDeg;
        _appliedAutocenterStrength = _config.AutocenterStrength;
        _appliedDamperStrength = _config.DamperStrength;
        _appliedFrictionStrength = _config.FrictionStrength;
        _appliedRpmLedPercent = _config.RpmLedPercent;
        RefreshAppliedSettingsReadout();
    }

    /// <summary>Compact "currently applied to the wheel" readout shown in the sticky bar above the tabs.</summary>
    private void RefreshAppliedSettingsReadout()
    {
        AppliedSettingsLabel.Text =
            $"Range {_appliedRotationDeg}°  |  Autocenter {_appliedAutocenterStrength}%  |  Damper {_appliedDamperStrength}%  |  Friction {_appliedFrictionStrength}%  |  Gain {_config.MasterGain * 100:F0}%  |  RPM LEDs {_appliedRpmLedPercent}%";
    }

    /// <summary>Updates the "(idxN)" suffix labels next to each pedal role wherever they're shown, to reflect the current remap.</summary>
    private void RefreshPedalChannelLabels()
    {
        ThrottleChannelSuffixLabel.Text = $"(idx{(int)_config.PedalRoles.Throttle})";
        BrakeChannelSuffixLabel.Text = $"(idx{(int)_config.PedalRoles.Brake})";
        ClutchChannelSuffixLabel.Text = $"(idx{(int)_config.PedalRoles.Clutch})";

        ThrottleCalChannelSuffixLabel.Text = $"(idx{(int)_config.PedalRoles.Throttle})";
        BrakeCalChannelSuffixLabel.Text = $"(idx{(int)_config.PedalRoles.Brake})";
        ClutchCalChannelSuffixLabel.Text = $"(idx{(int)_config.PedalRoles.Clutch})";
    }

    private void SafeWrite(IWheelTransport t, byte[] report)
    {
        try { t.Write(report); }
        catch (Exception ex) { StatusText.Text = $"Write failed: {ex.Message}"; }
    }

    // ---- Profiles tab: per-game rotation/autocenter/damper CRUD -------------

    private void RefreshGameProfilesUi()
    {
        if (ProfilesList is null) // constructor calls this before InitializeComponent finished wiring? guarded anyway
            return;

        ProfilesList.ItemsSource = null;
        ProfilesList.ItemsSource = _gameProfiles;

        ActiveProfileLabel.Text = _activeGameProfile is { } active
            ? $"Active: {active.Name} ({active.RotationDeg}°, autocenter {active.AutocenterStrength}%, damper {active.DamperStrength}%)"
            : "Active: none";
    }

    private void AddProfileButton_Click(object sender, RoutedEventArgs e)
    {
        var profile = new GameProfile("New Game", "processname", 900, 0, 0);
        if (!ShowProfileEditor(profile, out GameProfile edited))
            return;

        _gameProfiles.Add(edited);
        SaveGameProfiles();
    }

    /// <summary>
    /// "Add preset ▾" — opens a menu of the built-in <see cref="GameProfilePresets"/>.
    /// Picking one adds that ready-to-use profile and saves immediately, so a game
    /// like Wreckfest 2 works out-of-the-box (Profiles → Add preset → Wreckfest 2 → done).
    /// </summary>
    private void AddPresetButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement anchor)
            return;

        var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = anchor };
        foreach (GameProfile preset in GameProfilePresets.All)
        {
            GameProfile captured = preset;
            var item = new System.Windows.Controls.MenuItem { Header = preset.Name };
            item.Click += (_, _) => AddPreset(captured);
            menu.Items.Add(item);
        }

        menu.IsOpen = menu.Items.Count > 0;
    }

    /// <summary>Adds a preset profile (or a fresh copy if one with the same name already exists), saves, and selects it.</summary>
    private void AddPreset(GameProfile preset)
    {
        // Avoid piling up duplicates: if a same-named profile already exists,
        // replace it with the fresh preset so "Add preset" stays idempotent.
        int existing = _gameProfiles.FindIndex(p => string.Equals(p.Name, preset.Name, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0)
            _gameProfiles[existing] = preset;
        else
            _gameProfiles.Add(preset);

        SaveGameProfiles();
        ProfilesList.SelectedItem = preset;
        StatusText.Text = $"Added preset '{preset.Name}' — ready to use.";
    }

    private void EditProfileButton_Click(object sender, RoutedEventArgs e)
    {
        if (ProfilesList.SelectedItem is not GameProfile selected)
        {
            StatusText.Text = "Select a profile to edit first.";
            return;
        }

        if (!ShowProfileEditor(selected, out GameProfile edited))
            return;

        int index = _gameProfiles.IndexOf(selected);
        if (index >= 0)
            _gameProfiles[index] = edited;

        SaveGameProfiles();
    }

    private void DeleteProfileButton_Click(object sender, RoutedEventArgs e)
    {
        if (ProfilesList.SelectedItem is not GameProfile selected)
        {
            StatusText.Text = "Select a profile to delete first.";
            return;
        }

        _gameProfiles.Remove(selected);
        SaveGameProfiles();
    }

    /// <summary>
    /// Persists <see cref="_gameProfiles"/> and pushes the updated list into
    /// the running <see cref="GameDetector"/> so edits (including deletions)
    /// take effect on the next poll without restarting the app.
    /// </summary>
    private void SaveGameProfiles()
    {
        try
        {
            GameProfileStore.Save(_gameProfiles);
            _gameDetector.UpdateProfiles(_gameProfiles);
            StatusText.Text = $"Game profiles saved to {GameProfileStore.DefaultPath}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Save game profiles failed: {ex.Message}";
        }

        RefreshGameProfilesUi();
    }

    /// <summary>
    /// Shows a small modal dialog to edit a single <see cref="GameProfile"/>'s
    /// fields. Returns true and sets <paramref name="edited"/> if the user
    /// clicked OK with valid input; false (unchanged) if cancelled.
    /// </summary>
    private bool ShowProfileEditor(GameProfile source, out GameProfile edited)
    {
        var dialog = new GameProfileEditorWindow(source) { Owner = this };
        bool? result = dialog.ShowDialog();
        if (result == true)
        {
            edited = dialog.Result!;
            return true;
        }

        edited = source;
        return false;
    }

    protected override void OnClosed(EventArgs e)
    {
        _uiTimer.Stop();

        // Flush any debounced-but-not-yet-written settings change rather than
        // dropping it on the floor when the window closes mid-debounce.
        if (_persistDebounceTimer.IsEnabled)
        {
            _persistDebounceTimer.Stop();
            try { ConfigStore.Save(_config); } catch { /* best effort on shutdown */ }
        }

        // Stop telemetry (also disposes the game-FFB output while the wheel
        // transport is still valid) before disconnecting the device.
        StopTelemetry();

        _gameDetector.Stop();
        _gameDetector.Dispose();
        _device.Disconnect();
        base.OnClosed(e);
    }
}
