using AMud.App.Services;
using AMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;

namespace AMud.App.Views;

public partial class SessionsWindow : Window
{
    public SessionsWindow()
    {
        InitializeComponent();
        ProfileList.DoubleTapped += OnProfileDoubleTapped;
        // cMUD: a double-click on the notes panel opens the Notes to edit them.
        NotesPanel.DoubleTapped += (_, _) => (DataContext as SessionsViewModel)?.EditNotesCommand.Execute(null);
    }

    private SessionsViewModel? _subscribed;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        KeyBindings.Clear();
        if (_subscribed is not null) _subscribed.PropertyChanged -= OnViewModelChanged;
        _subscribed = DataContext as SessionsViewModel;
        if (_subscribed is not { } vm) return;
        vm.PropertyChanged += OnViewModelChanged;
        vm.EditNotesRequested += () => NotesBox.Focus();
        KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.S, PlatformInfo.IsMacOS ? KeyModifiers.Meta : KeyModifiers.Control),
            Command = vm.SaveCommand,
        });
    }

    /// <summary>
    /// The view model kept the edited session selected (a click on another one asks about the unsaved edits first):
    /// put the list's selection back, which the binding alone does not do for a value it just wrote.
    /// </summary>
    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionsViewModel.SelectedProfile) && sender is SessionsViewModel vm
            && !ReferenceEquals(ProfileList.SelectedItem, vm.SelectedProfile))
            ProfileList.SelectedItem = vm.SelectedProfile;
    }

    private void OnProfileDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is SessionsViewModel vm && vm.ConnectCommand.CanExecute(null)) vm.ConnectCommand.Execute(null);
    }
}
