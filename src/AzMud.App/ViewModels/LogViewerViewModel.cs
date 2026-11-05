using AzMud.App.Output;
using AzMud.Client.Ansi;
using AzMud.Client.Logging;
using AzMud.Core.Text;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// File › View Log…: a session log shown with its colours, read-only (cMUD opens an ANSI log in colour in its editor).
/// Text and ANSI logs (<c>.log</c>, <c>.txt</c>, <c>.ans</c>) and HTML logs (<c>.htm</c>, <c>.html</c>) are read by
/// <see cref="LogReader"/>; the lines go into an output buffer shown like the session output, with Find.
/// </summary>
public sealed partial class LogViewerViewModel : ViewModelBase
{
    public LogViewerViewModel(string path, IReadOnlyList<StyledLine> lines, DisplaySettings display, Action<Uri>? openUri = null)
    {
        Path = path;
        Display = display;
        Output = new OutputBuffer(Math.Max(1000, lines.Count + 1));
        Output.AppendRange(lines);
        Find = new FindViewModel(Output);
        _openUri = openUri;
        var format = LogReader.Detect(path, "") == LogFormat.Html ? "HTML" : lines.Any(l => l.Runs.Any(r => !r.Style.Equals(TextStyle.Default))) ? "ANSI" : "text";
        Summary = $"{lines.Count:N0} lines · {format} log · {path}";
    }

    private readonly Action<Uri>? _openUri;

    /// <summary>The log file.</summary>
    public string Path { get; }

    public string Title => $"{System.IO.Path.GetFileName(Path)} — Log";

    /// <summary>The number of lines, the format and the path (under the log).</summary>
    public string Summary { get; }

    /// <summary>The log's lines.</summary>
    public OutputBuffer Output { get; }

    public FindViewModel Find { get; }

    /// <summary>The fonts it is shown with (the app's output font).</summary>
    public DisplaySettings Display { get; }

    /// <summary>Reads <paramref name="path"/> in the background (ANSI colours in the session's palette, when given).</summary>
    public static async Task<LogViewerViewModel> LoadAsync(string path, DisplaySettings display, AnsiParserOptions? ansi = null, Action<Uri>? openUri = null)
    {
        var lines = await Task.Run(() => LogReader.ReadFile(path, ansi));
        return new LogViewerViewModel(path, lines, display, openUri);
    }

    /// <summary>A link in the log was clicked: web addresses open in the browser (the log's commands are not sent anywhere).</summary>
    [RelayCommand]
    private void OpenLink(string? link)
    {
        if (link is null) return;
        var url = link.StartsWith("mxp:", StringComparison.OrdinalIgnoreCase) ? AzMud.Client.Mxp.MxpLink.Parse(link).Url : link;
        if (url is not null && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto") _openUri?.Invoke(uri);
    }
}
