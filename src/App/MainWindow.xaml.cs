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

    public MainWindow()
    {
        InitializeComponent();

        BuildRawBytePanel();
        BuildBitGrid();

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
        if (raw is null)
        {
            LastReadAgoLabel.Text = string.Empty;
            return;
        }

        var now = DateTime.UtcNow;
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

        if (raw.Length > 5)
        {
            double steer = SteeringScaling.ToCentered(raw[4], raw[5]);
            SteeringValueLabel.Text = steer.ToString("F3");
            SteeringBarFill.Width = (steer + 1.0) / 2.0 * BarMaxWidth;
        }
        if (raw.Length > 6) Pedal1Fill.Width = PedalScaling.ToPressedFraction(raw[6]) * BarMaxWidth;
        if (raw.Length > 7) Pedal2Fill.Width = PedalScaling.ToPressedFraction(raw[7]) * BarMaxWidth;
        if (raw.Length > 8) Pedal3Fill.Width = PedalScaling.ToPressedFraction(raw[8]) * BarMaxWidth;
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
