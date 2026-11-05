using System.ComponentModel;
using System.Text.RegularExpressions;
using AzMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace AzMud.App.Views;

/// <summary>
/// The help window: renders a topic's Markdown (headings, lists, tables, code, bold) as text, with its links to other
/// topics (<c>[text](topic)</c>, and a <c>#command</c> or <c>%function</c> in backticks that has a topic) clickable;
/// Back and Forward (⌘[ and ⌘], Alt+Left and Alt+Right elsewhere) go through the topics read.
/// </summary>
public partial class HelpWindow : Window
{
    private HelpViewModel? _subscribed;

    public HelpWindow()
    {
        InitializeComponent();
        Opened += (_, _) => SearchBox.Focus();
        var mac = AzMud.App.Services.PlatformInfo.IsMacOS;
        KeyBindings.Add(new Avalonia.Input.KeyBinding
        {
            Gesture = mac ? new Avalonia.Input.KeyGesture(Avalonia.Input.Key.OemOpenBrackets, Avalonia.Input.KeyModifiers.Meta)
                : new Avalonia.Input.KeyGesture(Avalonia.Input.Key.Left, Avalonia.Input.KeyModifiers.Alt),
            Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => _subscribed?.GoBackCommand.Execute(null)),
        });
        KeyBindings.Add(new Avalonia.Input.KeyBinding
        {
            Gesture = mac ? new Avalonia.Input.KeyGesture(Avalonia.Input.Key.OemCloseBrackets, Avalonia.Input.KeyModifiers.Meta)
                : new Avalonia.Input.KeyGesture(Avalonia.Input.Key.Right, Avalonia.Input.KeyModifiers.Alt),
            Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => _subscribed?.GoForwardCommand.Execute(null)),
        });
    }

    /// <summary>The links of the topic shown, in order (tests): their text and what they open.</summary>
    public IReadOnlyList<(string Text, string Target)> Links => _links;

    private readonly List<(string Text, string Target)> _links = [];

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is { } old) old.PropertyChanged -= OnViewModelChanged;
        _subscribed = DataContext as HelpViewModel;
        if (_subscribed is { } vm) vm.PropertyChanged += OnViewModelChanged;
        Render();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HelpViewModel.Body)) Render();
    }

    /// <summary>The rendered paragraphs of the topic (tests).</summary>
    public StackPanel BodyPanel => Body;

    private void Render()
    {
        Body.Children.Clear();
        _links.Clear();
        TopicScroller.Offset = default;
        if (_subscribed?.Body is not { Length: > 0 } markdown) return;
        var mono = this.TryFindResource("MonospaceFontFamily", out var f) && f is FontFamily family ? family : new FontFamily("monospace");
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var paragraph = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                Flush(paragraph);
                var code = new List<string>();
                for (i++; i < lines.Length && !lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal); i++) code.Add(lines[i]);
                Body.Children.Add(new Border
                {
                    Classes = { "helpCode" },
                    Child = new SelectableTextBlock { Text = string.Join('\n', code), FontFamily = mono, TextWrapping = TextWrapping.NoWrap },
                });
                continue;
            }
            if (line.StartsWith('|'))
            {
                Flush(paragraph);
                var table = new List<string>();
                for (; i < lines.Length && lines[i].StartsWith('|'); i++)
                    if (!Regex.IsMatch(lines[i], @"^\|[\s:|-]+\|?\s*$")) table.Add(lines[i].Trim().Trim('|').Replace(" | ", "  │  ").Replace("`", ""));
                i--;
                Body.Children.Add(new SelectableTextBlock { Text = string.Join('\n', table), FontFamily = mono, TextWrapping = TextWrapping.Wrap, Classes = { "helpTable" } });
                continue;
            }
            if (line.StartsWith('#'))
            {
                Flush(paragraph);
                var heading = new SelectableTextBlock { Classes = { "helpSubheading" } };
                AddInlines(heading, line.TrimStart('#').Trim(), mono);
                Body.Children.Add(heading);
                continue;
            }
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal) || Regex.IsMatch(trimmed, @"^\d+\.\s"))
            {
                Flush(paragraph);
                var indent = (line.Length - trimmed.Length) / 2;
                var bullet = trimmed[0] is '-' or '*' ? "•  " + trimmed[2..] : trimmed;
                var item = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Avalonia.Thickness(8 + indent * 16, 0, 0, 0) };
                AddInlines(item, bullet, mono);
                Body.Children.Add(item);
                continue;
            }
            if (line.Trim().Length == 0 || line.Trim() == "---") Flush(paragraph);
            else paragraph.Add(line.Trim());
        }
        Flush(paragraph);

        void Flush(List<string> p)
        {
            if (p.Count == 0) return;
            var block = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
            AddInlines(block, string.Join(' ', p), mono);
            Body.Children.Add(block);
            p.Clear();
        }
    }

    /// <summary>
    /// `code` in the monospace font (a link when it is a <c>#command</c> or <c>%function</c> with a topic), **bold** in bold,
    /// _italic_ and *italic* in italics, and [text](topic) as a link to the topic.
    /// </summary>
    private void AddInlines(SelectableTextBlock block, string text, FontFamily mono)
    {
        block.Inlines ??= new InlineCollection();
        foreach (Match m in Regex.Matches(text, @"\[([^\]]+)\]\(([^)]+)\)|`([^`]+)`|\*\*([^*]+)\*\*|(?<![\w])_([^_]+)_(?![\w])|(?<![\w*])\*([^*\s][^*]*)\*(?![\w*])|([^`*_\[]+|[`*_\[])"))
        {
            if (m.Groups[1].Success)
            {
                var target = m.Groups[2].Value.Trim();
                if (target.StartsWith("http", StringComparison.OrdinalIgnoreCase) || _subscribed?.LinkTarget(target) is null)
                    block.Inlines.Add(new Run(m.Groups[1].Value)); // not a topic: the text alone
                else block.Inlines.Add(Link(m.Groups[1].Value, target, null));
                continue;
            }
            if (m.Groups[3].Success)
            {
                var code = m.Groups[3].Value;
                if (code.Length > 1 && code[0] is '#' or '%' && Regex.IsMatch(code, @"^[#%][A-Za-z][\w]*$") && _subscribed?.LinkTarget(code) is { } topic
                    && !ReferenceEquals(topic, _subscribed.SelectedTopic))
                    block.Inlines.Add(Link(code, code, mono));
                else block.Inlines.Add(new Run(code) { FontFamily = mono });
                continue;
            }
            if (m.Groups[4].Success) block.Inlines.Add(new Run(m.Groups[4].Value) { FontWeight = FontWeight.Bold });
            else if (m.Groups[5].Success) block.Inlines.Add(new Run(m.Groups[5].Value) { FontStyle = FontStyle.Italic });
            else if (m.Groups[6].Success) block.Inlines.Add(new Run(m.Groups[6].Value) { FontStyle = FontStyle.Italic });
            else block.Inlines.Add(new Run(m.Value));
        }
    }

    /// <summary>A clickable link to the topic <paramref name="target"/>, in the accent colour and underlined.</summary>
    private InlineUIContainer Link(string text, string target, FontFamily? font)
    {
        _links.Add((text, target));
        var label = new TextBlock
        {
            Text = text,
            Classes = { "helpLink" },
            TextDecorations = TextDecorations.Underline,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            Tag = target,
        };
        if (font is not null) label.FontFamily = font;
        if (this.TryFindResource("MudLinkBrush", ActualThemeVariant, out var accent) && accent is IBrush brush) label.Foreground = brush;
        label.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            _subscribed?.FollowLink(target);
        };
        return new InlineUIContainer(label) { BaselineAlignment = BaselineAlignment.TextBottom };
    }
}
