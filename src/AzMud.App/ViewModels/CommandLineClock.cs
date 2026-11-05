using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's command-line clock ("Show clock", <c>Clock</c>; "24-hour clock", <c>TwentyFourhr</c>, off: 12-hour with am/pm)
/// and the status bar's column number ("Show column number", <c>ColumnNum</c>). One for the window; every tab shows it.
/// </summary>
public sealed partial class CommandLineClock : ViewModelBase
{
    [ObservableProperty] public partial bool IsVisible { get; set; } = true;

    [ObservableProperty] public partial bool TwentyFourHour { get; set; }

    [ObservableProperty] public partial string Text { get; private set; } = "";

    /// <summary>The date, for the clock's tooltip.</summary>
    [ObservableProperty] public partial string Date { get; private set; } = "";

    /// <summary>The status bar shows the command line's caret column.</summary>
    [ObservableProperty] public partial bool ShowColumn { get; set; }

    /// <summary>The time as the clock shows it: <c>15:07</c>, or <c>3:07 pm</c> on a 12-hour clock.</summary>
    public static string Format(DateTimeOffset time, bool twentyFourHour) => twentyFourHour
        ? time.ToString("HH:mm", CultureInfo.InvariantCulture)
        : time.ToString("h:mm ", CultureInfo.InvariantCulture) + (time.Hour < 12 ? "am" : "pm");

    /// <summary>Shows <paramref name="now"/> (the window's timer calls it every second).</summary>
    public void Update(DateTimeOffset now)
    {
        Text = Format(now, TwentyFourHour);
        Date = now.ToString("dddd d MMMM yyyy", CultureInfo.CurrentCulture);
    }
}
