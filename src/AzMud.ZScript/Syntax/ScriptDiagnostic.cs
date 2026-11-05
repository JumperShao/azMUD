namespace AzMud.ZScript.Syntax;

/// <summary>Severity of a <see cref="ScriptDiagnostic"/>.</summary>
public enum DiagnosticSeverity
{
    /// <summary>The script runs, but something looks wrong (e.g. an unknown function or command).</summary>
    Warning,
    /// <summary>A syntax error. The parser recovers and the rest of the script still runs.</summary>
    Error,
}

/// <summary>A syntax error or warning with its position in the script text.</summary>
/// <param name="Severity">Error or warning.</param>
/// <param name="Message">Human-readable description.</param>
/// <param name="Offset">0-based character offset in the script.</param>
/// <param name="Length">Length of the offending text (may be 0).</param>
/// <param name="Line">1-based line number.</param>
/// <param name="Column">1-based column number.</param>
public sealed record ScriptDiagnostic(DiagnosticSeverity Severity, string Message, int Offset, int Length, int Line, int Column)
{
    public override string ToString() => $"{(Severity == DiagnosticSeverity.Error ? "error" : "warning")} at line {Line}, column {Column}: {Message}";
}

/// <summary>Collects diagnostics for one parse, computing line/column positions from offsets.</summary>
internal sealed class DiagnosticBag
{
    private readonly string _text;
    private readonly List<ScriptDiagnostic> _items = new();

    public DiagnosticBag(string text) => _text = text;

    public IReadOnlyList<ScriptDiagnostic> Items => _items;

    public bool HasErrors => _items.Any(d => d.Severity == DiagnosticSeverity.Error);

    public void Error(int offset, int length, string message) => Add(DiagnosticSeverity.Error, offset, length, message);

    public void Warning(int offset, int length, string message) => Add(DiagnosticSeverity.Warning, offset, length, message);

    private void Add(DiagnosticSeverity severity, int offset, int length, string message)
    {
        offset = Math.Clamp(offset, 0, _text.Length);
        var (line, col) = Position(_text, offset);
        if (_items.Any(d => d.Offset == offset && d.Message == message)) return;
        _items.Add(new ScriptDiagnostic(severity, message, offset, Math.Max(0, length), line, col));
    }

    public static (int Line, int Column) Position(string text, int offset)
    {
        var line = 1;
        var lineStart = 0;
        for (var i = 0; i < offset && i < text.Length; i++)
        {
            if (text[i] != '\n') continue;
            line++;
            lineStart = i + 1;
        }
        return (line, offset - lineStart + 1);
    }
}

/// <summary>
/// Stops runaway nesting before it overflows the stack: a stack overflow cannot be caught in .NET and ends the whole
/// application, so the recursive parts of the parser, the evaluator and the interpreter check the remaining stack first.
/// </summary>
internal static class StackGuard
{
    public const string Message = "Script nesting too deep (recursive or very deeply nested script?)";

    /// <summary>Throws a <see cref="ZScriptRuntimeException"/> when the thread is close to the end of its stack.</summary>
    public static void Ensure()
    {
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new ZScriptRuntimeException(Message);
    }
}

/// <summary>Thrown for errors detected while running a script (reported to the host, aborting the script).</summary>
public sealed class ZScriptRuntimeException : Exception
{
    public ZScriptRuntimeException(string message) : base(message) { }

    /// <summary>The setting (alias, function...) whose script raised the error.</summary>
    public AzMud.Core.Model.SettingItem? Setting { get; internal set; }
}
