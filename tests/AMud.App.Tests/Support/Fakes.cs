using AMud.App.Services;
using AMud.App.Session;
using AMud.App.ViewModels;
using AMud.Core.Model;
using AMud.Core.Scripting;
using AMud.Core.Text;
using Avalonia.Threading;

namespace AMud.App.Tests.Support;

public sealed class MemoryProfileStore : IProfileStore
{
    public List<Profile> Saved { get; } = new();

    public IReadOnlyList<Profile> LoadAll() => [];

    public void Save(Profile profile) => Saved.Add(profile);

    public void Delete(Profile profile) { }
}

public sealed class MemoryPreferencesStore : IPreferencesStore
{
    public AppPreferences Current { get; set; } = new() { ShowSessionsOnStartup = false };

    public AppPreferences Load() => Current.Clone();

    public void Save(AppPreferences preferences) => Current = preferences.Clone();
}

public sealed class FakeWindowService : IWindowService, IScriptDialogService, IMapperDialogs
{
    /// <summary>Answers for the mapper's text prompts (label text, door name, zone name), in order; empty = cancel.</summary>
    public Queue<string?> TextAnswers { get; } = new();

    /// <summary>The mapper's text prompts: (title, caption, initial text).</summary>
    public List<(string Title, string Caption, string? Initial)> TextPrompts { get; } = new();

    /// <summary>Fills in the Zone Properties dialog before OK ("the user types").</summary>
    public Action<ZonePropertiesViewModel>? EditZoneDialog { get; set; }

    /// <summary>Fills in the Mapper Preferences dialog before OK.</summary>
    public Action<MapperPreferencesViewModel>? EditMapperPreferences { get; set; }

    public Task<string?> PromptTextAsync(string title, string caption, string? initial)
    {
        TextPrompts.Add((title, caption, initial));
        return Task.FromResult(TextAnswers.Count > 0 ? TextAnswers.Dequeue() : null);
    }

    public Task<bool> ShowZonePropertiesAsync(ZonePropertiesViewModel zone)
    {
        EditZoneDialog?.Invoke(zone);
        zone.OkCommand.Execute(null);
        return Task.FromResult(zone.Accepted);
    }

    public Task<bool> ShowMapperPreferencesAsync(MapperPreferencesViewModel preferences)
    {
        EditMapperPreferences?.Invoke(preferences);
        preferences.OkCommand.Execute(null);
        return Task.FromResult(preferences.Accepted);
    }

    /// <summary>Answers for script dialogs, in order (a string, a list of indexes, an int, or null = cancel).</summary>
    public Queue<object?> DialogAnswers { get; } = new();

    /// <summary>The dialogs scripts opened: (kind, caption, details).</summary>
    public List<(string Kind, string? Caption, string Details)> Dialogs { get; } = new();

    public List<Uri> OpenedUris { get; } = new();

    public List<string> SavePrompts { get; } = new();

    public Task<string?> PromptAsync(string caption, string? defaultValue, bool password)
    {
        Dialogs.Add(("prompt", caption, defaultValue ?? ""));
        return Task.FromResult(DialogAnswers.Count > 0 ? DialogAnswers.Dequeue() as string : null);
    }

    public Task<IReadOnlyList<int>?> PickAsync(string? caption, IReadOnlyList<PickItem> items, bool multiple)
    {
        Dialogs.Add(("pick", caption, string.Join("|", items.Select(i => i.Caption))));
        return Task.FromResult(DialogAnswers.Count > 0 ? DialogAnswers.Dequeue() as IReadOnlyList<int> : null);
    }

    public Task<int?> YesNoAsync(string question, IReadOnlyList<DialogButton> buttons)
    {
        Dialogs.Add(("yesno", question, string.Join("|", buttons.Select(b => b.Caption))));
        return Task.FromResult(DialogAnswers.Count > 0 ? DialogAnswers.Dequeue() as int? : null);
    }

    public string? PickResult { get; set; }
    public string? SaveResult { get; set; }
    public int MapperShown { get; private set; }
    public List<RoomPropertiesViewModel> RoomDialogs { get; } = new();

    /// <summary>What the room dialog does: apply the fields (true) or cancel.</summary>
    public bool AcceptRoomDialog { get; set; } = true;

    /// <summary>Fills in the room dialog before it is applied ("the user types").</summary>
    public Action<RoomPropertiesViewModel>? EditRoomDialog { get; set; }

    public Task<Profile?> ShowSessionsAsync() => Task.FromResult<Profile?>(null);
    public void ShowSettingsEditor(SettingsEditorViewModel editor) { }
    public void ShowMapper(MapperViewModel mapper) => MapperShown++;
    public Task ShowPreferencesAsync(PreferencesViewModel preferences) => Task.CompletedTask;
    public Task<string?> PickFileAsync(string title, IReadOnlyList<FileFilter> filters) => Task.FromResult(PickResult);

    public Task<string?> PickSaveFileAsync(string title, string suggestedName, IReadOnlyList<FileFilter> filters)
    {
        SavePrompts.Add(suggestedName);
        return Task.FromResult(SaveResult);
    }

    public Task<bool> ShowRoomPropertiesAsync(RoomPropertiesViewModel room)
    {
        RoomDialogs.Add(room);
        EditRoomDialog?.Invoke(room);
        return Task.FromResult(AcceptRoomDialog && room.Apply());
    }

    public Task ShowMessageAsync(string title, string message) => Task.CompletedTask;
    public void OpenUri(Uri uri) => OpenedUris.Add(uri);
    public void Quit() { }
}

/// <summary>An <see cref="IMudSession"/> whose events the test raises (from any thread).</summary>
public sealed class FakeMudSession(Profile profile) : IMudSession
{
    public Profile Profile { get; } = profile;
    public bool IsConnected { get; set; }
    public List<string> Submitted { get; } = new();

    public event EventHandler<StyledLine>? LineAdded;
    public event EventHandler<StyledLine?>? PromptUpdated;
    public event EventHandler? OutputCleared;
    public event EventHandler? Connected;
    public event EventHandler<string?>? Disconnected;
    public event EventHandler<bool>? EchoModeChanged;
    public event EventHandler<string>? StatusChanged;

    public void RaiseLine(string text) => LineAdded?.Invoke(this, new StyledLine(text));
    public void RaisePrompt(string? text) => PromptUpdated?.Invoke(this, text is null ? null : new StyledLine(text));
    public void RaiseCleared() => OutputCleared?.Invoke(this, EventArgs.Empty);
    public void RaiseConnected() => Connected?.Invoke(this, EventArgs.Empty);
    public void RaiseDisconnected(string? reason) => Disconnected?.Invoke(this, reason);
    public void RaiseEcho(bool password) => EchoModeChanged?.Invoke(this, password);
    public void RaiseStatus(string text) => StatusChanged?.Invoke(this, text);

    public void Connect(string host, int port) { }
    public void Disconnect() { }
    public void SubmitInput(string text) => Submitted.Add(text);
    public void RunScript(string code, ScriptLanguage language) { }
    public void SetWindowSize(int columns, int rows) { }
    public void NotifySettingsChanged(SettingItem? item = null) { }
    public void Dispose() { }
}

public sealed class FakeSessionFactory(Func<Profile, IMudSession> create) : ISessionFactory
{
    public IMudSession Create(Profile profile) => create(profile);
}

/// <summary>A temporary directory, deleted on dispose.</summary>
public sealed class TempDir : IDisposable
{
    public TempDir() => Directory.CreateDirectory(Path);

    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "amud-app-tests-" + Guid.NewGuid().ToString("N"));

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

public static class Ui
{
    /// <summary>Pumps the UI thread until <paramref name="condition"/> holds (fails after <paramref name="timeoutMs"/>).</summary>
    public static async Task WaitUntil(Func<bool> condition, int timeoutMs = 10_000, string? what = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) Assert.Fail($"Timed out waiting for {what ?? "condition"}.");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5);
        }
    }

    /// <summary>Runs all queued UI jobs (including Background ones).</summary>
    public static void Drain()
    {
        for (var i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();
    }

    public static MainWindowViewModel CreateMainViewModel(ISessionFactory factory, FakeWindowService? windows = null,
        MemoryPreferencesStore? preferences = null, MemoryProfileStore? store = null) =>
        new(new ProfileLibrary(store ?? new MemoryProfileStore()), factory, windows ?? new FakeWindowService(),
            new UnavailableImportService(), preferences ?? new MemoryPreferencesStore());
}
