using System.Collections.ObjectModel;
using AMud.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>
/// The in-app command reference (#HELP, Help › Commands and Functions): the topics of <see cref="HelpLibrary"/>, searchable,
/// with the online cMUD knowledge base for anything it does not have.
/// </summary>
public sealed partial class HelpViewModel : ViewModelBase
{
    private readonly HelpLibrary _library;
    private readonly Action<Uri> _openUri;

    public HelpViewModel(HelpLibrary library, Action<Uri> openUri)
    {
        _library = library;
        _openUri = openUri;
        Results = new ObservableCollection<HelpTopic>(library.Topics);
        SelectedTopic = library.Topics.FirstOrDefault(t => t.Title.StartsWith("2. Category", StringComparison.Ordinal)) ?? library.Topics.FirstOrDefault();
    }

    public ObservableCollection<HelpTopic> Results { get; }

    [ObservableProperty] public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading), nameof(Body), nameof(BookText))]
    public partial HelpTopic? SelectedTopic { get; set; }

    public string Heading => SelectedTopic?.Title ?? "No topic";

    public string Body => SelectedTopic?.Body ?? "";

    public string BookText => SelectedTopic is { } t ? $"zScript reference › {t.Book}" : "";

    /// <summary>Shows the topic for <paramref name="topic"/> (#HELP topic); false (and the search filled in) when none matches.</summary>
    public bool Show(string? topic)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            SearchText = "";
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

    partial void OnSearchTextChanged(string value)
    {
        var keep = SelectedTopic;
        Results.Clear();
        foreach (var t in _library.Search(value).Take(400)) Results.Add(t);
        SelectedTopic = keep is not null && Results.Contains(keep) ? keep : Results.FirstOrDefault();
    }

    /// <summary>Opens the online knowledge base (on the searched text or the topic).</summary>
    [RelayCommand]
    private void OpenOnline() => _openUri(HelpLibrary.OnlineUri(SearchText.Length > 0 ? SearchText : SelectedTopic?.Title));
}
