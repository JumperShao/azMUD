namespace AzMud.ZScript.Runtime;

/// <summary>Names of cMUD's predefined <c>%variables</c> (docs/reference/zscript-functions.md §2).</summary>
internal static class Predefined
{
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "action", "caption", "char", "class", "cr", "crlf", "lf", "cmud", "zmud", "context", "ctime", "curwin",
        "curwinid", "def", "host", "i", "j", "ioresult", "ip", "key", "lastcom", "lastcom2", "lastcom3",
        "lastinput", "lastin2", "line", "line2", "line3", "linecol", "module", "mud", "mxp", "names", "null",
        "pass", "port", "rec", "repeatnum", "secs", "selected", "selline", "selpos", "selword", "session",
        "sessionnum", "tick", "title", "trigger", "val", "version", "window", "windowid", "zmap", "gmcp",
        "gmcp_errors",
    };

    /// <summary>The names (without <c>%</c>), for completion.</summary>
    public static IReadOnlyCollection<string> AllNames => Names;

    /// <summary>
    /// Predefined variables whose value can be a record, so that <c>%name.key</c> reads a field. <c>%i</c>/<c>%j</c>:
    /// cMUD 3.x "%i.key still performs a key lookup" (<c>#forall %gmcp.char.items.list.items {#print {%i.id}}</c>).
    /// </summary>
    private static readonly HashSet<string> Records = new(StringComparer.OrdinalIgnoreCase)
    {
        "gmcp", "gmcp_errors", "mxp", "mud", "rec", "i", "j",
    };

    /// <summary>True if <paramref name="name"/> is a predefined variable (including <c>%param1</c>, <c>%t1</c>, <c>%x1</c>).</summary>
    public static bool IsVariable(string name)
    {
        if (Names.Contains(name)) return true;
        return IsIndexed(name, "param", out _) || IsIndexed(name, "t", out _) || IsIndexed(name, "x", out _);
    }

    public static bool HasFields(string name) => Records.Contains(name);

    /// <summary>Parses names such as <c>param3</c>, <c>t12</c>, <c>x1</c>.</summary>
    public static bool IsIndexed(string name, string prefix, out int index)
    {
        index = 0;
        return name.Length > prefix.Length && name.Length <= prefix.Length + 2 &&
               name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
               int.TryParse(name.AsSpan(prefix.Length), out index) && index is >= 1 and <= 99;
    }
}
