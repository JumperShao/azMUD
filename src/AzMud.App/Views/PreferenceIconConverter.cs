using System.Globalization;
using AzMud.App.Styles;
using Avalonia.Data.Converters;

namespace AzMud.App.Views;

/// <summary>A Preferences category's icon in the list (<see cref="PreferenceIcons.ForCategory"/>).</summary>
public sealed class PreferenceIconConverter : IValueConverter
{
    public static PreferenceIconConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => PreferenceIcons.ForCategory(value as string);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
