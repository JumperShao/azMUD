using System.Text;
using AzMud.App.Tests.Support;
using AzMud.App.Views;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// A session with everything the status bar and the button bars show, rendered headlessly (kept when AZMUD_TEST_SHOTS
/// names a folder): coloured #STATUS items, gauges (a #GAUGE, a gauge button, an MXP &lt;GAUGE&gt;), an MXP &lt;STAT&gt;,
/// the #STWIN window, buttons on two bars, and a colour scheme.
/// </summary>
public class StatusBarScreenshotTests
{
    [AvaloniaFact]
    public async Task StatusStrip_Gauges_MxpStats_TwoButtonBars_AndAScheme_Render()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Aardwolf");
        var profile = tab.Session!.Profile;
        h.ViewModel.Prefs.Set("Scheme", profile, "cMUD default");
        var window = new MainWindow { DataContext = h.ViewModel, Width = 1100, Height = 640 };
        window.Show();
        Ui.Drain();

        tab.Input.Submit("#VAR hp 312;#VAR maxhp 400;#VAR mana 90;#VAR maxmana 350;#VAR tank Bob");
        tab.Input.Submit("#GAUGE hp {HP @hp} @hp @maxhp {@maxhp/4} \"\" #2EA043 red #303030");
        tab.Input.Submit("#GAUGE mana {Mana @mana} @mana @maxmana {@maxmana/4} \"\" #3A7BD5 #D0A020 #303030");
        tab.Input.Submit("#STATUS {%ansi(high,yellow)Gold:%ansi(white) 1234  <color #40C0C0>Tank:</color> @tank  <send \"score\">[score]</send>}");
        tab.Input.Submit("#STW {<color yellow>Affects</color>%crSanctuary 12m%cr<color red>Poison</color> 3m}");
        tab.Input.Submit("#BUTTON 1 {Look} {look}");
        tab.Input.Submit("#BUTTON 2 {Score} {score}");
        tab.Input.Submit("#BUTTON 3 {Recall} {recall} \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" #603030 \"\" \"\" \"\" \"\" \"\" \"Recall to the temple\"");
        tab.Input.Submit("#BUTTON 4 {Stance} {stance} {Defensive|Normal|Berserk} {stance defensive|stance normal|stance berserk} \"\" stance \"\" \"\" \"\" \"\" \"\" \"\" \"\" #404040 {#305030|#505030|#703030} Multi");
        tab.Input.Submit("#BUTTON 5 {Flee} {flee} \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" #A03030 \"\" \"\" \"\" \"\" \"\" \"\" \"\" 2");
        tab.Input.Submit("#BUTTON 6 {Rest} {rest} \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" \"\" 2");
        tab.Input.Submit("#VAR stance 2");
        var client = tab.Client!.Client;
        client.SetMxpEnabled(true);
        void Receive(string text) => client.ReceiveData(Encoding.UTF8.GetBytes(text));
        Receive("\e[1z<!EN moves 180>\r\n\e[1z<!EN maxmoves 220>\r\n\e[1z<!EN align 850>\r\n\e[1z<!EN gold 1234>\r\n");
        Receive("\e[1z<GAUGE moves Max=maxmoves Caption=Moves Color=#B070E0>\r\n\e[1z<STAT align Caption=Align>\r\n");
        Receive("\e[1;33mThe Grand City of Aylor\e[0m\r\n\e[36mYou are standing in the main square. A fountain splashes.\e[0m\r\n");
        Receive("\e[32m[Exits: north east south west]\e[0m\r\n\e[31mA cityguard\e[0m is here, watching you.\r\n");
        await Ui.WaitUntil(() => tab.StatusStrip.Gauges.Count >= 3 && tab.StatusStrip.Items.Count >= 2 && tab.ButtonBars[1].HasButtons,
            what: "gauges, stats and both bars");
        tab.RefreshStatusStrip();
        await Ui.WaitUntil(() => tab.StatusStrip.Window.HasContent, what: "the status window");
        Ui.Drain();
        await Task.Delay(50);
        Ui.Drain();

        var layout = tab.Layout;
        Assert.True(layout.IsOpen(layout.StatusStrip));
        Assert.True(layout.IsOpen(layout.ButtonBars[0]));
        Assert.True(layout.IsOpen(layout.ButtonBars[1]));
        Assert.True(layout.IsOpen(layout.StatusWindow));
        Assert.Contains(tab.StatusStrip.Gauges, g => g.Id == "mxp:moves");
        Assert.Contains(tab.StatusStrip.Items, i => i.Text == "Align: 850");
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "status-strip-and-button-bars.png");

        // The strip alone, larger.
        var strip = window.ActiveView!.ToolView(layout.StatusStrip)!;
        Assert.True(strip.Bounds.Height > 10);
        window.Close();
    }
}
