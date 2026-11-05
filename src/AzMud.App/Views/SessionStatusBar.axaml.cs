using Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>A window's status bar: the connection, the status line, the badges and the timers of the session it shows.</summary>
public partial class SessionStatusBar : UserControl
{
    public SessionStatusBar() => InitializeComponent();

    /// <summary>The caret column (ColumnNum; tests).</summary>
    public TextBlock ColumnNumberText => ColumnNumber;
}
