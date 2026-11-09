using Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>
/// Update Ready (the <c>AutoUpdate</c> preference's "tell me when it is ready"): a newer release is downloaded. Restart Now
/// closes with true; When I Quit (or Escape, or the window's close button) with false, and it installs as azMUD quits.
/// What's New opens the release's page.
/// </summary>
public partial class UpdateReadyWindow : Window
{
    public UpdateReadyWindow() : this("azMUD", null)
    {
    }

    public UpdateReadyWindow(string version, Uri? notes)
    {
        InitializeComponent();
        Heading.Text = $"azMUD {version} is ready to install";
        RestartButton.Click += (_, _) => Close(true);
        LaterButton.Click += (_, _) => Close(false);
        NotesButton.IsVisible = notes is not null;
        NotesButton.Click += (_, _) =>
        {
            if (notes is not null) _ = Launcher.LaunchUriAsync(notes);
        };
        Opened += (_, _) => RestartButton.Focus();
    }

    /// <summary>Asks over <paramref name="owner"/>; true for Restart Now.</summary>
    public static async Task<bool> AskAsync(Window owner, string version, Uri? notes) =>
        await new UpdateReadyWindow(version, notes).ShowDialog<bool?>(owner) == true;
}
