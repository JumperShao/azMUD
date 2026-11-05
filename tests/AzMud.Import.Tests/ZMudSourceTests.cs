using AzMud.Core.Model;
using AzMud.Import.Package;
using AzMud.Import.Text;

namespace AzMud.Import.Tests;

/// <summary>
/// The zMUD-source mode of the text importer: zMUD syntax is converted as the cMUD manual's "Changes for zMUD users"
/// (KB 2622) describes, and a Compatibility Report (KB 2786) lists the conversions and what may behave differently.
/// </summary>
public sealed class ZMudSourceTests
{
    private static SettingsImportResult Zmud(string text) => ZScriptTextReader.Read(text, "zmud.txt", "zMUD", zmudSource: true);

    private static T One<T>(SettingsImportResult r, Func<T, bool>? where = null) where T : SettingItem =>
        r.Profile.All<T>().Single(where ?? (_ => true));

    [Fact]
    public void Plain_cmud_imports_are_unchanged()
    {
        var r = ZScriptTextReader.Read("#ALIAS k {kill}\n#ALIAS atconnect {#echo hi}\n#FUNC half($x) {#RETURN ($x/2)}\n#IF (@a | @b) {x}");
        Assert.Null(r.CompatibilityReport);
        Assert.False(One<Alias>(r, a => a.Name == "k").AutoAppend);
        Assert.Contains(r.Profile.All<Alias>(), a => a.Name == "atconnect");
        Assert.Single(r.Profile.All<FunctionSetting>());
        Assert.DoesNotContain(r.Warnings, w => w.Code.StartsWith("zmud", StringComparison.Ordinal));
    }

    [Fact]
    public void Aliases_get_auto_append()
    {
        // KB 2681: "#alias k {kill}; k Zugg ... would send "kill Zugg" ... [Auto Append] is also enabled by default for any
        // aliases imported from a zMUD *.MUD file."
        var r = Zmud("#alias k {kill}");
        Assert.True(One<Alias>(r).AutoAppend);
        Assert.Contains(r.CompatibilityReport!.Converted, i => i.Message.Contains("Auto Append"));
    }

    [Fact]
    public void Special_aliases_become_events()
    {
        // KB 2736: "just changing your special "atconnect" alias to an "OnConnect" event is all you need to do".
        var r = Zmud("#ALIAS atconnect {#echo hi}\n#ALIAS atdisconnect {#echo bye}\n#ALIAS onroomenter {look}");
        Assert.Empty(r.Profile.All<Alias>());
        Assert.Equal(["onConnect", "onDisconnect", "onRoomEnter"], r.Profile.All<EventSetting>().Select(e => e.EventName));
        Assert.Equal("#echo hi", r.Profile.All<EventSetting>().First().Script);
        Assert.Contains(r.CompatibilityReport!.Converted, i => i.Setting == "alias \"atconnect\"" && i.Message.Contains("onConnect"));
    }

    [Fact]
    public void Func_is_zmuds_inline_function()
    {
        // KB 2994: the zMUD #FUNC is cMUD's #VARFUNC; cMUD's #FUNCTION is a script function.
        var r = Zmud("#FUNC half($x) {@x/2}\n#ALIAS mk {#FUNC dbl($x) {@x*2}}");
        Assert.Empty(r.Profile.All<FunctionSetting>());
        var v = One<Variable>(r);
        Assert.Equal("half", v.Name);
        Assert.Equal(VariableType.ExpandedString, v.Type);
        Assert.Equal("#VARFUNC dbl($x) {@x*2}", One<Alias>(r).Script);
    }

    [Fact]
    public void Class_specifiers_are_swapped()
    {
        // KB 2626: "zMUD: #VAR ./rootvar 123 / #VAR /currentvar 456 ... CMUD: #VAR /rootvar 123 / #VAR ./currentvar 456".
        var r = Zmud("#CLASS combat\n#VAR ./rootvar 123\n#VAR /currentvar 456\n#ALIAS setup {#VAR ./rootvar 1;#VAR /currentvar 2;#SAY @./rootvar}\n#CLASS 0");
        Assert.Same(r.Profile.Root, One<Variable>(r, v => v.Name == "rootvar").Parent);
        Assert.Equal("combat", One<Variable>(r, v => v.Name == "currentvar").Parent!.Name);
        Assert.Equal("#VAR /rootvar 1;#VAR ./currentvar 2;#SAY @/rootvar", One<Alias>(r).Script);
    }

    [Fact]
    public void Logical_operators_are_converted()
    {
        // KB 2625: cMUD's || && OR AND; a single | is the string-list separator.
        var r = Zmud("""
            #TRIGGER {^HP: (%d)} {#IF (%1 < 10 | @fleeing) {flee} {#IF (@a&@b) {x}}}
            #TRIGGER (@hp < 10 & @mana > 5) {cast heal}
            #ALIAS ok {#IF ((&Kind = "Weapon") & %ismember(@x, {a|b})) {yes};#VAR list {a|b}}
            """);
        var hp = One<Trigger>(r, t => t.Pattern.StartsWith("^HP"));
        Assert.Equal("#IF (%1 < 10 || @fleeing) {flee} {#IF (@a&&@b) {x}}", hp.Script);
        Assert.Equal("@hp < 10 && @mana > 5", One<Trigger>(r, t => t.TriggerType == TriggerConditionType.Expression).Pattern);
        Assert.Equal("#IF ((&Kind = \"Weapon\") && %ismember(@x, {a|b})) {yes};#VAR list {a|b}", One<Alias>(r).Script);
    }

    [Fact]
    public void Immediate_evaluation_and_expansion_are_converted()
    {
        // KB 2623: "#VAR hp [@maxhp/2]" is not supported (use (...)); "#ALIAS @spell {cast <@spell>}" becomes
        // "$spell = ...;#ALIAS $spell {cast $spell}".
        var r = Zmud("""
            #VAR half [@maxhp/2]
            #ALIAS a1 {#VAR hp [@maxhp/2]}
            #ALIAS a2 {#ALIAS @spell {cast <@spell>}}
            #ALIAS a3 {#ALIAS kk {kill <%1>}}
            #ALIAS a4 {say [@a+1]}
            """);
        Assert.Equal("(@maxhp/2)", One<Variable>(r).Value);
        Assert.Equal("#VAR hp (@maxhp/2)", One<Alias>(r, a => a.Name == "a1").Script);
        Assert.Equal("$spell = @spell;#ALIAS @spell {cast $spell}", One<Alias>(r, a => a.Name == "a2").Script);
        Assert.Equal("#ALIAS kk {kill %1}", One<Alias>(r, a => a.Name == "a3").Script);
        Assert.Equal("say [@a+1]", One<Alias>(r, a => a.Name == "a4").Script);
        Assert.Contains(r.CompatibilityReport!.Warnings, i => i.Setting == "alias \"a4\"" && i.Message.Contains("%eval"));
    }

    [Fact]
    public void Gag_in_an_input_trigger_becomes_noinput()
    {
        // KB 2739: zMUD's #GAG in #ONINPUT stopped the command; in cMUD that is #NOINPUT (#GAG only hides the echo).
        var r = Zmud("#ONINPUT {^quit$} {#GAG}\n#TRIGGER {spam} {#GAG}");
        Assert.Equal("#NOINPUT", One<Trigger>(r, t => t.Pattern == "^quit$").Script);
        Assert.Equal("#GAG", One<Trigger>(r, t => t.Pattern == "spam").Script);
    }

    [Fact]
    public void At_assignments_are_converted()
    {
        // KB 3003: "@VarName = 2592" does not compile in cMUD; "VarName = 2592" does.
        var r = Zmud("#ALIAS a {@VarName = 2592;#IF (@x == 1) {@y = @x}}");
        Assert.Equal("VarName = 2592;#IF (@x == 1) {y = @x}", One<Alias>(r).Script);
    }

    [Fact]
    public void Constructs_that_may_differ_are_reported()
    {
        var r = Zmud("""
            #ALIAS make {#ALIAS %1 {cast %1 %%1}}
            #ALIAS g {#GALIAS x {y}}
            #ALIAS m {#MENU {File|Exit}}
            #ALIAS t {#T+ newclass}
            #ALIAS each {#FORALL @list {%i}}
            #ALIAS p {#PRIORITY {#LOOP 10 {x}}}
            """);
        var report = r.CompatibilityReport!;
        Assert.Contains(report.Warnings, i => i.Setting == "alias \"make\"" && i.Message.Contains("%%1"));
        Assert.Contains(report.Warnings, i => i.Setting == "alias \"g\"" && i.Message.Contains("#GALIAS"));
        Assert.Contains(report.Warnings, i => i.Setting == "alias \"m\"" && i.Message.Contains("#CMD"));
        Assert.Contains(report.Warnings, i => i.Setting.Contains("newclass") && i.Message.Contains("#CLASS newclass 1"));
        Assert.Contains(report.Issues, i => i.Kind == CompatibilityIssueKind.Info && i.Setting == "alias \"each\"" && i.Message.Contains("#EXEC"));
        Assert.Contains(report.Issues, i => i.Kind == CompatibilityIssueKind.Info && i.Message.Contains("#PRIORITY"));
        // Every issue is also an import warning, with its line.
        Assert.Contains(r.Warnings, w => w.Code == ImportWarningCodes.ZMudCompatibility && w.Location == "line 1" && w.Message.Contains("%%1"));
        Assert.Contains(r.Warnings, w => w.Code == ImportWarningCodes.ZMudConverted);

        var text = report.ToText();
        Assert.StartsWith("Compatibility Report for zmud.txt", text);
        Assert.Contains("May behave differently", text);
        Assert.Contains("Converted", text);
        Assert.Contains("line 1: alias \"make\":", text);
        Assert.True(text.IndexOf("May behave differently", StringComparison.Ordinal) < text.IndexOf("Converted (", StringComparison.Ordinal));
    }

    [Fact]
    public void A_toggle_of_a_defined_class_is_not_reported()
    {
        var r = Zmud("#CLASS autolog\n#TRIGGER {Password:} {#PW;#T- autolog}\n#CLASS 0");
        Assert.DoesNotContain(r.CompatibilityReport!.Warnings, i => i.Setting.Contains("autolog"));
    }

    [Fact]
    public void SettingsImporter_reads_zmud_source_on_request()
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory("azmud-zmud-").FullName, "export.txt");
        File.WriteAllText(file, "#ALIAS k {kill}\n#ALIAS atconnect {#echo hi}\n");
        try
        {
            var plain = SettingsImporter.Import(file);
            Assert.Null(plain.CompatibilityReport);
            Assert.Equal(2, plain.Profile.All<Alias>().Count());

            var zmud = SettingsImporter.Import(file, new CmudImportOptions { ZMudSource = true });
            Assert.NotNull(zmud.CompatibilityReport);
            Assert.True(One<Alias>(zmud).AutoAppend);
            Assert.Equal("onConnect", One<EventSetting>(zmud).EventName);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        }
    }
}
