using System.Xml;
using AMud.Core.Model;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Platform;

namespace AMud.App.Controls;

/// <summary>
/// Script editor used by the settings editor. Wraps AvaloniaEdit's <see cref="TextEditor"/> and exposes a bindable
/// <see cref="Text"/>. <see cref="Language"/> selects the highlighting definition (see <see cref="ScriptHighlighting"/>);
/// this is the seam for richer editing later (completion, error squiggles from the script engines, etc).
/// </summary>
public sealed class ScriptEditor : UserControl
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<ScriptEditor, string?>(nameof(Text), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<ScriptLanguage> LanguageProperty =
        AvaloniaProperty.Register<ScriptEditor, ScriptLanguage>(nameof(Language));

    public static readonly StyledProperty<bool> ShowLineNumbersProperty =
        AvaloniaProperty.Register<ScriptEditor, bool>(nameof(ShowLineNumbers), true);

    private readonly TextEditor _editor;
    private bool _syncing;

    public ScriptEditor()
    {
        _editor = new TextEditor
        {
            ShowLineNumbers = true,
            LineNumbersMargin = new Thickness(6, 0, 8, 0),
            WordWrap = false,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            SyntaxHighlighting = ScriptHighlighting.For(ScriptLanguage.ZScript),
        };
        _editor.Options.ConvertTabsToSpaces = true;
        _editor.Options.IndentationSize = 2;
        _editor.Classes.Add("script");
        _editor.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            _syncing = true;
            try { SetCurrentValue(TextProperty, _editor.Text); }
            finally { _syncing = false; }
        };
        Content = _editor;
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public ScriptLanguage Language { get => GetValue(LanguageProperty); set => SetValue(LanguageProperty, value); }
    public bool ShowLineNumbers { get => GetValue(ShowLineNumbersProperty); set => SetValue(ShowLineNumbersProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty && !_syncing)
        {
            var text = Text ?? "";
            if (_editor.Text != text)
            {
                _syncing = true;
                try { _editor.Text = text; }
                finally { _syncing = false; }
            }
        }
        else if (change.Property == LanguageProperty) _editor.SyntaxHighlighting = ScriptHighlighting.For(Language);
        else if (change.Property == ShowLineNumbersProperty) _editor.ShowLineNumbers = ShowLineNumbers;
    }
}

/// <summary>Loads the bundled .xshd highlighting definitions (Assets/Highlighting) once per language.</summary>
public static class ScriptHighlighting
{
    private static readonly Dictionary<ScriptLanguage, IHighlightingDefinition?> Cache = new();

    public static IHighlightingDefinition? For(ScriptLanguage language)
    {
        if (Cache.TryGetValue(language, out var def)) return def;
        var file = language switch
        {
            ScriptLanguage.Lua => "Lua.xshd",
            _ => "ZScript.xshd",
        };
        try
        {
            using var stream = AssetLoader.Open(new Uri($"avares://AMud.App/Assets/Highlighting/{file}"));
            using var reader = XmlReader.Create(stream);
            def = HighlightingLoader.Load(reader, HighlightingManager.Instance);
        }
        catch (Exception ex) when (ex is IOException or XmlException or HighlightingDefinitionInvalidException)
        {
            System.Diagnostics.Trace.WriteLine($"aMUD: highlighting {file} failed: {ex.Message}");
            def = null;
        }
        Cache[language] = def;
        return def;
    }
}
