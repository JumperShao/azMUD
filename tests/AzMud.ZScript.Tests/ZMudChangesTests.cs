using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>
/// Places where cMUD changed zMUD's behaviour (help, "Changes for zMUD users", KB 2622) and azMUD follows cMUD
/// (docs/reference/zmud-to-cmud-changes.md).
/// </summary>
public sealed class ZMudChangesTests : ScriptTestBase
{
    [Fact]
    public void Gag_in_OnInput_only_hides_the_echo()
    {
        // KB 2739: "The #GAG command now simply prevents the command from being echoed to the screen. To clear the text
        // being sent to the MUD, use the new #NOINPUT command."
        Run("#ONINPUT {^tell } {#GAG}");
        Input("tell bob secret");
        Assert.Equal(["tell bob secret"], Host.Sent);
        Assert.Equal(["tell bob secret"], Host.EchoGagged);
    }

    [Fact]
    public void NoInput_stops_the_command()
    {
        // #NOINPUT help: #ONINPUT {^target (%w)} {#VAR target %1;#NOINPUT} "prevent[s] any command from being sent".
        Run("#ONINPUT {^target (%w)} {#VAR target %1;#NOINPUT}");
        Input("target orc");
        Assert.Equal("orc", Var("target"));
        Assert.Empty(Host.Sent);
        Assert.Empty(Host.EchoGagged);
    }

    [Fact]
    public void ZMudCompat_preference_turns_on_zmud_operators_per_profile()
    {
        // cMUD (KB 2625): | is the string-list separator, only || && OR AND are operators. The zMUDCompat preference
        // (%pref ID list) restores zMUD's single | and &.
        Assert.Equal("a|b", EvalText("a|b"));
        Assert.Equal("0", EvalText("%pref(zMUDCompat)"));
        Run("#CALL %pref(zMUDCompat,1)");
        Assert.True(ZScriptEngine.IsZMudCompatible(Profile));
        Assert.Equal("1", Profile.Options[ZScriptEngine.ZMudCompatOption]);
        Assert.Equal("1", EvalText("%pref(zMUDCompat)"));
        Assert.Equal("1", EvalText("1 | 0"));
        Assert.Equal("0", EvalText("1 & 0"));
        Run("#IF (1 & 0) {#SAY yes} {#SAY no}");
        Assert.Equal(["no"], Host.Echoes);

        // Back to cMUD: cached scripts are parsed again.
        Run("#CALL %pref(zMUDCompat,0)");
        Assert.False(ZScriptEngine.IsZMudCompatible(Profile));
        Assert.Equal("a|b", EvalText("a|b"));
    }

    [Fact]
    public void Converted_immediate_expansion_runs_as_cmud_describes()
    {
        // KB 2623: zMUD "#ALIAS @spell {cast <@spell>}"; the importer's zMUD-source mode writes
        // "$spell = @spell;#ALIAS @spell {cast $spell}", which cMUD (and azMUD) substitute into the new alias.
        Run("spell = heal;$spell = @spell;#ALIAS @spell {cast $spell}");
        Assert.Equal("cast heal", Profile.FindAlias("heal")?.Script);
    }

    [Fact]
    public void ZMudCompat_is_read_from_the_profile()
    {
        Profile.Options[ZScriptEngine.ZMudCompatOption] = "true";
        Assert.Equal("1", EvalText("0 | 1"));
        Profile.Options.Remove(ZScriptEngine.ZMudCompatOption);
        Assert.Equal("0|1", EvalText("0|1"));
    }
}

/// <summary>
/// cMUD never processes MUD text in the middle of a running script (help, "#PRIORITY command", KB 2627). A script that
/// yields to keep the UI responsive holds the host's incoming data until it ends or really waits ("Threads", KB 2892:
/// "The commands that will cause a thread to suspend itself are: #WAIT, #WAITFOR, #WAITTHREAD, #WAITSIGNAL").
/// </summary>
public sealed class IncomingHoldTests : ScriptTestBase
{
    public IncomingHoldTests() : base(new ZScriptOptions { Random = new Random(42), YieldInterval = TimeSpan.Zero }) { }

    /// <summary>Runs the zero-delay continuations (the test host runs the time slices one after another).</summary>
    private void RunPending() => Host.Drain();

    [Fact]
    public void A_yielding_script_holds_incoming_data_until_it_ends()
    {
        Engine.Execute("#LOOP 500 {#ADD n 1}", new AzMud.Core.Scripting.ScriptContext());
        Assert.Equal(1, Engine.PendingScripts);
        Assert.Equal(1, Host.Holds);
        RunPending();
        Assert.Equal("500", Var("n"));
        Assert.Equal(0, Host.Holds);
        // One hold for the whole run, however many time slices it took.
        Assert.Equal(1, Host.TotalHolds);
        Assert.Equal(1, Host.MaxHolds);
    }

    [Fact]
    public void A_real_wait_releases_the_hold()
    {
        Engine.Execute("#LOOP 200 {#ADD n 1};#WAIT 1000;#LOOP 200 {#ADD m 1}", new AzMud.Core.Scripting.ScriptContext());
        Assert.Equal(1, Host.Holds);
        RunPending(); // runs to the #WAIT
        Assert.Equal("200", Var("n"));
        Assert.Equal(0, Host.Holds); // waiting: MUD text may be processed
        Assert.Equal(1, Host.TotalHolds);
        Host.AdvanceMs(1000); // the rest runs (and yields, holding again)
        Assert.Equal("200", Var("m"));
        Assert.Equal(0, Host.Holds);
        Assert.Equal(2, Host.TotalHolds);
    }

    [Fact]
    public void WaitFor_releases_the_hold()
    {
        Engine.Execute("#LOOP 200 {#ADD n 1};#WAITFOR {^Password:} 5000 {got = 1}", new AzMud.Core.Scripting.ScriptContext());
        RunPending();
        Assert.Equal(0, Host.Holds);
        Host.ReceiveLine("Password:");
        Assert.Equal("1", Var("got"));
    }

    [Fact]
    public void Abort_releases_the_hold()
    {
        Engine.Execute("#LOOP 100000 {#ADD n 1}", new AzMud.Core.Scripting.ScriptContext());
        Assert.Equal(1, Host.Holds);
        Engine.Abort(); // ESC
        RunPending();
        Assert.NotEqual("100000", Var("n"));
        Assert.Equal(0, Engine.PendingScripts);
        Assert.Equal(0, Host.Holds);
    }

    [Fact]
    public void Short_scripts_and_functions_never_hold()
    {
        Run("#FUNCTION count() {#LOOP 500 {#ADD k 1};#RETURN @k}");
        Assert.Equal("500", EvalText("@count()"));
        Assert.Equal(0, Host.MaxHolds);
        Run("#VAR x 1");
        Assert.Equal(0, Host.MaxHolds);
    }
}
