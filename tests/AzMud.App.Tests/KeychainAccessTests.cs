using System.Diagnostics;
using AzMud.App.Services;

namespace AzMud.App.Tests;

/// <summary>
/// macOS passwords through Apple's security tool (no Keychain prompt for each new build) or per app, chosen by
/// <c>%pref(KeychainAccess)</c>. The round trips use the real tool with a throwaway service name, deleted afterwards.
/// </summary>
public class KeychainAccessTests
{
    [Theory]
    [InlineData("hunter2", "hunter2")]
    [InlineData("deadbeef", "deadbeef")] // hex-looking ASCII stays as it is: the tool prints printable ASCII as is
    [InlineData("70c3a4737377c3b672642022712220e29c93", "pässwörd \"q\" ✓")] // how the tool prints non-ASCII bytes
    [InlineData("", "")]
    [InlineData("abc", "abc")]
    public void An_earlier_builds_password_is_read_as_the_tool_prints_it(string printed, string password) =>
        Assert.Equal(password, SecurityToolCredentialStore.Legacy(printed));

    [Fact]
    public void The_macOS_store_switches_between_the_tool_and_per_app()
    {
        var tool = new MemoryCredentialStore();
        var perApp = new MemoryCredentialStore();
        var store = new MacCredentialStore(tool, perApp);
        Assert.False(store.PerApp); // the tool by default, while builds have no Apple Team ID
        store.Set("k", "via tool");
        Assert.Equal("via tool", tool.Secrets["k"]);
        store.PerApp = true;
        store.Set("k", "per app");
        Assert.Equal("per app", perApp.Secrets["k"]);
        Assert.Equal("per app", store.Get("k"));
        Assert.Equal("tool", AzMud.App.Preferences.PreferenceCatalog.Default["KeychainAccess"].Default);
    }

    [Fact]
    public void Passwords_round_trip_through_the_security_tool_and_an_earlier_builds_item_is_saved_again()
    {
        if (!OperatingSystem.IsMacOS() || !File.Exists("/usr/bin/security")) return;
        var service = "azMUD-test-" + Guid.NewGuid().ToString("N");
        var store = new SecurityToolCredentialStore(service);
        try
        {
            foreach (var secret in new[] { "plain", "with spaces and \"quotes\" and \\ back", "pässwörd ✓", "deadbeef" })
            {
                Assert.True(store.Set("acct", secret));
                Assert.Equal(secret, store.Get("acct"));
                Assert.False(store.LastReadDenied);
            }
            store.Delete("acct");
            Assert.Null(store.Get("acct"));
            Assert.False(store.LastReadDenied); // not there is not denied

            // An item saved the old way (here by the tool itself, as plain text): read, then kept in the tool's form.
            Security("add-generic-password", "-s", service, "-a", "old", "-w", "legacy-pw");
            Assert.Equal("legacy-pw", store.Get("old"));
            Assert.StartsWith(SecurityToolCredentialStore.Prefix, Security("find-generic-password", "-s", service, "-a", "old", "-w"));
            Assert.Equal("legacy-pw", store.Get("old"));
        }
        finally
        {
            store.Delete("acct");
            store.Delete("old");
        }
    }

    private static string Security(params string[] args)
    {
        var start = new ProcessStartInfo("/usr/bin/security") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) start.ArgumentList.Add(a);
        using var p = Process.Start(start)!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return output.Trim();
    }
}
