using AzMud.Core.Scripting;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AzMud.App.Views;

/// <summary>
/// The dialogs scripts open (#PROMPT, #PICK, #YESNO), built in code. Each <c>Create…</c> method returns the window; its
/// <c>ShowDialog&lt;T&gt;</c> result is the answer (null = cancelled / Escape). Controls are named (<c>Input</c>,
/// <c>List</c>, <c>Ok</c>, <c>Cancel</c>, <c>Button0</c>...) for tests.
/// </summary>
public static class ScriptDialogs
{
    public static Window CreatePrompt(string caption, string? defaultValue, bool password)
    {
        var input = new TextBox { Name = "Input", Text = defaultValue ?? "", PasswordChar = password ? '•' : '\0', MinWidth = 320 };
        var window = Dialog("azMUD", out var ok, out var cancel);
        ok.Click += (_, _) => window.Close(input.Text ?? "");
        cancel.Click += (_, _) => window.Close(null);
        window.Content = Layout(new TextBlock { Text = caption, TextWrapping = TextWrapping.Wrap }, input, Buttons(ok, cancel));
        window.Opened += (_, _) =>
        {
            input.Focus();
            input.SelectAll();
        };
        return window;
    }

    public static Window CreatePick(string? caption, IReadOnlyList<PickItem> items, bool multiple)
    {
        var list = new ListBox
        {
            Name = "List",
            ItemsSource = items.Select(i => i.Caption).ToList(),
            SelectionMode = multiple ? SelectionMode.Multiple | SelectionMode.Toggle : SelectionMode.Single,
            MaxHeight = 360,
            MinWidth = 320,
        };
        for (var i = 0; i < items.Count; i++)
            if (items[i].Selected) list.Selection.Select(i);
        var window = Dialog(caption is { Length: > 0 } ? caption : "Pick", out var ok, out var cancel);
        ok.Click += (_, _) => window.Close((IReadOnlyList<int>)list.Selection.SelectedIndexes.OrderBy(i => i).ToList());
        cancel.Click += (_, _) => window.Close(null);
        list.DoubleTapped += (_, _) =>
        {
            if (!multiple && list.SelectedIndex >= 0) window.Close((IReadOnlyList<int>)[list.SelectedIndex]);
        };
        // Enter accepts, as the OK button (the default button) does; the list would take the key for itself otherwise.
        // A single pick takes the highlighted item; a multiple pick what is ticked. Esc still cancels.
        list.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Return) || e.KeyModifiers != KeyModifiers.None) return;
            e.Handled = true;
            if (multiple) window.Close((IReadOnlyList<int>)list.Selection.SelectedIndexes.OrderBy(i => i).ToList());
            else if (list.SelectedIndex >= 0) window.Close((IReadOnlyList<int>)[list.SelectedIndex]);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // The list has the keyboard from the start (arrows choose, Enter accepts), on the preselected item or the first.
        window.Opened += (_, _) =>
        {
            if (!multiple && list.SelectedIndex < 0 && items.Count > 0) list.SelectedIndex = 0;
            list.Focus();
            if (list.ContainerFromIndex(Math.Max(0, list.SelectedIndex)) is { } item) item.Focus();
        };
        window.Content = Layout(caption is { Length: > 0 } ? new TextBlock { Text = caption, TextWrapping = TextWrapping.Wrap } : null, list, Buttons(ok, cancel));
        return window;
    }

    public static Window CreateYesNo(string question, IReadOnlyList<DialogButton> buttons)
    {
        if (buttons.Count == 0) buttons = [new DialogButton("Yes", true), new DialogButton("No")];
        var window = new Window { Title = "azMUD" };
        Configure(window);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var anyDefault = buttons.Any(b => b.IsDefault);
        for (var i = 0; i < buttons.Count; i++)
        {
            var index = i;
            var b = new Button
            {
                Name = "Button" + i,
                Content = buttons[i].Caption,
                IsDefault = buttons[i].IsDefault || (!anyDefault && i == 0),
                MinWidth = 72,
                HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            b.Click += (_, _) => window.Close((int?)index);
            row.Children.Add(b);
        }
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) window.Close(null);
        };
        window.Content = Layout(new TextBlock { Text = question, TextWrapping = TextWrapping.Wrap }, null, row);
        return window;
    }

    private static Window Dialog(string title, out Button ok, out Button cancel)
    {
        var window = new Window { Title = title };
        Configure(window);
        ok = new Button { Name = "Ok", Content = "OK", IsDefault = true, MinWidth = 72, HorizontalContentAlignment = HorizontalAlignment.Center };
        cancel = new Button { Name = "Cancel", Content = "Cancel", IsCancel = true, MinWidth = 72, HorizontalContentAlignment = HorizontalAlignment.Center };
        return window;
    }

    private static void Configure(Window window)
    {
        window.Width = 440;
        window.SizeToContent = SizeToContent.Height;
        window.CanResize = false;
        window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        window.ShowInTaskbar = false;
    }

    private static StackPanel Buttons(Button ok, Button cancel) =>
        new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } };

    private static StackPanel Layout(Control? header, Control? body, Control buttons)
    {
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 14 };
        if (header is not null) panel.Children.Add(header);
        if (body is not null) panel.Children.Add(body);
        panel.Children.Add(buttons);
        return panel;
    }
}
