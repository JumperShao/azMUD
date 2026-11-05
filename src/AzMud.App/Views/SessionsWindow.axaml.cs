using AzMud.App.Services;
using AzMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace AzMud.App.Views;

public partial class SessionsWindow : Window
{
    /// <summary>The drag's data format: the dragged session's name.</summary>
    internal static readonly DataFormat<string> SessionFormat = DataFormat.CreateInProcessFormat<string>("azmud-session");

    private ProfileItemViewModel? _dragItem, _dragged;
    private PointerPressedEventArgs? _dragPress;
    private Point _dragStart;
    private bool _dragging;

    public SessionsWindow()
    {
        InitializeComponent();
        ProfileList.DoubleTapped += OnProfileDoubleTapped;
        // cMUD: a double-click on the notes panel opens the Notes to edit them.
        NotesPanel.DoubleTapped += (_, _) => (DataContext as SessionsViewModel)?.EditNotesCommand.Execute(null);
        // cMUD: "click on a session icon and drag it over the folder and release the mouse button to drop the icon into the folder".
        ProfileList.AddHandler(PointerPressedEvent, OnListPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ProfileList.AddHandler(PointerMovedEvent, OnListPointerMoved, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ProfileList.AddHandler(DragDrop.DragOverEvent, OnListDragOver);
        ProfileList.AddHandler(DragDrop.DropEvent, OnListDrop);
        ProfileList.ContextRequested += OnListContextRequested;
    }

    private SessionsViewModel? _subscribed;

    private SessionsViewModel? ViewModel => DataContext as SessionsViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        KeyBindings.Clear();
        if (_subscribed is not null) _subscribed.PropertyChanged -= OnViewModelChanged;
        _subscribed = DataContext as SessionsViewModel;
        if (_subscribed is not { } vm) return;
        vm.PropertyChanged += OnViewModelChanged;
        vm.EditNotesRequested += () => NotesBox.Focus();
        vm.Prompt ??= (caption, initial) => ScriptDialogs.CreatePrompt(caption, initial, password: false).ShowDialog<string?>(this);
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
        if (e.PropertyName is nameof(SessionsViewModel.SelectedProfile) or nameof(SessionsViewModel.SelectedEntry) && sender is SessionsViewModel vm
            && !ReferenceEquals(ProfileList.SelectedItem, vm.SelectedEntry))
            ProfileList.SelectedItem = vm.SelectedEntry;
    }

    private void OnProfileDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        // cMUD: "Double-click the folder to open it".
        if (EntryAt(e.Source) is SessionFolderItemViewModel folder)
        {
            vm.OpenFolder(folder);
            return;
        }
        if (vm.ConnectCommand.CanExecute(null)) vm.ConnectCommand.Execute(null);
    }

    private static object? EntryAt(object? source) => (source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext;

    // ------------------------------------------------------------------ right-click menus

    private void OnListContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        var menu = new ContextMenu();
        MenuItem Item(string header, Action action)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => action();
            return item;
        }
        switch (EntryAt(e.Source))
        {
            case SessionFolderItemViewModel { IsParent: false } folder:
                menu.Items.Add(Item("Open", () => vm.OpenFolder(folder)));
                menu.Items.Add(Item("Rename…", () => vm.RenameFolderCommand.Execute(folder)));
                menu.Items.Add(Item("Delete Folder", () => vm.DeleteFolderCommand.Execute(folder)));
                break;
            case ProfileItemViewModel session:
                var move = new MenuItem { Header = "Move to Folder" };
                foreach (var target in vm.MoveTargets)
                    move.Items.Add(Item(target.Length == 0 ? "(top of the list)" : target.Replace("/", " › "), () => vm.MoveToFolder(session, target)));
                menu.Items.Add(move);
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("New Folder…", () => vm.NewFolderCommand.Execute(null)));
                break;
            default:
                menu.Items.Add(Item("New Folder…", () => vm.NewFolderCommand.Execute(null)));
                break;
        }
        e.Handled = true;
        menu.Open(ProfileList);
    }

    // ------------------------------------------------------------------ drag a session onto a folder

    private void OnListPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _dragItem = null;
        _dragging = false;
        if (!e.GetCurrentPoint(ProfileList).Properties.IsLeftButtonPressed || EntryAt(e.Source) is not ProfileItemViewModel item) return;
        _dragItem = item;
        _dragPress = e;
        _dragStart = e.GetPosition(ProfileList);
    }

    private async void OnListPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragItem is null || _dragPress is null || _dragging) return;
        var delta = e.GetPosition(ProfileList) - _dragStart;
        if (Math.Abs(delta.X) < 6 && Math.Abs(delta.Y) < 6) return;
        _dragging = true;
        _dragged = _dragItem;
        // The drag carries the session's name as text too: macOS's drag session needs an item it can put on the pasteboard.
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(SessionFormat, _dragged.Name));
        data.Add(DataTransferItem.CreateText(_dragged.Name));
        try { await DragDrop.DoDragDropAsync(_dragPress, data, DragDropEffects.Move); }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException) { } // no drag on this platform
        finally
        {
            _dragItem = null;
            _dragPress = null;
            _dragging = false;
            _dragged = null;
        }
    }

    /// <summary>The session dragged and the folder under the mouse, or null when it is not a session over a folder.</summary>
    private (ProfileItemViewModel Session, SessionFolderItemViewModel Folder)? DropInfo(DragEventArgs e)
    {
        if (ViewModel is not { } vm || e.DataTransfer.TryGetValue(SessionFormat) is not { } name) return null;
        var session = _dragged ?? vm.Profiles.FirstOrDefault(p => p.Name == name);
        return session is not null && EntryAt(e.Source) is SessionFolderItemViewModel folder ? (session, folder) : null;
    }

    private void OnListDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = DropInfo(e) is not null ? DragDropEffects.Move : DragDropEffects.None;

    private void OnListDrop(object? sender, DragEventArgs e)
    {
        if (ViewModel is not { } vm || DropInfo(e) is not { } info) return;
        vm.MoveToFolder(info.Session, info.Folder.Path);
        e.Handled = true;
    }
}
