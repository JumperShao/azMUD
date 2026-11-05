using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// File › Import cMUD/zMUD Settings… with the zMUD-source conversion: offered for text exports (by default when the text
/// looks like zMUD's), and the Compatibility Report shown in a window to copy or save.
/// </summary>
public class ImportUiTests
{
    private const string ZMud = "#ALIAS atconnect {#echo hi}\n#ALIAS heal {#VAR hp [@maxhp/2]}\n#ALIAS k {kill}\n";

    private sealed class Shell : IDisposable
    {
        public Shell()
        {
            ViewModel = new MainWindowViewModel(new ProfileLibrary(new MemoryProfileStore()), new FakeSessionFactory(p => new FakeMudSession(p)),
                Windows, new CmudImportService(_ => Dir.Path), new MemoryPreferencesStore())
            {
                Layouts = new AzMud.App.Docking.MemoryLayoutStore(),
            };
        }

        public TempDir Dir { get; } = new();
        public FakeWindowService Windows { get; } = new();
        public MainWindowViewModel ViewModel { get; }

        public string Write(string name, string text)
        {
            var path = Dir.File(name);
            File.WriteAllText(path, text);
            return path;
        }

        public void Dispose()
        {
            ViewModel.Dispose();
            Dir.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task A_zMUD_export_is_converted_and_its_report_shown()
    {
        using var s = new Shell();
        var path = s.Write("mygame.txt", ZMud);
        s.Windows.DialogAnswers.Enqueue(0); // Convert from zMUD
        var outcome = await s.ViewModel.ImportSettingsFileAsync(path);
        Assert.NotNull(outcome);

        var (kind, question, buttons) = s.Windows.Dialogs.Single();
        Assert.Equal("yesno", kind);
        Assert.Contains("looks like a zMUD settings export", question);
        Assert.Equal("Convert from zMUD|Import as cMUD|Cancel", buttons);

        var profile = s.ViewModel.Library.Profiles.Single(p => p.Name == "mygame");
        Assert.Contains(profile.All<EventSetting>(), e => e.EventName == "onConnect");
        Assert.True(profile.All<Alias>().Single(a => a.Name == "k").AutoAppend);
        Assert.Contains("converted from zMUD", outcome.Summary);

        var report = s.Windows.Reports.Single();
        Assert.Equal("Compatibility Report — mygame.txt", report.Title);
        Assert.Equal(outcome.Report!.ToText(), report.Text);
        Assert.Contains("onConnect", report.Text);
        Assert.Equal("mygame-compatibility.txt", report.SuggestedFileName);

        // Copy and Save.
        string? clip = null;
        report.SetClipboard = t => clip = t;
        report.CopyCommand.Execute(null);
        Assert.Equal(report.Text, clip);
        var saved = s.Dir.File("report.txt");
        report.PickSaveFile = (_, _, _) => Task.FromResult<string?>(saved);
        await report.SaveCommand.ExecuteAsync(null);
        Assert.Equal(report.Text, await File.ReadAllTextAsync(saved));
        Assert.Equal(saved, report.SavedPath);
    }

    [AvaloniaFact]
    public async Task Importing_as_cMUD_keeps_the_text_and_shows_no_report()
    {
        using var s = new Shell();
        var path = s.Write("plain.txt", ZMud);
        s.Windows.DialogAnswers.Enqueue(1); // Import as cMUD
        var outcome = await s.ViewModel.ImportSettingsFileAsync(path);
        Assert.Null(outcome!.Report);
        Assert.Empty(s.Windows.Reports);
        var profile = s.ViewModel.Library.Profiles.Single(p => p.Name == "plain");
        Assert.Contains(profile.All<Alias>(), a => a.Name == "atconnect");
    }

    [AvaloniaFact]
    public async Task Cancel_imports_nothing()
    {
        using var s = new Shell();
        var path = s.Write("cancel.txt", ZMud);
        s.Windows.DialogAnswers.Enqueue(2);
        Assert.Null(await s.ViewModel.ImportSettingsFileAsync(path));
        Assert.DoesNotContain(s.ViewModel.Library.Profiles, p => p.Name == "cancel");
    }

    [AvaloniaFact]
    public async Task A_cMUD_export_defaults_to_cMUD_and_other_formats_are_not_asked()
    {
        using var s = new Shell();
        var path = s.Write("cmud.txt", "#ALIAS k {kill %1}\n#TRIGGER {^You are hungry} {eat bread}\n");
        s.Windows.DialogAnswers.Enqueue(1);
        await s.ViewModel.ImportSettingsFileAsync(path);
        var (_, question, _) = s.Windows.Dialogs.Single();
        Assert.Contains("If it was written for zMUD", question);

        // A converted file whose report has entries always shows it; an XML export never asks.
        s.Windows.Dialogs.Clear();
        var xml = s.Write("export.xml", "<cmud><alias name=\"k2\"><value>kill</value></alias></cmud>");
        await s.ViewModel.ImportSettingsFileAsync(xml);
        Assert.Empty(s.Windows.Dialogs);
        Assert.Empty(s.Windows.Reports);
    }

    [AvaloniaFact]
    public void The_report_window_renders_without_binding_errors()
    {
        using var errors = new BindingErrors();
        var report = new ReportViewModel("Compatibility Report — x.txt", "Compatibility Report for x.txt\n\nConverted\n  alias \"k\": Auto Append turned on.", "x-compatibility.txt");
        var window = new ReportWindow { DataContext = report };
        var closed = false;
        report.CloseRequested += (_, _) =>
        {
            closed = true;
            window.Close();
        };
        window.Show();
        Ui.Drain();
        Assert.Equal(report.Text, window.FindControl<TextBox>("ReportText")!.Text);
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "compatibility-report.png");
        report.CloseCommand.Execute(null);
        Assert.True(closed);
        Assert.Empty(errors.Errors);
    }
}
