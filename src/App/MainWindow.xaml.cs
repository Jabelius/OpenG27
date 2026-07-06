using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using OpenG27FFB.App.Logic;
using OpenG27FFB.Core;
using OpenG27FFB.VJoy;

namespace OpenG27FFB.App;

public partial class MainWindow : Window
{
    private const int ReportLength = 12;
    private const double FadeDurationMs = 800.0;
    private const double BarMaxWidth = 300.0;

    private static readonly Color HighlightColor = Colors.Yellow;
    private static readonly Color NormalColor = Color.FromRgb(0xE8, 0xE8, 0xE8);

    private readonly G27Device _device = new();
    private readonly VJoyBridge _vjoyBridge = new();
    private readonly DispatcherTimer _uiTimer;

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

        BuildRawBytePanel();
        BuildBitGrid();
        ApplyConfigToUi();
        RefreshVJoyStatus();
        RefreshBridgeStatus();
        RefreshGameProfilesUi();

        _device.InputReportReceived += OnInputReportReceived;
        _device.InputReportReceived += OnBridgeInputReportReceived;
        _device.StatusChanged += (_, msg) => Dispatcher.Invoke(() => StatusText.Text = msg);
        _device.ReadError += (_, ex) => Dispatcher.Invoke(() => StatusText.Text = $"Read loop stopped: {ex.Message}");

        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) }; // ~30 Hz
        _uiTimer.Tick += UiTimer_Tick;
        _uiTimer.Start();

        _gameDetector = new GameDetector(_gameProfiles);
        _gameDetector.GameActivated += (_, profile) => Dispatcher.Invoke(() => OnGameActivated(profile));
        _gameDetector.GameDeactivated += (_, profile) => Dispatcher.Invoke(() => OnGameDeactivated(profile));
        _gameDetector.Start();

        if (_config.AutoConnectOnStartup)
            _ = AutoConnectOnStartupAsync();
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

            if (_device.Transport is { } transport)
            {
                SafeWrite(transport, Lg4ffReports.SetRange(_config.RotationDeg));
                ApplyPersistentFfbSettings();
            }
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

    /// <summary>
    /// Runs on the G27Device background read thread (same as
    /// <see cref="OnInputReportReceived"/>) — feeds every raw report
    /// straight into the vJoy bridge when it is running, independent of the
    /// ~30 Hz UI timer, so vJoy sees input at the wheel's native report rate.
    /// No-op (and cheap) when the bridge isn't running.
    /// </summary>
    private void OnBridgeInputReportReceived(object? sender, byte[] report)
    {
        if (!_vjoyBridge.IsRunning)
            return;
        if (report.Length < G27ReportParser.MinLength)
            return;

        G27RawState state = G27ReportParser.Parse(report);
        _vjoyBridge.Update(state, _config);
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

        var changed = ByteChangeTracker.GetChangedIndices(_previousDisplayed, raw);
        HashSet<int>? changedSet = changed.Count > 0 ? new HashSet<int>(changed) : null;

        for (int i = 0; i < ReportLength; i++)
        {
            byte value = i < raw.Length ? raw[i] : (byte)0;
            _byteHexLabels[i].Text = value.ToString("X2");

            if (changedSet is not null && changedSet.Contains(i))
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

            double steer = _config.Steering.Normalize(s.Steering, _config.Deadzone);
            double throttle = _config.Throttle.Normalize(s.Throttle);
            double brake = _config.Brake.Normalize(s.Brake);
            double clutch = _config.Clutch.Normalize(s.Clutch);

            // Decoded panel bars, now driven by calibration instead of raw scaling.
            SteeringValueLabel.Text = steer.ToString("F3");
            SteeringBarFill.Width = (steer + 1.0) / 2.0 * BarMaxWidth;
            Pedal1Fill.Width = throttle * BarMaxWidth;
            Pedal2Fill.Width = brake * BarMaxWidth;
            Pedal3Fill.Width = clutch * BarMaxWidth;

            // Calibration panel live readouts.
            SteeringLiveRawLabel.Text = s.Steering.ToString("X4");
            SteeringNormalizedLabel.Text = steer.ToString("F3");
            ThrottleLiveRawLabel.Text = s.Throttle.ToString("X2");
            ThrottleNormalizedLabel.Text = throttle.ToString("F3");
            BrakeLiveRawLabel.Text = s.Brake.ToString("X2");
            BrakeNormalizedLabel.Text = brake.ToString("F3");
            ClutchLiveRawLabel.Text = s.Clutch.ToString("X2");
            ClutchNormalizedLabel.Text = clutch.ToString("F3");
        }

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
        StatusText.Text = "Connecting (native-mode switch, waiting ~3s for USB re-enumeration)...";
        try
        {
            await Task.Run(() => _device.Connect());
            StatusText.Text = $"Connected (maxIn={_device.InputReportLength})";
            DisconnectButton.IsEnabled = true;
            SetFfbControlsEnabled(true);
            _previousDisplayed = null;
            Array.Clear(_lastChangedUtc);
            Array.Clear(_changeCounts);

            if (_device.Transport is { } transport)
            {
                SafeWrite(transport, Lg4ffReports.SetRange(_config.RotationDeg));
                ApplyPersistentFfbSettings();
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Connect failed: {ex.Message}";
            ConnectButton.IsEnabled = true;
        }
    }

    private void DisconnectButton_Click(object sender, RoutedEventArgs e)
    {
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
            SafeWrite(t, Lg4ffReports.ConstantForce(ForceScaling.SliderToForceByte(pct)));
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

        _config.Throttle = _config.Throttle with { Rest = (int)Math.Round(_pedalRestAveragers[0].Mean) };
        _config.Brake = _config.Brake with { Rest = (int)Math.Round(_pedalRestAveragers[1].Mean) };
        _config.Clutch = _config.Clutch with { Rest = (int)Math.Round(_pedalRestAveragers[2].Mean) };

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

        _config.Throttle = _config.Throttle with { Pressed = FarthestFromRest(_pedalRangeTrackers[0], _config.Throttle.Rest) };
        _config.Brake = _config.Brake with { Pressed = FarthestFromRest(_pedalRangeTrackers[1], _config.Brake.Rest) };
        _config.Clutch = _config.Clutch with { Pressed = FarthestFromRest(_pedalRangeTrackers[2], _config.Clutch.Rest) };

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
        byte[] raws = { s.Throttle, s.Brake, s.Clutch };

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

            ThrottleFullCapturedLabel.Text = FarthestFromRest(_pedalRangeTrackers[0], _config.Throttle.Rest).ToString("X2");
            BrakeFullCapturedLabel.Text = FarthestFromRest(_pedalRangeTrackers[1], _config.Brake.Rest).ToString("X2");
            ClutchFullCapturedLabel.Text = FarthestFromRest(_pedalRangeTrackers[2], _config.Clutch.Rest).ToString("X2");
        }
    }

    /// <summary>Of a tracked min/max range, returns whichever endpoint is furthest from <paramref name="rest"/> — the "fully pressed" extreme regardless of the pedal's raw polarity.</summary>
    private static int FarthestFromRest(RangeTracker tracker, int rest)
    {
        if (!tracker.HasData) return rest;
        int distMin = Math.Abs(tracker.Min - rest);
        int distMax = Math.Abs(tracker.Max - rest);
        return distMax >= distMin ? tracker.Max : tracker.Min;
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

    // ---- Settings panel -----------------------------------------------------

    private void RotationSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        int deg = (int)Math.Round(e.NewValue);
        RotationValueLabel.Text = deg.ToString();
        _config.RotationDeg = deg;
    }

    private void ApplyRotationButton_Click(object sender, RoutedEventArgs e)
    {
        if (_device.Transport is { } t)
            SafeWrite(t, Lg4ffReports.SetRange(_config.RotationDeg));
        else
            StatusText.Text = "Not connected — rotation will apply on next connect.";
    }

    private void MasterGainSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        MasterGainValueLabel.Text = $"{e.NewValue:F0}%";
        _config.MasterGain = e.NewValue / 100.0;
    }

    private void DeadzoneSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        DeadzoneValueLabel.Text = $"{e.NewValue:F0}%";
        _config.Deadzone = e.NewValue / 100.0;
    }

    private void AutocenterStrengthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        int pct = (int)Math.Round(e.NewValue);
        AutocenterStrengthValueLabel.Text = $"{pct}%";
        _config.AutocenterStrength = pct;
        ApplyPersistentFfbSettings();
    }

    private void DamperStrengthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        int pct = (int)Math.Round(e.NewValue);
        DamperStrengthValueLabel.Text = $"{pct}%";
        _config.DamperStrength = pct;
        ApplyPersistentFfbSettings();
    }

    /// <summary>
    /// Pushes the persisted autocenter/damper strengths (from <see cref="_config"/>)
    /// to the wheel. Applied on connect and whenever the user changes the
    /// Autocenter/Damper sliders or saves config. No-op when disconnected.
    /// </summary>
    private void ApplyPersistentFfbSettings()
    {
        if (_device.Transport is not { } t)
            return;

        ApplyAutocenterAndDamper(t, _config.AutocenterStrength, _config.DamperStrength);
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

        if (_device.Transport is not { } t)
        {
            StatusText.Text = $"{profile.Name} detected — game running but wheel not connected.";
            return;
        }

        SafeWrite(t, Lg4ffReports.SetRange(profile.RotationDeg));
        ApplyAutocenterAndDamper(t, profile.AutocenterStrength, profile.DamperStrength);

        StatusText.Text = $"{profile.Name} detected — applied {profile.RotationDeg}°, autocenter {profile.AutocenterStrength}%, damper {profile.DamperStrength}%";
    }

    /// <summary>
    /// Reverts the wheel to the app's own Settings-tab values when a
    /// detected game's process is no longer running.
    /// </summary>
    private void OnGameDeactivated(GameProfile profile)
    {
        _activeGameProfile = null;
        RefreshGameProfilesUi();

        if (_device.Transport is not { } t)
        {
            StatusText.Text = $"{profile.Name} closed — wheel not connected.";
            return;
        }

        SafeWrite(t, Lg4ffReports.SetRange(_config.RotationDeg));
        ApplyAutocenterAndDamper(t, _config.AutocenterStrength, _config.DamperStrength);

        StatusText.Text = $"{profile.Name} closed — reverted to app settings ({_config.RotationDeg}°, autocenter {_config.AutocenterStrength}%, damper {_config.DamperStrength}%)";
    }

    private void AutoConnectOnStartupCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        _config.AutoConnectOnStartup = AutoConnectOnStartupCheckBox.IsChecked == true;
    }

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
    }

    // ---- vJoy setup ------------------------------------------------------

    private async void VJoySetupButton_Click(object sender, RoutedEventArgs e)
    {
        VJoySetupButton.IsEnabled = false;
        VJoyRecheckButton.IsEnabled = false;
        VJoyLogText.Clear();

        var progress = new Progress<string>(line =>
        {
            VJoyLogText.AppendText(line + Environment.NewLine);
            VJoyLogText.ScrollToEnd();
        });

        try
        {
            SetupResult result = await VJoySetup.RunSetupAsync(progress);
            VJoyLogText.AppendText(result.Message + Environment.NewLine);
            if (result.RebootRequired)
            {
                VJoyLogText.AppendText(
                    "vJoy configured — RESTART Windows to activate force feedback, then click 'Re-check vJoy'." +
                    Environment.NewLine);
            }
            VJoyLogText.ScrollToEnd();
        }
        catch (Exception ex)
        {
            VJoyLogText.AppendText($"Unexpected error: {ex.Message}" + Environment.NewLine);
            VJoyLogText.ScrollToEnd();
        }
        finally
        {
            RefreshVJoyStatus();
            RefreshBridgeStatus();
            VJoySetupButton.IsEnabled = true;
            VJoyRecheckButton.IsEnabled = true;
        }
    }

    private void VJoyRecheckButton_Click(object sender, RoutedEventArgs e)
    {
        RefreshVJoyStatus();
        RefreshBridgeStatus();
    }

    /// <summary>
    /// Refreshes the vJoy status line, explicitly reporting whether force
    /// feedback is actually active (as opposed to merely configured — a
    /// pending reboot means the driver still reports the old, non-FFB
    /// config). Safe to call before the device is installed/configured.
    /// </summary>
    private void RefreshVJoyStatus()
    {
        if (!VJoySetup.IsInstalled())
        {
            VJoyStatusLabel.Text = "vJoy: not installed";
            VJoyStatusLabel.Foreground = Brushes.Gray;
            return;
        }

        if (VJoySetup.IsDeviceFfbEnabled())
        {
            VJoyStatusLabel.Text = "vJoy: installed · FFB ENABLED";
            VJoyStatusLabel.Foreground = Brushes.Green;
        }
        else
        {
            VJoyStatusLabel.Text = "vJoy: installed · FFB not active — REBOOT required";
            VJoyStatusLabel.Foreground = Brushes.DarkOrange;
        }
    }

    // ---- Wreckfest bridge (input only) --------------------------------------

    private void BridgeToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_vjoyBridge.IsRunning)
        {
            _vjoyBridge.Stop();
            RefreshBridgeStatus();
            return;
        }

        if (!_vjoyBridge.VJoyAvailable())
        {
            RefreshBridgeStatus();
            StatusText.Text = "vJoy not available — run \"Set up vJoy\" first.";
            return;
        }

        BridgeStartResult result = _vjoyBridge.Start();
        BridgeStatusLabel.Text = result.Message;
        if (!result.Success)
            StatusText.Text = result.Message;

        RefreshBridgeStatus();
    }

    /// <summary>
    /// Refreshes the bridge status line/toggle button label/enabled state.
    /// Called at startup, after every toggle, and after "Set up vJoy"
    /// completes (vJoy may have just become available).
    /// </summary>
    private void RefreshBridgeStatus()
    {
        bool available = _vjoyBridge.VJoyAvailable();

        BridgeStatusLabel.Text = _vjoyBridge.DescribeAvailability();
        BridgeToggleButton.Content = _vjoyBridge.IsRunning ? "Stop Wreckfest Bridge" : "Start Wreckfest Bridge";
        BridgeToggleButton.IsEnabled = _vjoyBridge.IsRunning || available;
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
        _gameDetector.Stop();
        _gameDetector.Dispose();
        _vjoyBridge.Stop();
        _device.Disconnect();
        base.OnClosed(e);
    }
}
