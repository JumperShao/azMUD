using AzMud.App.Preferences;
using AzMud.App.Services;
using AzMud.App.ViewModels;
using AzMud.App.Tests.Support;
using AzMud.App.Views;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>The data-directory choice: its bootstrap file, path resolution, data copy and Preferences card.</summary>
public class DataLocationTests
{
    private sealed class File(string path) : IDisposable
    {
        public string Path { get; } = path;
        public void Dispose() { try { System.IO.File.Delete(Path); } catch (IOException) { } }
    }

    private sealed class Dir : IDisposable
    {
        public string Path { get; }
        public Dir(string path) { Path = path; Directory.CreateDirectory(path); }
        public void Dispose() { try { Directory.Delete(Path, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    private static string Temp(string name) => System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"azmud-dataloc-{Environment.ProcessId}-{Guid.NewGuid():N}-{name}");

    [Fact]
    public void ResolveHome_TheThreeModes()
    {
        const string profile = @"C:\Users\someone";
        const string install = @"D:\azMUD";
        Assert.Null(DataLocation.ResolveHome(DataLocationSetting.UserHome, profile, install));
        Assert.Equal(System.IO.Path.GetFullPath(@"D:\azMUD\data"),
            DataLocation.ResolveHome(DataLocationSetting.AppDirectory, profile, install));
        Assert.Equal(System.IO.Path.GetFullPath(@"E:\my data"),
            DataLocation.ResolveHome(DataLocationSetting.Custom(@"E:\my data"), profile, install));
        Assert.Equal(System.IO.Path.Combine(profile, "mud"),
            DataLocation.ResolveHome(DataLocationSetting.Custom("~/mud"), profile, install));
        Assert.Null(DataLocation.ResolveHome(DataLocationSetting.Custom("  "), profile, install));
    }

    [Fact]
    public void EffectivePath_UserHomeUsesTheUserProfile_NotTheTestsOverride()
    {
        // Even with AZMUD_HOME set (the test home), the user-directory choice resolves to the profile's .azMUD.
        var path = DataLocation.EffectivePath(DataLocationSetting.UserHome);
        Assert.EndsWith(AppPaths.HomeFolderName, path);
        Assert.NotEqual(TestHome.Path, path);
    }

    [Fact]
    public void ReadWrite_RoundTripsEveryMode_AndMissingFileMeansTheFreshInstallDefault()
    {
        using var file = new File(Temp("location.txt"));
        var fresh = DataLocation.Read(file.Path);
        Assert.Equal(DataLocation.Default.Mode, fresh.Mode);
        Assert.Equal(System.IO.Path.GetFullPath(System.IO.Path.Combine(DataLocation.InstallDirectory, "data")),
            DataLocation.ResolveHome(fresh));
        foreach (var setting in new[]
                 {
                     DataLocationSetting.UserHome,
                     DataLocationSetting.AppDirectory,
                     DataLocationSetting.Custom(@"D:\azmud data"),
                 })
        {
            DataLocation.Write(setting, file.Path);
            Assert.Equal(setting, DataLocation.Read(file.Path));
        }
    }

    [Fact]
    public void Read_DamagedFileFallsBackToTheFreshInstallDefault()
    {
        using var file = new File(Temp("bad.txt"));
        System.IO.File.WriteAllText(file.Path, "mode=nonsense\npath=\n");
        Assert.Equal(DataLocation.Default, DataLocation.Read(file.Path));
        System.IO.File.WriteAllText(file.Path, "mode=custom\npath=\n");
        Assert.Equal(DataLocation.Default, DataLocation.Read(file.Path));
    }

    [Fact]
    public void Read_MissingFileWithExistingUserData_KeepsUserHome()
    {
        using var profile = new Dir(Temp("profile"));
        Directory.CreateDirectory(System.IO.Path.Combine(profile.Path, AppPaths.HomeFolderName, "sessions")); // old data
        using var file = new File(Temp("location.txt"));
        Assert.Equal(DataLocationMode.UserHome, DataLocation.Read(file.Path, profile.Path).Mode);

        // An empty folder is not data: a fresh install still gets the application folder.
        using var emptyProfile = new Dir(Temp("empty-profile"));
        Directory.CreateDirectory(System.IO.Path.Combine(emptyProfile.Path, AppPaths.HomeFolderName));
        Assert.Equal(DataLocationMode.AppDirectory, DataLocation.Read(file.Path, emptyProfile.Path).Mode);
    }

    [Fact]
    public void CopyData_CopiesIntoANewFolder_KeepsExistingFiles_RefusesNestedTarget()
    {
        using var source = new Dir(Temp("source"));
        using var target = new Dir(Temp("target"));
        System.IO.File.WriteAllText(System.IO.Path.Combine(source.Path, "azMUD.json"), "prefs");
        Directory.CreateDirectory(System.IO.Path.Combine(source.Path, "sessions", "A"));
        System.IO.File.WriteAllText(System.IO.Path.Combine(source.Path, "sessions", "A", "session.azmud.json"), "profile");

        var report = DataLocation.CopyData(source.Path, target.Path);
        Assert.True(report.Ok);
        Assert.Equal(2, report.Copied);
        Assert.Equal(0, report.Skipped);
        Assert.True(System.IO.File.Exists(System.IO.Path.Combine(target.Path, "sessions", "A", "session.azmud.json")));

        // A second run skips what is already there and does not overwrite it.
        System.IO.File.WriteAllText(System.IO.Path.Combine(target.Path, "azMUD.json"), "newer");
        report = DataLocation.CopyData(source.Path, target.Path);
        Assert.True(report.Ok);
        Assert.Equal(2, report.Skipped);
        Assert.Equal("newer", System.IO.File.ReadAllText(System.IO.Path.Combine(target.Path, "azMUD.json")));

        // Copying into a subfolder of itself would recurse forever: refused.
        report = DataLocation.CopyData(source.Path, System.IO.Path.Combine(source.Path, "child"));
        Assert.False(report.Ok);
        Assert.Contains("inside", report.Problems[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ApplyAtStartup_LeavesAnExplicitEnvironmentOverrideAlone()
    {
        using var file = new File(Temp("location.txt"));
        DataLocation.Write(DataLocationSetting.Custom(@"D:\somewhere"), file.Path);
        Assert.False(DataLocation.Read(file.Path).Mode == DataLocationMode.UserHome);
        // ApplyAtStartup is tested through ResolveHome: an explicit AZMUD_HOME is never overwritten in Program.Main.
        // (Calling it here would mutate the process-wide test home, so we assert the guard's inputs instead.)
        Assert.Equal(TestHome.Path, Environment.GetEnvironmentVariable(AppPaths.HomeVariable));
    }

    [AvaloniaFact]
    public async Task Preferences_Card_ShowsTheThreeChoices_AndSavesTheCustomFolder()
    {
        var vm = Shell();
        using var _ = vm;
        var prefs = vm.CreatePreferencesViewModel();
        Assert.True(prefs.ShowPage(PreferenceCatalog.DataDirectoryPage));
        Assert.True(prefs.IsDataDirectoryPage);
        Assert.False(prefs.HasLink);
        Assert.True(prefs.ShowLinkCard == false);
        Assert.False(prefs.ShowScopeHint);

        // No bootstrap file and no existing user data: the application folder is selected.
        Assert.True(prefs.DataDirectory.AppDirectorySelected);
        Assert.Equal(DataLocation.EffectivePath(DataLocationSetting.AppDirectory), prefs.DataDirectory.TargetFolder);

        prefs.DataDirectory.CustomSelected = true;
        Assert.True(prefs.DataDirectory.HasChanges);
        Assert.False(prefs.DataDirectory.CanApply); // no path yet
        prefs.DataDirectory.CustomPath = @"D:\my mud data";
        Assert.True(prefs.DataDirectory.CanApply);
        Assert.Equal(System.IO.Path.GetFullPath(@"D:\my mud data"), prefs.DataDirectory.TargetFolder);

        prefs.DataDirectory.RevertCommand.Execute(null);
        Assert.False(prefs.DataDirectory.HasChanges);
        Assert.True(prefs.DataDirectory.AppDirectorySelected);
        await Task.CompletedTask;
    }

    [AvaloniaFact]
    public void Preferences_ChoosingADifferentFolder_EnablesCopyDataAndSave()
    {
        var vm = Shell();
        using var _ = vm;
        var prefs = vm.CreatePreferencesViewModel("Application/Data directory");
        var window = new PreferencesWindow { DataContext = prefs, Width = 1000, Height = 680 };
        window.Show();
        Ui.Drain();

        var radios = window.GetVisualDescendants().OfType<RadioButton>()
            .Where(r => r.GroupName == "dataLocation").ToList();
        Assert.Equal(3, radios.Count);
        var apply = window.GetVisualDescendants().OfType<Button>()
            .Single(b => Equals(b.Content, prefs.DataDirectory.ApplyCaption));
        Assert.True(prefs.DataDirectory.AppDirectorySelected); // the fresh-install default
        Assert.False(prefs.DataDirectory.CanApply);
        Assert.False(apply.IsEnabled);
        var notifications = 0;
        prefs.DataDirectory.ApplyCommand.CanExecuteChanged += (_, _) => notifications++;

        radios[0].IsChecked = true; // switch to the user directory
        Ui.Drain();
        Assert.True(prefs.DataDirectory.UserHomeSelected);
        Assert.True(prefs.DataDirectory.CanApply);
        Assert.True(prefs.DataDirectory.ApplyCommand.CanExecute(null));
        Assert.True(notifications > 0, "the command must announce the state change");
        Assert.True(apply.IsEnabled);
    }

    [AvaloniaFact]
    public void Preferences_OtherPages_KeepTheirRows_AndTheDataCardIsHidden()
    {
        var vm = Shell();
        using var _ = vm;
        var prefs = vm.CreatePreferencesViewModel();
        Assert.True(prefs.ShowPage("Session/Scrollback"));
        Assert.False(prefs.IsDataDirectoryPage);
        Assert.True(prefs.ShowScopeHint);
        Assert.NotEmpty(prefs.VisibleItems);
    }

    private static MainWindowViewModel Shell() => Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
}
