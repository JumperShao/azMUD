using System.Globalization;
using AzMud.Core.Text;
using ZColors = AzMud.ZScript.Runtime.Colors;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>A colour of the picker: its zScript name and how it looks.</summary>
public sealed record PickerColor(string Name, RgbColor Color)
{
    public IBrush Brush { get; } = new SolidColorBrush(Avalonia.Media.Color.FromRgb(Color.R, Color.G, Color.B));

    public override string ToString() => Name;
}

/// <summary>
/// cMUD's colour picker (the main window's Ctrl-I "pick color"): choose a colour and its name or code goes in where the
/// caret is, on the command line or in a script, for <c>#COLOR</c>, <c>#CW</c>, <c>%ansi</c> or MXP. A named colour is
/// inserted as its name (zMUD's sixteen colours as <c>#COLOR</c> spells them, <c>high,red</c>; the HTML names); any other
/// as <c>$RRGGBB</c> (cMUD 3's change log: "Color Picker now uses $RRGGBB color values for un-named colors"). The text
/// to insert can be edited before Insert; Cancel inserts nothing.
/// </summary>
public sealed partial class ColorPickerViewModel : ViewModelBase
{
    private bool _updating;

    public ColorPickerViewModel(string? initial = null)
    {
        if (initial is { Length: > 0 } text && ZColors.TryParse(text, out var spec) && spec.Foreground is { } color)
            SetColor(color, Swatch(text.Trim()));
        else SetColor(Basic[4].Color, Basic[4]); // red
    }

    /// <summary>zMUD's sixteen colours as <c>#COLOR</c> names them (DOS order: the dark ones, then <c>high,…</c>).</summary>
    public static IReadOnlyList<PickerColor> Basic { get; } =
    [
        new("black", ZColors.Dos[0]), new("blue", ZColors.Dos[1]), new("green", ZColors.Dos[2]), new("cyan", ZColors.Dos[3]),
        new("red", ZColors.Dos[4]), new("magenta", ZColors.Dos[5]), new("brown", ZColors.Dos[6]), new("gray", ZColors.Dos[7]),
        new("high,black", ZColors.Dos[8]), new("high,blue", ZColors.Dos[9]), new("high,green", ZColors.Dos[10]), new("high,cyan", ZColors.Dos[11]),
        new("high,red", ZColors.Dos[12]), new("high,magenta", ZColors.Dos[13]), new("yellow", ZColors.Dos[14]), new("white", ZColors.Dos[15]),
    ];

    /// <summary>The HTML colour names zScript knows (<c>gold</c>, <c>aliceblue</c>…).</summary>
    public static IReadOnlyList<PickerColor> Named { get; } = ZColors.HtmlColors.Select(p => new PickerColor(p.Key, p.Value)).ToList();

    private static PickerColor? Swatch(string name) =>
        Basic.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        ?? Named.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The swatch clicked (null once the colour is changed by hand).</summary>
    [ObservableProperty] public partial PickerColor? SelectedSwatch { get; set; }

    [ObservableProperty] public partial int Red { get; set; }

    [ObservableProperty] public partial int Green { get; set; }

    [ObservableProperty] public partial int Blue { get; set; }

    /// <summary>The colour as <c>$RRGGBB</c> (typing one, or <c>#RRGGBB</c> or a name, picks it).</summary>
    [ObservableProperty] public partial string Hex { get; set; } = "";

    /// <summary>What Insert puts in: the name of a named colour, else <c>$RRGGBB</c>; editable.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InsertCommand))]
    public partial string Value { get; set; } = "";

    [ObservableProperty] public partial IBrush Preview { get; set; } = Brushes.Red;

    /// <summary>What was inserted (null: cancelled).</summary>
    public string? Result { get; private set; }

    /// <summary>Insert or Cancel was chosen.</summary>
    public event EventHandler? CloseRequested;

    partial void OnSelectedSwatchChanged(PickerColor? value)
    {
        if (value is not null && !_updating) SetColor(value.Color, value);
    }

    partial void OnRedChanged(int value) => FromChannels();

    partial void OnGreenChanged(int value) => FromChannels();

    partial void OnBlueChanged(int value) => FromChannels();

    partial void OnHexChanged(string value)
    {
        if (_updating) return;
        var text = value.Trim();
        if (ZColors.TryParseHex(text, out var color)) SetColor(color, null);
        else if (Swatch(text) is { } named) SetColor(named.Color, named);
    }

    private void FromChannels()
    {
        if (_updating) return;
        SetColor(new RgbColor((byte)Math.Clamp(Red, 0, 255), (byte)Math.Clamp(Green, 0, 255), (byte)Math.Clamp(Blue, 0, 255)), null);
    }

    private void SetColor(RgbColor color, PickerColor? swatch)
    {
        _updating = true;
        try
        {
            // A colour typed or mixed that is a named one gets its name (a basic colour first, as #COLOR reads names).
            swatch ??= Basic.FirstOrDefault(s => s.Color == color) ?? Named.FirstOrDefault(s => s.Color == color);
            SelectedSwatch = swatch;
            Red = color.R;
            Green = color.G;
            Blue = color.B;
            Hex = Code(color);
            Value = swatch?.Name ?? Code(color);
            Preview = new SolidColorBrush(Avalonia.Media.Color.FromRgb(color.R, color.G, color.B));
        }
        finally { _updating = false; }
    }

    /// <summary>cMUD's <c>$RRGGBB</c> code of a colour.</summary>
    public static string Code(RgbColor color) =>
        string.Create(CultureInfo.InvariantCulture, $"${color.R:X2}{color.G:X2}{color.B:X2}");

    private bool CanInsert() => Value.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanInsert))]
    private void Insert()
    {
        Result = Value.Trim();
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }
}
