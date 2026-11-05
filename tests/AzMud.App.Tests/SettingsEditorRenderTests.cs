using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Logging;
using Avalonia.Media.Imaging;
using Avalonia.Styling;

namespace AzMud.App.Tests;

/// <summary>
/// Headless renders of the package editor (an alias, a trigger on the Pattern wizard, the Script wizard) in the dark and
/// light themes, written to <c>$AZMUD_TEST_SHOTS/editor-shots</c> (or <c>&lt;temp&gt;/azmud-editor-shots</c>) for a visual
/// comparison with cMUD's Package Editor. Each render also checks that nothing logged a binding error.
/// </summary>
public class SettingsEditorRenderTests
{
    internal static string ShotDir => Environment.GetEnvironmentVariable("AZMUD_TEST_SHOTS") is { Length: > 0 } d
        ? Path.Combine(d, "editor-shots")
        : Path.Combine(Path.GetTempPath(), "azmud-editor-shots");

    internal static string Save(WriteableBitmap frame, string name, string? subfolder = null)
    {
        var dir = subfolder is null ? ShotDir : Path.Combine(ShotDir, subfolder);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        frame.Save(path, PngBitmapEncoderOptions.Default);
        return path;
    }

    /// <summary>A profile like the one in cMUD's Package Editor screenshot (sample.mud: aliases, class folders).</summary>
    internal static Profile SampleProfile()
    {
        var profile = new Profile { Name = "sample.mud" };
        var sample = profile.Root.Add(new ClassFolder { Name = "Sample" });
        foreach (var (name, enabled) in new[] { ("autofollow", false), ("autog", true), ("autojoin", true), ("Autolog", false), ("autoloot", false), ("endjoin", false), ("just", false) })
            sample.Add(new ClassFolder { Name = name, Enabled = enabled }).Add(new Alias { Name = name[..2] + "x", Script = "say " + name });
        var system = sample.Add(new ClassFolder { Name = "System" });
        system.Add(new Variable { Name = "food", Value = "bread" });
        system.Add(new Variable { Name = "bag", Value = "backpack" });
        system.Add(new Variable { Name = "friends", Type = VariableType.StringList, Value = "Zugg|Bob|Alice" });
        var tick = sample.Add(new ClassFolder { Name = "tick" });
        tick.Add(new Alarm { TimeSpec = "*60", Script = "#echo tick" });
        foreach (var name in new[] { "atconnect", "bb", "bf", "br", "by", "db", "debname", "dj", "door", "ds" })
            sample.Add(new Alias { Name = name, Script = $"#echo {name}" });
        var eb = sample.Add(new Alias
        {
            Name = "eb",
            Priority = 520,
            Parameters = { "$container" },
            Comment = "Eat bread from a bag (the cMUD sample).",
            Script = "#local $bag\n#if (%null($container))\n  {$bag = @bag}\n  {$bag = $container}\nget @food $bag\neat @food",
        });
        sample.Add(new Trigger { Pattern = "You get (%d) coins", Script = "#color yellow\n#var gold %1" });
        sample.Add(new Macro { Key = "F5", Script = "look" });
        sample.Add(new EventSetting { EventName = "onConnect", Script = "#echo connected" });
        _ = eb;
        profile.Root.Add(new ClassFolder { Name = "tells", ObjectType = ClassObjectType.Window }).Add(new Trigger { Pattern = "* tells you *", Script = "#capture tells" });
        return profile;
    }

    private static (SettingsEditorWindow Window, SettingsEditorViewModel Editor) Open(Profile profile)
    {
        var editor = new SettingsEditorViewModel(profile, _ => { }, () => { }, new SettingsEditorOptions
        {
            RecentLines = () => ["You get 120 coins", "Bob tells you: hi", "The sun rises."],
        });
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1180, Height = 760 };
        window.Show();
        Ui.Drain();
        return (window, editor);
    }

    [AvaloniaTheory]
    [InlineData("dark")]
    [InlineData("light")]
    public void Editor_RendersAliasPatternWizardAndScriptWizard(string variant)
    {
        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        var sink = new CapturingLogSink();
        var previousSink = Logger.Sink;
        Logger.Sink = sink;
        app.RequestedThemeVariant = variant == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var profile = SampleProfile();
            var (window, editor) = Open(profile);
            var sample = (ClassNodeViewModel)editor.Nodes[0];
            sample.IsExpanded = true;

            // 1. An alias, as in cMUD's screenshot.
            var eb = sample.Children.OfType<AliasNodeViewModel>().Single(a => a.Name == "eb");
            editor.Selected = eb;
            Ui.Drain();
            Assert.Equal("Alias: eb", eb.HeaderTitle);
            using (var frame = window.CaptureRenderedFrame()!) Save(frame, $"editor-alias-{variant}.png");

            // 2. A new trigger on the Pattern wizard: "You get 120 coins", 120 → (%d).
            editor.Selected = sample;
            editor.Add(SettingKind.Trigger);
            var trigger = Assert.IsType<TriggerNodeViewModel>(editor.Selected);
            editor.SelectTab(EditorTab.Pattern);
            var wizard = editor.PatternWizard!;
            wizard.SampleText = "You get 120 coins";
            wizard.UseText();
            wizard.Select(8, 3);
            wizard.SelectedChoice = PatternWizardViewModel.Choices.Single(c => c.Kind == PatternMatchKind.Digits);
            wizard.SaveCapture = true;
            wizard.Merge();
            wizard.AnchorStart = true;
            Ui.Drain();
            Assert.Equal("^You get (%d) coins", trigger.Pattern);
            Assert.True(wizard.IsMatch);
            using (var frame = window.CaptureRenderedFrame()!) Save(frame, $"editor-pattern-wizard-{variant}.png");

            // 3. Next: Add Actions → the Script wizard with three steps.
            wizard.NextCommand.Execute(null);
            Assert.True(editor.IsWizardTab);
            var script = editor.ScriptWizard!;
            foreach (var kind in new[] { WizardActionKind.ColorText, WizardActionKind.CaptureLine, WizardActionKind.Command })
            {
                script.SelectedAction = script.AvailableActions.Single(a => a.Kind == kind);
                script.AddStep();
            }
            ((CommandStep)script.Steps[2]).Command = "split %1";
            script.SelectedStep = script.Steps[0];
            Ui.Drain();
            Assert.Equal("#color red\n#capture log\nsplit %1", trigger.Script);
            using (var frame = window.CaptureRenderedFrame()!) Save(frame, $"editor-script-wizard-{variant}.png");

            // 3b. The Test Pattern tab (cMUD's Trigger Tester) on the sample and the recent lines.
            editor.SelectTab(EditorTab.Test);
            var tester = editor.TriggerTester!;
            tester.SampleText = "You get 120 coins";
            tester.TestCommand.Execute(null);
            Ui.Drain();
            Assert.True(tester.IsMatch);
            using (var frame = window.CaptureRenderedFrame()!) Save(frame, $"editor-trigger-tester-{variant}.png");

            // 4. The Compiled Code and XML tabs of the trigger.
            editor.SelectTab(EditorTab.Compiled);
            Ui.Drain();
            using (var frame = window.CaptureRenderedFrame()!) Save(frame, $"editor-compiled-{variant}.png");
            editor.SelectTab(EditorTab.Xml);
            Ui.Drain();
            using (var frame = window.CaptureRenderedFrame()!) Save(frame, $"editor-xml-{variant}.png");

            // 5. The kind filter (aliases only, no class folders) and a search.
            editor.KindFilters.Single(f => f.Kind == SettingKind.Alias).Toggle();
            editor.ShowClassFolders = false;
            editor.SearchText = "d";
            editor.Selected = eb;
            editor.SelectTab(EditorTab.Script);
            Ui.Drain();
            using (var frame = window.CaptureRenderedFrame()!) Save(frame, $"editor-filtered-{variant}.png");
            window.Close();
        }
        finally
        {
            Logger.Sink = previousSink;
            app.RequestedThemeVariant = previousTheme;
        }
        Assert.Empty(sink.Errors);
    }
}

/// <summary>Collects Avalonia binding and property warnings (a render with any fails).</summary>
internal sealed class CapturingLogSink : ILogSink
{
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
}
