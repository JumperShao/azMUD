using System.Globalization;
using AMud.Core.Model;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace AMud.App.Views;

/// <summary>Maps a <see cref="SettingKind"/> to its theme brush (<c>Kind{Kind}Brush</c> in Styles/Theme.axaml).</summary>
public sealed class KindBrushConverter : IValueConverter
{
    public static KindBrushConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value switch
        {
            SettingKind.Class => "KindClassBrush",
            SettingKind.Alias => "KindAliasBrush",
            SettingKind.Trigger => "KindTriggerBrush",
            SettingKind.Variable => "KindVariableBrush",
            SettingKind.Alarm => "KindAlarmBrush",
            SettingKind.Macro => "KindMacroBrush",
            SettingKind.Button => "KindButtonBrush",
            SettingKind.Event => "KindEventBrush",
            SettingKind.Path => "KindPathBrush",
            SettingKind.Function => "KindFunctionBrush",
            SettingKind.Menu => "KindMenuBrush",
            SettingKind.TabWord => "KindTabWordBrush",
            SettingKind.Direction => "KindDirectionBrush",
            SettingKind.Location => "KindLocationBrush",
            _ => "KindOtherBrush",
        };
        var app = Application.Current;
        return app is not null && app.TryGetResource(key, app.ActualThemeVariant, out var brush) ? brush as IBrush : Brushes.Gray;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
