using AMud.Core.Model;
using AMud.Import.Cmud;
using EventHandler = AMud.Core.Model.EventHandler;

namespace AMud.Import.Tests.Support;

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
        Eq("Encoding", a.Encoding, b.Encoding);
        Eq("MapFile", a.MapFile, b.MapFile);
        Eq("Character", a.Character, b.Character);
        foreach (var p in typeof(ScriptSyntaxOptions).GetProperties())
            Eq("Syntax." + p.Name, p.GetValue(a.Syntax), p.GetValue(b.Syntax));
        Eq("Options", string.Join(";", a.Options.OrderBy(k => k.Key).Select(k => k.Key + "=" + k.Value)),
            string.Join(";", b.Options.OrderBy(k => k.Key).Select(k => k.Key + "=" + k.Value)));

        var da = a.TryGetCmudData() ?? new CmudProfileData();
        var db = b.TryGetCmudData() ?? new CmudProfileData();
        CompareItem("root", a.Root, b.Root, da, db, d, compareRows, compareIds);

        string PathOf(Profile p, string? id) =>
            id is null || id == p.Root.Id ? "" : p.Root.Descendants().OfType<ClassFolder>().FirstOrDefault(f => f.Id == id)?.FullPath ?? "<missing " + id + ">";

        Eq("Directions.Count", da.Directions.Count, db.Directions.Count);
        for (var i = 0; i < Math.Min(da.Directions.Count, db.Directions.Count); i++)
        {
            var x = da.Directions[i];
            var y = db.Directions[i];
            var w = $"Direction[{i}]";
            Eq(w + ".Character", x.Character, y.Character);
            Eq(w + ".Reverse", x.ReverseCharacter, y.ReverseCharacter);
            Eq(w + ".MapDirection", x.MapDirection, y.MapDirection);
            Eq(w + ".Commands", string.Join("|", x.Commands), string.Join("|", y.Commands));
            Eq(w + ".Enabled", x.Enabled, y.Enabled);
            Eq(w + ".Priority", x.Priority, y.Priority);
            Eq(w + ".Comment", x.Comment, y.Comment);
            Eq(w + ".Parent", PathOf(a, x.ParentId), PathOf(b, y.ParentId));
            if (compareRows) RowEq(w + ".Row", x.PackageRow, y.PackageRow, d, compareIds);
        }
        Eq("Locations.Count", da.Locations.Count, db.Locations.Count);
        for (var i = 0; i < Math.Min(da.Locations.Count, db.Locations.Count); i++)
        {
            var x = da.Locations[i];
            var y = db.Locations[i];
            var w = $"Location[{i}]";
            Eq(w + ".Name", x.Name, y.Name);
            Eq(w + ".Color", x.Color, y.Color);
            Eq(w + ".RoomId", x.RoomId, y.RoomId);
            Eq(w + ".MapGuid", x.MapGuid, y.MapGuid);
            Eq(w + ".Enabled", x.Enabled, y.Enabled);
            Eq(w + ".Priority", x.Priority, y.Priority);
            Eq(w + ".Parent", PathOf(a, x.ParentId), PathOf(b, y.ParentId));
            if (compareRows) RowEq(w + ".Row", x.PackageRow, y.PackageRow, d, compareIds);
        }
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

    private static string Describe(CmudPackageInfo? p) =>
        p is null ? "null" : $"{p.RowId}|{p.PkgId}|{p.Flags}|{p.Name}|{p.Version}|{p.Description}|{p.MinVersion}|{p.MaxVersion}|{p.RawDesc}";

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

    private static void CompareExtras(string w, SettingExtras? x, SettingExtras? y, List<string> d, bool compareRows, bool compareIds)
    {
        x ??= new SettingExtras();
        y ??= new SettingExtras();
        void Eq<T>(string what, T p, T q)
        {
            if (!EqualityComparer<T>.Default.Equals(p, q)) d.Add($"{w}.{what}: '{p}' != '{q}'");
        }
        Eq("ArgList", x.ArgList, y.ArgList);
        Eq("StateType", x.StateType, y.StateType);
        Eq("StateTypeName", x.StateTypeName, y.StateTypeName);
        Eq("Param", x.Param, y.Param);
        Eq("ObjectType", x.ObjectType, y.ObjectType);
        Eq("Guid", x.Guid, y.Guid);
        Eq("AutoAppend", x.AutoAppend, y.AutoAppend);
        Eq("VariableType", x.VariableType, y.VariableType);
        Eq("Json", x.Json, y.Json);
        Eq("Sorted", x.Sorted, y.Sorted);
        Eq("LineColor", x.LineColor, y.LineColor);
        Eq("NotSaved", x.NotSaved, y.NotSaved);
        Eq("Verbatim", x.Verbatim, y.Verbatim);
        Eq("TriggerOnTrigger", x.TriggerOnTrigger, y.TriggerOnTrigger);
        Eq("MacroOptions", x.MacroOptions, y.MacroOptions);
        Eq("ClassOptions", x.ClassOptions, y.ClassOptions);
        Eq("ButtonType", x.ButtonType, y.ButtonType);
        Eq("Properties", Props(x), Props(y));
        if (compareRows) RowEq(w + ".Row", x.PackageRow, y.PackageRow, d, compareIds);
    }

    private static string Props(SettingExtras e) =>
        e.Properties is null ? "" : string.Join(";", e.Properties.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + "=" + k.Value));

    private static void CompareItem(string w, SettingItem x, SettingItem y, CmudProfileData da, CmudProfileData db, List<string> d,
        bool compareRows, bool compareIds)
    {
        void Eq<T>(string what, T p, T q)
        {
            if (!EqualityComparer<T>.Default.Equals(p, q)) d.Add($"{w}.{what}: '{p}' != '{q}'");
        }
        if (x.GetType() != y.GetType())
        {
            d.Add($"{w}: type {x.GetType().Name} != {y.GetType().Name}");
            return;
        }
        Eq("Name", x.Name, y.Name);
        Eq("Enabled", x.Enabled, y.Enabled);
        Eq("Priority", x.Priority, y.Priority);
        Eq("Comment", x.Comment, y.Comment);
        if (x is ScriptedSetting sx && y is ScriptedSetting sy)
        {
            Eq("Script", sx.Script, sy.Script);
            Eq("Language", sx.Language, sy.Language);
        }
        CompareExtras(w + ".cmud", da.Get(x), db.Get(y), d, compareRows, compareIds);
        switch (x, y)
        {
            case (ClassFolder fx, ClassFolder fy):
                Eq("Flags", fx.Flags, fy.Flags);
                Eq("Children.Count", fx.Children.Count, fy.Children.Count);
                for (var i = 0; i < Math.Min(fx.Children.Count, fy.Children.Count); i++)
                    CompareItem($"{w}/{fx.Children[i].Name}[{i}]", fx.Children[i], fy.Children[i], da, db, d, compareRows, compareIds);
                break;
            case (Alias ax, Alias ay):
                Eq("IsRegex", ax.IsRegex, ay.IsRegex);
                break;
            case (Trigger tx, Trigger ty):
                Eq("Pattern", tx.Pattern, ty.Pattern);
                Eq("PatternType", tx.PatternType, ty.PatternType);
                Eq("Flags", tx.Flags, ty.Flags);
                Eq("Conditions.Count", tx.Conditions.Count, ty.Conditions.Count);
                for (var i = 0; i < Math.Min(tx.Conditions.Count, ty.Conditions.Count); i++)
                {
                    var cx = tx.Conditions[i];
                    var cy = ty.Conditions[i];
                    Eq($"Cond[{i}].Pattern", cx.Pattern, cy.Pattern);
                    Eq($"Cond[{i}].PatternType", cx.PatternType, cy.PatternType);
                    Eq($"Cond[{i}].ConditionType", cx.ConditionType, cy.ConditionType);
                    Eq($"Cond[{i}].Param", cx.Param, cy.Param);
                    Eq($"Cond[{i}].Script", cx.Script, cy.Script);
                    Eq($"Cond[{i}].Language", cx.Language, cy.Language);
                    Eq($"Cond[{i}].Flags", cx.Flags, cy.Flags);
                    CompareExtras($"{w}.Cond[{i}].cmud", da.Get(tx)?.GetCondition(i), db.Get(ty)?.GetCondition(i), d, compareRows, compareIds);
                }
                break;
            case (Variable vx, Variable vy):
                Eq("Value", vx.Value, vy.Value);
                Eq("Type", vx.Type, vy.Type);
                Eq("DefaultValue", vx.DefaultValue, vy.DefaultValue);
                Eq("UseDefault", vx.UseDefault, vy.UseDefault);
                break;
            case (Alarm ax, Alarm ay):
                Eq("TimeSpec", ax.TimeSpec, ay.TimeSpec);
                Eq("Temporary", ax.Temporary, ay.Temporary);
                break;
            case (Button bx, Button by):
                Eq("Caption", bx.Caption, by.Caption);
                Eq("OffCaption", bx.OffCaption, by.OffCaption);
                Eq("OffScript", bx.OffScript, by.OffScript);
                Eq("IsToggle", bx.IsToggle, by.IsToggle);
                break;
            case (EventHandler ex, EventHandler ey):
                Eq("Parameters", string.Join(",", ex.Parameters), string.Join(",", ey.Parameters));
                break;
            case (PathSetting px, PathSetting py):
                Eq("Speedwalk", px.Speedwalk, py.Speedwalk);
                break;
            case (Gauge gx, Gauge gy):
                Eq("Caption", gx.Caption, gy.Caption);
                Eq("ValueExpression", gx.ValueExpression, gy.ValueExpression);
                Eq("MaxExpression", gx.MaxExpression, gy.MaxExpression);
                Eq("Color", gx.Color, gy.Color);
                break;
            case (StatusBarItem stx, StatusBarItem sty):
                Eq("Expression", stx.Expression, sty.Expression);
                break;
        }
    }
}
