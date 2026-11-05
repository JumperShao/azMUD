using System.Collections.ObjectModel;
using AzMud.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The in-app help (#HELP, the Help menu): the user guide and the command reference of <see cref="HelpLibrary"/>,
/// searchable, with links between topics, Back and Forward through the topics read (cMUD's help browser has both), and
/// the online cMUD knowledge base for anything it does not have.
/// </summary>
public sealed partial class HelpViewModel : ViewModelBase
{
    private readonly HelpLibrary _library;
    private readonly Action<Uri> _openUri;
    private readonly List<HelpTopic> _history = [];
    private int _position = -1;
    private bool _navigating;

    public HelpViewModel(HelpLibrary library, Action<Uri> openUri)
    {
        _library = library;
        _openUri = openUri;
        Results = new ObservableCollection<HelpTopic>(library.Topics);
        SelectedTopic = ContentsTopic;
    }

    public ObservableCollection<HelpTopic> Results { get; }

    /// <summary>Help › Contents: the user guide's first topic (else the reference's category index).</summary>
    private HelpTopic? ContentsTopic =>
        _library.Topics.FirstOrDefault(t => t.Book == HelpLibrary.GuideBook && t.Title == HelpLibrary.WelcomeTopic)
        ?? _library.Topics.FirstOrDefault(t => t.Title.StartsWith("2. Category", StringComparison.Ordinal))
        ?? _library.Topics.FirstOrDefault();

    [ObservableProperty] public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading), nameof(Body), nameof(BookText))]
    public partial HelpTopic? SelectedTopic { get; set; }

    public string Heading => SelectedTopic?.Title ?? "No topic";

    public string Body => SelectedTopic?.Body ?? "";

    public string BookText => SelectedTopic is { } t
        ? t.Book == HelpLibrary.GuideBook ? "azMUD user guide" : $"zScript reference › {t.Book}"
        : "";

    /// <summary>The topics read before and after this one (Back and Forward), oldest first (tests).</summary>
    public IReadOnlyList<HelpTopic> History => _history;

    public bool CanGoBack => _position > 0;

    public bool CanGoForward => _position >= 0 && _position < _history.Count - 1;

    /// <summary>Shows the topic for <paramref name="topic"/> (#HELP topic); false (and the search filled in) when none matches.</summary>
    public bool Show(string? topic)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            SearchText = "";
            SelectedTopic = ContentsTopic;
            return true;
        }
        if (_library.Find(topic) is { } found)
        {
            SearchText = "";
            SelectedTopic = found;
            return true;
        }
        SearchText = topic.Trim();
        return false;
    }

    /// <summary>The topic a link names (a title, a #command, a %function), or null: such text is shown as a link.</summary>
    public HelpTopic? LinkTarget(string target) => _library.FindExact(target);

    /// <summary>A link was clicked: its topic is shown (the search is cleared when it hides it). False when it names none.</summary>
    public bool FollowLink(string? target)
    {
        if (target is null || LinkTarget(target) is not { } topic) return false;
        if (!Results.Contains(topic)) SearchText = "";
        SelectedTopic = topic;
        return true;
    }

    /// <summary>A link or the Contents button (its parameter: the topic).</summary>
    [RelayCommand]
    private void OpenTopic(string? target) => FollowLink(target);

    partial void OnSelectedTopicChanged(HelpTopic? value)
    {
        if (value is null || _navigating) return;
        if (_position >= 0 && ReferenceEquals(_history[_position], value)) return;
        // A new topic: the ones after the current are dropped, as in a browser.
        if (_position < _history.Count - 1) _history.RemoveRange(_position + 1, _history.Count - _position - 1);
        _history.Add(value);
        _position = _history.Count - 1;
        NotifyHistory();
    }

    /// <summary>Back: the topic read before this one.</summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void GoBack() => MoveTo(_position - 1);

    /// <summary>Forward: the topic read after this one (after Back).</summary>
    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void GoForward() => MoveTo(_position + 1);

    private void MoveTo(int position)
    {
        if (position < 0 || position >= _history.Count) return;
        _position = position;
        _navigating = true;
        try
        {
            var topic = _history[position];
            if (!Results.Contains(topic)) SearchText = "";
            SelectedTopic = topic;
        }
        finally { _navigating = false; }
        NotifyHistory();
    }

    private void NotifyHistory()
    {
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        GoBackCommand.NotifyCanExecuteChanged();
        GoForwardCommand.NotifyCanExecuteChanged();
    }

    partial void OnSearchTextChanged(string value)
    {
        var keep = SelectedTopic;
        Results.Clear();
        foreach (var t in _library.Search(value).Take(400)) Results.Add(t);
        // Searching shows the first match without making it a step of Back and Forward.
        var was = _navigating;
        _navigating = true;
        try { SelectedTopic = keep is not null && Results.Contains(keep) ? keep : Results.FirstOrDefault(); }
        finally { _navigating = was; }
    }

    /// <summary>Opens the online knowledge base (on the searched text or the topic).</summary>
    [RelayCommand]
    private void OpenOnline() => _openUri(HelpLibrary.OnlineUri(SearchText.Length > 0 ? SearchText : SelectedTopic?.Title));
}
