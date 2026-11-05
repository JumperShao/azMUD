using AzMud.Core.Model;
using AzMud.Import.Native;

namespace AzMud.App.ViewModels;

/// <summary>Creates settings for the editor: new ones (New ▾) and detached copies (drafts).</summary>
public static class SettingFactory
{
    /// <summary>An empty setting of <paramref name="kind"/>.</summary>
    public static SettingItem Empty(SettingKind kind) => kind switch
    {
        SettingKind.Class => new ClassFolder(),
        SettingKind.Alias => new Alias(),
        SettingKind.Trigger => new Trigger(),
        SettingKind.Variable => new Variable(),
        SettingKind.Alarm => new Alarm(),
        SettingKind.Macro => new Macro(),
        SettingKind.Button => new Button(),
        SettingKind.Event => new EventSetting(),
        SettingKind.Path => new PathSetting(),
        SettingKind.Gauge => new Gauge(),
        SettingKind.StatusBar => new StatusBarItem(),
        SettingKind.Function => new FunctionSetting(),
        SettingKind.Menu => new MenuItem(),
        SettingKind.TabWord => new TabWord(),
        SettingKind.Direction => new DirectionSetting(),
        SettingKind.Location => new LocationSetting(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>A new setting of <paramref name="kind"/> with the editor's default name or pattern.</summary>
    public static SettingItem New(SettingKind kind) => kind switch
    {
        SettingKind.Class => new ClassFolder { Name = "New class" },
        SettingKind.Alias => new Alias { Name = "newalias" },
        SettingKind.Trigger => new Trigger { Pattern = "some text" },
        SettingKind.Variable => new Variable { Name = "newvar" },
        SettingKind.Alarm => new Alarm { TimeSpec = "*60" },
        SettingKind.Macro => new Macro { Key = "F12" },
        SettingKind.Button => new Button { Caption = "Button" },
        SettingKind.Event => new EventSetting { EventName = "onConnect" },
        SettingKind.Path => new PathSetting { Name = "newpath" },
        SettingKind.Gauge => new Gauge { Caption = "Gauge" },
        SettingKind.StatusBar => new StatusBarItem { Name = "status" },
        SettingKind.Function => new FunctionSetting { Name = "newfunc" },
        SettingKind.Menu => new MenuItem { Caption = "New menu item" },
        SettingKind.TabWord => new TabWord { Name = "newword" },
        SettingKind.Direction => new DirectionSetting { Character = "x" },
        SettingKind.Location => new LocationSetting { Name = "newlocation" },
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>
    /// A detached copy of <paramref name="item"/>'s own properties (<see cref="SettingItem.CopyFrom"/>): a class is
    /// copied without its children, so a draft of a big class costs nothing.
    /// </summary>
    public static SettingItem ShallowCopy(SettingItem item)
    {
        var copy = Empty(item.Kind);
        copy.CopyFrom(item);
        return copy;
    }
}

/// <summary>
/// A text that is equal for two settings exactly when their own properties are (not the id, parent or children):
/// the native profile JSON of a shallow copy. The editor uses it to tell a draft that was changed back from one with
/// real changes, and a live setting changed by a script from one that was only re-announced.
/// </summary>
public static class SettingSnapshot
{
    public static string Fingerprint(SettingItem item)
    {
        var copy = SettingFactory.ShallowCopy(item);
        copy.Id = "";
        var transient = copy.Transient;
        copy.Transient = false; // the native format leaves transient settings out
        var profile = new Profile { Name = "" };
        profile.Root.Id = "";
        profile.Root.Add(copy);
        return (transient ? "T" : "S") + NativeProfileSerializer.Serialize(profile);
    }

    public static bool SameContent(SettingItem a, SettingItem b) => a.GetType() == b.GetType() && Fingerprint(a) == Fingerprint(b);
}
