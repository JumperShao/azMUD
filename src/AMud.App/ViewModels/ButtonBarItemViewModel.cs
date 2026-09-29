using AMud.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>A <see cref="Button"/> setting shown in the button bar above the command line.</summary>
public sealed partial class ButtonBarItemViewModel(Button model, Action<string, ScriptLanguage> run) : ViewModelBase
{
    public Button Model { get; } = model;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption))]
    public partial bool IsOn { get; set; }

    public string Caption => Model.IsToggle && IsOn && !string.IsNullOrEmpty(Model.OffCaption)
        ? Model.OffCaption!
        : string.IsNullOrEmpty(Model.Caption) ? Model.Name : Model.Caption;

    /// <summary>The button's tooltip, or else the script it runs.</summary>
    public string ToolTip => !string.IsNullOrEmpty(Model.ToolTip) ? Model.ToolTip
        : Model.IsToggle && IsOn ? Model.OffScript ?? "" : Model.Script;

    [RelayCommand]
    private void Click()
    {
        if (Model.IsToggle)
        {
            run(IsOn ? Model.OffScript ?? "" : Model.Script, Model.Language);
            IsOn = !IsOn;
            OnPropertyChanged(nameof(ToolTip));
        }
        else run(Model.Script, Model.Language);
    }
}
