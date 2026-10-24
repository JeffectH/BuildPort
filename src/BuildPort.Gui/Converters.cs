using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using BuildPort.Core.Diagnostics;
using BuildPort.Gui.ViewModels;

namespace BuildPort.Gui;

internal static class ThemeText
{
    public static IBrush Foreground
    {
        get
        {
            var application = Application.Current;
            if (application is not null
                && application.TryGetResource("SystemControlForegroundBaseHighBrush", application.ActualThemeVariant, out var resource)
                && resource is IBrush brush)
            {
                return brush;
            }

            return application?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? Brushes.White : Brushes.Black;
        }
    }
}

public sealed class TargetStatusToBrushConverter : IValueConverter
{
    public static readonly TargetStatusToBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        TargetStatusDisplay.Succeeded => Brushes.SeaGreen,
        TargetStatusDisplay.Failed or TargetStatusDisplay.PreflightFailed => Brushes.IndianRed,
        TargetStatusDisplay.Skipped => Brushes.Gray,
        TargetStatusDisplay.Uploading or TargetStatusDisplay.Checking => Brushes.DodgerBlue,
        _ => ThemeText.Foreground,
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class LogLevelToBrushConverter : IValueConverter
{
    public static readonly LogLevelToBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        LogLevel.Error => Brushes.IndianRed,
        LogLevel.Warning => Brushes.DarkOrange,
        LogLevel.Debug => Brushes.Gray,
        _ => ThemeText.Foreground,
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class ResultKindToBrushConverter : IValueConverter
{
    public static readonly ResultKindToBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        ReleaseResultKind.FullySucceeded => Brushes.SeaGreen,
        ReleaseResultKind.Partial => Brushes.DarkOrange,
        ReleaseResultKind.BlockedByPreflight => Brushes.IndianRed,
        _ => ThemeText.Foreground,
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class NullableProgressConverter : IValueConverter
{
    public static readonly NullableProgressConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is double fraction ? fraction * 100.0 : 0.0;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
