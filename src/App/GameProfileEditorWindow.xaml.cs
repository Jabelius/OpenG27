using System.Windows;
using OpenG27FFB.Core;

namespace OpenG27FFB.App;

/// <summary>
/// Modal editor for a single <see cref="GameProfile"/>'s fields: Name, process
/// match, rotation, autocenter %, damper %, plus the game-specific telemetry
/// settings (telemetry enable + port, Game-FFB enable/gain/invert, auto-range,
/// LEDs-from-RPM). The caller reads <see cref="Result"/> after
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
        ProcessMatchTextBox.Text = source.ProcessMatch;
        RotationSlider.Value = source.RotationDeg;
        AutocenterSlider.Value = source.AutocenterStrength;
        DamperSlider.Value = source.DamperStrength;

        TelemetryEnabledCheckBox.IsChecked = source.TelemetryEnabled;
        TelemetryPortBox.Text = source.TelemetryPort.ToString();
        GameFfbEnabledCheckBox.IsChecked = source.GameFfbEnabled;
        GameFfbGainSlider.Value = source.GameFfbGain;
        GameFfbInvertCheckBox.IsChecked = source.GameFfbInvert;
        AutoRangeCheckBox.IsChecked = source.AutoRangeFromGame;
        LedsFromRpmCheckBox.IsChecked = source.LedsFromTelemetryRpm;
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
        string processMatch = ProcessMatchTextBox.Text.Trim();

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

        int port = TelemetryListener.DefaultPort;
        if (int.TryParse(TelemetryPortBox.Text, out int parsedPort))
            port = Math.Clamp(parsedPort, 1, 65535);

        Result = new GameProfile(
            Name: name,
            ProcessMatch: processMatch,
            RotationDeg: (int)Math.Round(RotationSlider.Value),
            AutocenterStrength: (int)Math.Round(AutocenterSlider.Value),
            DamperStrength: (int)Math.Round(DamperSlider.Value),
            TelemetryEnabled: TelemetryEnabledCheckBox.IsChecked == true,
            TelemetryPort: port,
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
