using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.Core.Model;

namespace AzMud.App.Tests;

/// <summary>
/// A package file that is one cMUD module (<c>&lt;cmud&gt;&lt;module name="Spellup"&gt;…</c>, as cMUD's XML export
/// writes it) loads as that module, not wrapped in a second one named after the file, and exports back the same.
/// </summary>
public class PackageModuleTests
{
    private const string SpellupXml = """
        <?xml version="1.0" encoding="ISO-8859-1" ?>
        <cmud>
        <module name="Spellup">
          <uid>{AADA4F5C-19A1-4E1E-A74E-8F4245CC207D}</uid>
          <class name="Events">
            <event event="AntiAbuse_On" priority="3800"><value>#t- {Spellup|Triggers}</value></event>
          </class>
          <class name="Triggers">
            <trigger priority="10"><pattern>^You feel better\.$</pattern><value>#echo better</value></trigger>
          </class>
        </module>
        </cmud>
        """;

    [Fact]
    public void A_single_module_file_is_the_package_itself()
    {
        using var dir = new TempDir();
        var file = dir.File("spellup.xml");
        File.WriteAllText(file, SpellupXml);
        var session = new Profile { Name = "S" };
        var module = PackageLoader.Load(session, file);

        Assert.Equal("Spellup", module.Name);
        Assert.Equal(ClassObjectType.Module, module.ObjectType);
        Assert.Equal(["Events", "Triggers"], module.Children.OfType<ClassFolder>().Select(c => c.Name));
        Assert.Same(module, Assert.Single(PackageLoader.Loaded(session)));
        // The package's own class path resolves: Spellup|Triggers is the module's Triggers class.
        var triggers = session.Root.Children.OfType<ClassFolder>().Single(c => c.Name == "Spellup")
            .Children.OfType<ClassFolder>().Single(c => c.Name == "Triggers");
        Assert.Single(triggers.Children.OfType<Trigger>());

        // Unloading by the file name still works.
        Assert.True(PackageLoader.Unload(session, "spellup"));
        Assert.Empty(PackageLoader.Loaded(session));
    }

    [Fact]
    public void Exporting_it_writes_the_one_module_again()
    {
        using var dir = new TempDir();
        var file = dir.File("spellup.xml");
        File.WriteAllText(file, SpellupXml);
        var session = new Profile { Name = "S" };
        var module = PackageLoader.Load(session, file);

        var exported = PackageExport.PackageProfile(module);
        var only = Assert.IsType<ClassFolder>(Assert.Single(exported.Root.Children));
        Assert.Equal(("Spellup", ClassObjectType.Module), (only.Name, only.ObjectType));
        Assert.False(only.Transient);
        Assert.Null(only.GetExtension(PackageLoader.PackageExtension));
        Assert.Null(only.GetExtension(PackageLoader.OwnModuleExtension));

        // Written and read back: still one module, and loading it again nests nothing.
        var copy = dir.File("copy.xml");
        PackageExport.Export([module], copy, "Spellup");
        var again = PackageLoader.Load(new Profile { Name = "T" }, copy);
        Assert.Equal("Spellup", again.Name);
        Assert.Equal(["Events", "Triggers"], again.Children.OfType<ClassFolder>().Select(c => c.Name));
    }

    [Fact]
    public void A_file_of_loose_settings_is_still_wrapped_in_a_module_named_after_the_file()
    {
        using var dir = new TempDir();
        var file = dir.File("paths.xml");
        File.WriteAllText(file, """<?xml version="1.0" ?><cmud><path name="bank">3n2e</path><path name="inn">2s</path></cmud>""");
        var module = PackageLoader.Load(new Profile { Name = "S" }, file);
        Assert.Equal("paths", module.Name);
        Assert.Equal(2, module.Children.OfType<PathSetting>().Count());
        Assert.Null(module.GetExtension(PackageLoader.OwnModuleExtension));
    }

    [Fact]
    public void A_package_from_a_cmud_file_runs_with_cmuds_bugs_and_one_azmud_wrote_does_not()
    {
        using var dir = new TempDir();
        var file = dir.File("spellup.xml");
        File.WriteAllText(file, SpellupXml);
        var module = PackageLoader.Load(new Profile { Name = "S" }, file);
        Assert.Equal(PackageMode.Auto, PackageCompat.ModeOf(module));
        Assert.True(PackageCompat.RunsAsCmud(module));

        // Written by azMUD (cMUD XML keeps the module's marks, an azMUD package keeps them too): azMUD behaviour.
        foreach (var name in new[] { "copy.xml", "copy.json" })
        {
            var copy = dir.File(name);
            PackageExport.Export([module], copy, "Spellup");
            var again = PackageLoader.Load(new Profile { Name = "T" }, copy);
            Assert.True(PackageCompat.IsSaved(again), name);
            Assert.False(PackageCompat.RunsAsCmud(again), name);
        }

        // A mode set in the package goes with it.
        PackageCompat.SetMode(module, PackageMode.Cmud, null);
        var forced = dir.File("forced.json");
        PackageExport.Export([module], forced, "Spellup");
        var loaded = PackageLoader.Load(new Profile { Name = "U" }, forced);
        Assert.Equal(PackageMode.Cmud, PackageCompat.ModeOf(loaded));
        Assert.True(PackageCompat.RunsAsCmud(loaded));
    }

    [Fact]
    public void A_wrapped_package_carries_its_marks_in_the_files_options()
    {
        using var dir = new TempDir();
        var file = dir.File("paths.xml");
        File.WriteAllText(file, """<?xml version="1.0" ?><cmud><path name="bank">3n2e</path></cmud>""");
        var module = PackageLoader.Load(new Profile { Name = "S" }, file);
        Assert.True(PackageCompat.RunsAsCmud(module));
        PackageCompat.SetMode(module, PackageMode.AzMud, null);
        var copy = dir.File("paths.json");
        PackageExport.Export([module], copy, "paths");
        var again = PackageLoader.Load(new Profile { Name = "T" }, copy);
        Assert.Equal(PackageMode.AzMud, PackageCompat.ModeOf(again));
        Assert.True(PackageCompat.IsSaved(again));
    }
}
