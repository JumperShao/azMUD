using System.Globalization;
using AzMud.App.ViewModels;
using AzMud.Core.Scripting;
using Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>The mapper's dialogs (<see cref="IMapperDialogs"/>): owned by the floating map window when it is active, else the main window.</summary>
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

    public async Task<bool> ShowMoveRoomsAsync(MoveRoomsViewModel move)
    {
        var dialog = new MoveRoomsWindow { DataContext = move };
        move.CloseRequested += accepted => dialog.Close(accepted);
        return await dialog.ShowDialog<bool>(MapperOwner());
    }

    /// <summary>Map Preferences, over the window it was opened from (the Preferences window, the floating map, the main window).</summary>
    public async Task<bool> ShowMapPreferencesAsync(MapPreferencesViewModel preferences)
    {
        var dialog = new MapPreferencesWindow { DataContext = preferences };
        preferences.CloseRequested += accepted => dialog.Close(accepted);
        return await dialog.ShowDialog<bool>(ToolHostWindow.Of(Owner).FirstOrDefault(w => w.IsActive) ?? Owner.OwnedWindows.FirstOrDefault(w => w.IsActive) ?? Owner);
    }

    public async Task<bool> ShowPortalsAsync(PortalsViewModel portals)
    {
        var dialog = new PortalsWindow { DataContext = portals };
        portals.CloseRequested += accepted => dialog.Close(accepted);
        return await dialog.ShowDialog<bool>(MapperOwner());
    }

    public async Task<bool> ShowLinkKindsAsync(LinkKindsViewModel kinds)
    {
        var dialog = new LinkKindsWindow { DataContext = kinds };
        kinds.CloseRequested += accepted => dialog.Close(accepted);
        return await dialog.ShowDialog<bool>(MapperOwner());
    }

    public async Task<bool> ShowRoomKindsAsync(RoomKindsViewModel kinds)
    {
        var dialog = new RoomKindsWindow { DataContext = kinds };
        kinds.CloseRequested += accepted => dialog.Close(accepted);
        return await dialog.ShowDialog<bool>(MapperOwner());
    }

    /// <summary>The spreadsheet view, modeless (Room Properties opens over it); the task ends when it closes.</summary>
    public Task ShowRoomListAsync(RoomListViewModel rooms)
    {
        var window = new RoomListWindow { DataContext = rooms };
        var closed = new TaskCompletionSource();
        rooms.CloseRequested += window.Close;
        window.Closed += (_, _) => closed.TrySetResult();
        window.Show(MapperOwner());
        return closed.Task;
    }

    public async Task<int?> PickAsync(string title, string caption, IReadOnlyList<string> choices)
    {
        var dialog = ScriptDialogs.CreatePick(caption, choices.Select((c, i) => new PickItem(c, i.ToString(CultureInfo.InvariantCulture))).ToList(), multiple: false);
        dialog.Title = title;
        var picked = await dialog.ShowDialog<IReadOnlyList<int>?>(MapperOwner());
        return picked is [var index, ..] ? index : null;
    }

    public async Task<bool> ConfirmAsync(string title, string question, string confirm)
    {
        var dialog = ScriptDialogs.CreateYesNo(question, [new DialogButton(confirm), new DialogButton("Cancel", IsDefault: true)]);
        dialog.Title = title;
        return await dialog.ShowDialog<int?>(MapperOwner()) == 0;
    }

    public async Task ShowMapperConfigWizardAsync(MapperConfigWizardViewModel wizard)
    {
        var dialog = new MapperConfigWizardWindow { DataContext = wizard };
        wizard.CloseRequested += accepted => dialog.Close(accepted);
        await dialog.ShowDialog<bool>(MapperOwner());
    }

    /// <summary>The active floating tool window (the floating map) when there is one, else the main window.</summary>
    private Window MapperOwner() => ToolHostWindow.Of(Owner).FirstOrDefault(w => w.IsActive) ?? Owner;
}
