namespace FaviconCleaner;

internal sealed class PreviewForm : Form
{
    private const int PageSize = 250;
    private readonly (BrowserProfile Profile, IReadOnlyList<FaviconEntry> Entries)[] _groups;
    private readonly long[] _groupStarts;
    private readonly long _totalRows;
    private readonly DataGridView _grid;
    private readonly Button _previous = new() { Text = "上一页", AutoSize = true };
    private readonly Button _next = new() { Text = "下一页", AutoSize = true };
    private readonly Label _pageStatus = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private (BrowserProfile Profile, FaviconEntry Entry)[] _pageRows = [];
    private long _pageStart;

    internal PreviewForm(string target, IReadOnlyList<(BrowserProfile Profile, IReadOnlyList<FaviconEntry> Entries)> groups)
    {
        _groups = groups.Where(group => group.Entries.Count > 0).ToArray();
        _groupStarts = new long[_groups.Length];
        for (int index = 0; index < _groups.Length; index++)
        {
            _groupStarts[index] = _totalRows;
            _totalRows += _groups[index].Entries.Count;
        }

        Text = "Favicon 预览详情";
        Font = new Font("Microsoft YaHei UI", 10F);
        BackColor = Color.FromArgb(243, 246, 250);
        ForeColor = Color.FromArgb(25, 39, 52);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(1060, 540);
        MinimumSize = new Size(660, 380);
        MinimizeBox = false;
        ShowInTaskbar = false;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            ColumnCount = 1,
            RowCount = 3
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        layout.Controls.Add(new Label
        {
            AutoSize = true,
            Text = _totalRows > 0 ? $"{target} · {_totalRows:N0} 条图标关联记录" : $"{target} · 无匹配记录",
            Margin = new Padding(0, 0, 0, 12),
            Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold)
        }, 0, 0);
        _grid = CreateGrid();
        layout.Controls.Add(_grid, 0, 1);
        layout.Controls.Add(CreateFooter(), 0, 2);
        ShowPage(0);
    }

    private Control CreateFooter()
    {
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            Margin = new Padding(0, 10, 0, 0)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var pagination = new FlowLayoutPanel
        {
            Anchor = AnchorStyles.Left,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Visible = _totalRows > PageSize,
            Margin = Padding.Empty
        };
        _previous.Click += (_, _) => ShowPage(_pageStart - PageSize);
        _next.Click += (_, _) => ShowPage(_pageStart + PageSize);
        pagination.Controls.AddRange([_previous, _next, _pageStatus]);
        footer.Controls.Add(pagination, 0, 0);

        var close = new Button
        {
            Text = "关闭",
            DialogResult = DialogResult.Cancel,
            Anchor = AnchorStyles.Right,
            AutoSize = true,
            MinimumSize = new Size(90, 34),
            Margin = Padding.Empty
        };
        footer.Controls.Add(close, 1, 0);
        CancelButton = close;
        return footer;
    }

    private DataGridView CreateGrid()
    {
        var grid = new DataGridView
        {
            AccessibleName = "匹配到的网页和图标",
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            BackgroundColor = Color.White,
            GridColor = Color.FromArgb(220, 228, 235),
            BorderStyle = BorderStyle.FixedSingle,
            ReadOnly = true,
            VirtualMode = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText
        };
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(247, 249, 251);

        foreach (var (title, weight, minimum) in new[]
        {
            ("浏览器", 17F, 96), ("配置文件", 19F, 104), ("网页网址", 34F, 140), ("图标网址", 30F, 140)
        })
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = title,
                FillWeight = weight,
                MinimumWidth = minimum,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
        }

        grid.CellValueNeeded += (_, args) =>
        {
            if (args.RowIndex < 0 || args.RowIndex >= _pageRows.Length)
            {
                return;
            }

            var (profile, entry) = _pageRows[args.RowIndex];
            args.Value = args.ColumnIndex switch
            {
                0 => profile.Browser,
                1 => profile.Name,
                2 => entry.PageUrl,
                3 => entry.IconUrl.Length == 0 ? "—" : entry.IconUrl,
                _ => null
            };
        };
        grid.CellToolTipTextNeeded += (_, args) =>
        {
            if (args.RowIndex >= 0 && args.RowIndex < _pageRows.Length && args.ColumnIndex is 2 or 3)
            {
                var entry = _pageRows[args.RowIndex].Entry;
                args.ToolTipText = args.ColumnIndex == 2 ? entry.PageUrl : entry.IconUrl;
            }
        };
        return grid;
    }

    private void ShowPage(long start)
    {
        if (start < 0 || (start >= _totalRows && start != 0))
        {
            return;
        }

        _pageStart = start;
        _pageRows = ReadPage(start);
        _grid.ClearSelection();
        _grid.CurrentCell = null;
        _grid.RowCount = _pageRows.Length;
        if (_grid.FirstDisplayedScrollingRowIndex > 0)
        {
            _grid.FirstDisplayedScrollingRowIndex = 0;
        }
        _grid.Invalidate();

        long end = start + _pageRows.Length;
        _previous.Enabled = start > 0;
        _next.Enabled = end < _totalRows;
        _pageStatus.Text = _totalRows > 0 ? $"第 {start + 1:N0}–{end:N0} 条，共 {_totalRows:N0} 条" : string.Empty;
    }

    private (BrowserProfile Profile, FaviconEntry Entry)[] ReadPage(long start)
    {
        int count = (int)Math.Min(PageSize, _totalRows - start);
        if (count == 0)
        {
            return [];
        }

        var rows = new (BrowserProfile Profile, FaviconEntry Entry)[count];
        int groupIndex = Array.BinarySearch(_groupStarts, start);
        if (groupIndex < 0)
        {
            groupIndex = ~groupIndex - 1;
        }

        int entryIndex = (int)(start - _groupStarts[groupIndex]);
        for (int index = 0; index < count; index++)
        {
            var (profile, entries) = _groups[groupIndex];
            rows[index] = (profile, entries[entryIndex]);
            if (++entryIndex == entries.Count)
            {
                groupIndex++;
                entryIndex = 0;
            }
        }

        return rows;
    }
}
