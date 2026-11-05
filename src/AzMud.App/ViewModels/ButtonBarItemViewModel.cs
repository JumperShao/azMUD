using System.Globalization;
using AzMud.Core.Model;
using Avalonia.Layout;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// A <see cref="Button"/> setting shown in the button bar above the command line: a push, toggle or multi-state button, a
/// separator, or a menu button that opens a menu of the <see cref="MenuItem"/> settings in its class (sub-menus from
/// <see cref="MenuItem.SubMenuClass"/>). Captions are expanded (<c>HP @hp</c>) as cMUD does.
/// </summary>
/// <remarks>
/// A multi-state button's states come from its settings as #BUTTON defines them: the caption is the master caption,
/// <see cref="Button.OffCaption"/> (the "on caption") is a string list of the states' captions,
/// <see cref="Button.OffScript"/> (the "off command") a string list of their commands and the on colour
/// (<c>button.color</c>) a string list of their colours. As in cMUD, "the default state has a value of zero, with the
/// selectable menu items starting with a value of one": the button shows the current state's caption and colour, and
/// its menu (<see cref="StateMenu"/>) selects a state and runs that state's command; a click (<c>#BUTTON n</c>) moves to
/// the next state. The state number is written to <see cref="Button.Variable"/>, and a script changing the variable
/// changes the state. A multi-state button without states behaves like a push button. A toggle button keeps 1/0 in its
/// variable. cMUD's Value (<see cref="ButtonAppearance.ValueExpression"/>, #BUTTON's Value-expression) is an expression
/// that sets the state whenever the session's values change: 0 off, non-zero on, or a multi-state button's state number.
/// <para>
/// The appearance follows the imported button options (<see cref="ButtonAppearance"/>): the button and text colours,
/// the image (a file in the session folder or its <c>images</c> folder; cMUD's built-in images are not available), the
/// size when Auto Size is off (else the session's <c>DefButtonWidth</c>/<c>DefButtonHeight</c>), the image on the left
/// or on top, Toolbar Style, Inset, Stacked and Align Right.
/// </para>
/// </remarks>
public sealed partial class ButtonBarItemViewModel : ViewModelBase
{
    private readonly Action<string, ScriptLanguage> _run;
    private readonly Func<string, string>? _expand;
    private readonly Action<string, string>? _setVariable;
    private readonly Action<string>? _menuCaption;
    private readonly Func<string, string?>? _evaluate;
    private IReadOnlyList<ButtonMenuItemViewModel>? _menuItems;
    private readonly IReadOnlyList<string> _stateCaptions;
    private readonly IReadOnlyList<string> _stateScripts;

    private readonly IReadOnlyList<string> _stateColors;
    private readonly ButtonLook _look;

    public ButtonBarItemViewModel(Button model, Action<string, ScriptLanguage> run, Func<string, string>? expand = null,
        Action<string, string>? setVariable = null, Action<string>? menuCaption = null, ButtonLook? look = null,
        Func<string, string?>? evaluate = null)
    {
        Model = model;
        _evaluate = evaluate;
        _run = run;
        _expand = expand;
        _setVariable = setVariable;
        _menuCaption = menuCaption;
        _look = look ?? ButtonLook.Default;
        if (model.Type == ButtonType.MultiState)
        {
            _stateCaptions = SplitList(model.OffCaption);
            _stateScripts = SplitList(model.OffScript);
            _stateColors = model.GetExtension("button.color") is { } colors && colors.Contains('|') || model.GetExtension("button.offColor") is not null
                ? SplitList(model.GetExtension("button.color"))
                : [];
        }
        else _stateCaptions = _stateScripts = _stateColors = [];
        var (width, height) = ButtonAppearance.FixedSize(model);
        Width = width > 0 ? width : _look.DefaultWidth > 0 ? _look.DefaultWidth : double.NaN;
        Height = height > 0 ? height : _look.DefaultHeight > 0 ? _look.DefaultHeight : double.NaN;
        IsAutoPosition = ButtonAppearance.IsAutoPosition(model);
        (Left, Top) = ButtonAppearance.Position(model);
        IsStacked = ButtonAppearance.IsStacked(model);
        IsRightAligned = ButtonAppearance.IsRightAligned(model);
        IsToolStyle = ButtonAppearance.IsToolStyle(model);
        IsInset = ButtonAppearance.IsInset(model);
        ImageOrientation = ButtonAppearance.ImageOnTop(model) ? Orientation.Vertical : Orientation.Horizontal;
        ImageSpacing = ButtonAppearance.ImageSpacing(model);
        if (model.GetExtension("button.image") is { Length: > 0 } image) Image = _look.LoadImage?.Invoke(image.Trim());
        Foreground = Brush(model.GetExtension("button.textColor"));
        IsOn = model.IsToggle && model.IsOn;
        ReadVariable();
        RefreshValue();
    }

    // ------------------------------------------------------------------ appearance

    /// <summary>The width (NaN: fit the caption).</summary>
    public double Width { get; }

    /// <summary>The height (NaN: the theme's).</summary>
    public double Height { get; }

    /// <summary>After the previous button (cMUD's Auto Position); off, the button is at <see cref="Left"/>, <see cref="Top"/>.</summary>
    public bool IsAutoPosition { get; }

    /// <summary>Pixels from the left of its bar (or of the output, for a floating button) when Auto Position is off.</summary>
    public double Left { get; }

    /// <summary>Pixels from the top of its bar (or of the output) when Auto Position is off.</summary>
    public double Top { get; }

    /// <summary>Stacked under the previous button (cMUD's Stacked).</summary>
    public bool IsStacked { get; }

    /// <summary>On the bar's right edge (cMUD's Align Right).</summary>
    public bool IsRightAligned { get; }

    /// <summary>Borders only while the mouse is over it (cMUD's Toolbar Style).</summary>
    public bool IsToolStyle { get; }

    /// <summary>Drawn inset in a frame (cMUD's Inset).</summary>
    public bool IsInset { get; }

    /// <summary>The button's image, or null.</summary>
    public IImage? Image { get; }

    public bool HasImage => Image is not null;

    /// <summary>The image left of the caption (horizontal) or above it (vertical).</summary>
    public Orientation ImageOrientation { get; }

    public double ImageSpacing { get; }

    /// <summary>The caption's colour (cMUD's Text color), or null for the theme's.</summary>
    public IBrush? Foreground { get; }

    /// <summary>The colour of the button in its current state (cMUD's Button color), or null for the theme's.</summary>
    public IBrush? Background
    {
        get
        {
            if (ButtonAppearance.IsTransparent(Model)) return null;
            var off = Model.GetExtension("button.offColor");
            var on = Model.GetExtension("button.color");
            string? color;
            if (Model.IsToggle)
                color = IsOn ? (off is not null ? on : null) ?? off ?? on : off ?? on;
            else if (StateCount > 0)
                color = State > 0 && State - 1 < _stateColors.Count && _stateColors[State - 1].Length > 0 ? _stateColors[State - 1]
                    : off ?? (on is not null && !on.Contains('|') ? on : null);
            else color = off ?? on;
            return Brush(color);
        }
    }

    public bool HasCaption => Caption.Length > 0;

    private static IBrush? Brush(string? color) => StatusStripViewModel.ParseColor(color) is { } c ? new SolidColorBrush(c) : null;

    public Button Model { get; }

    public bool IsSeparator => Model.Type == ButtonType.Separator;

    public bool IsMenu => Model.Type == ButtonType.Menu;

    /// <summary>A multi-state button with states: a button with the states' menu.</summary>
    public bool IsMultiState => StateCount > 0;

    /// <summary>Push or toggle (or a multi-state button without states): an ordinary button.</summary>
    public bool IsPlainButton => !IsSeparator && !IsMenu && !IsMultiState;

    /// <summary>The number of states of a multi-state button besides the default one (0 for other buttons).</summary>
    public int StateCount => Math.Max(_stateCaptions.Count, _stateScripts.Count);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption), nameof(ToolTip), nameof(Background), nameof(HasCaption))]
    public partial bool IsOn { get; set; }

    /// <summary>The state is the setting's (<see cref="Button.IsOn"/>), shared with #BUTTON in scripts.</summary>
    partial void OnIsOnChanged(bool value)
    {
        if (Model.IsToggle) Model.IsOn = value;
    }

    /// <summary>A multi-state button's current state: 0 the default (master) state, 1.. the states.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption), nameof(ToolTip), nameof(Background), nameof(HasCaption), nameof(StateMenu))]
    public partial int State { get; set; }

    /// <summary>A multi-state button's menu: its states, the current one checked.</summary>
    public IReadOnlyList<ButtonStateViewModel> StateMenu =>
        Enumerable.Range(1, StateCount).Select(i => new ButtonStateViewModel(this, i, Expand(StateCaption(i)), i == State)).ToList();

    private string StateCaption(int state) =>
        state >= 1 && state - 1 < _stateCaptions.Count && _stateCaptions[state - 1].Length > 0 ? _stateCaptions[state - 1]
        : string.IsNullOrEmpty(Model.Caption) ? Model.Name : Model.Caption;

    /// <summary>A state picked from the menu: shown, its command runs, its number goes to the variable.</summary>
    public void SelectState(int state)
    {
        if (StateCount == 0) return;
        State = Math.Clamp(state, 0, StateCount);
        var script = State >= 1 && State - 1 < _stateScripts.Count && _stateScripts[State - 1].Length > 0 ? _stateScripts[State - 1] : Model.Script;
        if (script.Length > 0) _run(script, Model.Language);
        WriteVariable(State.ToString(CultureInfo.InvariantCulture));
    }

    public string Caption => Expand(RawCaption);

    private string RawCaption
    {
        get
        {
            if (Model.IsToggle && IsOn && !string.IsNullOrEmpty(Model.OffCaption)) return Model.OffCaption!;
            if (StateCount > 0) return StateCaption(State);
            return string.IsNullOrEmpty(Model.Caption) ? Model.Name : Model.Caption;
        }
    }

    /// <summary>The button's tooltip (expanded), or else the script it runs.</summary>
    public string ToolTip => !string.IsNullOrEmpty(Model.ToolTip) ? Expand(Model.ToolTip)
        : Model.IsToggle && IsOn ? Model.OffScript ?? ""
        : StateCount > 0 ? State == 0 ? $"{StateCount} states" : $"State {State} of {StateCount}" : Model.Script;

    /// <summary>For a menu button: the enabled menu items of its class, in order (built when first shown).</summary>
    public IReadOnlyList<ButtonMenuItemViewModel> MenuItems => _menuItems ??=
        IsMenu ? ButtonMenuItemViewModel.ForClass(Model.Parent, _run, 0, _expand, _menuCaption) : [];

    [RelayCommand]
    private void Click()
    {
        if (Model.IsToggle)
        {
            // The state changes first (it is the setting's, so a bar rebuilt by the command shows the new state).
            var script = IsOn ? Model.OffScript ?? "" : Model.Script;
            IsOn = !IsOn;
            WriteVariable(IsOn ? "1" : "0");
            _run(script, Model.Language);
        }
        else if (StateCount > 0) SelectState(State % StateCount + 1);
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

    /// <summary>cMUD's Value: the expression that sets the button's state, or null.</summary>
    public string? ValueExpression => ButtonAppearance.ValueExpression(Model);

    /// <summary>
    /// Evaluates the Value expression (the session's values may have changed) and shows the state it gives: a toggle is
    /// on for a non-zero value, a multi-state button shows that state. A button without one, or an expression that does
    /// not evaluate, keeps its state.
    /// </summary>
    public void RefreshValue()
    {
        if (ValueExpression is not { } expression || _evaluate is null || Model.Type is not (ButtonType.Toggle or ButtonType.MultiState)) return;
        if (_evaluate(expression) is { } value) Apply(value);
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
        var text = value?.Trim() ?? "";
        int n;
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)) n = i;
        else if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) n = (int)Math.Truncate(d);
        else n = 0;
        if (Model.IsToggle) IsOn = n != 0;
        else if (StateCount > 0) State = Math.Clamp(n, 0, StateCount);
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

/// <summary>A state in a multi-state button's menu.</summary>
public sealed partial class ButtonStateViewModel(ButtonBarItemViewModel button, int state, string caption, bool isCurrent) : ViewModelBase
{
    public int State { get; } = state;

    public string Caption { get; } = caption;

    public bool IsCurrent { get; } = isCurrent;

    [RelayCommand]
    private void Select() => button.SelectState(State);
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
