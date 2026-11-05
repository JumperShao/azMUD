using AzMud.Import.Text;

namespace AzMud.Import.Tests;

/// <summary>Detecting a zMUD text export, so File › Import can offer the zMUD-source conversion by default.</summary>
public sealed class ZMudSourceDetectorTests
{
    [Theory]
    [InlineData("#ALIAS atconnect {#echo hi}")]
    [InlineData("#ALIAS heal {#VAR hp [@maxhp/2]}")]
    [InlineData("#TRIGGER {You are hungry} {#IF (@food | @drink) {eat}}")]
    [InlineData("#ALIAS make {#ALIAS %1 {cast %1 %%1}}")]
    [InlineData("#ALIAS go {@target = %1}")]
    [InlineData("#GALIAS k {kill %1}")]
    [InlineData("#ALIAS q {#MENU {File|Exit}}")]
    public void zMUD_syntax_is_evidence(string text)
    {
        var d = ZMudSourceDetector.Detect(text);
        Assert.True(d.IsLikely, text);
        Assert.NotEmpty(d.Evidence);
        Assert.True(d.Count >= 1);
    }

    [Theory]
    [InlineData("#ALIAS k {kill %1}\n#TRIGGER {^You are hungry} {eat bread}")]
    [InlineData("#FUNCTION half($x) {#RETURN ($x/2)}")]
    [InlineData("#CLASS {Combat}\n#ALIAS ./k {kill}\n#CLASS 0")]
    [InlineData("#ONINPUT {^secret} {#GAG}")]
    [InlineData("#VAR hp 100\n#IF (@a || @b) {x}")]
    public void Syntax_both_clients_accept_is_not(string text)
    {
        var d = ZMudSourceDetector.Detect(text);
        Assert.False(d.IsLikely, string.Join("; ", d.Evidence));
    }

    [Theory]
    [InlineData("#VAR hp [@maxhp/2]")]
    [InlineData("#IF (@food | @drink) {eat}")]
    [InlineData("@target = %1")]
    [InlineData("#ALIAS %1 {cast %1 %%1}")]
    [InlineData("#MENU {File|Exit}")]
    public void One_scripts_zMUD_syntax_is_found(string script)
    {
        // The package-wide Compatibility Report checks each setting's script on its own.
        var d = ZMudSourceDetector.DetectScript(script);
        Assert.True(d.IsLikely, script);
        Assert.NotEmpty(d.Evidence);
    }

    [Theory]
    [InlineData("kill %1;#echo done")]
    [InlineData("#IF (@a || @b) {x}")]
    [InlineData("#VAR hp 100")]
    [InlineData("")]
    public void A_cMUD_script_has_no_zMUD_syntax(string script) =>
        Assert.False(ZMudSourceDetector.DetectScript(script).IsLikely, script);

    [Fact]
    public void The_special_aliases_are_named_by_their_events()
    {
        Assert.Equal("onConnect", ZMudSourceDetector.SpecialAliasEvent("atconnect"));
        Assert.Equal("onWalkEnd", ZMudSourceDetector.SpecialAliasEvent("OnWalkEnd"));
        Assert.Null(ZMudSourceDetector.SpecialAliasEvent("kk"));
    }

    [Fact]
    public void Files_other_than_text_exports_are_not_checked()
    {
        var dir = Path.Combine(Path.GetTempPath(), "azmud-detect-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var text = Path.Combine(dir, "zmud.txt");
            File.WriteAllText(text, "#ALIAS atconnect {#echo hi}\n#ALIAS k {kill}\n");
            var d = ZMudSourceDetector.DetectFile(text);
            Assert.NotNull(d);
            Assert.True(d.IsLikely);
            Assert.Contains(d.Evidence, e => e.Contains("special alias", StringComparison.Ordinal));

            var xml = Path.Combine(dir, "export.xml");
            File.WriteAllText(xml, "<cmud><alias name=\"k\"><value>kill</value></alias></cmud>");
            Assert.Null(ZMudSourceDetector.DetectFile(xml));
            Assert.Null(ZMudSourceDetector.DetectFile(Path.Combine(dir, "missing.txt")));

            // Importing with the option gives the report.
            var result = SettingsImporter.Import(text, new Package.CmudImportOptions { ZMudSource = true });
            Assert.False(result.CompatibilityReport!.IsEmpty);
            Assert.Null(SettingsImporter.Import(text).CompatibilityReport);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
