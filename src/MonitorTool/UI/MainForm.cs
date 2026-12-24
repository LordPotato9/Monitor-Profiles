using System.Drawing.Drawing2D;
using MonitorTool.Core.Core;
using MonitorTool.Core.Models;

namespace MonitorTool.UI;

/// <summary>The main window of the tool.</summary>
public sealed class MainForm : Form
{
    private readonly DisplayService _service = new();
    private readonly ProfileStore _store = new();

    private DisplaySnapshot _snapshot = new(Array.Empty<MonitorInfo>());

    /// <summary>
    /// The layout the user is working with. It is the source of truth for the
    /// mirroring, so a monitor that is currently switched off can still be part of a
    /// mirrored pair and joins as soon as it is powered on.
    /// </summary>
    private DisplayProfile _draft = new();

    private FittedListView _monitorList = null!;
    private FittedListView _layoutList = null!;
    private StatusStrip _statusBar = null!;
    private ToolStripStatusLabel _statusLabel = null!;
    private Button _mirrorButton = null!;
    private Button _extendButton = null!;
    private Button _disconnectButton = null!;
    private Button _enableButton = null!;
    private Button _applyLayoutButton = null!;
    private Button _editLayoutButton = null!;
    private Button _deleteLayoutButton = null!;
    private Button _saveLayoutButton = null!;

    /// <summary>The width every column would like to have, used to fit the list.</summary>
    private readonly Dictionary<ListView, int[]> _naturalWidths = new();

    /// <summary>The width the columns have right now, used to spot a change.</summary>
    private readonly Dictionary<ListView, int[]> _appliedWidths = new();

    /// <summary>Guards the column fit against its own resize.</summary>
    private bool _fitting;

    public MainForm()
    {
        Text = "Monitor Tool";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(900, 560);
        Size = new Size(1160, 700);
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9f);

        ApplyApplicationIcon();

        BuildInterface();

        RefreshDisplays();
        RefreshLayouts();

        Shown += (_, _) =>
        {
            FitColumns(_monitorList);
            FitColumns(_layoutList);
        };
    }

    /// <summary>
    /// Loads the application icon so the window, task bar and Alt+Tab entry use it
    /// instead of the default WinForms icon.
    /// </summary>
    private void ApplyApplicationIcon()
    {
        try
        {
            using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("MonitorTool.app.ico");
            if (stream is not null)
            {
                Icon = new Icon(stream);
            }
        }
        catch (Exception)
        {
            // The icon is purely cosmetic, so a failure here must not stop the tool.
        }
    }

    private void BuildInterface()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Theme.Background,
            Padding = new Padding(16, 14, 16, 10),
        };

        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        root.Controls.Add(BuildHeader(), 0, 0);
        root.Controls.Add(BuildContent(), 0, 1);
        root.Controls.Add(BuildActionBar(), 0, 2);

        _statusLabel = new ToolStripStatusLabel("Ready") { ForeColor = Theme.TextDim, Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        _statusBar = new StatusStrip { BackColor = Theme.Surface, SizingGrip = false };
        _statusBar.Items.Add(_statusLabel);

        var host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background, Padding = new Padding(0, 0, 0, 0) };
        host.Controls.Add(root);
        host.Controls.Add(_statusBar);

        Controls.Add(host);
    }

    private Control BuildHeader()
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };

        var title = new Label
        {
            Text = "Monitor Tool",
            Font = new Font("Segoe UI Semibold", 17f),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new Point(0, 0),
        };

        var subtitle = new Label
        {
            Text = "Switch between extended and duplicated displays, or turn a display off.",
            Font = new Font("Segoe UI", 9.5f),
            ForeColor = Theme.TextDim,
            AutoSize = true,
            Location = new Point(2, 31),
        };

        var refresh = MakeButton("Refresh", Theme.Accent, Color.White, 96);
        refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        refresh.Location = new Point(0, 6);
        refresh.Click += (_, _) => RefreshDisplays();

        panel.Controls.Add(title);
        panel.Controls.Add(subtitle);
        panel.Controls.Add(refresh);

        panel.Resize += (_, _) =>
        {
            refresh.Left = panel.ClientSize.Width - refresh.Width;
            subtitle.Left = 2;
        };

        return panel;
    }

    private Control BuildContent()
    {
        var columns = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Background,
        };

        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));

        columns.Controls.Add(BuildMonitorPane(), 0, 0);
        columns.Controls.Add(BuildLayoutPane(), 1, 0);

        return columns;
    }

    private Control BuildMonitorPane()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Background,
            Padding = new Padding(0, 0, 10, 0),
        };

        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        panel.Controls.Add(MakeHeading("Displays"), 0, 0);

        _monitorList = new FittedListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = true,
            HideSelection = false,
            OwnerDraw = true,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            GridLines = false,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            ShowItemToolTips = true,
        };

        _monitorList.Columns.Add("", 34);
        _monitorList.Columns.Add("Monitor", 190);
        _monitorList.Columns.Add("State", 100);
        _monitorList.Columns.Add("Resolution", 100);
        _monitorList.Columns.Add("Hz", 72);
        _monitorList.Columns.Add("Position", 86);
        _monitorList.Columns.Add("Port", 108);

        _monitorList.DrawColumnHeader += OnDrawColumnHeader;
        _monitorList.DrawItem += OnDrawMonitorItem;
        _monitorList.DrawSubItem += OnDrawMonitorSubItem;
        _monitorList.SelectedIndexChanged += (_, _) => UpdateActionState();
        _monitorList.DoubleClick += (_, _) => MirrorSelection();
        _monitorList.Resize += (_, _) => FitColumns(_monitorList);
        _monitorList.ColumnWidthChanged += (_, _) => OnColumnWidthChanged(_monitorList);
        _monitorList.ColumnDragged += (_, e) => OnColumnDragged(_monitorList, e);

        panel.Controls.Add(_monitorList, 0, 1);

        return panel;
    }

    private Control BuildLayoutPane()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Background,
        };

        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        panel.Controls.Add(MakeHeading("Layouts"), 0, 0);

        _layoutList = new FittedListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            HideSelection = false,
            OwnerDraw = true,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            GridLines = false,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
        };

        _layoutList.Columns.Add("Name", 150);
        _layoutList.Columns.Add("Content", 160);
        _layoutList.Columns.Add("Saved", 130);

        _layoutList.DrawColumnHeader += OnDrawColumnHeader;
        _layoutList.DrawItem += OnDrawLayoutItem;
        _layoutList.DrawSubItem += OnDrawLayoutSubItem;
        _layoutList.SelectedIndexChanged += (_, _) => UpdateActionState();
        _layoutList.DoubleClick += (_, _) => ApplySelectedLayout();
        _layoutList.Resize += (_, _) => FitColumns(_layoutList);
        _layoutList.ColumnWidthChanged += (_, _) => OnColumnWidthChanged(_layoutList);
        _layoutList.ColumnDragged += (_, e) => OnColumnDragged(_layoutList, e);

        panel.Controls.Add(_layoutList, 0, 1);

        return panel;
    }

    private Control BuildActionBar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Background,
        };

        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));

        var left = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Background,
            Padding = new Padding(0, 8, 0, 0),
        };

        _mirrorButton = MakeButton("Duplicate selected", Theme.Accent, Color.White, 150);
        _mirrorButton.Click += (_, _) => MirrorSelection();

        _extendButton = MakeButton("Extend all", Theme.SurfaceAlt, Theme.Text, 96);
        _extendButton.Click += (_, _) => ExtendAll();

        _disconnectButton = MakeButton("Disconnect", Theme.SurfaceAlt, Theme.Text, 100);
        _disconnectButton.Click += (_, _) => DisconnectSelection();

        _enableButton = MakeButton("Enable", Theme.SurfaceAlt, Theme.Text, 82);
        _enableButton.Click += (_, _) => EnableSelection();

        left.Controls.Add(_mirrorButton);
        left.Controls.Add(_extendButton);
        left.Controls.Add(_disconnectButton);
        left.Controls.Add(_enableButton);

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Theme.Background,
            Padding = new Padding(0, 8, 0, 0),
        };

        _saveLayoutButton = MakeButton("Save current layout", Theme.SurfaceAlt, Theme.Text, 150);
        _saveLayoutButton.Click += (_, _) => SaveCurrentLayout();

        _deleteLayoutButton = MakeButton("Delete", Theme.SurfaceAlt, Theme.Text, 82);
        _deleteLayoutButton.Click += (_, _) => DeleteSelectedLayout();

        _editLayoutButton = MakeButton("Edit", Theme.SurfaceAlt, Theme.Text, 72);
        _editLayoutButton.Click += (_, _) => EditSelectedLayout();

        _applyLayoutButton = MakeButton("Apply layout", Theme.Accent, Color.White, 116);
        _applyLayoutButton.Click += (_, _) => ApplySelectedLayout();

        right.Controls.Add(_applyLayoutButton);
        right.Controls.Add(_editLayoutButton);
        right.Controls.Add(_deleteLayoutButton);
        right.Controls.Add(_saveLayoutButton);

        bar.Controls.Add(left, 0, 0);
        bar.Controls.Add(right, 1, 0);

        return bar;
    }

    private static Label MakeHeading(string text) => new()
    {
        Text = text.ToUpperInvariant(),
        Font = new Font("Segoe UI Semibold", 8.5f),
        ForeColor = Theme.TextFaint,
        AutoSize = true,
        Location = new Point(2, 6),
    };

    private static Button MakeButton(string text, Color fill, Color fore, int width)
    {
        var button = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            BackColor = fill,
            ForeColor = fore,
            Font = new Font("Segoe UI", 9f),
            Size = new Size(width, 34),
            Margin = new Padding(0, 0, 8, 0),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };

        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = fill == Theme.SurfaceAlt ? Theme.Border : fill;
        button.FlatAppearance.MouseOverBackColor = fill == Theme.SurfaceAlt ? Theme.Border : Theme.Accent;
        button.FlatAppearance.MouseDownBackColor = Theme.AccentDark;

        return button;
    }

    private void OnDrawColumnHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
    {
        var list = sender as ListView;
        Rectangle bounds = e.Bounds;

        // The native header control paints any strip to the right of the last
        // column in the system colour, which shows up as a white gap. The last
        // column is painted across the whole header width so it is covered.
        if (list is not null && e.ColumnIndex == list.Columns.Count - 1)
        {
            int headerWidth = list is FittedListView fitted ? fitted.HeaderClientWidth : list.ClientSize.Width;
            int width = headerWidth - bounds.Left;
            if (width > bounds.Width)
            {
                bounds = new Rectangle(bounds.Left, bounds.Top, width, bounds.Height);
            }
        }

        using var brush = new SolidBrush(Theme.SurfaceAlt);
        e.Graphics.FillRectangle(brush, bounds);

        using var pen = new Pen(Theme.Border);
        e.Graphics.DrawLine(pen, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);

        Rectangle textBounds = e.Bounds;
        textBounds.Offset(6, 0);
        textBounds.Height -= 4;

        TextRenderer.DrawText(
            e.Graphics,
            e.Header?.Text ?? string.Empty,
            new Font("Segoe UI Semibold", 8.5f),
            textBounds,
            Theme.TextFaint,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void OnColumnWidthChanged(FittedListView list)
    {
        if (_fitting)
        {
            return;
        }

        RememberColumnWidths(list);
        FitColumns(list);
    }

    /// <summary>
    /// Excel-style divider drag: only the dragged column changes width and the
    /// following columns shift. To keep the whole table in one view (no bottom
    /// scroll bar, no empty strip), the last column absorbs the difference.
    /// </summary>
    private void OnColumnDragged(FittedListView list, FittedListView.ColumnDragEventArgs e)
    {
        int count = list.Columns.Count;
        int column = e.Column;
        if (count < 2 || column < 0 || column >= count - 1 || e.StartWidths.Length != count)
        {
            return;
        }

        int available = list.ClientSize.Width - VerticalScrollBarWidth(list);
        int last = count - 1;
        int[] widths = (int[])e.StartWidths.Clone();

        // Sum of the fixed columns (everything except the dragged and last one).
        int fixedTotal = 0;
        for (int i = 0; i < count; i++)
        {
            if (i != column && i != last)
            {
                fixedTotal += widths[i];
            }
        }

        int maxColumn = Math.Max(MinColumnWidth, available - fixedTotal - MinColumnWidth);
        widths[column] = Math.Clamp(e.DesiredWidth, MinColumnWidth, maxColumn);
        widths[last] = Math.Max(MinColumnWidth, available - fixedTotal - widths[column]);

        // If the last column would be squeezed below its minimum, take the
        // remaining space from the columns to the right of the dragged one.
        int deficit = (fixedTotal + widths[column] + widths[last]) - available;
        for (int i = last - 1; i > column && deficit > 0; i--)
        {
            int slack = Math.Max(0, widths[i] - MinColumnWidth);
            int take = Math.Min(deficit, slack);
            widths[i] -= take;
            deficit -= take;
        }

        if (deficit > 0)
        {
            widths[column] = Math.Max(MinColumnWidth, widths[column] - deficit);
        }

        // Hand any rounding drift to the last column so the sum matches exactly.
        int sum = 0;
        for (int i = 0; i < count; i++)
        {
            sum += widths[i];
        }

        widths[last] += available - sum;

        _naturalWidths[list] = widths;
        _fitting = true;
        try
        {
            for (int i = 0; i < count; i++)
            {
                list.Columns[i].Width = widths[i];
            }
        }
        finally
        {
            _fitting = false;
        }

        if (!_appliedWidths.TryGetValue(list, out int[]? applied) || !SameWidths(applied, widths))
        {
            _appliedWidths[list] = widths;
            RefreshScrollRange(list);
        }

        list.HideHorizontalScrollBar();
    }

    private void RememberColumnWidths(FittedListView list)
    {
        int[] widths = new int[list.Columns.Count];
        for (int i = 0; i < widths.Length; i++)
        {
            widths[i] = list.Columns[i].Width;
        }

        _naturalWidths[list] = widths;
    }

    /// <summary>
    /// Keeps the columns in step with the list width: they are stretched when
    /// there is room left and scaled down when they do not fit. Without this the
    /// area right of the last column stays empty and the native header paints it
    /// in the system colour.
    /// </summary>
    private void FitColumns(ListView list)
    {
        if (_fitting)
        {
            return;
        }

        int count = list.Columns.Count;
        if (count == 0)
        {
            return;
        }

        if (!_naturalWidths.TryGetValue(list, out int[]? natural))
        {
            natural = new int[count];
            for (int i = 0; i < count; i++)
            {
                natural[i] = list.Columns[i].Width;
            }

            _naturalWidths[list] = natural;
        }

        // Fit to the list client width so the columns never overflow into a
        // horizontal scroll bar. The header's own 1-2 extra pixels are covered
        // by OnDrawColumnHeader extending the last column's background.
        int available = list.ClientSize.Width - VerticalScrollBarWidth(list);
        if (available <= 0)
        {
            return;
        }

        int total = 0;
        for (int i = 0; i < count; i++)
        {
            total += natural[i];
        }

        int[] widths = new int[count];

        if (total <= available)
        {
            // There is room left, the last column takes it.
            for (int i = 0; i < count; i++)
            {
                widths[i] = natural[i];
            }

            widths[count - 1] += available - total;
        }
        else
        {
            // Scale the columns down so they all fit and no horizontal scroll
            // bar shows up underneath the list. The first column only holds a
            // status dot and keeps its size.
            int keep = natural[0];
            double scale = (double)(available - keep) / Math.Max(1, total - keep);

            widths[0] = keep;
            int used = keep;
            for (int i = 1; i < count; i++)
            {
                int width = Math.Max(MinColumnWidth, (int)Math.Round(natural[i] * scale));
                widths[i] = width;
                used += width;
            }

            // Hand out the rounding drift, or take it back when the columns are
            // a little too wide because of the minimum width.
            int drift = available - used;
            while (drift != 0)
            {
                int target = -1;
                int room = 0;
                for (int i = 1; i < count; i++)
                {
                    int free = widths[i] - MinColumnWidth;
                    if (free > room)
                    {
                        room = free;
                        target = i;
                    }
                }

                if (target < 0)
                {
                    break;
                }

                int step = drift > 0 ? Math.Min(drift, room) : Math.Max(drift, -room);
                widths[target] += step;
                drift -= step;
            }
        }

        _fitting = true;
        try
        {
            for (int i = 0; i < count; i++)
            {
                list.Columns[i].Width = widths[i];
            }
        }
        finally
        {
            _fitting = false;
        }

        if (!_appliedWidths.TryGetValue(list, out int[]? applied) || !SameWidths(applied, widths))
        {
            _appliedWidths[list] = widths;
            RefreshScrollRange(list);
        }

        if (list is FittedListView fitted)
        {
            fitted.HideHorizontalScrollBar();
        }
    }

    private static bool SameWidths(int[] left, int[] right)
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        for (int i = 0; i < left.Length; i++)
        {
            if (left[i] != right[i])
            {
                return false;
            }
        }

        return true;
    }
    /// <summary>
    /// The native list keeps the horizontal scroll bar on screen when the
    /// columns become narrower. A short resize makes the control look at the
    /// range again, so the bar disappears when everything fits.
    /// </summary>
    private void RefreshScrollRange(ListView list)
    {
        if (_fitting)
        {
            return;
        }

        _fitting = true;
        try
        {
            int width = list.Width;
            list.Width = width - 1;
            list.Width = width;
        }
        finally
        {
            _fitting = false;
        }
    }

    private const int MinColumnWidth = 48;

    private static int VerticalScrollBarWidth(ListView list)
    {
        if (list.Items.Count == 0 || !list.IsHandleCreated)
        {
            return 0;
        }

        Rectangle first = list.Items[0].Bounds;
        int rowHeight = first.Height > 0 ? first.Height : list.Font.Height + 4;

        return rowHeight * list.Items.Count > list.ClientSize.Height
            ? SystemInformation.VerticalScrollBarWidth
            : 0;
    }

    private void OnDrawMonitorItem(object? sender, DrawListViewItemEventArgs e)
    {
        e.DrawDefault = false;

        var item = (ListViewItem)e.Item!;
        var monitor = (MonitorInfo)item.Tag!;
        var list = (ListView)sender!;

        Color background = item.Selected ? Theme.AccentDark : item.Index % 2 == 0 ? Theme.Surface : Theme.SurfaceAlt;
        using var brush = new SolidBrush(background);
        e.Graphics.FillRectangle(brush, e.Bounds);

        // Paint every column here. When the hot item changes Windows repaints the
        // row but only sends DrawSubItem for the first column, so text in the other
        // columns would otherwise vanish until the row is selected.
        int x = e.Bounds.Left;
        for (int column = 0; column < list.Columns.Count && column < item.SubItems.Count; column++)
        {
            var bounds = new Rectangle(x, e.Bounds.Top, list.Columns[column].Width, e.Bounds.Height);
            DrawMonitorCell(e.Graphics, monitor, item.SubItems[column].Text, column, bounds);
            x += bounds.Width;
        }
    }

    private void OnDrawMonitorSubItem(object? sender, DrawListViewSubItemEventArgs e)
    {
        e.DrawDefault = false;
    }

    private void DrawMonitorCell(Graphics graphics, MonitorInfo monitor, string text, int column, Rectangle bounds)
    {
        if (column == 0)
        {
            Theme.DrawDot(graphics, Theme.ForState(monitor.State), bounds, monitor.IsActive);
            return;
        }

        Color color = column switch
        {
            1 => Theme.Text,
            2 => Theme.ForState(monitor.State),
            _ => Theme.TextDim,
        };

        if (monitor.IsMirrored && column == 3)
        {
            text += "  (mirrored)";
            color = Theme.Warning;
        }

        bounds.Offset(4, 0);
        bounds.Width -= 6;

        TextRenderer.DrawText(
            graphics,
            text,
            Font,
            bounds,
            color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void OnDrawLayoutItem(object? sender, DrawListViewItemEventArgs e)
    {
        e.DrawDefault = false;

        var item = (ListViewItem)e.Item!;
        var list = (ListView)sender!;

        Color background = item.Selected ? Theme.AccentDark : item.Index % 2 == 0 ? Theme.Surface : Theme.SurfaceAlt;
        using var brush = new SolidBrush(background);
        e.Graphics.FillRectangle(brush, e.Bounds);

        // Paint every column here for the same reason as the monitor list: a hover
        // repaint only sends DrawSubItem for column 0.
        int x = e.Bounds.Left;
        for (int column = 0; column < list.Columns.Count && column < item.SubItems.Count; column++)
        {
            var bounds = new Rectangle(x, e.Bounds.Top, list.Columns[column].Width, e.Bounds.Height);
            bounds.Offset(4, 0);
            bounds.Width -= 6;

            TextRenderer.DrawText(
                e.Graphics,
                item.SubItems[column].Text,
                Font,
                bounds,
                column == 0 ? Theme.Text : Theme.TextDim,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            x += list.Columns[column].Width;
        }
    }

    private void OnDrawLayoutSubItem(object? sender, DrawListViewSubItemEventArgs e)
    {
        e.DrawDefault = false;
    }

    private void RefreshDisplays()
    {
        try
        {
            _snapshot = _service.Capture();
        }
        catch (Exception ex)
        {
            SetStatus("Could not read the display configuration: " + ex.Message, Theme.Danger);
            return;
        }

        SyncDraft();

        _monitorList.BeginUpdate();
        _monitorList.Items.Clear();

        foreach (MonitorInfo monitor in _snapshot.Monitors)
        {
            // Windows keeps one device instance per output, so a monitor that was
            // plugged into another output before shows up twice. Such a record is
            // the same physical monitor and is not listed a second time.
            if (monitor.HasConnectedTwin)
            {
                continue;
            }

            var item = new ListViewItem(new[]
            {
                string.Empty,
                monitor.Name,
                monitor.StateText,
                monitor.ResolutionText,
                monitor.RefreshRateText,
                monitor.PositionText,
                monitor.Port ?? monitor.Connector ?? "-",
            })
            {
                Tag = monitor,
            };

            if (!monitor.IsActive)
            {
                item.ForeColor = Theme.TextFaint;
            }

            string? tip = BuildMonitorTip(monitor);
            if (tip is not null)
            {
                item.ToolTipText = tip;
            }

            _monitorList.Items.Add(item);
        }

        _monitorList.EndUpdate();
        FitColumns(_monitorList);
        UpdateActionState();
    }

    /// <summary>
    /// Explains a monitor that is also known on another output, so that a model
    /// that appears more than once in the registry is not mistaken for a second
    /// monitor.
    /// </summary>
    private string? BuildMonitorTip(MonitorInfo monitor)
    {
        var others = _snapshot.Monitors
            .Where(m => m.HasConnectedTwin && string.Equals(m.Name, monitor.Name, StringComparison.OrdinalIgnoreCase))
            .Select(m => m.Port ?? "another output")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (others.Count == 0)
        {
            return null;
        }

        return $"{monitor.Name} is also known on {string.Join(" and ", others)}.";
    }

    /// <summary>
    /// Takes over the sizes and positions of the live desktop without throwing away
    /// what the user has arranged, such as a monitor that is part of a mirrored pair
    /// but currently switched off.
    /// </summary>
    private void SyncDraft()
    {
        var live = LayoutBuilder.FromCurrent(_snapshot);

        foreach (MonitorInfo monitor in _snapshot.Monitors)
        {
            ProfileEntry? entry = live.Entries.FirstOrDefault(e => e.MonitorId == monitor.Id);
            if (entry is null)
            {
                continue;
            }

            ProfileEntry? previous = _draft.Entries.FirstOrDefault(e => e.MonitorId == monitor.Id);

            if (monitor.IsActive)
            {
                if (monitor.CloneGroup is null)
                {
                    // A display that stands on its own takes the place it has now.
                    entry.X = monitor.X;
                    entry.Y = monitor.Y;
                    entry.Width = monitor.Width;
                    entry.Height = monitor.Height;
                }

                entry.RefreshRate = monitor.RefreshRate;
                entry.PixelFormat = monitor.PixelFormat;
                entry.TargetSignal = monitor.TargetSignal is null ? null : VideoSignalData.FromNative(monitor.TargetSignal);
                entry.Enabled = true;
                entry.CloneGroup = monitor.CloneGroup;
            }
            else if (previous is not null)
            {
                // Not on the desktop, so whatever the user arranged is kept.
                entry.Enabled = previous.Enabled;
                entry.CloneGroup = previous.CloneGroup;
            }
        }

        // Find out which group of the layout ended up in which group of the desktop.
        var liveNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string group in _draft.Entries.Where(e => e.CloneGroup is not null).Select(e => e.CloneGroup!).Distinct())
        {
            ProfileEntry? member = _draft.Entries.FirstOrDefault(e =>
                e.CloneGroup == group && live.Entries.Any(l => l.MonitorId == e.MonitorId && l.Enabled));

            if (member is null)
            {
                continue;
            }

            ProfileEntry? liveMember = live.Entries.FirstOrDefault(l => l.MonitorId == member.MonitorId);
            if (liveMember?.CloneGroup is null)
            {
                continue;
            }

            liveNames[group] = liveMember.CloneGroup;
        }

        // Monitors that are not part of the desktop keep the place they have in the layout.
        foreach (ProfileEntry entry in _draft.Entries)
        {
            if (live.Entries.Any(e => e.MonitorId == entry.MonitorId))
            {
                continue;
            }

            ProfileEntry copy = entry.Clone();
            if (copy.CloneGroup is not null && liveNames.TryGetValue(copy.CloneGroup, out string? name))
            {
                copy.CloneGroup = name;
            }

            live.Entries.Add(copy);
        }

        _draft = live;
    }

    private void RefreshLayouts()
    {
        _layoutList.BeginUpdate();
        _layoutList.Items.Clear();

        foreach (DisplayProfile profile in _store.Load())
        {
            var item = new ListViewItem(new[] { profile.Name, profile.Summary, profile.ModifiedAt.ToString("yyyy-MM-dd HH:mm") })
            {
                Tag = profile,
            };

            _layoutList.Items.Add(item);
        }

        _layoutList.EndUpdate();
        FitColumns(_layoutList);
        UpdateActionState();
    }

    private void UpdateActionState()
    {
        ListViewItem[] selected = _monitorList.SelectedItems.Cast<ListViewItem>().ToArray();
        var monitors = selected.Select(i => (MonitorInfo)i.Tag!).ToList();

        bool hasSelection = monitors.Count > 0;
        bool canMirror = monitors.Count >= 2 && monitors.All(m => m.IsPresent);
        bool canDisconnect = monitors.Count > 0 && monitors.Any(m => m.IsActive);
        bool canEnable = monitors.Count > 0 && monitors.Any(m => !m.IsActive);

        _mirrorButton.Enabled = canMirror;
        _extendButton.Enabled = _snapshot.ActiveCount > 1;
        _disconnectButton.Enabled = canDisconnect;
        _enableButton.Enabled = canEnable;

        bool hasLayout = _layoutList.SelectedItems.Count > 0;
        _applyLayoutButton.Enabled = hasLayout;
        _editLayoutButton.Enabled = hasLayout;
        _deleteLayoutButton.Enabled = hasLayout;
        _saveLayoutButton.Enabled = _snapshot.Monitors.Count > 0;
    }

    private void MirrorSelection()
    {
        var monitors = SelectedMonitors();
        if (monitors.Count < 2)
        {
            SetStatus("Select at least two displays to duplicate them.", Theme.Warning);
            return;
        }

        if (!monitors.Any(m => m.IsActive))
        {
            SetStatus("At least one of the selected displays has to be switched on.", Theme.Warning);
            return;
        }

        _draft = LayoutBuilder.WithMirrors(_draft, monitors.Select(m => m.Id));
        ApplyProfile(_draft, "Duplicating " + string.Join(" and ", monitors.Select(m => m.Name)) + ".");
    }

    private void ExtendAll()
    {
        _draft = LayoutBuilder.WithoutMirrors(_draft);
        ApplyProfile(_draft, "Extending all displays.");
    }

    private void DisconnectSelection()
    {
        var monitors = SelectedMonitors();
        if (monitors.Count == 0)
        {
            SetStatus("Select the displays you want to disconnect.", Theme.Warning);
            return;
        }

        _draft = LayoutBuilder.Without(_draft, monitors.Select(m => m.Id));
        ApplyProfile(_draft, "Disconnecting " + string.Join(", ", monitors.Select(m => m.Name)) + ".");
    }

    private void EnableSelection()
    {
        var monitors = SelectedMonitors();
        if (monitors.Count == 0)
        {
            SetStatus("Select the displays you want to enable.", Theme.Warning);
            return;
        }

        _draft = LayoutBuilder.With(_draft, monitors.Select(m => m.Id));
        ApplyProfile(_draft, "Enabling " + string.Join(", ", monitors.Select(m => m.Name)) + ".");
    }

    private void ApplyProfile(DisplayProfile profile, string action)
    {
        SetStatus(action + " Please wait...", Theme.TextDim);

        try
        {
            ApplyResult result = _service.Apply(profile);

            if (result.Success)
            {
                var parts = new List<string> { result.Message };

                if (result.Skipped.Count > 0)
                {
                    parts.Add("not connected: " + string.Join(", ", result.Skipped));
                }

                if (result.Disconnected.Count > 0)
                {
                    parts.Add("switched off: " + string.Join(", ", result.Disconnected));
                }

                SetStatus(string.Join(". ", parts) + ".", Theme.Success);
            }
            else
            {
                SetStatus(result.Message, Theme.Danger);
            }
        }
        catch (Exception ex)
        {
            SetStatus("The layout could not be applied: " + ex.Message, Theme.Danger);
        }

        RefreshDisplays();
    }

    private void SaveCurrentLayout()
    {
        using var dialog = new NameDialog("Save layout", "Name of the new layout:");
        if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.Value))
        {
            return;
        }

        DisplayProfile profile = LayoutBuilder.Copy(_draft);
        profile.Name = dialog.Value.Trim();

        try
        {
            _store.Save(profile);
            RefreshLayouts();
            SetStatus($"Saved layout \"{profile.Name}\".", Theme.Success);
        }
        catch (Exception ex)
        {
            SetStatus("The layout could not be saved: " + ex.Message, Theme.Danger);
        }
    }

    private void ApplySelectedLayout()
    {
        if (_layoutList.SelectedItems.Count == 0)
        {
            return;
        }

        var profile = (DisplayProfile)_layoutList.SelectedItems[0].Tag!;
        _draft = LayoutBuilder.Copy(profile);
        ApplyProfile(_draft, $"Applying \"{profile.Name}\".");
    }

    private void EditSelectedLayout()
    {
        if (_layoutList.SelectedItems.Count == 0)
        {
            return;
        }

        var profile = (DisplayProfile)_layoutList.SelectedItems[0].Tag!;

        using var dialog = new LayoutDialog(profile, _snapshot);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            _store.Save(dialog.Result);
            RefreshLayouts();
            SetStatus($"Updated layout \"{dialog.Result.Name}\".", Theme.Success);
        }
        catch (Exception ex)
        {
            SetStatus("The layout could not be saved: " + ex.Message, Theme.Danger);
        }
    }

    private void DeleteSelectedLayout()
    {
        if (_layoutList.SelectedItems.Count == 0)
        {
            return;
        }

        var profile = (DisplayProfile)_layoutList.SelectedItems[0].Tag!;

        if (MessageBox.Show(
                this,
                $"Delete the layout \"{profile.Name}\"?",
                "Monitor Tool",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            _store.Delete(profile);
            RefreshLayouts();
            SetStatus($"Deleted layout \"{profile.Name}\".", Theme.Success);
        }
        catch (Exception ex)
        {
            SetStatus("The layout could not be deleted: " + ex.Message, Theme.Danger);
        }
    }

    private List<MonitorInfo> SelectedMonitors() => _monitorList.SelectedItems
        .Cast<ListViewItem>()
        .Select(i => (MonitorInfo)i.Tag!)
        .ToList();

    private void SetStatus(string text, Color color)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = color;
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        RefreshDisplays();
    }
}
