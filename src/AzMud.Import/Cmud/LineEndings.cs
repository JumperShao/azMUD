namespace AzMud.Import.Cmud;

/// <summary>Script line-ending conversion. cMUD stores scripts with CRLF; azMUD's model uses LF.</summary>
internal static class LineEndings
{
    public static string ToLf(string? s) => string.IsNullOrEmpty(s) ? s ?? "" : s.Replace("\r\n", "\n");

    public static string ToCrLf(string? s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        return s.Replace("\r\n", "\n").Replace("\n", "\r\n");
    }

    /// <summary>True when <paramref name="a"/> and <paramref name="b"/> differ only in CRLF vs LF.</summary>
    public static bool EquivalentIgnoringLineEndings(string? a, string? b) =>
        string.Equals(ToLf(a), ToLf(b), StringComparison.Ordinal);
}
