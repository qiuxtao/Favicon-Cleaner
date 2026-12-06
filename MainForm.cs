namespace FaviconCleaner;

internal sealed class MainForm : Form
{
    private const string ReadyMessage = "建议先退出对应浏览器。若仍有进程，可在操作前选择强制结束。";
    private static readonly Color Background = Color.FromArgb(243, 246, 250);
    private static readonly Color Ink = Color.FromArgb(25, 39, 52);
    private static readonly Color Muted = Color.FromArgb(70, 88, 103);
    private static readonly Color Accent = Color.FromArgb(16, 101, 97);

    private readonly TextBox _domain = new()
    {
        Dock = DockStyle.Fill,
        PlaceholderText = "例如 github 或 /settings",
        AccessibleName = "网址关键字",
        Margin = new Padding(0, 0, 14, 0)
    };
    private readonly Label _searchLabel = new()
    {
        Text = "网址关键字",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 0, 14, 0)
    };
    private readonly CheckBox _exactDomain = new()
    {
        Text = "精确匹配域名",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = Padding.Empty
    };
    private readonly ListView _profiles = new()
    {
        AccessibleName = "浏览器配置",
        Dock = DockStyle.Fill,
        View = View.Details,
        HeaderStyle = ColumnHeaderStyle.Nonclickable,
        FullRowSelect = true,
        ShowItemToolTips = true,
        CheckBoxes = true,
        MultiSelect = false,
        HideSelection = false,
        Margin = Padding.Empty
    };
    private readonly Button _rescan = CreateButton("重新扫描");
    private readonly Button _add = CreateButton("添加配置文件夹");
    private readonly Button _preview = CreateButton("预览详情");
    private readonly Button _clean = CreateButton("清理图标", primary: true);
    private readonly Label _status = new()
    {
        AutoSize = true,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = Muted,
        Margin = new Padding(0, 0, 14, 0)
    };
    private readonly List<BrowserProfile> _customProfiles = [];
    private bool _busy;
    private bool _reloadingProfiles;

    internal MainForm()
    {
        Text = "Favicon 清理器";
        Font = new Font("Microsoft YaHei UI", 10F);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Background;
        ForeColor = Ink;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(810, 580);
        MinimumSize = new Size(690, 500);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(24, 20, 24, 20),
            ColumnCount = 1,
            RowCount = 5
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        layout.Controls.Add(CreateHeader(), 0, 0);
        layout.Controls.Add(CreateDomainEditor(), 0, 1);
        layout.Controls.Add(CreateProfileHeader(), 0, 2);
        layout.Controls.Add(_profiles, 0, 3);
        layout.Controls.Add(CreateFooter(), 0, 4);

        _profiles.Columns.Add("浏览器");
        _profiles.Columns.Add("配置文件");
        _profiles.Columns.Add("匹配 / 清理结果");
        _profiles.Resize += (_, _) => ResizeColumns();
        _profiles.ItemChecked += (_, _) => UpdateActions();
        _domain.TextChanged += (_, _) => ResetResults();
        _exactDomain.CheckedChanged += (_, _) =>
        {
            _searchLabel.Text = _exactDomain.Checked ? "网页域名" : "网址关键字";
            _domain.AccessibleName = _searchLabel.Text;
            _domain.PlaceholderText = _exactDomain.Checked
                ? "例如 github.com 或 https://github.com"
                : "例如 github 或 /settings";
            ResetResults();
        };
        _rescan.Click += (_, _) => RefreshProfiles();
        _add.Click += (_, _) => AddProfile();
        _preview.Click += async (_, _) => await RunAsync(clean: false);
        _clean.Click += async (_, _) => await RunAsync(clean: true);
        FormClosing += (_, args) => args.Cancel = _busy;
        AcceptButton = _preview;

        RefreshProfiles();
        ResizeColumns();
        ActiveControl = _domain;
    }

    private static Control CreateHeader()
    {
        var panel = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            BackColor = Color.FromArgb(22, 47, 60),
            Padding = new Padding(18, 12, 18, 14),
            Margin = new Padding(0, 0, 0, 18)
        };
        panel.Controls.Add(new Label
        {
            Text = "Favicon 清理器",
            AutoSize = true,
            Font = new Font("Microsoft YaHei UI", 22F, FontStyle.Bold),
            ForeColor = Color.White,
            Margin = new Padding(0, 0, 0, 3)
        });
        panel.Controls.Add(new Label
        {
            Text = "按网页网址关键字或域名清理浏览器缓存的网站图标。",
            AutoSize = true,
            ForeColor = Color.FromArgb(220, 235, 240),
            Margin = Padding.Empty
        });
        return panel;
    }

    private Control CreateDomainEditor()
    {
        var row = CreateRow(new Padding(0, 0, 0, 16));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(_searchLabel);
        row.Controls.Add(_domain);
        row.Controls.Add(_exactDomain);
        return row;
    }

    private Control CreateProfileHeader()
    {
        var row = CreateRow(new Padding(0, 0, 0, 7));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(new Label
        {
            Text = "浏览器配置",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold),
            Margin = Padding.Empty
        });
        row.Controls.Add(_rescan);
        row.Controls.Add(_add);
        return row;
    }

    private Control CreateFooter()
    {
        var row = CreateRow(new Padding(0, 12, 0, 0));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(_status);
        row.Controls.Add(_preview);
        row.Controls.Add(_clean);
        return row;
    }

    private static TableLayoutPanel CreateRow(Padding margin) => new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Dock = DockStyle.Fill,
        ColumnCount = 3,
        RowCount = 1,
        Margin = margin
    };

    private static Button CreateButton(string text, bool primary = false)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right,
            MinimumSize = new Size(0, 34),
            Margin = new Padding(8, 0, 0, 0),
            Padding = new Padding(12, 3, 12, 3),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Accent : Color.White,
            ForeColor = primary ? Color.White : Ink,
            UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderColor = primary ? Accent : Color.FromArgb(178, 190, 200);
        return button;
    }

    private void ResizeColumns()
    {
        if (_profiles.Columns.Count != 3)
        {
            return;
        }

        int width = _profiles.ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
        if (width > 0)
        {
            _profiles.Columns[0].Width = width * 27 / 100;
            _profiles.Columns[1].Width = width * 47 / 100;
            _profiles.Columns[2].Width = width - _profiles.Columns[0].Width - _profiles.Columns[1].Width;
        }
    }

    private void RefreshProfiles(string? selectFolder = null)
    {
        var selected = _profiles.CheckedItems.Cast<ListViewItem>()
            .Select(item => ((BrowserProfile)item.Tag!).Folder)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (selectFolder is not null)
        {
            selected.Add(selectFolder);
        }

        _reloadingProfiles = true;
        _profiles.BeginUpdate();
        try
        {
            _profiles.Items.Clear();
            foreach (var profile in BrowserProfiles.Discover().Concat(_customProfiles).DistinctBy(
                profile => profile.Folder, StringComparer.OrdinalIgnoreCase))
            {
                var item = new ListViewItem([profile.Browser, profile.Name, "—"])
                {
                    Tag = profile,
                    ToolTipText = profile.Folder,
                    Checked = selected.Contains(profile.Folder)
                };
                _profiles.Items.Add(item);
                if (string.Equals(profile.Folder, selectFolder, StringComparison.OrdinalIgnoreCase))
                {
                    item.Selected = true;
                    item.EnsureVisible();
                }
            }
        }
        finally
        {
            _profiles.EndUpdate();
            _reloadingProfiles = false;
        }

        ResetResults();
    }

    private void AddProfile()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择包含 Favicons 数据库的 Chromium 浏览器配置文件夹",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dialog.SelectedPath));
        var profile = BrowserProfiles.CreateManualProfile(folder);
        if (!File.Exists(profile.DatabasePath))
        {
            MessageBox.Show(this, "该文件夹没有 Favicons 数据库。请选择浏览器配置文件夹，例如 Default 或 Profile 1。",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!_profiles.Items.Cast<ListViewItem>().Any(item =>
            string.Equals(((BrowserProfile)item.Tag!).Folder, folder, StringComparison.OrdinalIgnoreCase)))
        {
            _customProfiles.Add(profile);
        }

        RefreshProfiles(folder);
    }

    private void ResetResults()
    {
        foreach (ListViewItem item in _profiles.Items)
        {
            item.SubItems[2].Text = "—";
            item.ToolTipText = ((BrowserProfile)item.Tag!).Folder;
        }

        _status.ForeColor = Muted;
        _status.Text = _profiles.Items.Count == 0
            ? "未找到浏览器配置。可手动添加含 Favicons 文件的配置文件夹。"
            : ReadyMessage;
        UpdateActions();
    }

    private void UpdateActions()
    {
        if (_reloadingProfiles)
        {
            return;
        }

        bool canRun = !_busy && _profiles.CheckedItems.Count > 0 && !string.IsNullOrWhiteSpace(_domain.Text);
        _preview.Enabled = canRun;
        _clean.Enabled = canRun;
        _domain.Enabled = !_busy;
        _exactDomain.Enabled = !_busy;
        _profiles.Enabled = !_busy;
        _rescan.Enabled = !_busy;
        _add.Enabled = !_busy;
        UseWaitCursor = _busy;
    }

    private async Task RunAsync(bool clean)
    {
        DomainTarget target;
        try
        {
            target = DomainTarget.Parse(_domain.Text, _exactDomain.Checked);
        }
        catch (FormatException exception)
        {
            _status.ForeColor = Color.Maroon;
            _status.Text = exception.Message;
            _domain.Focus();
            return;
        }

        var items = _profiles.CheckedItems.Cast<ListViewItem>().ToArray();
        var profiles = items.Select(item => (BrowserProfile)item.Tag!).ToArray();
        string targetSummary = target.Exact
            ? $"网页域名为「{target.SearchText}」"
            : $"网页网址包含「{target.SearchText}」";
        string operation = clean ? "清理" : "预览";
        string description = $"{operation} {profiles.Length} 个配置中的所有匹配图标";

        _busy = true;
        UpdateActions();
        _status.ForeColor = Muted;
        _status.Text = "正在检查浏览器进程…";

        try
        {
            var running = await Task.Run(() => BrowserProcesses.Find(profiles));
            UseWaitCursor = false;
            var failures = new List<string>();
            if (running.Length > 0)
            {
                bool? forceStop = AskToStopBrowsers(running, operation, $"{description}。\n{targetSummary}", clean);
                if (forceStop is null)
                {
                    _status.Text = $"已取消{operation}。";
                    return;
                }

                if (forceStop.Value)
                {
                    UseWaitCursor = true;
                    _status.Text = "正在结束浏览器进程…";
                    var stopped = await Task.Run(() => BrowserProcesses.Stop(running));
                    failures.AddRange(stopped.Failures);
                }
            }
            else if (clean && MessageBox.Show(this, $"{description}？\n\n{targetSummary}", Text,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK)
            {
                _status.Text = "已取消清理。";
                return;
            }

            string action = clean ? "清理" : "匹配";
            UseWaitCursor = true;
            _status.Text = $"正在{action}图标关联记录…";
            var results = await Task.Run(() => profiles.Select(profile => ProcessProfile(profile, target, clean)).ToArray());
            long total = 0;
            for (int i = 0; i < results.Length; i++)
            {
                var item = items[i];
                var result = results[i];
                if (result.Error is { } error)
                {
                    item.SubItems[2].Text = clean ? "清理失败" : "读取失败";
                    item.ToolTipText = $"{profiles[i].Folder}\n{error}";
                    failures.Add($"{profiles[i].Browser} · {profiles[i].Name}\n{error}");
                }
                else
                {
                    item.SubItems[2].Text = $"{action} {result.Count:N0} 条";
                    item.ToolTipText = profiles[i].Folder;
                    total += result.Count;
                }
            }

            string summary = $"{targetSummary}\n{action} {total:N0} 条图标关联记录";
            UseWaitCursor = false;
            if (failures.Count > 0)
            {
                _status.ForeColor = Color.Maroon;
                _status.Text = $"{summary}，部分操作失败。";
                string details = string.Join("\n\n", failures.Take(5));
                if (failures.Count > 5)
                {
                    details += $"\n\n另有 {failures.Count - 5} 条失败信息。";
                }

                MessageBox.Show(this, details, "部分操作失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else
            {
                _status.Text = summary + "。";
            }

            if (!clean && results.Any(result => result.Error is null))
            {
                var groups = results.Select((result, index) => (Profile: profiles[index], result.Entries)).ToArray();
                using var preview = new PreviewForm(targetSummary, groups);
                preview.ShowDialog(this);
            }
        }
        finally
        {
            _busy = false;
            UpdateActions();
        }
    }

    private bool? AskToStopBrowsers(BrowserProcessMatch[] running, string operation, string description, bool clean)
    {
        string browsers = string.Join("\n", running.GroupBy(process => process.Browser)
            .Select(group => $"{group.Key}（{group.Count()} 个进程）"));
        var forceStop = new TaskDialogButton($"强制结束并{operation}");
        var continueRunning = clean ? new TaskDialogButton("继续尝试清理") : null;
        var cancel = TaskDialogButton.Cancel;
        var page = new TaskDialogPage
        {
            Caption = Text,
            Heading = "检测到浏览器仍在运行",
            Text = $"{description}\n\n{browsers}\n\n强制结束可能关闭这些浏览器的其他窗口，并丢失未保存的内容。",
            Icon = TaskDialogIcon.Warning,
            DefaultButton = cancel
        };
        page.Buttons.Add(forceStop);
        if (continueRunning is not null)
        {
            page.Buttons.Add(continueRunning);
        }
        page.Buttons.Add(cancel);

        var choice = TaskDialog.ShowDialog(this, page, TaskDialogStartupLocation.CenterOwner);
        return choice == forceStop ? true : choice == continueRunning ? false : null;
    }

    private static (long Count, IReadOnlyList<FaviconEntry> Entries, string? Error) ProcessProfile(
        BrowserProfile profile, DomainTarget target, bool clean)
    {
        try
        {
            if (clean)
            {
                return (ChromiumFavicons.Clean(profile.DatabasePath, target), [], null);
            }

            var entries = ChromiumFavicons.Preview(profile.DatabasePath, target);
            return (entries.Count, entries, null);
        }
        catch (Exception exception)
        {
            return (0, [], exception.Message);
        }
    }
}
