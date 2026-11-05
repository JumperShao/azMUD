using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>The settings editor follows changes made outside it (command line, scripts).</summary>
public class SettingsEditorSyncTests
{
    private static IEnumerable<SettingNodeViewModel> All(IEnumerable<SettingNodeViewModel> nodes) =>
        nodes.SelectMany(n => n.Children is { } c ? All(c).Prepend(n) : [n]);

    [AvaloniaFact]
    public async Task AliasTypedOnTheCommandLine_AppearsInTheOpenEditor()
    {
        await using var h = await LoopbackHarness.StartAsync();
        await h.ViewModel.ShowSettingsEditorCommand.ExecuteAsync(null);
        var editor = h.Windows.SettingsEditors.Last();
        Assert.DoesNotContain(All(editor.Nodes), n => n.Model is Alias { Name: "gg" });

        h.ViewModel.Input.Submit("#ALIAS gg {get gold}");
        await Ui.WaitUntil(() => All(editor.Nodes).Any(n => n.Model is Alias { Name: "gg" }), what: "alias node in the editor");

        h.ViewModel.Input.Submit("#CLASS Combat");
        h.ViewModel.Input.Submit("#TRIGGER {You are hungry} {eat bread}");
        h.ViewModel.Input.Submit("#CLASS 0");
        await Ui.WaitUntil(() => All(editor.Nodes).Any(n => n.Model is Trigger { Pattern: "You are hungry" }),
            what: "trigger node in its class");
        var trigger = All(editor.Nodes).Single(n => n.Model is Trigger { Pattern: "You are hungry" });
        Assert.Equal("Combat", trigger.Parent?.Name);

        h.ViewModel.Input.Submit("#UNALIAS gg");
        await Ui.WaitUntil(() => !All(editor.Nodes).Any(n => n.Model is Alias { Name: "gg" }), what: "alias node removed");
    }

    [AvaloniaFact]
    public async Task ReopeningTheEditor_ShowsSettingsAddedWhileItWasClosed()
    {
        await using var h = await LoopbackHarness.StartAsync();
        await h.ViewModel.ShowSettingsEditorCommand.ExecuteAsync(null);
        var editor = h.Windows.SettingsEditors.Last();
        h.Profile.Root.Add(new Variable { Name = "target", Value = "orc" }); // no change notification at all

        await h.ViewModel.ShowSettingsEditorCommand.ExecuteAsync(null);
        Assert.Same(editor, h.Windows.SettingsEditors.Last());
        Assert.Contains(All(editor.Nodes), n => n.Model is Variable { Name: "target" });
    }
}
