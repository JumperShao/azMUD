using AzMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AzMud.App.Views;

/// <summary>
/// The icon and colour of each <see cref="SettingKind"/> (the package editor's filter bar, tree rows, header and New ▾).
/// The icons are <see cref="StreamGeometry"/> resources drawn as the main toolbar's (24×24 silhouettes in one colour):
/// kinds that have a main-toolbar button share its geometry (Styles/ToolbarIcons.axaml), the rest are in
/// Styles/EditorIcons.axaml. The colours are the theme's <c>Kind{Kind}Brush</c> (Styles/Theme.axaml).
/// </summary>
public static class SettingKindIcons
{
    /// <summary>The filter bar's "All" button.</summary>
    public const string AllKey = "KindIconAll";

    /// <summary>The filter bar's "show class folders" toggle (the tree with its folders).</summary>
    public const string ClassTreeKey = "KindIconClassTree";

    public static string KeyFor(SettingKind kind) => kind switch
    {
        SettingKind.Class => "ToolbarIconSessions",
        SettingKind.Trigger => "ToolbarIconTriggers",
        SettingKind.Macro => "ToolbarIconMacros",
        SettingKind.Button => "ToolbarIconButtons",
        SettingKind.Path => "ToolbarIconPaths",
        var k => "KindIcon" + k,
    };

    public static string BrushKeyFor(SettingKind kind) => kind switch
    {
        SettingKind.Gauge or SettingKind.StatusBar => "KindOtherBrush",
        var k => "Kind" + k + "Brush",
    };

    public static Geometry? GeometryFor(SettingKind kind) => Find(KeyFor(kind)) as Geometry;

    internal static object? Find(string key)
    {
        var app = Application.Current;
        return app is not null && app.TryGetResource(key, app.ActualThemeVariant, out var value) ? value : null;
    }
}

/// <summary>
/// A setting kind's icon: its geometry, in the kind's colour while <see cref="IsTinted"/> (else the foreground a style
/// gives it). Both follow the theme.
/// </summary>
public sealed class KindIcon : PathIcon
{
    public static readonly StyledProperty<SettingKind?> KindProperty =
        AvaloniaProperty.Register<KindIcon, SettingKind?>(nameof(Kind));

    public static readonly StyledProperty<bool> IsTintedProperty =
        AvaloniaProperty.Register<KindIcon, bool>(nameof(IsTinted), true);

    private IDisposable? _data;
    private IDisposable? _tint;

    public SettingKind? Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>Drawn in the kind's colour (true) or in the foreground set by a style (false).</summary>
    public bool IsTinted
    {
        get => GetValue(IsTintedProperty);
        set => SetValue(IsTintedProperty, value);
    }

    public KindIcon() => Classes.Add("kindIcon");

    /// <summary>Styled as a PathIcon (so type selectors match PathIcon; select these with <c>PathIcon.kindIcon</c>).</summary>
    protected override Type StyleKeyOverride => typeof(PathIcon);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KindProperty) UpdateData();
        if (change.Property == KindProperty || change.Property == IsTintedProperty) UpdateTint();
    }

    private void UpdateData()
    {
        _data?.Dispose();
        ClearValue(DataProperty);
        _data = Kind is { } kind ? Bind(DataProperty, this.GetResourceObservable(SettingKindIcons.KeyFor(kind))) : null;
    }

    private void UpdateTint()
    {
        _tint?.Dispose();
        ClearValue(ForegroundProperty);
        _tint = Kind is { } kind && IsTinted ? Bind(ForegroundProperty, this.GetResourceObservable(SettingKindIcons.BrushKeyFor(kind))) : null;
    }
}
