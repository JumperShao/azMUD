using AzMud.App.Views;
using Avalonia.Controls;

namespace AzMud.App.Tests.Support;

/// <summary>A window showing one <see cref="MapPanel"/> (as the floating map window does), for the mapper view tests.</summary>
public sealed class MapHostWindow : Window
{
    public MapHostWindow()
    {
        Content = Panel;
    }

    public MapPanel Panel { get; } = new();
}
