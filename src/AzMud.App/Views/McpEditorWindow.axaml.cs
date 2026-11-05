using AzMud.App.ViewModels;
using Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>Shows a <see cref="McpEditorViewModel"/>: the MUD's text with the focus, Save and Cancel.</summary>
public partial class McpEditorWindow : Window
{
    public McpEditorWindow()
    {
        InitializeComponent();
        Opened += (_, _) => EditorBox.Focus();
    }

    /// <summary>The editor's text box.</summary>
    public TextBox Editor => EditorBox;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is McpEditorViewModel vm) vm.CloseRequested += (_, _) => Close();
    }
}
