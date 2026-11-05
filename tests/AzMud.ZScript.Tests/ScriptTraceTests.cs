using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>
/// The engine's messages for the script debugger (cMUD's thread start, end and resume, and compiles), the command and
/// function tables the editor completes from, and path recording for Tools › Record Path.
/// </summary>
public sealed class ScriptTraceTests : ScriptTestBase
{
    private readonly List<ScriptTrace> _traces = [];

    public ScriptTraceTests() => Engine.Trace += _traces.Add;

    private IEnumerable<string> Texts(ScriptTraceKind kind) => _traces.Where(t => t.Kind == kind).Select(t => t.Text);

    [Fact]
    public void A_script_run_is_a_thread_start_and_end_with_its_setting()
    {
        Run("#trigger {^hello} {wave}");
        _traces.Clear();
        Host.ReceiveLine("hello");
        var trigger = Profile.All<Trigger>().Single();
        Assert.Contains(_traces, t => t.Kind == ScriptTraceKind.ThreadStart && t.Text == "trigger \"^hello\" started" && ReferenceEquals(t.Source, trigger));
        Assert.Contains(_traces, t => t.Kind == ScriptTraceKind.ThreadEnd && t.Text == "trigger \"^hello\" ended" && ReferenceEquals(t.Source, trigger));
    }

    [Fact]
    public void The_command_line_is_a_script_of_its_own()
    {
        Run("#alias hello {wave}");
        _traces.Clear();
        Input("hello");
        Assert.Contains("command line started", Texts(ScriptTraceKind.ThreadStart));
        Assert.Contains("command line ended", Texts(ScriptTraceKind.ThreadEnd));
    }

    [Fact]
    public void A_wait_ends_the_thread_for_now_and_resumes_it()
    {
        Run("#trigger {^ping} {pong1;#wait 100;pong2}");
        _traces.Clear();
        Host.ReceiveLine("ping");
        Assert.Contains(Texts(ScriptTraceKind.ThreadStart), t => t.StartsWith("trigger \"^ping\" started", StringComparison.Ordinal));
        Assert.Contains(Texts(ScriptTraceKind.ThreadEnd), t => t.EndsWith("(trigger \"^ping\") waiting", StringComparison.Ordinal));
        Assert.DoesNotContain(Texts(ScriptTraceKind.ThreadResume), _ => true);
        Host.AdvanceMs(100);
        Assert.Contains(Texts(ScriptTraceKind.ThreadResume), t => t.EndsWith("(trigger \"^ping\") resumed", StringComparison.Ordinal));
        Assert.Equal(["pong1", "pong2"], Host.Sent);
        // The script's own end comes after the resume.
        Assert.Equal(ScriptTraceKind.ThreadEnd, _traces[^1].Kind);
    }

    [Fact]
    public void Named_threads_start_end_and_are_suspended_and_resumed()
    {
        Run("#THREAD worker {#wait 1000;#say done}");
        Host.Drain();
        Assert.Contains(Texts(ScriptTraceKind.ThreadStart), t => t.Contains("\"worker\" started", StringComparison.Ordinal));
        Run("#SUSPEND worker");
        Assert.Contains(Texts(ScriptTraceKind.ThreadEnd), t => t.Contains("\"worker\" suspended", StringComparison.Ordinal));
        Run("#RESUME worker");
        Assert.Contains(Texts(ScriptTraceKind.ThreadResume), t => t.Contains("\"worker\" resumed", StringComparison.Ordinal));
        Host.AdvanceMs(1000);
        Assert.Contains(Texts(ScriptTraceKind.ThreadEnd), t => t.Contains("\"worker\" ended", StringComparison.Ordinal));
    }

    [Fact]
    public void A_script_is_compiled_once()
    {
        Run("#say compile me");
        Run("#say compile me");
        Assert.Single(Texts(ScriptTraceKind.Compile), t => t.Contains("#say compile me", StringComparison.Ordinal));
    }

    [Fact]
    public void A_failing_handler_does_not_break_the_script()
    {
        Engine.Trace += _ => throw new InvalidOperationException("debugger broke");
        Run("#say still runs");
        Assert.Equal(["still runs"], Host.Echoes);
    }

    [Fact]
    public void The_tables_complete_commands_and_functions()
    {
        Assert.Contains(ZScriptEngine.AllCommands, c => c.Name == "ALIAS" && c.MinAbbrev == "AL");
        Assert.Equal("ALIAS", ZScriptEngine.ResolveCommand("al")?.Name);
        Assert.NotNull(ZScriptEngine.FindFunction("len"));
        Assert.Contains("selword", ZScriptEngine.PredefinedVariableNames);
    }

    [Fact]
    public void Path_recording_records_the_directions_walked()
    {
        Assert.False(Engine.IsRecordingPath);
        Engine.StartPathRecording();
        Input("n");
        Input("e");
        Input("e");
        Assert.True(Engine.IsRecordingPath);
        Assert.Equal("n2e", Engine.RecordedPath);
        Engine.StopPathRecording();
        Assert.False(Engine.IsRecordingPath);
        Assert.Equal("", Engine.RecordedPath);
    }
}
