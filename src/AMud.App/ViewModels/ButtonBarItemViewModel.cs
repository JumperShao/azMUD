using AMud.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>
/// A <see cref="Button"/> setting shown in the button bar above the command line. Push, toggle and multi-state buttons
/// are buttons (a multi-state button runs its script like a push button); a separator is a divider; a menu button
/// opens a menu of the <see cref="MenuItem"/> settings in its class (sub-menus from <see cref="MenuItem.SubMenuClass"/>).
/// </summary>
public sealed partial class ButtonBarItemViewModel(Button model, Action<string, ScriptLanguage> run) : ViewModelBase
{
    private IReadOnlyList<ButtonMenuItemViewModel>? _menuItems;

    public Button Model { get; } = model;

    public bool IsSeparator => Model.Type == ButtonType.Separator;

    public bool IsMenu => Model.Type == ButtonType.Menu;

    /// <summary>Push, toggle or multi-state: an ordinary button.</summary>
    public bool IsPlainButton => !IsSeparator && !IsMenu;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption))]
    public partial bool IsOn { get; set; }

    public string Caption => Model.IsToggle && IsOn && !string.IsNullOrEmpty(Model.OffCaption)
        ? Model.OffCaption!
        : string.IsNullOrEmpty(Model.Caption) ? Model.Name : Model.Caption;

    /// <summary>The button's tooltip, or else the script it runs.</summary>
    public string ToolTip => !string.IsNullOrEmpty(Model.ToolTip) ? Model.ToolTip
        : Model.IsToggle && IsOn ? Model.OffScript ?? "" : Model.Script;

    /// <summary>For a menu button: the enabled menu items of its class, in order (built when first shown).</summary>
    public IReadOnlyList<ButtonMenuItemViewModel> MenuItems => _menuItems ??= IsMenu ? ButtonMenuItemViewModel.ForClass(Model.Parent, run, 0) : [];

    [RelayCommand]
    private void Click()
    {
        if (Model.IsToggle)
        {
            run(IsOn ? Model.OffScript ?? "" : Model.Script, Model.Language);
            IsOn = !IsOn;
            OnPropertyChanged(nameof(ToolTip));
        }
        else if (!IsSeparator) run(Model.Script, Model.Language);
    }
}

/// <summary>An entry of a menu button's menu: a <see cref="MenuItem"/> setting.</summary>
public sealed partial class ButtonMenuItemViewModel(MenuItem model, Action<string, ScriptLanguage> run, IReadOnlyList<ButtonMenuItemViewModel>? children)
    : ViewModelBase
{
    public MenuItem Model { get; } = model;

    public string Caption => Model.IsSeparator ? "—" : Model.Caption.Length > 0 ? Model.Caption : Model.Name;

    public bool IsSeparator => Model.IsSeparator;

    /// <summary>The sub-menu's items, or null.</summary>
    public IReadOnlyList<ButtonMenuItemViewModel>? Children { get; } = children;

    [RelayCommand]
    private void Click()
    {
        if (!IsSeparator && Model.Script.Length > 0) run(Model.Script, Model.Language);
    }

    /// <summary>The enabled menu items directly in <paramref name="folder"/>.</summary>
    internal static IReadOnlyList<ButtonMenuItemViewModel> ForClass(ClassFolder? folder, Action<string, ScriptLanguage> run, int depth)
    {
        if (folder is null || depth > 8) return [];
        var profileRoot = folder;
        while (profileRoot.Parent is not null) profileRoot = profileRoot.Parent;
        return folder.Children.OfType<MenuItem>().Where(m => m.IsEffectivelyEnabled)
            .Select(m =>
            {
                IReadOnlyList<ButtonMenuItemViewModel>? sub = null;
                if (m.SubMenuClass is { Length: > 0 } name)
                {
                    var cls = name.IndexOfAny(['/', '\\']) >= 0
                        ? profileRoot.ResolveClass(name)
                        : profileRoot.Descendants().OfType<ClassFolder>().FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
                    if (cls is not null && !ReferenceEquals(cls, folder)) sub = ForClass(cls, run, depth + 1);
                }
                return new ButtonMenuItemViewModel(m, run, sub is { Count: > 0 } ? sub : null);
            })
            .ToList();
    }
}
