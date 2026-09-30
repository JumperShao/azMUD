using System.ComponentModel;
using System.Text.RegularExpressions;
using AMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace AMud.App.Views;

/// <summary>The command reference window: renders a topic's Markdown (headings, lists, tables, code, bold) as text.</summary>
public partial class HelpWindow : Window
{
    private HelpViewModel? _subscribed;

    public HelpWindow()
    {
        InitializeComponent();
        Opened += (_, _) => SearchBox.Focus();
    }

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

    /// <summary>`code` in the monospace font, **bold** in bold, _italic_ and *italic* in italics.</summary>
    private static void AddInlines(SelectableTextBlock block, string text, FontFamily mono)
    {
        block.Inlines ??= new InlineCollection();
        foreach (Match m in Regex.Matches(text, @"`([^`]+)`|\*\*([^*]+)\*\*|(?<![\w])_([^_]+)_(?![\w])|(?<![\w*])\*([^*\s][^*]*)\*(?![\w*])|([^`*_]+|[`*_])"))
        {
            if (m.Groups[1].Success) block.Inlines.Add(new Run(m.Groups[1].Value) { FontFamily = mono });
            else if (m.Groups[2].Success) block.Inlines.Add(new Run(m.Groups[2].Value) { FontWeight = FontWeight.Bold });
            else if (m.Groups[3].Success) block.Inlines.Add(new Run(m.Groups[3].Value) { FontStyle = FontStyle.Italic });
            else if (m.Groups[4].Success) block.Inlines.Add(new Run(m.Groups[4].Value) { FontStyle = FontStyle.Italic });
            else block.Inlines.Add(new Run(m.Value));
        }
    }
}
