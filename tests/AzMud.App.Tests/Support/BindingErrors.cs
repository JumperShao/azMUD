using Avalonia.Logging;

namespace AzMud.App.Tests.Support;

/// <summary>Collects Avalonia's binding and property warnings while it is installed (dispose to restore the previous sink).</summary>
public sealed class BindingErrors : ILogSink, IDisposable
{
    private readonly ILogSink? _previous = Logger.Sink;

    public BindingErrors() => Logger.Sink = this;

    public List<string> Errors { get; } = [];

    public bool IsEnabled(LogEventLevel level, string area) =>
        level >= LogEventLevel.Warning && area is LogArea.Binding or LogArea.Property;

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
        Log(level, area, source, messageTemplate, []);

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
    {
        if (IsEnabled(level, area))
            lock (Errors) Errors.Add($"[{area}] {messageTemplate} ({string.Join(", ", propertyValues)}) on {source}");
    }

    public void Dispose() => Logger.Sink = _previous;
}
