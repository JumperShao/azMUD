using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;

namespace AzMud.App.Tests;

/// <summary>Several sessions at once: tabs, the active session, and the cross-session commands (#ALL, name:command...).</summary>
public class MultiSessionTests
{
    [AvaloniaFact]
    public async Task Connecting_OpensTabs_AndClosingATab_DisconnectsIt()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var welcome = vm.Active;
        var one = await h.ConnectAsync("One");
        Assert.Same(welcome, one); // the empty welcome tab is used for the first session
        var two = await h.ConnectAsync("Two");
        Assert.Equal([one, two], vm.Sessions);
        Assert.Same(two, vm.Active);
        Assert.True(two.IsActive);
        Assert.False(one.IsActive);
        Assert.Equal("Two — azMUD", vm.Title);
        Assert.NotEqual(one.Number, two.Number);

        // The shell's members follow the active tab.
        Assert.Same(two.Output, vm.Output);
        vm.Activate(one);
        Assert.Same(one.Output, vm.Output);
        Assert.Same(one.Mapper, vm.Mapper);
        Assert.True(vm.IsConnected);

        // Closing a tab disconnects its session; the other stays connected.
        var client = one.Client!.Client;
        vm.CloseSessionCommand.Execute(one);
        await Ui.WaitUntil(() => !client.IsConnected, what: "the closed session disconnected");
        Assert.Equal([two], vm.Sessions);
        Assert.Same(two, vm.Active);
        Assert.True(two.Client!.Client.IsConnected);

        // Closing the last tab leaves an empty one.
        vm.CloseSessionCommand.Execute(null);
        Assert.Single(vm.Sessions);
        Assert.False(vm.Active.HasSession);
    }

    [AvaloniaFact]
    public async Task All_SendsToEverySession()
    {
        await using var h = TransportHarness.Create();
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two");
        two.Input.Submit("#ALL {say hello everyone}");
        await h.WaitSent(one, "say hello everyone\r\n");
        await h.WaitSent(two, "say hello everyone\r\n");
    }

    [AvaloniaFact]
    public async Task All_WithOneSession_RunsHere()
    {
        await using var h = TransportHarness.Create();
        var one = await h.ConnectAsync("One");
        one.Input.Submit("#ALL {look}");
        await h.WaitSent(one, "look\r\n");
    }

    [AvaloniaFact]
    public async Task NameColonCommand_RunsInThatSession_AndFocusesIt()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two");
        vm.Activate(one);

        // :name:cmd runs there without the focus.
        one.Input.Submit(":Two:kill orc");
        await h.WaitSent(two, "kill orc\r\n");
        Assert.DoesNotContain("kill orc", h.Sent(one));
        Assert.Same(one, vm.Active);

        // name:cmd runs there and focuses it.
        one.Input.Submit("two:get all");
        await h.WaitSent(two, "get all\r\n");
        Assert.Same(two, vm.Active);

        // ::cmd gives the focus back to the typing session's own window.
        one.Input.Submit("::score");
        await h.WaitSent(one, "score\r\n");
        Assert.Same(one, vm.Active);

        // Text that merely contains a colon is sent as it is.
        one.Input.Submit("ooc:hello");
        await h.WaitSent(one, "ooc:hello\r\n");
    }

    [AvaloniaFact]
    public async Task ExecWin_RunsAScriptInAnotherSession()
    {
        await using var h = TransportHarness.Create();
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two");
        one.Input.Submit("#EXECWIN Two {#VAR target orc;kill @target}");
        await h.WaitSent(two, "kill orc\r\n");
        Assert.Equal("orc", two.Session!.Profile.FindVariable("target")?.Value);
        Assert.Null(one.Session!.Profile.FindVariable("target"));
    }

    [AvaloniaFact]
    public async Task Name_RenamesTheWindow_ForRouting_AndTheTab()
    {
        await using var h = TransportHarness.Create();
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two");
        two.Input.Submit("#NAME tank");
        Ui.Drain();
        Assert.Equal("tank", two.WindowName);
        Assert.Equal("tank (Two)", two.TabCaption);
        one.Input.Submit(":tank:rescue One");
        await h.WaitSent(two, "rescue One\r\n");
        Assert.Same(two, h.ViewModel.FindSession("TANK"));
    }

    [AvaloniaFact]
    public async Task ScriptFunctions_SeeTheSessions()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two");
        vm.Activate(one);
        one.Input.Submit("#VAR n %sessionnum;#VAR cur %curwin;#VAR w %window(Two)");
        two.Input.Submit("#VAR n %sessionnum;#VAR cur %curwin");
        Ui.Drain();
        // %sessionnum counts from 0, as in cMUD 3.34.
        Assert.Equal((one.Number - 1).ToString(), one.Session!.Profile.FindVariable("n")!.Value);
        Assert.Equal((two.Number - 1).ToString(), two.Session!.Profile.FindVariable("n")!.Value);
        // %curwin is the window with the focus: One, seen from both sessions.
        Assert.Equal("One", one.Session.Profile.FindVariable("cur")!.Value);
        Assert.Equal("One", two.Session.Profile.FindVariable("cur")!.Value);
        Assert.NotEqual("0", one.Session.Profile.FindVariable("w")!.Value);
    }

    [AvaloniaFact]
    public async Task Session_OpensASavedSession_OrAHost_InANewTab()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        vm.Library.Add(new Profile { Name = "Saved", Host = "saved.invalid", Port = 23 });
        var one = await h.ConnectAsync("One");
        one.Input.Submit("#SESSION Saved");
        Ui.Drain();
        Assert.Equal(2, vm.Sessions.Count);
        Assert.Equal("Saved", vm.Active.SessionName);
        one.Input.Submit("#SESSION other.invalid 5000");
        Ui.Drain();
        Assert.Equal(3, vm.Sessions.Count);
        Assert.Equal("other.invalid", vm.Active.Session!.Profile.Host);
        Assert.Equal(5000, vm.Active.Session.Profile.Port);
    }

    [AvaloniaFact]
    public async Task MainWindow_ShowsATabPerSession_AndSwitchesContent()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two");
        var window = new MainWindow { DataContext = vm, Width = 1000, Height = 700 };
        window.Show();
        Ui.Drain();
        Assert.Equal(2, window.SessionTabStrip.ItemCount);
        var views = window.SessionViews.ToList();
        Assert.Equal(2, views.Count);
        Assert.Same(two, window.ActiveView!.DataContext);
        Assert.True(window.ActiveView.IsVisible);
        Assert.False(views.Single(v => v.DataContext == one).IsVisible);

        // Ctrl+Tab switches to the next tab; each keeps its own command line.
        window.ActiveView.CommandInput.Text = "draft in two";
        window.KeyPress(Key.Tab, RawInputModifiers.Control, PhysicalKey.Tab, null);
        Ui.Drain();
        Assert.Same(one, vm.Active);
        Assert.Same(one, window.ActiveView!.DataContext);
        Assert.Equal("", window.ActiveView.CommandInput.Text ?? "");
        vm.Activate(two);
        Ui.Drain();
        Assert.Equal("draft in two", window.ActiveView!.CommandInput.Text);

        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        TestShots.Save(frame!, "multi-session-tabs.png");
        window.Close();
    }
}
