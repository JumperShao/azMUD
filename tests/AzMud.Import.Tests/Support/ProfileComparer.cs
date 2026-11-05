using AzMud.Core.Model;
using AzMud.Import.Cmud;

namespace AzMud.Import.Tests.Support;

/// <summary>Deep structural comparison of two profiles (ids are ignored; cross references are compared by class path).</summary>
internal static class ProfileComparer
{
    /// <param name="compareIds">Compare pkg row ids.</param>
    /// <param name="compareRows">Compare the preserved pkg rows too (structural columns parent/owner/pkgid excluded).</param>
    public static List<string> Diff(Profile a, Profile b, bool compareRows = true, bool compareIds = false)
    {
        var d = new List<string>();
        void Eq<T>(string what, T x, T y)
        {
            if (!EqualityComparer<T>.Default.Equals(x, y)) d.Add($"{what}: '{x}' != '{y}'");
        }

        Eq("Name", a.Name, b.Name);
        Eq("Host", a.Host, b.Host);
        Eq("Port", a.Port, b.Port);
        Eq("UseTls", a.UseTls, b.UseTls);
        Eq("AllowInvalidCertificates", a.AllowInvalidCertificates, b.AllowInvalidCertificates);
        Eq("Encoding", a.Encoding, b.Encoding);
        Eq("MapFile", a.MapFile, b.MapFile);
        Eq("Character", a.Character, b.Character);
        Eq("SessionIcon", a.SessionIcon, b.SessionIcon);
        Eq("ColorCodes", Describe(a.ColorCodes), Describe(b.ColorCodes));
        foreach (var p in typeof(ScriptSyntaxOptions).GetProperties())
            Eq("Syntax." + p.Name, p.GetValue(a.Syntax), p.GetValue(b.Syntax));
        Eq("Options", string.Join(";", a.Options.OrderBy(k => k.Key).Select(k => k.Key + "=" + k.Value)),
            string.Join(";", b.Options.OrderBy(k => k.Key).Select(k => k.Key + "=" + k.Value)));

        var da = a.TryGetCmudData() ?? new CmudProfileData();
        var db = b.TryGetCmudData() ?? new CmudProfileData();
        CompareItem("root", a.Root, b.Root, da, db, d, compareRows, compareIds);

        string PathOf(Profile p, string? id) =>
            id is null || id == p.Root.Id ? "" : p.Root.Descendants().OfType<ClassFolder>().FirstOrDefault(f => f.Id == id)?.FullPath ?? "<missing " + id + ">";

        Eq("Unsupported.Count", da.Unsupported.Count, db.Unsupported.Count);
        for (var i = 0; i < Math.Min(da.Unsupported.Count, db.Unsupported.Count); i++)
        {
            var x = da.Unsupported[i];
            var y = db.Unsupported[i];
            Eq($"Unsupported[{i}].Kind", x.Kind, y.Kind);
            Eq($"Unsupported[{i}].Parent", PathOf(a, x.ParentId), PathOf(b, y.ParentId));
            RowEq($"Unsupported[{i}].Row", x.Row, y.Row, d, compareIds);
        }
        if (compareRows)
        {
            Eq("Package", Describe(da.Package), Describe(db.Package));
            Eq("Config", string.Join(";", da.Config.Select(c => $"{c.Pid}:{c.PreferenceId}:{c.Parent}:{c.ValInt}:{c.ValStr}")),
                string.Join(";", db.Config.Select(c => $"{c.Pid}:{c.PreferenceId}:{c.Parent}:{c.ValInt}:{c.ValStr}")));
            Eq("Views.Count", da.Views.Count, db.Views.Count);
        }
        return d;
    }

    private static string Describe(ColorCodeOptions c) => $"{c.Enabled}|{c.Prefix}|{string.Join(",", c.Codes)}";

    private static string Describe(CmudPackageInfo? p) =>
        p is null ? "null" : $"{p.RowId}|{p.PkgId}|{p.Flags}|{p.Name}|{p.Version}|{p.Description}|{p.MinVersion}|{p.MaxVersion}|{p.RawDesc}";

    private static string Describe(IReadOnlyDictionary<string, string> e) =>
        string.Join(";", e.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Select(k => k.Key + "=" + k.Value));

    private static void RowEq(string what, CmudRow? x, CmudRow? y, List<string> d, bool compareIds)
    {
        if (x is null && y is null) return;
        if (x is null || y is null) { d.Add($"{what}: one row is null"); return; }
        var cols = new (string, object?, object?)[]
        {
            ("kind", x.Kind, y.Kind), ("subkind", x.Subkind, y.Subkind), ("valkind", x.Valkind, y.Valkind),
            ("enabled", x.Enabled, y.Enabled), ("priority", x.Priority, y.Priority), ("flag", x.Flag, y.Flag), ("opt", x.Opt, y.Opt),
            ("state", x.State, y.State), ("userint", x.UserInt, y.UserInt), ("name", x.Name, y.Name), ("idname", x.IdName, y.IdName),
            ("val", x.Val, y.Val), ("userval", x.UserVal, y.UserVal), ("comment", x.Comment, y.Comment), ("options", x.Options, y.Options),
        };
        foreach (var (n, a, b) in cols)
            if (!Equals(a, b)) d.Add($"{what}.{n}: {a} != {b}");
        if (compareIds && x.Id != y.Id) d.Add($"{what}.id: {x.Id} != {y.Id}");
    }

    private static void CompareItem(string w, SettingItem x, SettingItem y, CmudProfileData da, CmudProfileData db, List<string> d,
        bool compareRows, bool compareIds)
    {
        void Eq<T>(string what, T p, T q)
        {
            if (!EqualityComparer<T>.Default.Equals(p, q)) d.Add($"{w}.{what}: '{p}' != '{q}'");
        }
        static string L(IEnumerable<string> items) => string.Join(",", items);
        if (x.GetType() != y.GetType())
        {
            d.Add($"{w}: type {x.GetType().Name} != {y.GetType().Name}");
            return;
        }
        Eq("Name", x.Name, y.Name);
        Eq("Enabled", x.Enabled, y.Enabled);
        Eq("Priority", x.Priority, y.Priority);
        Eq("Comment", x.Comment, y.Comment);
        Eq("Transient", x.Transient, y.Transient);
        Eq("Extensions", Describe(x.Extensions), Describe(y.Extensions));
        if (x is ScriptedSetting sx && y is ScriptedSetting sy)
        {
            Eq("Script", sx.Script, sy.Script);
            Eq("Language", sx.Language, sy.Language);
        }
        if (compareRows) RowEq(w + ".Row", da.Get(x)?.PackageRow, db.Get(y)?.PackageRow, d, compareIds);
        switch (x, y)
        {
            case (ClassFolder fx, ClassFolder fy):
                Eq("Flags", fx.Flags, fy.Flags);
                Eq("ObjectType", fx.ObjectType, fy.ObjectType);
                Eq("Guid", fx.Guid, fy.Guid);
                Eq("OnEnableScript", fx.OnEnableScript, fy.OnEnableScript);
                Eq("OnDisableScript", fx.OnDisableScript, fy.OnDisableScript);
                Eq("ScriptLanguage", fx.ScriptLanguage, fy.ScriptLanguage);
                Eq("Children.Count", fx.Children.Count, fy.Children.Count);
                for (var i = 0; i < Math.Min(fx.Children.Count, fy.Children.Count); i++)
                    CompareItem($"{w}/{fx.Children[i].Name}[{i}]", fx.Children[i], fy.Children[i], da, db, d, compareRows, compareIds);
                break;
            case (Alias ax, Alias ay):
                Eq("IsRegex", ax.IsRegex, ay.IsRegex);
                Eq("Parameters", L(ax.Parameters), L(ay.Parameters));
                Eq("AutoAppend", ax.AutoAppend, ay.AutoAppend);
                Eq("ParseArguments", ax.ParseArguments, ay.ParseArguments);
                break;
            case (Trigger tx, Trigger ty):
                Eq("Pattern", tx.Pattern, ty.Pattern);
                Eq("PatternType", tx.PatternType, ty.PatternType);
                Eq("Flags", tx.Flags, ty.Flags);
                Eq("TriggerType", tx.TriggerType, ty.TriggerType);
                Eq("Param", tx.Param, ty.Param);
                Eq("LineColor", tx.LineColor, ty.LineColor);
                Eq("Conditions.Count", tx.Conditions.Count, ty.Conditions.Count);
                for (var i = 0; i < Math.Min(tx.Conditions.Count, ty.Conditions.Count); i++)
                {
                    var cx = tx.Conditions[i];
                    var cy = ty.Conditions[i];
                    Eq($"Cond[{i}].Pattern", cx.Pattern, cy.Pattern);
                    Eq($"Cond[{i}].PatternType", cx.PatternType, cy.PatternType);
                    Eq($"Cond[{i}].ConditionType", cx.ConditionType, cy.ConditionType);
                    Eq($"Cond[{i}].Name", cx.Name, cy.Name);
                    Eq($"Cond[{i}].Param", cx.Param, cy.Param);
                    Eq($"Cond[{i}].Script", cx.Script, cy.Script);
                    Eq($"Cond[{i}].Language", cx.Language, cy.Language);
                    Eq($"Cond[{i}].Flags", cx.Flags, cy.Flags);
                    Eq($"Cond[{i}].LineColor", cx.LineColor, cy.LineColor);
                    Eq($"Cond[{i}].Extensions", Describe(cx.Extensions), Describe(cy.Extensions));
                    if (compareRows)
                        RowEq($"{w}.Cond[{i}].Row", da.Get(tx)?.GetCondition(i)?.PackageRow, db.Get(ty)?.GetCondition(i)?.PackageRow, d, compareIds);
                }
                break;
            case (Variable vx, Variable vy):
                Eq("Value", vx.Value, vy.Value);
                Eq("Type", vx.Type, vy.Type);
                Eq("DefaultValue", vx.DefaultValue, vy.DefaultValue);
                Eq("UseDefault", vx.UseDefault, vy.UseDefault);
                Eq("Sorted", vx.Sorted, vy.Sorted);
                Eq("Parameters", L(vx.Parameters), L(vy.Parameters));
                break;
            case (Alarm ax, Alarm ay):
                Eq("TimeSpec", ax.TimeSpec, ay.TimeSpec);
                Eq("Temporary", ax.Temporary, ay.Temporary);
                break;
            case (Macro mx, Macro my):
                Eq("Options", mx.Options, my.Options);
                break;
            case (Button bx, Button by):
                Eq("Type", bx.Type, by.Type);
                Eq("Caption", bx.Caption, by.Caption);
                Eq("OffCaption", bx.OffCaption, by.OffCaption);
                Eq("OffScript", bx.OffScript, by.OffScript);
                Eq("Variable", bx.Variable, by.Variable);
                Eq("ToolTip", bx.ToolTip, by.ToolTip);
                break;
            case (EventSetting ex, EventSetting ey):
                Eq("EventName", ex.EventName, ey.EventName);
                Eq("Parameters", L(ex.Parameters), L(ey.Parameters));
                break;
            case (PathSetting px, PathSetting py):
                Eq("Speedwalk", px.Speedwalk, py.Speedwalk);
                break;
            case (Gauge gx, Gauge gy):
                Eq("Caption", gx.Caption, gy.Caption);
                Eq("ValueExpression", gx.ValueExpression, gy.ValueExpression);
                Eq("MaxExpression", gx.MaxExpression, gy.MaxExpression);
                Eq("LowExpression", gx.LowExpression, gy.LowExpression);
                Eq("Color", gx.Color, gy.Color);
                break;
            case (StatusBarItem stx, StatusBarItem sty):
                Eq("Expression", stx.Expression, sty.Expression);
                break;
            case (FunctionSetting fx, FunctionSetting fy):
                Eq("Parameters", L(fx.Parameters), L(fy.Parameters));
                break;
            case (MenuItem mx, MenuItem my):
                Eq("Caption", mx.Caption, my.Caption);
                Eq("SubMenuClass", mx.SubMenuClass, my.SubMenuClass);
                break;
            case (TabWord tx, TabWord ty):
                Eq("Value", tx.Value, ty.Value);
                break;
            case (DirectionSetting dx, DirectionSetting dy):
                Eq("ReverseCharacter", dx.ReverseCharacter, dy.ReverseCharacter);
                Eq("MapDirection", dx.MapDirection, dy.MapDirection);
                Eq("Commands", L(dx.Commands), L(dy.Commands));
                break;
            case (LocationSetting lx, LocationSetting ly):
                Eq("RoomId", lx.RoomId, ly.RoomId);
                Eq("Color", lx.Color, ly.Color);
                Eq("MapGuid", lx.MapGuid, ly.MapGuid);
                break;
        }
    }
}
