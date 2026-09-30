using System.Collections.ObjectModel;
using System.Globalization;
using AMud.Client.Ansi;
using AMud.Core.Model;
using AMud.Core.Text;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AMud.App.ViewModels;

/// <summary>
/// The script status strip under the output: cMUD status-bar items (<see cref="StatusBarItem"/>, <c>#STATUS</c>,
/// <c>#STWIN</c>) and gauges (<see cref="Gauge"/>, <c>#GAUGE</c>, MXP &lt;GAUGE&gt;).
/// </summary>
/// <remarks>
/// <see cref="Refresh"/> re-evaluates every enabled setting (the owner calls it when variables change and on a timer).
/// Items and gauges set only through <see cref="SetItem"/>/<see cref="UpdateGauge"/> (no setting of that id) keep their
/// last value. An expression that fails is not evaluated again until it changes, so a broken gauge reports its error
/// once rather than on every refresh.
/// </remarks>
public sealed class StatusStripViewModel : ViewModelBase
{
    private readonly HashSet<string> _broken = new(StringComparer.Ordinal);

    public ObservableCollection<StatusItemViewModel> Items { get; } = [];

    public ObservableCollection<GaugeViewModel> Gauges { get; } = [];

    public bool HasContent => Items.Count > 0 || Gauges.Count > 0;

    /// <summary>Number of refreshes so far (diagnostics, tests).</summary>
    public int RefreshCount { get; private set; }

    public void Clear()
    {
        Items.Clear();
        Gauges.Clear();
        _broken.Clear();
        OnPropertyChanged(nameof(HasContent));
    }

    /// <summary>Sets the text of a status item (<c>IClientUi.SetStatusItem</c>); "" is the default item.</summary>
    public void SetItem(string id, string text)
    {
        var item = Items.FirstOrDefault(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase));
        if (item is null)
        {
            Items.Add(item = new StatusItemViewModel(id));
            OnPropertyChanged(nameof(HasContent));
        }
        item.Text = OneLine(text);
    }

    /// <summary>Updates a gauge (<c>IClientUi.UpdateGauge</c>), creating it if needed.</summary>
    public void UpdateGauge(string id, string caption, double value, double max, string? color)
    {
        var gauge = FindGauge(id);
        if (gauge is null)
        {
            Gauges.Add(gauge = new GaugeViewModel(id));
            OnPropertyChanged(nameof(HasContent));
        }
        gauge.Set(caption, value, max, ParseColor(color) ?? GaugeViewModel.DefaultColor, null);
    }

    /// <summary>
    /// Re-evaluates the profile's enabled status items and gauges. <paramref name="expand"/> renders a status
    /// expression (<c>HP: @hp</c>), <paramref name="evaluate"/> a gauge expression; both return null on failure.
    /// </summary>
    public void Refresh(Profile profile, Func<string, string?> expand, Func<string, string?> evaluate)
    {
        RefreshCount++;
        var itemIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var setting in profile.Active<StatusBarItem>())
        {
            if (setting.GetExtension("status.showInBar") is "0" or "false") continue;
            if (!itemIds.Add(setting.Name)) continue;
            var item = Items.FirstOrDefault(i => string.Equals(i.Id, setting.Name, StringComparison.OrdinalIgnoreCase));
            if (item is null) Items.Add(item = new StatusItemViewModel(setting.Name));
            item.FromSetting = true;
            if (Run(expand, setting.Expression) is { } text) item.Text = OneLine(text);
        }
        foreach (var stale in Items.Where(i => i.FromSetting && !itemIds.Contains(i.Id)).ToList()) Items.Remove(stale);

        var gaugeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var setting in profile.Active<Gauge>())
        {
            var id = setting.Name.Length > 0 ? setting.Name : setting.Caption;
            if (!gaugeIds.Add(id)) continue;
            var gauge = FindGauge(id);
            if (gauge is null) Gauges.Add(gauge = new GaugeViewModel(id));
            gauge.FromSetting = true;
            var value = Number(Run(evaluate, setting.ValueExpression)) ?? gauge.Value;
            var max = Number(Run(evaluate, setting.MaxExpression)) is { } m && m > 0 ? m : 100;
            var low = setting.LowExpression is { Length: > 0 } lowExpr ? Number(Run(evaluate, lowExpr)) : null;
            var color = ParseColor(setting.Color) ?? GaugeViewModel.DefaultColor;
            if (low is { } l && value <= l) color = ParseColor(setting.GetExtension("gauge.lowColor")) ?? GaugeViewModel.LowColor;
            // Captions may refer to variables and functions (HP @hp, %proper(@target)).
            var caption = setting.Caption.IndexOfAny(['@', '%', '$']) >= 0 ? expand(setting.Caption) ?? setting.Caption : setting.Caption;
            gauge.Set(caption, value, max, color, ParseColor(setting.GetExtension("gauge.backColor")));
        }
        foreach (var stale in Gauges.Where(g => g.FromSetting && !gaugeIds.Contains(g.Id)).ToList()) Gauges.Remove(stale);
        OnPropertyChanged(nameof(HasContent));
    }

    private string? Run(Func<string, string?> f, string expression)
    {
        if (string.IsNullOrWhiteSpace(expression) || _broken.Contains(expression)) return null;
        var result = f(expression);
        if (result is null) _broken.Add(expression);
        return result;
    }

    private GaugeViewModel? FindGauge(string id) =>
        Gauges.FirstOrDefault(g => string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase));

    private static string OneLine(string text) => text.Replace("\r\n", "  ").Replace('\r', ' ').Replace('\n', ' ');

    private static double? Number(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    /// <summary>A cMUD colour: a name, <c>#rrggbb</c>, a zMUD colour number 0..15 or a Delphi TColor (BGR) number.</summary>
    public static Color? ParseColor(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec)) return null;
        spec = spec.Trim();
        if (int.TryParse(spec, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 15)
            return Color.FromRgb((byte)n, (byte)(n >> 8), (byte)(n >> 16));
        if (CmudColors.TryParse(spec, AnsiPalette.ZMud, out RgbColor rgb) && !rgb.IsDefault) return Color.FromRgb(rgb.R, rgb.G, rgb.B);
        return Color.TryParse(spec, out var c) ? c : null;
    }
}

/// <summary>One status-bar item of the strip.</summary>
public sealed partial class StatusItemViewModel(string id) : ViewModelBase
{
    public string Id { get; } = id;

    /// <summary>Backed by a <see cref="StatusBarItem"/> setting (removed with it).</summary>
    internal bool FromSetting { get; set; }

    [ObservableProperty] public partial string Text { get; set; } = "";
}

/// <summary>One gauge of the strip: a bar filled to <see cref="Value"/>/<see cref="Maximum"/> with a caption.</summary>
public sealed partial class GaugeViewModel(string id) : ViewModelBase
{
    public static readonly Color DefaultColor = Color.FromRgb(0x2E, 0xA0, 0x43);
    public static readonly Color LowColor = Color.FromRgb(0xD0, 0x3B, 0x3B);
    public static readonly Color DefaultBackColor = Color.FromRgb(0x3A, 0x3A, 0x3A);

    /// <summary>Width of the bar in the strip.</summary>
    public const double BarWidth = 140;

    public string Id { get; } = id;

    internal bool FromSetting { get; set; }

    [ObservableProperty] public partial string Caption { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FillWidth), nameof(Text))]
    public partial double Value { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FillWidth), nameof(Text))]
    public partial double Maximum { get; set; } = 100;

    [ObservableProperty] public partial IBrush Fill { get; set; } = new SolidColorBrush(DefaultColor);

    [ObservableProperty] public partial IBrush Back { get; set; } = new SolidColorBrush(DefaultBackColor);

    public double FillWidth => Maximum <= 0 ? 0 : BarWidth * Math.Clamp(Value / Maximum, 0, 1);

    public string Text => string.Create(CultureInfo.InvariantCulture, $"{Caption} {Value:0.##}/{Maximum:0.##}").Trim();

    internal void Set(string caption, double value, double max, Color color, Color? back)
    {
        Caption = caption;
        Value = value;
        Maximum = max > 0 ? max : 100;
        if (Fill is not SolidColorBrush f || f.Color != color) Fill = new SolidColorBrush(color);
        var b = back ?? DefaultBackColor;
        if (Back is not SolidColorBrush bb || bb.Color != b) Back = new SolidColorBrush(b);
        OnPropertyChanged(nameof(Text));
    }
}
