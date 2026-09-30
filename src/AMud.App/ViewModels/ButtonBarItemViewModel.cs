using System.Globalization;
using AMud.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>
/// A <see cref="Button"/> setting shown in the button bar above the command line: a push, toggle or multi-state button, a
/// separator, or a menu button that opens a menu of the <see cref="MenuItem"/> settings in its class (sub-menus from
/// <see cref="MenuItem.SubMenuClass"/>). Captions are expanded (<c>HP @hp</c>) as cMUD does.
/// </summary>
/// <remarks>
/// A multi-state button's states come from its settings as #BUTTON defines them: <see cref="Button.OffCaption"/> (the
/// "on caption") is a string list of the states' captions and <see cref="Button.OffScript"/> (the "off command") a
/// string list of their commands. A click moves to the next state (wrapping) and runs that state's command; the state
/// number (0 = the first state) is written to <see cref="Button.Variable"/>, and a script changing the variable changes
/// the state. A multi-state button without states behaves like a push button. A toggle button keeps 1/0 in its variable.
/// </remarks>
public sealed partial class ButtonBarItemViewModel : ViewModelBase
{
    private readonly Action<string, ScriptLanguage> _run;
    private readonly Func<string, string>? _expand;
    private readonly Action<string, string>? _setVariable;
    private readonly Action<string>? _menuCaption;
    private IReadOnlyList<ButtonMenuItemViewModel>? _menuItems;
    private readonly IReadOnlyList<string> _stateCaptions;
    private readonly IReadOnlyList<string> _stateScripts;

    public ButtonBarItemViewModel(Button model, Action<string, ScriptLanguage> run, Func<string, string>? expand = null,
        Action<string, string>? setVariable = null, Action<string>? menuCaption = null)
    {
        Model = model;
        _run = run;
        _expand = expand;
        _setVariable = setVariable;
        _menuCaption = menuCaption;
        if (model.Type == ButtonType.MultiState)
        {
            _stateCaptions = SplitList(model.OffCaption);
            _stateScripts = SplitList(model.OffScript);
        }
        else _stateCaptions = _stateScripts = [];
        ReadVariable();
    }

    public Button Model { get; }

    public bool IsSeparator => Model.Type == ButtonType.Separator;

    public bool IsMenu => Model.Type == ButtonType.Menu;

    /// <summary>Push, toggle or multi-state: an ordinary button.</summary>
    public bool IsPlainButton => !IsSeparator && !IsMenu;

    /// <summary>The number of states of a multi-state button (0 for other buttons).</summary>
    public int StateCount => Math.Max(_stateCaptions.Count, _stateScripts.Count);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption), nameof(ToolTip))]
    public partial bool IsOn { get; set; }

    /// <summary>A multi-state button's current state (0-based).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption), nameof(ToolTip))]
    public partial int State { get; set; }

    public string Caption => Expand(RawCaption);

    private string RawCaption
    {
        get
        {
            if (Model.IsToggle && IsOn && !string.IsNullOrEmpty(Model.OffCaption)) return Model.OffCaption!;
            if (StateCount > 0 && State < _stateCaptions.Count && _stateCaptions[State].Length > 0) return _stateCaptions[State];
            return string.IsNullOrEmpty(Model.Caption) ? Model.Name : Model.Caption;
        }
    }

    /// <summary>The button's tooltip (expanded), or else the script it runs.</summary>
    public string ToolTip => !string.IsNullOrEmpty(Model.ToolTip) ? Expand(Model.ToolTip)
        : Model.IsToggle && IsOn ? Model.OffScript ?? ""
        : StateCount > 0 ? $"State {State + 1} of {StateCount}" : Model.Script;

    /// <summary>For a menu button: the enabled menu items of its class, in order (built when first shown).</summary>
    public IReadOnlyList<ButtonMenuItemViewModel> MenuItems => _menuItems ??=
        IsMenu ? ButtonMenuItemViewModel.ForClass(Model.Parent, _run, 0, _expand, _menuCaption) : [];

    [RelayCommand]
    private void Click()
    {
        if (Model.IsToggle)
        {
            _run(IsOn ? Model.OffScript ?? "" : Model.Script, Model.Language);
            IsOn = !IsOn;
            WriteVariable(IsOn ? "1" : "0");
        }
        else if (StateCount > 0)
        {
            State = (State + 1) % StateCount;
            var script = State < _stateScripts.Count && _stateScripts[State].Length > 0 ? _stateScripts[State] : Model.Script;
            if (script.Length > 0) _run(script, Model.Language);
            WriteVariable(State.ToString(CultureInfo.InvariantCulture));
        }
        else if (!IsSeparator) _run(Model.Script, Model.Language);
    }

    /// <summary>A variable changed: the button follows its state variable.</summary>
    public void OnVariableChanged(Variable variable)
    {
        if (Model.Variable is { Length: > 0 } name && string.Equals(variable.Name, name.TrimStart('@'), StringComparison.OrdinalIgnoreCase))
            Apply(variable.Value);
    }

    /// <summary>Re-expands the caption (variables it refers to may have changed).</summary>
    public void RefreshCaption()
    {
        if (RawCaption.IndexOfAny(['@', '%', '$']) >= 0) OnPropertyChanged(nameof(Caption));
        if (Model.ToolTip?.IndexOfAny(['@', '%', '$']) >= 0) OnPropertyChanged(nameof(ToolTip));
    }

    /// <summary>The bar is being rebuilt.</summary>
    public void Detach() => _menuItems = null;

    private void ReadVariable()
    {
        if (Model.Variable is not { Length: > 0 } name) return;
        var root = Model.Parent;
        while (root?.Parent is not null) root = root.Parent;
        if (root?.Descendants().OfType<Variable>().FirstOrDefault(v => string.Equals(v.Name, name.TrimStart('@'), StringComparison.OrdinalIgnoreCase)) is { } variable)
            Apply(variable.Value);
    }

    private void Apply(string? value)
    {
        if (!int.TryParse(value?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) n = 0;
        if (Model.IsToggle) IsOn = n != 0;
        else if (StateCount > 0) State = Math.Clamp(n, 0, StateCount - 1);
    }

    private void WriteVariable(string value)
    {
        if (Model.Variable is { Length: > 0 } name) _setVariable?.Invoke(name.TrimStart('@'), value);
    }

    private string Expand(string text) => _expand is null || text.IndexOfAny(['@', '%', '$']) < 0 ? text : _expand(text);

    /// <summary>Splits a cMUD string list (<c>a|b|{c|d}</c>) at the top-level bars, keeping braces and quotes together.</summary>
    internal static IReadOnlyList<string> SplitList(string? list)
    {
        if (string.IsNullOrEmpty(list)) return [];
        var parts = new List<string>();
        var depth = 0;
        var quoted = false;
        var start = 0;
        for (var i = 0; i < list.Length; i++)
        {
            var c = list[i];
            if (c == '"') quoted = !quoted;
            else if (!quoted && c is '{' or '(') depth++;
            else if (!quoted && c is '}' or ')') depth = Math.Max(0, depth - 1);
            else if (c == '|' && depth == 0 && !quoted)
            {
                parts.Add(Unbrace(list[start..i]));
                start = i + 1;
            }
        }
        parts.Add(Unbrace(list[start..]));
        return parts.Count == 1 && parts[0].Length == 0 ? [] : parts;
    }

    private static string Unbrace(string s)
    {
        s = s.Trim();
        return s.Length >= 2 && s[0] == '{' && s[^1] == '}' ? s[1..^1] : s;
    }
}

/// <summary>An entry of a menu button's menu: a <see cref="MenuItem"/> setting (its caption expanded).</summary>
public sealed partial class ButtonMenuItemViewModel(MenuItem model, Action<string, ScriptLanguage> run, IReadOnlyList<ButtonMenuItemViewModel>? children,
    Func<string, string>? expand = null, Action<string>? menuCaption = null)
    : ViewModelBase
{
    public MenuItem Model { get; } = model;

    public string Caption => Model.IsSeparator ? "—"
        : Model.Caption.Length > 0 ? expand is not null && Model.Caption.IndexOfAny(['@', '%', '$']) >= 0 ? expand(Model.Caption) : Model.Caption
        : Model.Name;

    public bool IsSeparator => Model.IsSeparator;

    /// <summary>The sub-menu's items, or null.</summary>
    public IReadOnlyList<ButtonMenuItemViewModel>? Children { get; } = children;

    [RelayCommand]
    private void Click()
    {
        if (IsSeparator || Model.Script.Length == 0) return;
        menuCaption?.Invoke(Caption); // %caption while the command runs
        run(Model.Script, Model.Language);
    }

    /// <summary>The enabled menu items directly in <paramref name="folder"/>.</summary>
    internal static IReadOnlyList<ButtonMenuItemViewModel> ForClass(ClassFolder? folder, Action<string, ScriptLanguage> run, int depth,
        Func<string, string>? expand = null, Action<string>? menuCaption = null)
    {
        if (folder is null || depth > 8) return [];
        var profileRoot = folder;
        while (profileRoot.Parent is not null) profileRoot = profileRoot.Parent;
        return folder.Children.OfType<MenuItem>().Where(m => m.IsEffectivelyEnabled)
            .Select(m => ForItem(m, profileRoot, folder, run, depth, expand, menuCaption))
            .ToList();
    }

    /// <summary>One menu item, with the sub-menu of its <see cref="MenuItem.SubMenuClass"/> (not <paramref name="folder"/> itself).</summary>
    internal static ButtonMenuItemViewModel ForItem(MenuItem m, ClassFolder profileRoot, ClassFolder? folder, Action<string, ScriptLanguage> run, int depth,
        Func<string, string>? expand = null, Action<string>? menuCaption = null)
    {
        IReadOnlyList<ButtonMenuItemViewModel>? sub = null;
        if (m.SubMenuClass is { Length: > 0 } name && FindMenuClass(profileRoot, name) is { } cls && !ReferenceEquals(cls, folder))
            sub = ForClass(cls, run, depth + 1, expand, menuCaption);
        return new ButtonMenuItemViewModel(m, run, sub is { Count: > 0 } ? sub : null, expand, menuCaption);
    }

    /// <summary>The class a sub-menu names: a class path, or the first class with that name.</summary>
    internal static ClassFolder? FindMenuClass(ClassFolder profileRoot, string name) =>
        name.IndexOfAny(['/', '\\']) >= 0
            ? profileRoot.ResolveClass(name)
            : profileRoot.Descendants().OfType<ClassFolder>().FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
}
