using System.Text;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Logging;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// The package editor on cMUD's own sample packages (<c>testData/</c>, local only; skipped when absent): each is
/// imported through the app's import path, opened in the editor, and every node's panel is rendered with no binding
/// errors; every zScript script parses without errors on the Compiled Code tab. Renders of the tree and of one setting
/// of each kind go to <c>$AZMUD_TEST_SHOTS/editor-shots/packages</c>, with a summary of what each package holds.
/// </summary>
public class SettingsEditorSamplePackagesTests
{
    public static TheoryData<string> Samples => new()
    {
        "Packages/Aardwolf.pkg", "Packages/Channels.pkg", "Packages/Clickable URLs.pkg", "Packages/Combat.pkg",
        "Packages/default.pkg", "Packages/English Directions.pkg", "Packages/English Keypad.pkg", "Packages/Eventhandler.pkg",
        "Packages/Lasertag.pkg", "Packages/Mapper.pkg", "Packages/untitled.pkg", "aardwolf/aardwolf.pkg",
    };

    private static string? FindReference(string relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "testData", relative);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Samples))]
    public async Task SamplePackage_RendersInTheEditor(string relative)
    {
        var path = FindReference(relative);
        if (path is null) Assert.Skip($"testData/{relative} is not present");

        using var dir = new TempDir();
        var profile = new Profile { Name = Path.GetFileNameWithoutExtension(path) };
        var import = new CmudImportService(_ => dir.Path, new PackageLibrary(Path.Combine(dir.Path, "packages")));
        var summary = await import.ImportSettingsAsync(path, profile);
        Assert.StartsWith("Imported", summary);

        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        var sink = new CapturingLogSink();
        var previousSink = Logger.Sink;
        Logger.Sink = sink;
        app.RequestedThemeVariant = ThemeVariant.Dark;
        var name = Path.GetFileNameWithoutExtension(path).Replace(' ', '-') + (relative.StartsWith("aardwolf/", StringComparison.Ordinal) ? "-session" : "");
        var report = new StringBuilder();
        try
        {
            var editor = new SettingsEditorViewModel(profile, _ => { }, () => { });
            var window = new SettingsEditorWindow { DataContext = editor, Width = 1180, Height = 760 };
            window.Show();
            editor.ShowHidden = true;
            foreach (var c in editor.AllNodes().OfType<ClassNodeViewModel>()) c.IsExpanded = true;
            editor.Selected = editor.AllNodes().FirstOrDefault();
            Ui.Drain();
            using (var frame = window.CaptureRenderedFrame()!) SettingsEditorRenderTests.Save(frame, $"{name}-tree.png", "packages");

            var all = editor.AllNodes().ToList();
            report.AppendLine($"{relative}: {summary}");
            report.AppendLine($"  tabs: {string.Join(", ", editor.Packages.Select(p => p.Name))}");
            foreach (var group in all.GroupBy(n => n.Kind).OrderBy(g => g.Key))
                report.AppendLine($"  {group.Key}: {group.Count()} (e.g. {string.Join(", ", group.Take(4).Select(n => n.Label))})");
            var disabled = all.Where(n => !n.Current.Enabled).Select(n => n.Label).ToList();
            if (disabled.Count > 0) report.AppendLine($"  disabled: {string.Join(", ", disabled.Take(10))}");

            // Every node's panel renders; one of each kind is saved as a picture (Script tab, then Compiled Code and XML).
            foreach (var node in all)
            {
                editor.Selected = node;
                Ui.Drain();
                Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == node.HeaderTitle);
                Assert.DoesNotContain("(unnamed", node.Label);
            }
            foreach (var group in all.GroupBy(n => n.Kind))
            {
                var node = Representative(group.Key, group.ToList());
                editor.Selected = node;
                editor.SelectTab(EditorTab.Script);
                Ui.Drain();
                using (var frame = window.CaptureRenderedFrame()!) SettingsEditorRenderTests.Save(frame, $"{name}-{group.Key}.png", "packages");
                if (node.CompiledSource is { Length: > 0 })
                {
                    editor.SelectTab(EditorTab.Compiled);
                    Ui.Drain();
                    using var frame = window.CaptureRenderedFrame()!;
                    SettingsEditorRenderTests.Save(frame, $"{name}-{group.Key}-compiled.png", "packages");
                }
                editor.SelectTab(EditorTab.Xml);
                Ui.Drain();
                Assert.StartsWith("<?xml", editor.XmlText);
                if (group.Key is SettingKind.Alias or SettingKind.Trigger or SettingKind.Variable)
                {
                    using var frame = window.CaptureRenderedFrame()!;
                    SettingsEditorRenderTests.Save(frame, $"{name}-{group.Key}-xml.png", "packages");
                }
            }
            editor.SelectTab(EditorTab.Script);

            // Every zScript script compiles without errors.
            var problems = new List<string>();
            foreach (var node in all)
            {
                if (node.CompiledSource is not { Length: > 0 }) continue;
                var result = ScriptAnalysis.Analyze(node);
                foreach (var d in result.Diagnostics) problems.Add($"{node.KindName} {node.Label}: {d.Text}");
                if (result.PatternError is { } error) problems.Add($"{node.KindName} {node.Label}: pattern {error}");
            }
            if (problems.Count > 0) report.AppendLine("  diagnostics:\n    " + string.Join("\n    ", problems));
            File.AppendAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(SettingsEditorRenderTests.ShotDir, "packages")).FullName, $"{name}.txt"),
                report.ToString());
            Assert.DoesNotContain(problems, p => p.Contains("error ", StringComparison.Ordinal) || p.Contains(": pattern ", StringComparison.Ordinal));
            window.Close();
        }
        finally
        {
            Logger.Sink = previousSink;
            app.RequestedThemeVariant = previousTheme;
        }
        Assert.Empty(sink.Errors);
    }

    /// <summary>A setting that shows the kind well: the one with the longest script or value.</summary>
    private static SettingNodeViewModel Representative(SettingKind kind, List<SettingNodeViewModel> nodes) => kind switch
    {
        SettingKind.Variable => nodes.OfType<VariableNodeViewModel>().OrderByDescending(v => v.Type == VariableType.Record).ThenByDescending(v => v.Value.Length).First(),
        SettingKind.Class => nodes.OfType<ClassNodeViewModel>().OrderByDescending(c => c.Folder.ObjectType != ClassObjectType.Class).ThenByDescending(c => c.Children.Count).First(),
        _ => nodes.OrderByDescending(n => n.CompiledSource?.Length ?? n.SearchText.Length).First(),
    };
}
