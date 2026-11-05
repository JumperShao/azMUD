using AzMud.Core.Model;

namespace AzMud.App.Spelling;

/// <summary>A word the spell checker marks: where it is in the text, the word, and why.</summary>
/// <param name="IsName">A #command, %function, @variable or alias that does not exist (no suggestions), rather than a misspelled word.</param>
public readonly record struct Misspelling(int Start, int Length, string Word, bool IsName = false);

/// <summary>
/// cMUD's command-line spell checking (Preferences › Spelling): which words of a command line are misspelled. Script
/// syntax is not text to check: #commands, %functions, @variables, $locals, speedwalks (.3n2e), numbers, web and
/// e-mail addresses and paths are skipped, unless the options ask for #commands, %functions, @variables or the first
/// word (as an alias) to be checked against what exists. <see cref="IgnoreFirst"/> skips the first word (usually a MUD
/// command such as tell or say).
/// </summary>
public sealed class CommandLineSpelling
{
    private readonly Lazy<ISpellChecker> _checker;

    public CommandLineSpelling(ISpellChecker checker) => _checker = new Lazy<ISpellChecker>(checker);

    /// <summary>A checker made when it is first needed (the dictionary is loaded then).</summary>
    public CommandLineSpelling(Func<ISpellChecker> checker) => _checker = new Lazy<ISpellChecker>(checker);

    private static readonly Lazy<string[]> Commands = new(() => AzMud.ZScript.ZScriptEngine.CommandNames.Select(n => n.TrimStart('#')).ToArray());
    private static readonly Lazy<HashSet<string>> Functions = new(() =>
        new HashSet<string>(AzMud.ZScript.ZScriptEngine.FunctionNames.Select(n => n.TrimStart('%')), StringComparer.OrdinalIgnoreCase));

    public ISpellChecker Checker => _checker.Value;

    /// <summary>cMUD's <c>SpellCheck</c>: checking is on.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary><c>IgnoreFirst</c>: the first word is not checked.</summary>
    public bool IgnoreFirst { get; set; }

    /// <summary><c>SpellVars</c>: an @variable the session does not have is marked.</summary>
    public bool CheckVariables { get; set; }

    /// <summary><c>SpellAliases</c>: the first word is fine when it is an alias.</summary>
    public bool CheckAliases { get; set; }

    /// <summary><c>SpellCommands</c>: a #command azMUD does not know is marked.</summary>
    public bool CheckCommands { get; set; }

    /// <summary><c>SpellFunctions</c>: a %function azMUD (or the session) does not know is marked.</summary>
    public bool CheckFunctions { get; set; }

    /// <summary>The session whose aliases, variables and functions count (null: none).</summary>
    public Func<Profile?>? ProfileSource { get; set; }

    /// <summary>cMUD's <c>AutoCorrect</c>: words of <see cref="AutoCorrections"/> are replaced as they are typed.</summary>
    public bool AutoCorrect { get; set; }

    /// <summary>The auto-correct list (the <c>AutoCorrectList</c> preference): typo → correction.</summary>
    public IReadOnlyDictionary<string, string> AutoCorrections { get; set; } = new Dictionary<string, string>();

    /// <summary>Adds a typo and its correction to the list (the suggestions' Auto-Correct menu); set by the session.</summary>
    public Action<string, string>? AddAutoCorrection { get; set; }

    /// <summary>
    /// Auto-correct (cMUD's Auto Correct): when the word that ends at <paramref name="end"/> (where a space or punctuation
    /// was just typed, or the end of the line at Enter) is in the list, the text with it replaced and how far the text
    /// after it moved; null when nothing is replaced. Only words the spell checker would check are corrected (not
    /// #commands, @variables, speedwalks, addresses…), and not the first word with <see cref="IgnoreFirst"/>.
    /// </summary>
    public (string Text, int Shift)? Correct(string text, int end)
    {
        if (!Enabled || !AutoCorrect || AutoCorrections.Count == 0 || end <= 0 || end > text.Length) return null;
        var tokenStart = end;
        while (tokenStart > 0 && !char.IsWhiteSpace(text[tokenStart - 1]) && text[tokenStart - 1] != ';') tokenStart--;
        if (tokenStart == end) return null;
        var token = text[tokenStart..end];
        if (token[0] is '#' or '%' or '@' or '$' or '.' or '!' or '>' or '`' or '~' or ':' or '<' or '{' or '(' or '[') return null;
        if (token.Contains("://", StringComparison.Ordinal) || token.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            || token.Contains('@') || token.Contains('/') || token.Contains('\\') || token.Contains('_') || token.Any(char.IsDigit))
            return null;
        // The word: the letters (and inner apostrophes) that end the token, as Check splits it.
        var wordEnd = end;
        while (wordEnd > tokenStart && !char.IsLetter(text[wordEnd - 1])) wordEnd--;
        if (wordEnd != end && text[wordEnd..end].Any(c => c != '\'' && !char.IsPunctuation(c))) return null;
        var wordStart = wordEnd;
        while (wordStart > tokenStart && (char.IsLetter(text[wordStart - 1]) || text[wordStart - 1] == '\'' && wordStart - 1 > tokenStart && char.IsLetter(text[wordStart - 2])))
            wordStart--;
        if (wordStart == wordEnd) return null;
        if (IgnoreFirst && IsFirstWord(text, tokenStart)) return null;
        var word = text[wordStart..wordEnd];
        if (AutoCorrectList.Find(AutoCorrections, word) is not { } correction || correction == word) return null;
        return (text[..wordStart] + correction + text[wordEnd..], correction.Length - word.Length);
    }

    /// <summary>True when the token at <paramref name="start"/> is the first word of its command.</summary>
    private static bool IsFirstWord(string text, int start)
    {
        for (var i = start - 1; i >= 0; i--)
        {
            if (text[i] is ';' or '\n') return true;
            if (!char.IsWhiteSpace(text[i])) return false;
        }
        return true;
    }

    /// <summary>The misspelled words of <paramref name="text"/>, in order.</summary>
    public IReadOnlyList<Misspelling> Check(string text)
    {
        var result = new List<Misspelling>();
        if (!Enabled || text.Length == 0) return result;
        var profile = ProfileSource?.Invoke();
        var first = true;
        var i = 0;
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i]) || text[i] == ';')
            {
                if (text[i] == ';' || text[i] == '\n') first = true; // a new command
                i++;
                continue;
            }
            var start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != ';') i++;
            CheckToken(text, start, i - start, first, profile, result);
            first = false;
        }
        return result;
    }

    private void CheckToken(string text, int start, int length, bool first, Profile? profile, List<Misspelling> result)
    {
        var token = text.Substring(start, length);
        switch (token[0])
        {
            case '#':
                if (CheckCommands && Name(token, 1) is { Length: > 0 } command && !char.IsDigit(command[0])
                    && !Commands.Value.Any(c => c.StartsWith(command, StringComparison.OrdinalIgnoreCase)))
                    result.Add(new Misspelling(start, command.Length + 1, token[..(command.Length + 1)], IsName: true));
                return;
            case '%':
                if (CheckFunctions && Name(token, 1) is { Length: > 0 } function && !char.IsDigit(function[0])
                    && !Functions.Value.Contains(function) && profile?.FindFunction(function) is null)
                    result.Add(new Misspelling(start, function.Length + 1, token[..(function.Length + 1)], IsName: true));
                return;
            case '@':
                if (CheckVariables && profile is not null && Name(token, 1) is { Length: > 0 } variable && profile.ResolveVariable(variable) is null)
                    result.Add(new Misspelling(start, variable.Length + 1, token[..(variable.Length + 1)], IsName: true));
                return;
            case '$' or '.' or '!' or '>' or '`' or '~' or ':' or '<' or '{' or '(' or '[':
                return; // locals, speedwalks, history, map directions, verbatim lines, markup and expressions
        }
        if (token.Contains("://", StringComparison.Ordinal) || token.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            || token.Contains('@') || token.Contains('/') || token.Contains('\\') || token.Contains('_') || token.Any(char.IsDigit))
            return;
        if (first && CheckAliases && profile?.FindAlias(Name(token, 0)) is not null) return;
        if (first && IgnoreFirst) return;
        // The letter words in the token ("don't," checks don't; "north-east" checks north and east).
        var i = 0;
        while (i < token.Length)
        {
            if (!char.IsLetter(token[i]))
            {
                i++;
                continue;
            }
            var s = i;
            while (i < token.Length && (char.IsLetter(token[i]) || token[i] == '\'' && i + 1 < token.Length && char.IsLetter(token[i + 1]))) i++;
            var word = token[s..i];
            if (word.Length > 1 && !Checker.Check(word)) result.Add(new Misspelling(start + s, word.Length, word));
        }
    }

    /// <summary>The name at <paramref name="from"/>: letters, digits and the path characters of a variable.</summary>
    private static string Name(string token, int from)
    {
        var end = from;
        while (end < token.Length && (char.IsLetterOrDigit(token[end]) || token[end] is '_' || token[end] == '/' && end > from)) end++;
        return token[from..end];
    }

    /// <summary>Suggestions for a misspelled word (none for an unknown name).</summary>
    public IReadOnlyList<string> Suggest(Misspelling misspelling) => misspelling.IsName ? [] : Checker.Suggest(misspelling.Word);
}
