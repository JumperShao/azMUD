using System.Text.RegularExpressions;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Client.Mcp;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// MCP's <c>dns-org-mud-moo-simpleedit</c>: the MUD sends text to edit, an editor window opens, Save sends it back with
/// <c>dns-org-mud-moo-simpleedit-set</c> and Cancel discards it.
/// </summary>
public class McpEditorTests
{
    private static async Task<string> HandshakeAsync(TransportHarness h, SessionViewModel tab)
    {
        h.ServerSend(tab, "#$#mcp version: 2.1 to: 2.1\r\n");
        await h.WaitSent(tab, "#$#mcp-negotiate-end");
        return Regex.Match(h.Sent(tab), @"authentication-key: (\S+)").Groups[1].Value;
    }

    private static string Content(string key) =>
        $"#$#dns-org-mud-moo-simpleedit-content {key} reference: #42.description name: \"A room\" type: string-list content*: \"\" _data-tag: 9\r\n" +
        "#$#* 9 content: A bare room.\r\n#$#: 9\r\n";

    [AvaloniaFact]
    public async Task The_server_opens_an_editor_and_Save_sends_the_text_back()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Moo");
        var key = await HandshakeAsync(h, tab);
        h.ServerSend(tab, Content(key));
        await Ui.WaitUntil(() => h.Windows.McpEditors.Count == 1, what: "MCP editor");

        var editor = h.Windows.McpEditors[0];
        Assert.Equal("Edit A room — Moo", editor.Title);
        Assert.Equal("A bare room.", editor.Text);
        Assert.DoesNotContain(TransportHarness.Lines(tab), l => l.StartsWith("#$#", StringComparison.Ordinal));
        Assert.Same(editor, Assert.Single(tab.McpEditors));

        editor.Text = "A bare room.\nA lamp hangs here.";
        editor.Save();
        await h.WaitSent(tab, "#$#: ");
        var sent = h.Sent(tab);
        Assert.Contains($"#$#dns-org-mud-moo-simpleedit-set {key} reference: #42.description type: string-list content*: \"\" _data-tag: ", sent);
        Assert.Contains(" content: A bare room.\r\n", sent);
        Assert.Contains(" content: A lamp hangs here.\r\n", sent);
        Assert.Empty(tab.McpEditors);
    }

    [AvaloniaFact]
    public async Task Cancel_sends_nothing()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Moo");
        var key = await HandshakeAsync(h, tab);
        h.ServerSend(tab, Content(key));
        await Ui.WaitUntil(() => h.Windows.McpEditors.Count == 1, what: "MCP editor");
        var editor = h.Windows.McpEditors[0];
        editor.Text = "changed";
        editor.Cancel();
        await Task.Delay(100);
        Ui.Drain();
        Assert.DoesNotContain("simpleedit-set", h.Sent(tab));
        Assert.Empty(tab.McpEditors);
    }

    [AvaloniaFact]
    public void The_window_has_the_text_and_its_Save_and_Cancel_buttons_close_it()
    {
        using var errors = new BindingErrors();
        (McpEditRequest Request, string Text)? sent = null;
        var request = new McpEditRequest("#7.look", "look", "moo-code", "player:tell(\"hi\");");
        var vm = new McpEditorViewModel(request, "Moo", (r, t) => sent = (r, t));
        var window = new McpEditorWindow { DataContext = vm };
        window.Show();
        Ui.Drain();
        Assert.Equal("player:tell(\"hi\");", window.Editor.Text);
        Assert.True(window.Editor.AcceptsReturn);
        Assert.True(window.Editor.IsFocused);
        window.Editor.Text = "player:tell(\"bye\");";
        Ui.Drain();
        UiShots.Save(window, "mcp-editor.png");
        window.FindControl<Button>("SaveButton")!.Command!.Execute(null);
        Ui.Drain();
        Assert.Equal((request, "player:tell(\"bye\");"), sent);
        Assert.False(window.IsVisible);

        sent = null;
        var vm2 = new McpEditorViewModel(request with { Type = "string" }, "", (r, t) => sent = (r, t));
        var window2 = new McpEditorWindow { DataContext = vm2 };
        window2.Show();
        Ui.Drain();
        Assert.False(window2.Editor.AcceptsReturn); // a string is one line
        Assert.Equal("Edit look", window2.Title);
        window2.FindControl<Button>("CancelButton")!.Command!.Execute(null);
        Ui.Drain();
        Assert.Null(sent);
        Assert.False(window2.IsVisible);
        Assert.Empty(errors.Errors);
    }
}
