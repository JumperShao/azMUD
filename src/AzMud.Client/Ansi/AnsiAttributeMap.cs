namespace AzMud.Client.Ansi;

/// <summary>
/// What an ANSI attribute does on screen (cMUD's Preferences › ANSI Color › Attributes): "the following options can be
/// selected for any of the different ANSI code sequences".
/// </summary>
public enum AnsiAttributeAction
{
    /// <summary>The attribute is ignored.</summary>
    Disable,
    /// <summary>The colour is made brighter (cMUD's "Highlight color").</summary>
    Highlight,
    /// <summary>Brighter colour and a bold font: azMUD's (and zMUD's) default for bold.</summary>
    HighlightAndBold,
    /// <summary>A dim colour becomes bright, a bright one dim.</summary>
    ToggleBrightDim,
    Bold,
    Underline,
    Blink,
    Reverse,
    Italic,
    Strikeout,
}

/// <summary>
/// The mapping of the ANSI attributes bold (SGR 1), underline (4), blink (5), reverse (7) and strikeout (9): cMUD's
/// <c>ANSIBold</c>, <c>ANSIUnderline</c>, <c>ANSIBlink</c>, <c>ANSIReverse</c> and <c>ANSIStrike</c>.
/// </summary>
public sealed record AnsiAttributeMap(
    AnsiAttributeAction Bold = AnsiAttributeAction.HighlightAndBold,
    AnsiAttributeAction Underline = AnsiAttributeAction.Underline,
    AnsiAttributeAction Blink = AnsiAttributeAction.Blink,
    AnsiAttributeAction Reverse = AnsiAttributeAction.Reverse,
    AnsiAttributeAction Strike = AnsiAttributeAction.Strikeout)
{
    /// <summary>Every attribute as the MUD sent it (bold follows <see cref="AnsiParserOptions.BoldAsBright"/>).</summary>
    public static AnsiAttributeMap Identity { get; } = new();

    /// <summary>
    /// Nothing is remapped: the attributes keep their meaning and bold is either brighter-and-bold (the default) or bold
    /// only, which <see cref="AnsiParserOptions.BoldAsBright"/> already covers.
    /// </summary>
    public bool IsIdentity => Bold is AnsiAttributeAction.HighlightAndBold or AnsiAttributeAction.Bold
                              && Underline == AnsiAttributeAction.Underline && Blink == AnsiAttributeAction.Blink
                              && Reverse == AnsiAttributeAction.Reverse && Strike == AnsiAttributeAction.Strikeout;

    /// <summary>Bold brightens the colour (for the colour triggers' encoder).</summary>
    public bool BoldBrightens => Bold is AnsiAttributeAction.Highlight or AnsiAttributeAction.HighlightAndBold;
}
