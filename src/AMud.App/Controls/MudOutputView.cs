using System.Windows.Input;
using AMud.App.Output;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace AMud.App.Controls;

/// <summary>
/// The MUD output area: a <see cref="MudTextView"/> with a scroll bar, a "more output below" indicator and
/// zMUD-style split-screen scrollback (while scrolled back, a live pane at the bottom keeps showing new output).
/// Reports the terminal size in character cells for NAWS. FontFamily/FontSize are inherited by the text views.
/// </summary>
public sealed class MudOutputView : UserControl
{
    public static readonly StyledProperty<OutputBuffer?> BufferProperty =
        MudTextView.BufferProperty.AddOwner<MudOutputView>();

    public static readonly StyledProperty<int> WrapColumnProperty =
        MudTextView.WrapColumnProperty.AddOwner<MudOutputView>();

    public static readonly StyledProperty<bool> SplitScrollbackProperty =
        AvaloniaProperty.Register<MudOutputView, bool>(nameof(SplitScrollback), true);

    /// <summary>Executed with the link text (string) when a link in the output is clicked.</summary>
    public static readonly StyledProperty<ICommand?> LinkCommandProperty =
        AvaloniaProperty.Register<MudOutputView, ICommand?>(nameof(LinkCommand));

    public static readonly DirectProperty<MudOutputView, int> TerminalColumnsProperty =
        AvaloniaProperty.RegisterDirect<MudOutputView, int>(nameof(TerminalColumns), o => o.TerminalColumns,
            (o, v) => { }, defaultBindingMode: BindingMode.OneWayToSource);

    public static readonly DirectProperty<MudOutputView, int> TerminalRowsProperty =
        AvaloniaProperty.RegisterDirect<MudOutputView, int>(nameof(TerminalRows), o => o.TerminalRows,
            (o, v) => { }, defaultBindingMode: BindingMode.OneWayToSource);

    private readonly Grid _grid;
    private readonly ScrollBar _scrollBar;
    private readonly GridSplitter _splitter;
    private readonly Button _moreBelow;
    private bool _splitShown;
    private double _liveHeight = -1;
    private int _columns, _rows;

    public MudOutputView()
    {
        Main = new MudTextView();
        Live = new MudTextView { IsLive = true, IsVisible = false };
        Live.Classes.Add("live");
        foreach (var view in new[] { Main, Live })
        {
            view.Bind(MudTextView.BufferProperty, this.GetObservable(BufferProperty));
            view.Bind(MudTextView.WrapColumnProperty, this.GetObservable(WrapColumnProperty));
            view.SelectionCompleted += (_, _) => SelectionCompleted?.Invoke(this, EventArgs.Empty);
        }

        _scrollBar = new ScrollBar { Orientation = Orientation.Vertical, Minimum = 0, SmallChange = 1, AllowAutoHide = true };
        _scrollBar.Scroll += (_, e) =>
        {
            if (Buffer is { } b) Main.ScrollToLine(b.FirstIndex + (long)Math.Round(e.NewValue));
        };

        _moreBelow = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 18, 8),
            IsVisible = false,
            Focusable = false,
        };
        _moreBelow.Classes.Add("moreBelow");
        _moreBelow.Click += (_, _) => ScrollToEnd();

        _splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Rows, IsVisible = false, Focusable = false };
        _splitter.Classes.Add("outputSplitter");

        _grid = new Grid
        {
            RowDefinitions = new RowDefinitions("*,Auto,0"),
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
        };
        Add(Main, 0, 0);
        Add(_scrollBar, 0, 1);
        Add(_moreBelow, 0, 0);
        Add(_splitter, 1, 0, 2);
        Add(Live, 2, 0, 2);
        Content = _grid;

        Main.ScrollStateChanged += (_, _) => SyncScrollBar();
        Main.PropertyChanged += (_, e) =>
        {
            if (e.Property == MudTextView.IsScrolledBackProperty || e.Property == MudTextView.NewLinesBelowProperty)
                UpdateScrolledBackState();
        };

        AddHandler(MudTextView.LinkClickedEvent, (_, e) =>
        {
            if (LinkCommand is { } cmd && cmd.CanExecute(e.Link)) cmd.Execute(e.Link);
            e.Handled = true;
        });
        // The live pane doesn't scroll; wheel over it scrolls the main view.
        AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if (e.Handled) return;
            Main.ScrollRows((int)Math.Round(e.Delta.Y * 3));
            e.Handled = true;
        });

        ContextMenu = BuildContextMenu();
    }

    public MudTextView Main { get; }
    public MudTextView Live { get; }

    public OutputBuffer? Buffer { get => GetValue(BufferProperty); set => SetValue(BufferProperty, value); }
    public int WrapColumn { get => GetValue(WrapColumnProperty); set => SetValue(WrapColumnProperty, value); }
    public bool SplitScrollback { get => GetValue(SplitScrollbackProperty); set => SetValue(SplitScrollbackProperty, value); }
    public ICommand? LinkCommand { get => GetValue(LinkCommandProperty); set => SetValue(LinkCommandProperty, value); }

    public int TerminalColumns { get => _columns; private set => SetAndRaise(TerminalColumnsProperty, ref _columns, value); }
    public int TerminalRows { get => _rows; private set => SetAndRaise(TerminalRowsProperty, ref _rows, value); }

    public bool HasSelection => Main.HasSelection || Live.HasSelection;

    /// <summary>Raised after a mouse selection gesture, so the host can return focus to the command line.</summary>
    public event EventHandler? SelectionCompleted;

    public void ScrollToEnd() => Main.ScrollToEnd();
    public void PageUp() => Main.PageUp();
    public void PageDown() => Main.PageDown();
    public void ScrollToHome() => Main.ScrollToHome();

    public async Task<bool> CopySelectionAsync() =>
        Main.HasSelection ? await Main.CopySelectionAsync() : await Live.CopySelectionAsync();

    public void SelectAll() => Main.SelectAll();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SplitScrollbackProperty) UpdateScrolledBackState();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateTerminalSize();
    }

    private void Add(Control control, int row, int column, int columnSpan = 1)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Grid.SetColumnSpan(control, columnSpan);
        _grid.Children.Add(control);
    }

    private void SyncScrollBar()
    {
        var max = Main.ScrollMaximum;
        var viewport = Math.Max(1, Main.ViewportRows);
        _scrollBar.Maximum = max;
        _scrollBar.ViewportSize = viewport;
        _scrollBar.LargeChange = viewport;
        _scrollBar.Value = Main.ScrollValue;
        _scrollBar.IsEnabled = max > viewport;
        UpdateTerminalSize();
    }

    private void UpdateTerminalSize()
    {
        if (_splitShown) return; // the split pane is temporary; don't renegotiate NAWS for it
        var rowHeight = Main.RowHeight;
        if (rowHeight <= 0 || Bounds.Height <= 0) return;
        TerminalColumns = Main.Columns;
        TerminalRows = Math.Max(1, (int)Math.Floor((Bounds.Height - Main.Padding.Top - Main.Padding.Bottom) / rowHeight));
    }

    private void UpdateScrolledBackState()
    {
        var scrolledBack = Main.IsScrolledBack;
        _moreBelow.IsVisible = scrolledBack;
        _moreBelow.Content = Main.NewLinesBelow > 0
            ? $"▼ {Main.NewLinesBelow:N0} new line{(Main.NewLinesBelow == 1 ? "" : "s")} below"
            : "▼ More output below";

        var show = scrolledBack && SplitScrollback;
        if (show == _splitShown) return;
        _splitShown = show;
        var liveRow = _grid.RowDefinitions[2];
        if (show)
        {
            var height = _liveHeight > 0 ? _liveHeight : Math.Max(Main.RowHeight * 5, Bounds.Height * 0.3);
            liveRow.Height = new GridLength(Math.Min(height, Bounds.Height * 0.7));
        }
        else
        {
            _liveHeight = liveRow.ActualHeight;
            liveRow.Height = new GridLength(0);
        }
        _splitter.IsVisible = show;
        Live.IsVisible = show;
        if (!show) Live.ClearSelection();
    }

    private ContextMenu BuildContextMenu()
    {
        var copy = new MenuItem { Header = "Copy" };
        copy.Click += async (_, _) => await CopySelectionAsync();
        var selectAll = new MenuItem { Header = "Select All" };
        selectAll.Click += (_, _) => SelectAll();
        var end = new MenuItem { Header = "Scroll to End" };
        end.Click += (_, _) => ScrollToEnd();
        var menu = new ContextMenu { Items = { copy, selectAll, new Separator(), end } };
        menu.Opening += (_, _) => copy.IsEnabled = HasSelection;
        return menu;
    }
}
