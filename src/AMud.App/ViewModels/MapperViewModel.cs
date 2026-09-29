using AMud.Core.Mapping;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>
/// Placeholder for the mapper panel. The mapper agent's rendering API is not ready; this exposes the map service
/// (when a session provides one) and zoom state so the real <c>MapView</c> can bind to the same properties later.
/// </summary>
public sealed partial class MapperViewModel : ViewModelBase
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial IMapService? Map { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial string? ProfileName { get; set; }

    [ObservableProperty] public partial double Zoom { get; set; } = 1.0;

    public string StatusText => Map switch
    {
        null => ProfileName is null ? "No map loaded" : $"No map loaded for {ProfileName}",
        { CurrentRoomId: < 0 } => "Location unknown",
        var m => m.GetRoom(m.CurrentRoomId)?.Name ?? $"Room {m.CurrentRoomId}",
    };

    [RelayCommand]
    private void ZoomIn() => Zoom = Math.Min(4, Zoom * 1.25);

    [RelayCommand]
    private void ZoomOut() => Zoom = Math.Max(0.25, Zoom / 1.25);

    [RelayCommand]
    private void ResetZoom() => Zoom = 1;
}
