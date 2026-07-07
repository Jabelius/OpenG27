using System;
using System.Globalization;
using System.Windows.Data;
using OpenG27FFB.Core;

namespace OpenG27FFB.App.Logic;

/// <summary>
/// Display-only converter that turns a <see cref="RpmLedSource"/> enum value
/// into a friendly combo-box label (e.g. GameTelemetry -> "Game RPM (WF2)").
/// The combo's SelectedItem stays the enum value itself; this only affects how
/// each item is rendered.
/// </summary>
public sealed class RpmLedSourceLabelConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        RpmLedSource.Manual => "Manual",
        RpmLedSource.Throttle => "Throttle",
        RpmLedSource.Brake => "Brake",
        RpmLedSource.Clutch => "Clutch",
        RpmLedSource.Steering => "Steering",
        RpmLedSource.GameTelemetry => "Game RPM (WF2)",
        _ => value?.ToString() ?? string.Empty
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
