using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using OpenG27FFB.Core;

namespace OpenG27FFB.App;

/// <summary>
/// Modal editor for a single <see cref="GameProfile"/>'s fields: Name, process
/// match (via a running-process picker / .exe browser / free text), rotation,
/// autocenter %, damper %, and a telemetry format. The game-specific telemetry
/// tunables (Game-FFB enable/gain/invert, auto-range, LEDs-from-RPM) are only
/// shown when a telemetry-capable format is selected; generic (None) profiles
/// never show them. The listener port is derived statically from the format and
/// shown as a read-only label. The caller reads <see cref="Result"/> after
/// <see cref="Window.ShowDialog"/> returns true.
/// </summary>
public partial class GameProfileEditorWindow : Window
{
    /// <summary>The edited profile, set only when the user clicks OK with valid input.</summary>
    public GameProfile? Result { get; private set; }

    public GameProfileEditorWindow(GameProfile source)
    {
        InitializeComponent();

        NameTextBox.Text = source.Name;

        // Telemetry format combo: one item per format, showing its display name;
        // the enum value is carried in Tag.
        foreach (TelemetryFormat format in Enum.GetValues<TelemetryFormat>())
        {
            var item = new ComboBoxItem { Content = TelemetryFormats.DisplayName(format), Tag = format };
            TelemetryFormatCombo.Items.Add(item);
            if (format == source.TelemetryFormat)
                TelemetryFormatCombo.SelectedItem = item;
        }
        if (TelemetryFormatCombo.SelectedItem is null && TelemetryFormatCombo.Items.Count > 0)
            TelemetryFormatCombo.SelectedIndex = 0;

        PopulateRunningProcesses();
        ProcessMatchCombo.Text = source.ProcessMatch;

        RotationSlider.Value = source.RotationDeg;
        AutocenterSlider.Value = source.AutocenterStrength;
        DamperSlider.Value = source.DamperStrength;

        GameFfbEnabledCheckBox.IsChecked = source.GameFfbEnabled;
        GameFfbGainSlider.Value = source.GameFfbGain;
        GameFfbInvertCheckBox.IsChecked = source.GameFfbInvert;
        AutoRangeCheckBox.IsChecked = source.AutoRangeFromGame;
        LedsFromRpmCheckBox.IsChecked = source.LedsFromTelemetryRpm;

        UpdateTelemetrySectionVisibility();
    }

    /// <summary>The telemetry format currently selected in the combo (None if nothing/plain).</summary>
    private TelemetryFormat SelectedFormat =>
        (TelemetryFormatCombo.SelectedItem as ComboBoxItem)?.Tag is TelemetryFormat f ? f : TelemetryFormat.None;

    /// <summary>Fills the editable process combo with distinct, sorted names of currently-running processes.</summary>
    private void PopulateRunningProcesses()
    {
        // Preserve whatever the user has typed/selected across a refresh.
        string current = ProcessMatchCombo.Text;

        string[] names;
        try
        {
            names = Process.GetProcesses()
                .Select(p =>
                {
                    try { return p.ProcessName; }
                    catch { return string.Empty; }
                    finally { p.Dispose(); }
                })
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch
        {
            names = Array.Empty<string>();
        }

        ProcessMatchCombo.ItemsSource = names;
        ProcessMatchCombo.Text = current;
    }

    private void RefreshProcessesButton_Click(object sender, RoutedEventArgs e) => PopulateRunningProcesses();

    private void BrowseExeButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select the game's executable",
            Filter = "Executables (*.exe)|*.exe|All files (*.*)|*.*",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) == true)
            ProcessMatchCombo.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
    }

    private void TelemetryFormatCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        UpdateTelemetrySectionVisibility();
    }

    /// <summary>Telemetry tunables + static port are visible only for a telemetry-capable format.</summary>
    private void UpdateTelemetrySectionVisibility()
    {
        if (TelemetrySection is null) return;

        TelemetryFormat format = SelectedFormat;
        bool capable = format != TelemetryFormat.None;
        TelemetrySection.Visibility = capable ? Visibility.Visible : Visibility.Collapsed;
        if (capable)
            TelemetryPortLabel.Text = $"UDP {TelemetryFormats.PortFor(format)}";
    }

    private void RotationSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        RotationValueLabel.Text = ((int)Math.Round(e.NewValue)).ToString();
    }

    private void AutocenterSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        AutocenterValueLabel.Text = ((int)Math.Round(e.NewValue)).ToString();
    }

    private void DamperSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        DamperValueLabel.Text = ((int)Math.Round(e.NewValue)).ToString();
    }

    private void GameFfbGainSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return; // fires during XAML load before named elements exist
        GameFfbGainValueLabel.Text = ((int)Math.Round(e.NewValue)).ToString();
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        string name = NameTextBox.Text.Trim();
        string processMatch = ProcessMatchCombo.Text.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            ValidationLabel.Text = "Name is required.";
            return;
        }
        if (string.IsNullOrWhiteSpace(processMatch))
        {
            ValidationLabel.Text = "Process match is required.";
            return;
        }

        Result = new GameProfile(
            Name: name,
            ProcessMatch: processMatch,
            RotationDeg: (int)Math.Round(RotationSlider.Value),
            AutocenterStrength: (int)Math.Round(AutocenterSlider.Value),
            DamperStrength: (int)Math.Round(DamperSlider.Value),
            TelemetryFormat: SelectedFormat,
            GameFfbEnabled: GameFfbEnabledCheckBox.IsChecked == true,
            GameFfbGain: (int)Math.Round(GameFfbGainSlider.Value),
            GameFfbInvert: GameFfbInvertCheckBox.IsChecked == true,
            AutoRangeFromGame: AutoRangeCheckBox.IsChecked == true,
            LedsFromTelemetryRpm: LedsFromRpmCheckBox.IsChecked == true);

        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
