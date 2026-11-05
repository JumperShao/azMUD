using AzMud.App.Session;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>What the user chose in the AutoLog wizard.</summary>
public enum AutoLogChoice
{
    /// <summary>Closed or "Not now": ask again at the next login.</summary>
    NotNow,

    /// <summary>Create the AutoLog class and fill in the character and password.</summary>
    Create,

    /// <summary>"Never for this session": no more detection.</summary>
    Never,
}

/// <summary>Shows the AutoLog wizard (implemented by the view layer's <c>WindowService</c>; tests use a fake).</summary>
public interface IAutoLogDialogs
{
    /// <summary>Shows the wizard modally; returns the choice (<see cref="AutoLogWizardViewModel.Choice"/>).</summary>
    Task<AutoLogChoice> ShowAutoLogWizardAsync(AutoLogWizardViewModel wizard);
}

/// <summary>
/// The AutoLog wizard (cMUD's popup after it detected a login): the detected name prompt pattern, character name,
/// password prompt pattern and password (masked, with a reveal toggle), all editable, and Create / Not now / Never.
/// </summary>
public sealed partial class AutoLogWizardViewModel : ViewModelBase
{
    public AutoLogWizardViewModel(AutoLogDetection detection, string sessionName, bool canSavePassword = true)
    {
        SessionName = sessionName;
        NamePrompt = detection.NamePrompt;
        PasswordPrompt = detection.PasswordPrompt;
        NamePattern = AutoLog.ToPattern(detection.NamePrompt);
        Character = detection.Character;
        PasswordPattern = AutoLog.ToPattern(detection.PasswordPrompt);
        Password = detection.Password;
        CanSavePassword = canSavePassword;
    }

    public string SessionName { get; }

    public string Title => $"Log in to {SessionName} automatically?";

    /// <summary>The MUD's text the name was typed at (read-only, for reference).</summary>
    public string NamePrompt { get; }

    /// <summary>The MUD's text the password was typed at.</summary>
    public string PasswordPrompt { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    public partial string NamePattern { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    public partial string Character { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    public partial string PasswordPattern { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    public partial string Password { get; set; }

    /// <summary>Show the password in clear text (the eye toggle).</summary>
    [ObservableProperty] public partial bool RevealPassword { get; set; }

    /// <summary>The platform has a credential store (otherwise the password is kept only while azMUD runs).</summary>
    public bool CanSavePassword { get; }

    public string PasswordNote => CanSavePassword
        ? "The character and password are kept with the session (the password in the system's password store), never in the settings or packages."
        : "This system has no password store: the password is kept only while azMUD runs.";

    /// <summary>The choice (set by the buttons; <see cref="AutoLogChoice.NotNow"/> when the window is closed).</summary>
    public AutoLogChoice Choice { get; private set; }

    /// <summary>Raised when a button was pressed; the view closes the window.</summary>
    public event Action? CloseRequested;

    private bool CanCreate() =>
        !string.IsNullOrWhiteSpace(Character) && !string.IsNullOrEmpty(Password)
        && !string.IsNullOrWhiteSpace(NamePattern) && !string.IsNullOrWhiteSpace(PasswordPattern);

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private void Create() => Close(AutoLogChoice.Create);

    [RelayCommand]
    private void NotNow() => Close(AutoLogChoice.NotNow);

    [RelayCommand]
    private void Never() => Close(AutoLogChoice.Never);

    private void Close(AutoLogChoice choice)
    {
        Choice = choice;
        CloseRequested?.Invoke();
    }
}
