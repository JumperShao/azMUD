using AMud.App.ViewModels;
using Avalonia.Controls;

namespace AMud.App.Views;

/// <summary>The mapper's dialogs (<see cref="IMapperDialogs"/>): owned by the mapper window when it is active, else the main window.</summary>
public sealed partial class WindowService : IMapperDialogs
{
    public Task<string?> PromptTextAsync(string title, string caption, string? initial)
    {
        var dialog = ScriptDialogs.CreatePrompt(caption, initial, password: false);
        dialog.Title = title;
        return dialog.ShowDialog<string?>(MapperOwner());
    }

    public async Task<bool> ShowZonePropertiesAsync(ZonePropertiesViewModel zone)
    {
        var dialog = new ZonePropertiesWindow { DataContext = zone };
        zone.CloseRequested += accepted => dialog.Close(accepted);
        return await dialog.ShowDialog<bool>(MapperOwner());
    }

    public async Task<bool> ShowMapperPreferencesAsync(MapperPreferencesViewModel preferences)
    {
        var dialog = new MapperPreferencesWindow { DataContext = preferences };
        preferences.CloseRequested += accepted => dialog.Close(accepted);
        return await dialog.ShowDialog<bool>(MapperOwner());
    }

    public async Task<bool> ShowMoveRoomsAsync(MoveRoomsViewModel move)
    {
        var dialog = new MoveRoomsWindow { DataContext = move };
        move.CloseRequested += accepted => dialog.Close(accepted);
        return await dialog.ShowDialog<bool>(MapperOwner());
    }

    /// <summary>The detached mapper window when it is the active one, else the main window.</summary>
    private Window MapperOwner() =>
        owner.DataContext is MainWindowViewModel vm && _open.TryGetValue(vm.Mapper, out var mapper) && mapper.IsActive ? mapper : owner;
}
