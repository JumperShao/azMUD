using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AzMud.App.Claude;

/// <summary>
/// Whether the Claude Code CLI is installed (<see cref="IsAvailable"/>, which shows or hides Ask Claude in the package
/// editor) and how to run it (<see cref="Runner"/>). The path is looked up once (<see cref="ClaudeLocator"/>), off the
/// UI thread, and cached; <see cref="Refresh"/> checks again when the package editor opens: cheaply (the cached file
/// still there) when it was found, else the whole search, at most once per <see cref="RecheckInterval"/>.
/// </summary>
public sealed partial class ClaudeIntegration : ObservableObject
{
    private readonly IClaudeEnvironment _environment;
    private readonly Func<string, IClaudeRunner> _runnerFactory;
    private readonly TimeProvider _time;
    private DateTimeOffset _lastSearch = DateTimeOffset.MinValue;
    private Task? _pending;
    private bool _fixedPath;

    /// <summary>How often a full search runs again after <c>claude</c> was not found.</summary>
    public static readonly TimeSpan RecheckInterval = TimeSpan.FromSeconds(30);

    public ClaudeIntegration(IClaudeEnvironment environment, Func<string, IClaudeRunner>? runnerFactory = null, TimeProvider? time = null)
    {
        _environment = environment;
        _runnerFactory = runnerFactory ?? (path => new ClaudeProcessRunner(path));
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Never available (tests, and the app until the first search finished).</summary>
    public static ClaudeIntegration Disabled { get; } = new(new NoClaudeEnvironment());

    /// <summary>Available at once with <paramref name="runner"/> (tests).</summary>
    public static ClaudeIntegration WithRunner(IClaudeRunner runner, string path = "/usr/local/bin/claude")
    {
        var claude = new ClaudeIntegration(new NoClaudeEnvironment(), _ => runner);
        claude.SetPath(path);
        claude._fixedPath = true; // never searched again
        return claude;
    }

    /// <summary>The real one: searches in the background straight away.</summary>
    public static ClaudeIntegration CreateDefault()
    {
        var claude = new ClaudeIntegration(SystemClaudeEnvironment.Instance);
        claude.Refresh();
        return claude;
    }

    /// <summary><c>claude</c> was found: the package editor shows Ask Claude.</summary>
    [ObservableProperty] public partial bool IsAvailable { get; private set; }

    /// <summary>Where <c>claude</c> is, or null.</summary>
    [ObservableProperty] public partial string? ExecutablePath { get; private set; }

    /// <summary>Runs Claude (the path found); null when it is not available.</summary>
    public IClaudeRunner? Runner => ExecutablePath is { } path ? _runnerFactory(path) : null;

    /// <summary>
    /// Checks again in the background (the package editor opened): <see cref="IsAvailable"/> follows on the UI thread.
    /// Returns the check (tests await it).
    /// </summary>
    public Task Refresh()
    {
        if (_fixedPath) return Task.CompletedTask;
        if (_pending is { IsCompleted: false } running) return running;
        var cached = ExecutablePath;
        var now = _time.GetUtcNow();
        if (cached is null && now - _lastSearch < RecheckInterval) return Task.CompletedTask;
        _pending = Task.Run(() =>
        {
            string? found;
            if (cached is not null && _environment.IsExecutable(cached)) found = cached;
            else
            {
                _lastSearch = _time.GetUtcNow();
                found = ClaudeLocator.Locate(_environment);
            }
            if (found == cached) return;
            if (Dispatcher.UIThread.CheckAccess()) SetPath(found);
            else Dispatcher.UIThread.Post(() => SetPath(found));
        });
        return _pending;
    }

    private void SetPath(string? path)
    {
        ExecutablePath = path;
        IsAvailable = path is not null;
    }

    private sealed class NoClaudeEnvironment : IClaudeEnvironment
    {
        public bool IsWindows => OperatingSystem.IsWindows();
        public string? GetVariable(string name) => null;
        public string HomeDirectory => "/nonexistent";
        public bool IsExecutable(string path) => false;
        public string? Run(string file, IReadOnlyList<string> arguments, TimeSpan timeout) => null;
    }
}
