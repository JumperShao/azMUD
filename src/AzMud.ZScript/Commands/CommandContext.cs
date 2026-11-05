using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Commands;

/// <summary>
/// One command invocation: access to its arguments (pre-processed per parameter kind), the engine, the host
/// and the running script.
/// </summary>
public sealed class CommandContext
{
    internal CommandContext(ZScriptEngine engine, ExecutionFrame frame, CommandStatement statement)
    {
        Engine = engine;
        Frame = frame;
        Statement = statement;
    }

    public ZScriptEngine Engine { get; }

    internal ExecutionFrame Frame { get; }

    public CommandStatement Statement { get; }

    public IClientHost Host => Engine.Host ?? throw new InvalidOperationException("The engine is not initialized.");

    public Profile Profile => Engine.Profile;

    /// <summary>The host's user interface, or null (tests, headless sessions: commands fall back to host events).</summary>
    public IClientUi? Ui => Engine.Host?.Ui;

    public IReadOnlyList<Arg> Args => Statement.Args;

    public int Count => Statement.Args.Count;

    /// <summary>The script context (parameters, named parameters, triggering line).</summary>
    public ScriptContext Script => Frame.Context;

    /// <summary>The line that fired the trigger running this command, if any.</summary>
    public LineContext? Line => Frame.Line;

    internal Evaluator Ev => Engine.Evaluator;

    internal Interpreter Interp => Engine.Interpreter;

    public bool Has(int i) => i < Args.Count;

    /// <summary>True if argument <paramref name="i"/> exists and is not an empty <c>""</c> / <c>{}</c>.</summary>
    public bool HasValue(int i) => i < Args.Count && (Args[i].Form is ArgForm.Bare or ArgForm.Paren ? Args[i].Raw.Length > 0 : Args[i].Content.Length > 0);

    /// <summary>Argument expanded as text (String kinds).</summary>
    public string Text(int i) => i < Args.Count ? Ev.ArgText(Args[i], Frame) : "";

    /// <summary>Argument expanded as text, keeping the type of a single reference (lists, records).</summary>
    public ZValue TextValue(int i) => i < Args.Count ? Ev.ArgValue(Args[i], Frame) : ZValue.Null;

    /// <summary>Argument evaluated as an expression (Expression kinds).</summary>
    public ZValue Expr(int i) => i < Args.Count ? Ev.ArgExpr(Args[i], Frame) : ZValue.Null;

    /// <summary>Argument evaluated by its declared kind.</summary>
    public ZValue Value(int i) => i < Args.Count ? Ev.ArgByKind(Args[i], Frame) : ZValue.Null;

    public long Int(int i, long fallback = 0) => HasValue(i) ? Expr(i).AsInteger() : fallback;

    public bool Bool(int i) => i < Args.Count && Ev.ArgBool(Args[i], Frame);

    /// <summary>Argument text as written (content of braces/quotes), unexpanded.</summary>
    public string Raw(int i) => i < Args.Count ? Evaluator.ArgRaw(Args[i]) : "";

    /// <summary>
    /// Script text to store in a setting (CommandStore kind): the creating script's <c>%1..%99</c> and defined
    /// <c>$locals</c> are substituted (docs/reference/zscript-language.md §4).
    /// </summary>
    public string Stored(int i) => i < Args.Count ? Engine.SubstituteStored(Raw(i), Frame) : "";

    /// <summary>Expands arbitrary text (as a String argument) in the running script's scope (locals, loop variables, parameters).</summary>
    public string RenderText(string text) => Ev.Render(Engine.GetTemplate(text), Frame);

    /// <summary>Expanded text of all arguments from <paramref name="start"/> on, joined with spaces.</summary>
    public string TextFrom(int start) => string.Join(' ', Enumerable.Range(start, Math.Max(0, Count - start)).Select(Text));

    /// <summary>Argument <paramref name="i"/> parsed as a script block.</summary>
    public ScriptBlock Block(int i) => i < Args.Count ? Args[i].Block : ScriptBlock.Empty;

    /// <summary>Runs argument <paramref name="i"/> as a nested block (#ABORT inside stops only that block).</summary>
    public ValueTask<Flow> RunBlockAsync(int i) =>
        i < Args.Count ? Interp.RunNestedAsync(Args[i].Block, Frame) : new ValueTask<Flow>(Flow.Normal);

    public ValueTask<Flow> RunAsync(ScriptBlock block) => Interp.RunNestedAsync(block, Frame);

    /// <summary>
    /// Runs a loop body. #ABORT in it comes back as <see cref="Flow.Abort"/>, which ends the loop: cMUD's #ABORT "aborts
    /// the current block, such as the current #IF or #LOOP block" (in an #IF inside the body it ends only that #IF).
    /// </summary>
    public ValueTask<Flow> RunLoopBodyAsync(ScriptBlock block) => Interp.RunBlockAsync(block, Frame);

    /// <summary>Evaluates an expression argument as a condition.</summary>
    public bool Condition(Arg a) => Ev.ArgBool(a, Frame);

    public void Echo(string text) => Engine.EchoText(text, Frame);

    public void Error(string message) => Engine.Host?.Error($"#{Statement.Command.Name}: {message}");

    public void Warn(string message) => Engine.WarnOnce($"{Statement.Command.Name}:{message}", $"#{Statement.Command.Name}: {message}");
}
