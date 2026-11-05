namespace AzMud.Mapper.Model;

/// <summary>
/// The type of a portal (<c>PortalTbl</c>), for the rooms that block it: a <see cref="Portal"/> (a portal item, such as
/// an Aardwolf player's <c>port &lt;key&gt;</c> map portals) cannot be used from a No Portal room, a <see cref="Recall"/>
/// (Aardwolf's <c>recall</c> and <c>home</c>) cannot be used from a No Recall room (<see cref="RoomTravelFlags"/>).
/// </summary>
public enum PortalType
{
    Portal,
    Recall,
}

/// <summary>
/// The No Portal, No Recall and Maze room flags: words in the room's user string (<c>ObjectTbl.UserStr</c>, cMUD's
/// <c>%roomflags</c>), so that cMUD, older azMUD versions and the player's scripts (<c>%pos("NoPortal", %roomflags())</c>)
/// see them as they always have. azMUD's pathfinder does not use a <see cref="PortalType.Portal"/> portal from a No Portal
/// room, nor a <see cref="PortalType.Recall"/> one from a No Recall room. A Maze room (azMUD's) is one whose exits cannot be
/// trusted: paths avoid mazes when they can, and a walk through one stops there for the player to find the way out
/// (<see cref="Services.MapService.PlanWalk(Pathing.MapPath, out AzMud.Core.Mapping.WalkStop, out bool)"/>).
/// </summary>
/// <remarks>
/// <para><b>Tokens.</b> The string is split into tokens at white space, commas and semicolons (a GMCP flag list arrives
/// comma-separated); a token is a word, optionally followed by a bracketed part that may hold separators of its own
/// (<c>NoPort(run 3n)</c>). A token is a flag when its word is the flag's word (case-insensitive) and nothing follows the
/// bracketed part: <c>NoPortal</c>, <c>noportal</c>, <c>NoPortal(home)</c> and the older form <c>NoPort(...)</c> are No
/// Portal; <c>NoRecall</c> and <c>NoRecall(...)</c> are No Recall; <c>NoPortalX</c> and <c>MyNoPortal</c> are neither.
/// The bracketed part is the player's (a 2021 map keeps the command to use instead there, e.g. <c>NoPortal(home)</c>);
/// azMUD ignores it.</para>
/// <para><b>Writing.</b> Setting a flag appends its word (<c>NoPortal</c>, <c>NoRecall</c>) after a space, leaving the
/// rest of the string as it was (<c>ImmortalHomes NoPortal</c>); clearing it removes every token of the flag (bracketed
/// ones too) with the separators after it (or, at the end, before it), and nothing else.</para>
/// </remarks>
public static class RoomTravelFlags
{
    /// <summary>The word azMUD writes for No Portal.</summary>
    public const string NoPortalWord = "NoPortal";

    /// <summary>The word azMUD writes for No Recall.</summary>
    public const string NoRecallWord = "NoRecall";

    /// <summary>The word azMUD writes for Maze.</summary>
    public const string MazeWord = "Maze";

    private static readonly string[] NoPortalWords = [NoPortalWord, "NoPort"];
    private static readonly string[] NoRecallWords = [NoRecallWord];
    private static readonly string[] MazeWords = [MazeWord];

    /// <summary>The room is No Portal: portal items cannot be used from it.</summary>
    public static bool IsNoPortal(string? userString) => Has(userString, NoPortalWords);

    /// <summary>The room is No Recall: recall (and <c>home</c>) cannot be used from it.</summary>
    public static bool IsNoRecall(string? userString) => Has(userString, NoRecallWords);

    /// <summary>The room is part of a maze: its exits are not to be trusted on a walk.</summary>
    public static bool IsMaze(string? userString) => Has(userString, MazeWords);

    /// <summary><paramref name="userString"/> with Maze set or cleared (see the remarks).</summary>
    public static string SetMaze(string? userString, bool on) => Set(userString ?? "", MazeWords, MazeWord, on);

    /// <summary>The flag that blocks portals of <paramref name="type"/>.</summary>
    public static bool Blocks(string? userString, PortalType type) =>
        type == PortalType.Recall ? IsNoRecall(userString) : IsNoPortal(userString);

    /// <summary><paramref name="userString"/> with No Portal set or cleared (see the remarks).</summary>
    public static string SetNoPortal(string? userString, bool on) => Set(userString ?? "", NoPortalWords, NoPortalWord, on);

    /// <summary><paramref name="userString"/> with No Recall set or cleared (see the remarks).</summary>
    public static string SetNoRecall(string? userString, bool on) => Set(userString ?? "", NoRecallWords, NoRecallWord, on);

    /// <summary>
    /// The bracketed No Portal (<paramref name="recall"/> false) or No Recall tokens of <paramref name="userString"/>, such
    /// as <c>NoPortal(home)</c>: clearing the flag removes them, and the command they carry may be used by the player's
    /// scripts, so the editor asks first.
    /// </summary>
    public static IReadOnlyList<string> BracketedTokens(string? userString, bool recall)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(userString)) return list;
        var words = recall ? NoRecallWords : NoPortalWords;
        foreach (var (start, length) in Tokens(userString))
        {
            var token = userString.AsSpan(start, length);
            if (Matches(token, words) && token.IndexOf('(') >= 0) list.Add(token.ToString());
        }
        return list;
    }

    private static bool Has(string? userString, string[] words)
    {
        if (string.IsNullOrEmpty(userString)) return false;
        foreach (var (start, length) in Tokens(userString))
            if (Matches(userString.AsSpan(start, length), words)) return true;
        return false;
    }

    private static string Set(string s, string[] words, string word, bool on)
    {
        if (on)
        {
            if (Has(s, words)) return s;
            return s.Length == 0 ? word : IsSeparator(s[^1]) ? s + word : s + " " + word;
        }
        var spans = Tokens(s).Where(t => Matches(s.AsSpan(t.Start, t.Length), words)).ToList();
        if (spans.Count == 0) return s;
        // From the last token back, so that the earlier spans stay where they are.
        for (var k = spans.Count - 1; k >= 0; k--)
        {
            var (start, length) = spans[k];
            var end = start + length;
            var after = end;
            while (after < s.Length && IsSeparator(s[after])) after++;
            if (after > end && after < s.Length) s = s.Remove(start, after - start); // the separators after it
            else
            {
                // The last token: the separators before it go (and any after it, at the end of the string).
                var before = start;
                while (before > 0 && IsSeparator(s[before - 1])) before--;
                s = s.Remove(before, after - before);
            }
        }
        return s;
    }

    private static bool Matches(ReadOnlySpan<char> token, string[] words)
    {
        foreach (var w in words)
        {
            if (!token.StartsWith(w, StringComparison.OrdinalIgnoreCase)) continue;
            if (token.Length == w.Length) return true;
            // The word, then one bracketed part that ends the token.
            if (token[w.Length] == '(' && ClosingBracket(token, w.Length) == token.Length - 1) return true;
        }
        return false;
    }

    /// <summary>The index of the bracket that closes the one at <paramref name="open"/>, or -1.</summary>
    private static int ClosingBracket(ReadOnlySpan<char> s, int open)
    {
        var depth = 0;
        for (var i = open; i < s.Length; i++)
        {
            if (s[i] == '(') depth++;
            else if (s[i] == ')' && --depth == 0) return i;
        }
        return -1;
    }

    private static bool IsSeparator(char c) => char.IsWhiteSpace(c) || c is ',' or ';';

    /// <summary>The tokens of <paramref name="s"/> (start, length): runs of non-separators, brackets holding separators.</summary>
    private static List<(int Start, int Length)> Tokens(string s)
    {
        var list = new List<(int, int)>();
        var i = 0;
        while (i < s.Length)
        {
            while (i < s.Length && IsSeparator(s[i])) i++;
            if (i >= s.Length) break;
            var start = i;
            var depth = 0;
            while (i < s.Length && (depth > 0 || !IsSeparator(s[i])))
            {
                if (s[i] == '(') depth++;
                else if (s[i] == ')' && depth > 0) depth--;
                i++;
            }
            list.Add((start, i - start));
        }
        return list;
    }
}
