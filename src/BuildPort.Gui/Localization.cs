using System.ComponentModel;
using System.Reflection;
using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace BuildPort.Gui;

/// <summary>
/// One localized string that XAML binds to. A language switch raises <see cref="PropertyChanged"/>
/// on every instance, so the text updates without rebuilding the window.
/// </summary>
public sealed class LocString : INotifyPropertyChanged
{
    private const string CapsPrefix = "Caps.";

    private readonly PropertyInfo _property;

    public LocString(string key)
    {
        var (type, name) = key.StartsWith(CapsPrefix, StringComparison.Ordinal)
            ? (typeof(Caps), key[CapsPrefix.Length..])
            : (typeof(UiText), key);
        _property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Static)
            ?? throw new InvalidOperationException($"No localized string '{key}'.");
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Value => (string)_property.GetValue(null)!;

    internal void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
}

public static class Loc
{
    private static readonly Dictionary<string, LocString> Strings = [];

    internal static LocString Get(string key)
    {
        if (!Strings.TryGetValue(key, out var text))
        {
            Strings[key] = text = new LocString(key);
        }

        return text;
    }

    /// <summary>Call on the UI thread after <see cref="UiText.Language"/> changed.</summary>
    public static void Refresh()
    {
        foreach (var text in Strings.Values)
        {
            text.Refresh();
        }
    }
}

/// <summary>XAML: <c>{local:Tr Key}</c> binds to <see cref="UiText"/>; <c>{local:Tr Caps.Key}</c> to <see cref="Caps"/>.</summary>
public sealed class TrExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider)
        => new Binding(nameof(LocString.Value)) { Source = Loc.Get(key), Mode = BindingMode.OneWay };
}
