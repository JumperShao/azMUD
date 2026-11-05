namespace AzMud.App.Preferences;

/// <summary>
/// azMUD's Agents category: the Claude assistant's preferences (<c>Claude/</c>, the chat pane). Shown only while the
/// Claude Code CLI is installed (<see cref="PreferenceDefinition.Feature"/> <see cref="ClaudeFeature"/>), so the
/// Preferences window does not offer options for something that is not there; <c>%pref</c> reads and writes them anyway.
/// Each has an All sessions value and a session's own.
/// </summary>
public sealed partial class PreferenceCatalog
{
    /// <summary>The feature the Agents preferences need: the Claude Code CLI found on this computer.</summary>
    public const string ClaudeFeature = "claude";

    public const string ClaudeModelId = "ClaudeModel";
    public const string ClaudeModelOtherId = "ClaudeModelOther";
    public const string ClaudeEffortId = "ClaudeEffort";
    public const string ClaudeScrollbackId = "ClaudeScrollback";
    public const string ClaudeTimeoutId = "ClaudeTimeout";
    public const string ClaudeLanguageId = "ClaudeLanguage";

    /// <summary>The language Claude writes new settings in (<c>ClaudeLanguage</c>).</summary>
    public static AzMud.Core.Model.ScriptLanguage ClaudeLanguage(PreferenceService prefs, AzMud.Core.Model.Profile? profile) =>
        prefs.Get(ClaudeLanguageId, profile) == "lua" ? AzMud.Core.Model.ScriptLanguage.Lua : AzMud.Core.Model.ScriptLanguage.ZScript;

    /// <summary>The <c>ClaudeModel</c> value that means "the model in <c>ClaudeModelOther</c>".</summary>
    public const string OtherModel = "other";

    /// <summary>
    /// The model a session's Claude assistant uses: null for Claude Code's own setting, an alias from <c>claude --help</c>
    /// (opus, sonnet, fable) or the id typed in <c>ClaudeModelOther</c>.
    /// </summary>
    public static string? ClaudeModel(PreferenceService prefs, AzMud.Core.Model.Profile? profile)
    {
        var model = prefs.Get(ClaudeModelId, profile);
        if (model == OtherModel) return prefs.Get(ClaudeModelOtherId, profile) is { Length: > 0 } other ? other : null;
        return model is "" or "default" ? null : model;
    }

    /// <summary>The effort level (<c>--effort</c>), or null for Claude Code's own setting.</summary>
    public static string? ClaudeEffort(PreferenceService prefs, AzMud.Core.Model.Profile? profile) =>
        prefs.Get(ClaudeEffortId, profile) is { Length: > 0 } e && e != "default" ? e : null;

    private static void Agents(List<PreferenceDefinition> l)
    {
        const string category = "Agents";
        const string page = "Claude";
        PreferenceDefinition Claude(string id, string label, PreferenceKind kind, string def) =>
            new(id, category, page, label, kind, def)
            {
                Feature = ClaudeFeature,
                Scope = PreferenceScope.ProfileWithAppDefault,
                AppStorage = AppSlot.Value(id),
                ProfileStorage = ProfileSlot.Option(Pref(id)),
                Target = PreferenceTarget.App,
                Keywords = "claude assistant ai agent",
            };
        l.Add(Claude(ClaudeModelId, "Model", PreferenceKind.Choice, "default") with
        {
            // The aliases claude --help names ('fable', 'opus', or 'sonnet'); any other model id goes in "Other model".
            Choices =
            [
                new("default", "Default (Claude Code's setting)"), new("opus", "Opus"), new("sonnet", "Sonnet"), new("fable", "Fable"),
                new(OtherModel, "Other (the model id below)"),
            ],
            Help = "Which model the Claude assistant asks for (Claude Code's --model). Default leaves it to Claude Code's own setting. The chat pane can switch the model for one chat.",
        });
        l.Add(Claude(ClaudeModelOtherId, "Other model", PreferenceKind.Text, "") with
        {
            AllowEmpty = true,
            Placeholder = "a model id, e.g. claude-sonnet-4-5",
            Help = "Used when Model is Other: any model name or id Claude Code accepts.",
        });
        l.Add(Claude(ClaudeEffortId, "Effort", PreferenceKind.Choice, "default") with
        {
            Choices =
            [
                new("default", "Default (Claude Code's setting)"), new("low", "Low"), new("medium", "Medium"), new("high", "High"),
                new("xhigh", "Extra high"), new("max", "Max"),
            ],
            Help = "How hard Claude thinks before it answers (Claude Code's --effort): more is slower and costs more.",
        });
        l.Add(Claude(ClaudeLanguageId, "Language of new settings", PreferenceKind.Choice, "zscript") with
        {
            Choices = [new("zscript", "zScript (matches cMUD and your existing packages)"), new("lua", "Lua")],
            Help = "Claude is expected to write Lua more reliably than zScript; zScript keeps new settings consistent with cMUD and your existing packages. Changes to an existing setting keep its language, and a request can ask for the other one.",
            Keywords = "claude assistant ai agent language lua zscript",
        });
        l.Add(Claude(ClaudeScrollbackId, "Let Claude see the scrollback", PreferenceKind.Bool, "1") with
        {
            Help = "Claude can read the session's recent output (lines shown while the MUD asked for a password are hidden, and the saved password is masked). Off, it sees only your messages, the variables and the settings.",
            Keywords = "claude assistant ai agent privacy output",
        });
        l.Add(Claude(ClaudeTimeoutId, "Stop Claude after", PreferenceKind.Integer, "3") with
        {
            Min = 1, Max = 30, Unit = "minutes without a sign of life",
            Help = "A turn that shows no progress for this long is stopped (the time you take to answer Allow or Deny does not count).",
        });
    }
}
