using System.Globalization;
using AzMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;

namespace AzMud.App.Views;

/// <summary>
/// The Copy to / Move to picker of the package editor tree's right-click menu (<see cref="DestinationPickerViewModel"/>);
/// a double-click on a place is OK.
/// </summary>
public partial class SettingDestinationPicker : UserControl
{
    public SettingDestinationPicker()
    {
        InitializeComponent();
        Destinations.DoubleTapped += (_, e) =>
        {
            if (DataContext is DestinationPickerViewModel { Selected: not null } picker && picker.OkCommand.CanExecute(null))
            {
                picker.OkCommand.Execute(null);
                e.Handled = true;
            }
        };
        Destinations.KeyDown += (_, e) =>
        {
            if (DataContext is not DestinationPickerViewModel picker) return;
            if (e.Key == Key.Enter && picker.OkCommand.CanExecute(null)) picker.OkCommand.Execute(null);
            else if (e.Key == Key.Escape) picker.CancelCommand.Execute(null);
            else return;
            e.Handled = true;
        };
    }
}

/// <summary>An icon resource's geometry by its key (Styles/EditorIcons.axaml, ToolbarIcons.axaml).</summary>
public sealed class EditorIconConverter : IValueConverter
{
    public static EditorIconConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string key ? SettingKindIcons.Find(key) : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
