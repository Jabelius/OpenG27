using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using OpenG27FFB.App.Logic;
using OpenG27FFB.Core;

namespace OpenG27FFB.App;

public partial class MainWindow : Window
{
    private const int ReportLength = 12;
    private const double FadeDurationMs = 800.0;
    private const double BarMaxWidth = 300.0;

    private static readonly Color HighlightColor = Colors.Yellow;
    private static readonly Color NormalColor = Color.FromRgb(0xE8, 0xE8, 0xE8);

    private readonly G27Device _device = new();
    private readonly DispatcherTimer _uiTimer;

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

    // ---- Timed auto-range calibration wizard --------------------------
    //
    // Replaces the old "hold the wheel at an extreme and click a capture
    // button" flow: the user clicks Start, a countdown runs, and the app
    // samples the existing live-state pipeline (fed by _uiTimer at ~30 Hz)
    // to find centers/extremes automatically.
    private enum WizardKind { None, Steering, Pedals }

    private static readonly TimeSpan SteeringCenterPhaseDuration = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan SteeringSweepPhaseDuration = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan PedalsRestPhaseDuration = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan PedalsPressPhaseDuration = TimeSpan.FromSeconds(10);

    private WizardKind _activeWizard = WizardKind.None;
    private int _wizardPhase; // 1 = center/rest capture, 2 = sweep/press capture
    private DateTime _wizardPhaseEndUtc;

    private readonly Averager _steeringCenterAverager = new();
    private readonly RangeTracker _steeringRangeTracker = new();
    private AxisCalibration? _steeringBackup;

    // Index 0/1/2 = Throttle/Brake/Clutch (Pedal0/Pedal1/Pedal2), matching G27RawState.
    private readonly Averager[] _pedalRestAveragers = { new(), new(), new() };
    private readonly RangeTracker[] _pedalRangeTrackers = { new(), new(), new() };
    private (PedalCalibration Throttle, PedalCalibration Brake, PedalCalibration Clutch)? _pedalsBackup;

    public MainWindow()
    {
        InitializeComponent();

        BuildRawBytePanel();
        BuildBitGrid();
        ApplyConfigToUi();

        _device.InputReportReceived += OnInputReportReceived;
        _device.StatusChanged += (_, msg) => Dispatcher.Invoke(() => StatusText.Text = msg);
        _device.ReadError += (_, ex) => Dispatcher.Invoke(() => StatusText.Text = $"Read loop stopped: {ex.Message}");

        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) }; // ~30 Hz
        _uiTimer.Tick += UiTimer_Tick;
        _uiTimer.Start();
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
            if (_activeWizard != WizardKind.None)
                AdvanceWizard(null, now);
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
            double throttle = _config.Throttle.Normalize(s.Pedal0);
            double brake = _config.Brake.Normalize(s.Pedal1);
            double clutch = _config.Clutch.Normalize(s.Pedal2);

            // Decoded panel bars, now driven by calibration instead of raw scaling.
            SteeringValueLabel.Text = steer.ToString("F3");
            SteeringBarFill.Width = (steer + 1.0) / 2.0 * BarMaxWidth;
            Pedal1Fill.Width = throttle * BarMaxWidth;
            Pedal2Fill.Width = brake * BarMaxWidth;
            Pedal3Fill.Width = clutch * BarMaxWidth;

            // Calibration panel live readouts.
            SteeringLiveRawLabel.Text = s.Steering.ToString("X4");
            SteeringNormalizedLabel.Text = steer.ToString("F3");
            ThrottleLiveRawLabel.Text = s.Pedal0.ToString("X2");
            ThrottleNormalizedLabel.Text = throttle.ToString("F3");
            BrakeLiveRawLabel.Text = s.Pedal1.ToString("X2");
            BrakeNormalizedLabel.Text = brake.ToString("F3");
            ClutchLiveRawLabel.Text = s.Pedal2.ToString("X2");
            ClutchNormalizedLabel.Text = clutch.ToString("F3");
        }

        if (_activeWizard != WizardKind.None)
            AdvanceWizard(state, now);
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
                SafeWrite(transport, Lg4ffReports.SetRange(_config.RotationDeg));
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
        RangeTextBox.IsEnabled = enabled;
        ApplyRangeButton.IsEnabled = enabled;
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

    private void ApplyRangeButton_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(RangeTextBox.Text, out int deg))
        {
            StatusText.Text = "Invalid rotation range value.";
            return;
        }
        deg = Math.Clamp(deg, 40, 900);
        RangeTextBox.Text = deg.ToString();
        if (_device.Transport is { } t)
            SafeWrite(t, Lg4ffReports.SetRange(deg));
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

    // ---- Calibration panel: timed auto-range wizard ------------------------

    private void CalibrateSteeringButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeWizard != WizardKind.None) return;

        _steeringBackup = _config.Steering;
        _steeringCenterAverager.Reset();
        _steeringRangeTracker.Reset();

        _activeWizard = WizardKind.Steering;
        _wizardPhase = 1;
        _wizardPhaseEndUtc = DateTime.UtcNow + SteeringCenterPhaseDuration;
        CalibrationStatusLabel.Text = "Hold the wheel CENTERED and don't touch it...";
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
        _wizardPhaseEndUtc = DateTime.UtcNow + PedalsRestPhaseDuration;
        CalibrationStatusLabel.Text = "Feet OFF all pedals...";
        SetWizardControlsEnabled(running: true);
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
        CalibrationStatusLabel.Text = "Calibration cancelled — previous values restored.";
        CalibrationCountdownLabel.Text = string.Empty;
        ApplyConfigToUi();
        SetWizardControlsEnabled(running: false);
    }

    private void SetWizardControlsEnabled(bool running)
    {
        CalibrateSteeringButton.IsEnabled = !running;
        CalibratePedalsButton.IsEnabled = !running;
        CalibrationCancelButton.IsEnabled = running;
    }

    /// <summary>
    /// Advances whichever wizard is active by one UI-timer tick (~30 Hz).
    /// <paramref name="state"/> is null on ticks where no live report has
    /// been decoded yet — the countdown/phase-timeout logic still runs, but
    /// no sample is recorded.
    /// </summary>
    private void AdvanceWizard(G27RawState? state, DateTime now)
    {
        double remainingSeconds = Math.Max(0.0, (_wizardPhaseEndUtc - now).TotalSeconds);
        CalibrationCountdownLabel.Text = $"{Math.Ceiling(remainingSeconds):F0}s";

        switch (_activeWizard)
        {
            case WizardKind.Steering:
                AdvanceSteeringWizard(state, now);
                break;
            case WizardKind.Pedals:
                AdvancePedalsWizard(state, now);
                break;
        }
    }

    private void AdvanceSteeringWizard(G27RawState? state, DateTime now)
    {
        if (_wizardPhase == 1)
        {
            if (state is { } s)
            {
                _steeringCenterAverager.Add(s.Steering);
                SteeringCenterCapturedLabel.Text = ((int)Math.Round(_steeringCenterAverager.Mean)).ToString("X4");
            }

            if (now < _wizardPhaseEndUtc) return;

            if (_steeringCenterAverager.HasData)
                _config.Steering = _config.Steering with { Center = (int)Math.Round(_steeringCenterAverager.Mean) };

            _wizardPhase = 2;
            _steeringRangeTracker.Reset();
            _wizardPhaseEndUtc = now + SteeringSweepPhaseDuration;
            CalibrationStatusLabel.Text = "Turn the wheel FULL LEFT and FULL RIGHT a few times...";
        }
        else
        {
            if (state is { } s)
            {
                _steeringRangeTracker.Add(s.Steering);
                SteeringLeftCapturedLabel.Text = _steeringRangeTracker.Min.ToString("X4");
                SteeringRightCapturedLabel.Text = _steeringRangeTracker.Max.ToString("X4");
            }

            if (now < _wizardPhaseEndUtc) return;

            if (_steeringRangeTracker.HasData)
            {
                _config.Steering = _config.Steering with
                {
                    Left = _steeringRangeTracker.Min,
                    Right = _steeringRangeTracker.Max
                };
            }

            CompleteWizard("Steering calibration complete.");
        }
    }

    private void AdvancePedalsWizard(G27RawState? state, DateTime now)
    {
        if (_wizardPhase == 1)
        {
            if (state is { } s)
            {
                byte[] raws = { s.Pedal0, s.Pedal1, s.Pedal2 };
                for (int i = 0; i < 3; i++)
                    _pedalRestAveragers[i].Add(raws[i]);

                ThrottleRestCapturedLabel.Text = ((int)Math.Round(_pedalRestAveragers[0].Mean)).ToString("X2");
                BrakeRestCapturedLabel.Text = ((int)Math.Round(_pedalRestAveragers[1].Mean)).ToString("X2");
                ClutchRestCapturedLabel.Text = ((int)Math.Round(_pedalRestAveragers[2].Mean)).ToString("X2");
            }

            if (now < _wizardPhaseEndUtc) return;

            if (_pedalRestAveragers[0].HasData)
                _config.Throttle = _config.Throttle with { Rest = (int)Math.Round(_pedalRestAveragers[0].Mean) };
            if (_pedalRestAveragers[1].HasData)
                _config.Brake = _config.Brake with { Rest = (int)Math.Round(_pedalRestAveragers[1].Mean) };
            if (_pedalRestAveragers[2].HasData)
                _config.Clutch = _config.Clutch with { Rest = (int)Math.Round(_pedalRestAveragers[2].Mean) };

            foreach (var r in _pedalRangeTrackers) r.Reset();
            _wizardPhase = 2;
            _wizardPhaseEndUtc = now + PedalsPressPhaseDuration;
            CalibrationStatusLabel.Text = "Press each pedal (throttle, brake, clutch) all the way down, one or more times...";
        }
        else
        {
            if (state is { } s)
            {
                byte[] raws = { s.Pedal0, s.Pedal1, s.Pedal2 };
                for (int i = 0; i < 3; i++)
                    _pedalRangeTrackers[i].Add(raws[i]);

                ThrottleFullCapturedLabel.Text = FarthestFromRest(_pedalRangeTrackers[0], _config.Throttle.Rest).ToString("X2");
                BrakeFullCapturedLabel.Text = FarthestFromRest(_pedalRangeTrackers[1], _config.Brake.Rest).ToString("X2");
                ClutchFullCapturedLabel.Text = FarthestFromRest(_pedalRangeTrackers[2], _config.Clutch.Rest).ToString("X2");
            }

            if (now < _wizardPhaseEndUtc) return;

            if (_pedalRangeTrackers[0].HasData)
                _config.Throttle = _config.Throttle with { Pressed = FarthestFromRest(_pedalRangeTrackers[0], _config.Throttle.Rest) };
            if (_pedalRangeTrackers[1].HasData)
                _config.Brake = _config.Brake with { Pressed = FarthestFromRest(_pedalRangeTrackers[1], _config.Brake.Rest) };
            if (_pedalRangeTrackers[2].HasData)
                _config.Clutch = _config.Clutch with { Pressed = FarthestFromRest(_pedalRangeTrackers[2], _config.Clutch.Rest) };

            CompleteWizard("Pedal calibration complete.");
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
        CalibrationStatusLabel.Text = message;
        CalibrationCountdownLabel.Text = string.Empty;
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

    private void SaveConfigButton_Click(object sender, RoutedEventArgs e)
    {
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

    private void SafeWrite(IWheelTransport t, byte[] report)
    {
        try { t.Write(report); }
        catch (Exception ex) { StatusText.Text = $"Write failed: {ex.Message}"; }
    }

    protected override void OnClosed(EventArgs e)
    {
        _uiTimer.Stop();
        _device.Disconnect();
        base.OnClosed(e);
    }
}
