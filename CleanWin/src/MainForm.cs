using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CleanWin
{
    public sealed class MainForm : Form
    {
        private const int MaxDisplayedRows = 5000;

        private readonly FileSystemScanner _scanner = new FileSystemScanner();
        private ScanOptions _options = new ScanOptions();
        private ScanReport _report = ScanReport.Empty();
        private CleanupSuggestion _activeSuggestion;
        private bool _scanning;

        private readonly List<FileSystemWatcher> _watchers = new List<FileSystemWatcher>();
        private readonly Timer _watcherDebounce = new Timer();
        private readonly HashSet<string> _changedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly object _changedLock = new object();

        private ListBox _rootList;
        private CheckBox _allDrivesCheck;
        private CheckBox _duplicateCheck;
        private CheckBox _imageCheck;
        private CheckBox _hardLinkCheck;
        private CheckBox _customOnlyCheck;
        private TextBox _customExtensionsText;
        private Button _scanButton;
        private Label _statusLabel;
        private ProgressBar _progressBar;
        private TextBox _searchBox;
        private ComboBox _categoryCombo;
        private TabControl _tabs;
        private DataGridView _summaryGrid;
        private DataGridView _suggestionGrid;
        private DataGridView _fileGrid;
        private DataGridView _directoryGrid;
        private DataGridView _recycleGrid;
        private Button _reviewSuggestionButton;
        private Button _cleanSuggestionButton;
        private Button _deleteSelectedButton;
        private Button _restoreButton;
        private Button _permanentDeleteButton;
        private Button _renameButton;
        private Button _openButton;
        private Button _revealButton;
        private Button _copyToButton;
        private Button _moveToButton;

        public MainForm()
        {
            Text = "CleanWin - Windows 文件清理";
            Width = 1280;
            Height = 820;
            MinimumSize = new Size(1040, 680);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F);

            BuildUi();
            PopulateDefaults();
            WireEvents();
            LoadCachedReport();
        }

        private void BuildUi()
        {
            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.FixedPanel = FixedPanel.Panel1;
            split.SplitterDistance = 320;
            Controls.Add(split);

            Panel left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
            split.Panel1.Controls.Add(left);

            Label title = new Label
            {
                Text = "CleanWin",
                Dock = DockStyle.Top,
                Height = 34,
                Font = new Font(Font.FontFamily, 18F, FontStyle.Bold)
            };
            left.Controls.Add(title);

            _scanButton = new Button { Text = "开始扫描", Dock = DockStyle.Top, Height = 38 };
            left.Controls.Add(_scanButton);

            FlowLayoutPanel rootButtons = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, FlowDirection = FlowDirection.LeftToRight };
            Button addRoot = new Button { Text = "添加目录", Width = 92, Height = 28 };
            Button removeRoot = new Button { Text = "移除", Width = 70, Height = 28 };
            Button defaultRoots = new Button { Text = "默认目录", Width = 86, Height = 28 };
            addRoot.Click += delegate { AddRoot(); };
            removeRoot.Click += delegate { RemoveSelectedRoot(); };
            defaultRoots.Click += delegate { PopulateDefaultRoots(); };
            rootButtons.Controls.Add(addRoot);
            rootButtons.Controls.Add(removeRoot);
            rootButtons.Controls.Add(defaultRoots);
            left.Controls.Add(rootButtons);

            _rootList = new ListBox { Dock = DockStyle.Top, Height = 120 };
            left.Controls.Add(_rootList);

            _allDrivesCheck = new CheckBox { Text = "扫描所有固定磁盘（会自动跳过系统目录）", Dock = DockStyle.Top, Height = 26 };
            _duplicateCheck = new CheckBox { Text = "分析重复文件（会读取候选文件内容）", Dock = DockStyle.Top, Height = 26 };
            _imageCheck = new CheckBox { Text = "分析图片质量/相似图片", Dock = DockStyle.Top, Height = 26 };
            _hardLinkCheck = new CheckBox { Text = "检测硬链接", Dock = DockStyle.Top, Height = 26 };
            _customOnlyCheck = new CheckBox { Text = "只扫描指定扩展名", Dock = DockStyle.Top, Height = 26 };
            _customExtensionsText = new TextBox { Dock = DockStyle.Top, Height = 26 };
            _customExtensionsText.SetCueBanner("例如：jpg,png,zip,log");
            left.Controls.Add(_customExtensionsText);
            left.Controls.Add(_customOnlyCheck);
            left.Controls.Add(_hardLinkCheck);
            left.Controls.Add(_imageCheck);
            left.Controls.Add(_duplicateCheck);
            left.Controls.Add(_allDrivesCheck);

            Label rootHint = new Label
            {
                Text = "搜索像 Everything 一样查内存索引；扫描负责建索引，文件变化会增量刷新。",
                Dock = DockStyle.Top,
                Height = 54,
                ForeColor = Color.DimGray
            };
            left.Controls.Add(rootHint);

            _progressBar = new ProgressBar { Dock = DockStyle.Bottom, Height = 20 };
            _statusLabel = new Label
            {
                Text = "准备就绪",
                Dock = DockStyle.Bottom,
                Height = 70,
                ForeColor = Color.DimGray
            };
            left.Controls.Add(_progressBar);
            left.Controls.Add(_statusLabel);

            Panel right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10) };
            split.Panel2.Controls.Add(right);

            FlowLayoutPanel topBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 38,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            right.Controls.Add(topBar);

            _searchBox = new TextBox { Width = 310, Height = 28 };
            _searchBox.SetCueBanner("搜索文件名、扩展名或路径");
            _categoryCombo = new ComboBox { Width = 160, DropDownStyle = ComboBoxStyle.DropDownList };
            topBar.Controls.Add(_searchBox);
            topBar.Controls.Add(_categoryCombo);

            _reviewSuggestionButton = new Button { Text = "查看建议", Width = 86, Height = 28 };
            _cleanSuggestionButton = new Button { Text = "处理建议", Width = 86, Height = 28 };
            _deleteSelectedButton = new Button { Text = "移入回收站", Width = 96, Height = 28 };
            _restoreButton = new Button { Text = "恢复", Width = 62, Height = 28 };
            _permanentDeleteButton = new Button { Text = "彻底删除", Width = 86, Height = 28 };
            _renameButton = new Button { Text = "批量重命名", Width = 96, Height = 28 };
            _openButton = new Button { Text = "打开", Width = 62, Height = 28 };
            _revealButton = new Button { Text = "定位", Width = 62, Height = 28 };
            _copyToButton = new Button { Text = "复制到", Width = 72, Height = 28 };
            _moveToButton = new Button { Text = "移动到", Width = 72, Height = 28 };
            topBar.Controls.AddRange(new Control[]
            {
                _reviewSuggestionButton,
                _cleanSuggestionButton,
                _deleteSelectedButton,
                _restoreButton,
                _permanentDeleteButton,
                _renameButton,
                _openButton,
                _revealButton,
                _copyToButton,
                _moveToButton
            });

            _tabs = new TabControl { Dock = DockStyle.Fill };
            right.Controls.Add(_tabs);

            TabPage overview = new TabPage("总览/建议");
            SplitContainer overviewSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 210 };
            _summaryGrid = CreateGrid();
            _suggestionGrid = CreateGrid();
            overviewSplit.Panel1.Controls.Add(_summaryGrid);
            overviewSplit.Panel2.Controls.Add(_suggestionGrid);
            overview.Controls.Add(overviewSplit);
            _tabs.TabPages.Add(overview);

            TabPage files = new TabPage("文件/搜索");
            _fileGrid = CreateGrid();
            files.Controls.Add(_fileGrid);
            _tabs.TabPages.Add(files);

            TabPage dirs = new TabPage("目录占用");
            _directoryGrid = CreateGrid();
            dirs.Controls.Add(_directoryGrid);
            _tabs.TabPages.Add(dirs);

            TabPage recycle = new TabPage("回收站");
            _recycleGrid = CreateGrid();
            recycle.Controls.Add(_recycleGrid);
            _tabs.TabPages.Add(recycle);

            SetupColumns();
        }

        private void PopulateDefaults()
        {
            PopulateDefaultRoots();
            _duplicateCheck.Checked = true;
            _imageCheck.Checked = false;
            _hardLinkCheck.Checked = false;
            PopulateCategoryCombo();
        }

        private void PopulateDefaultRoots()
        {
            _rootList.Items.Clear();
            foreach (string root in FileSystemScanner.DefaultRoots())
            {
                _rootList.Items.Add(root);
            }
        }

        private void PopulateCategoryCombo()
        {
            _categoryCombo.Items.Clear();
            _categoryCombo.Items.Add(new CategoryItem(null, "全部分类"));
            foreach (FileCategory category in FileCategoryInfo.AllCategories())
            {
                _categoryCombo.Items.Add(new CategoryItem(category, FileCategoryInfo.Title(category)));
            }
            _categoryCombo.SelectedIndex = 0;
        }

        private void WireEvents()
        {
            _scanButton.Click += delegate { StartScan(); };
            _searchBox.TextChanged += delegate { RenderCurrentFiles(); };
            _categoryCombo.SelectedIndexChanged += delegate { RenderCurrentFiles(); };
            _suggestionGrid.CellDoubleClick += delegate { ReviewSelectedSuggestion(); };
            _reviewSuggestionButton.Click += delegate { ReviewSelectedSuggestion(); };
            _cleanSuggestionButton.Click += delegate { CleanSelectedSuggestion(); };
            _deleteSelectedButton.Click += delegate { DeleteSelectedFiles(); };
            _restoreButton.Click += delegate { RestoreSelectedRecycleEntries(); };
            _permanentDeleteButton.Click += delegate { PermanentlyDeleteSelectedRecycleEntries(); };
            _renameButton.Click += delegate { RenameSelectedFiles(); };
            _openButton.Click += delegate { OpenSelectedFile(); };
            _revealButton.Click += delegate { RevealSelectedFile(); };
            _copyToButton.Click += delegate { CopyOrMoveSelected(false); };
            _moveToButton.Click += delegate { CopyOrMoveSelected(true); };
            _tabs.SelectedIndexChanged += delegate { UpdateActionState(); };

            _watcherDebounce.Interval = 1400;
            _watcherDebounce.Tick += delegate
            {
                _watcherDebounce.Stop();
                ApplyWatcherChanges();
            };
        }

        private DataGridView CreateGrid()
        {
            DataGridView grid = new DataGridView();
            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.ReadOnly = true;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = true;
            grid.RowHeadersVisible = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.None;
            return grid;
        }

        private void SetupColumns()
        {
            _summaryGrid.Columns.Add("category", "分类");
            _summaryGrid.Columns.Add("count", "数量");
            _summaryGrid.Columns.Add("size", "大小");

            _suggestionGrid.Columns.Add("title", "建议");
            _suggestionGrid.Columns.Add("count", "数量");
            _suggestionGrid.Columns.Add("action", "可处理");
            _suggestionGrid.Columns.Add("size", "预计释放");
            _suggestionGrid.Columns.Add("desc", "说明");

            _fileGrid.Columns.Add("name", "名称");
            _fileGrid.Columns.Add("size", "大小");
            _fileGrid.Columns.Add("category", "分类");
            _fileGrid.Columns.Add("modified", "修改时间");
            _fileGrid.Columns.Add("path", "路径");
            _fileGrid.Columns["path"].FillWeight = 250;

            _directoryGrid.Columns.Add("path", "目录");
            _directoryGrid.Columns.Add("size", "大小");
            _directoryGrid.Columns.Add("count", "文件数");
            _directoryGrid.Columns.Add("sensitive", "受保护");
            _directoryGrid.Columns["path"].FillWeight = 260;

            _recycleGrid.Columns.Add("name", "名称");
            _recycleGrid.Columns.Add("size", "大小");
            _recycleGrid.Columns.Add("deleted", "删除时间");
            _recycleGrid.Columns.Add("original", "原路径");
            _recycleGrid.Columns["original"].FillWeight = 260;
        }

        private void AddRoot()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择要扫描的目录";
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    if (!_rootList.Items.Cast<string>().Any(p => String.Equals(p, dialog.SelectedPath, StringComparison.OrdinalIgnoreCase)))
                    {
                        _rootList.Items.Add(dialog.SelectedPath);
                    }
                }
            }
        }

        private void RemoveSelectedRoot()
        {
            List<object> selected = _rootList.SelectedItems.Cast<object>().ToList();
            foreach (object item in selected)
            {
                _rootList.Items.Remove(item);
            }
        }

        private ScanOptions ReadOptions()
        {
            ScanOptions options = new ScanOptions();
            options.ScanAllFixedDrives = _allDrivesCheck.Checked;
            options.ScanDuplicateFiles = _duplicateCheck.Checked;
            options.ScanImageQuality = _imageCheck.Checked;
            options.ScanHardLinks = _hardLinkCheck.Checked;
            options.CustomExtensionsOnly = _customOnlyCheck.Checked;
            foreach (object item in _rootList.Items)
            {
                options.IncludedDirectories.Add(item.ToString());
            }
            string[] extensions = (_customExtensionsText.Text ?? "").Split(new[] { ',', ';', ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < extensions.Length; i++)
            {
                options.CustomExtensions.Add(Formatters.CleanExtension(extensions[i]));
            }
            return options;
        }

        private void StartScan()
        {
            if (_scanning) return;
            _options = ReadOptions();
            _activeSuggestion = null;
            SetBusy(true, "开始扫描...");

            Task.Factory.StartNew(delegate
            {
                return _scanner.Scan(_options, delegate(ScanProgress progress)
                {
                    BeginInvoke((Action)(delegate { UpdateProgress(progress); }));
                });
            }).ContinueWith(task =>
            {
                BeginInvoke((Action)(delegate
                {
                    SetBusy(false, "扫描完成");
                    if (task.IsFaulted)
                    {
                        MessageBox.Show(this, task.Exception.GetBaseException().Message, "扫描失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    _report = task.Result;
                    RenderAll();
                    SetupWatchers();
                }));
            });
        }

        private void LoadCachedReport()
        {
            _options = ReadOptions();
            Task.Factory.StartNew(delegate { return _scanner.LoadCachedReport(_options); })
                .ContinueWith(task =>
                {
                    if (task.IsFaulted || task.Result == null) return;
                    BeginInvoke((Action)(delegate
                    {
                        _report = task.Result;
                        RenderAll();
                        SetupWatchers();
                        SetStatus("已载入上次扫描缓存：" + _report.TotalFiles.ToString() + " 个文件，搜索可立即使用。");
                    }));
                });
        }

        private void SetBusy(bool busy, string status)
        {
            _scanning = busy;
            _scanButton.Enabled = !busy;
            _scanButton.Text = busy ? "扫描中..." : "开始扫描";
            _progressBar.Style = busy ? ProgressBarStyle.Marquee : ProgressBarStyle.Blocks;
            if (!busy) _progressBar.Value = 0;
            SetStatus(status);
        }

        private void UpdateProgress(ScanProgress progress)
        {
            if (progress.Percent > 0)
            {
                _progressBar.Style = ProgressBarStyle.Blocks;
                _progressBar.Value = Math.Max(0, Math.Min(100, progress.Percent));
            }
            SetStatus("文件 " + progress.FilesScanned + "，目录 " + progress.DirectoriesScanned + "\n" + progress.CurrentPath);
        }

        private void SetStatus(string text)
        {
            _statusLabel.Text = text;
        }

        private void RenderAll()
        {
            RenderSummary();
            RenderSuggestions();
            RenderCurrentFiles();
            RenderDirectories();
            RenderRecycle();
            UpdateActionState();
        }

        private void RenderSummary()
        {
            _summaryGrid.Rows.Clear();
            foreach (CategorySummary summary in _report.Summaries.Where(s => s.FileCount > 0))
            {
                int row = _summaryGrid.Rows.Add(
                    FileCategoryInfo.Title(summary.Category),
                    summary.FileCount.ToString(),
                    summary.SizeBytes.FormatBytes());
                _summaryGrid.Rows[row].Tag = summary;
            }
        }

        private void RenderSuggestions()
        {
            _suggestionGrid.Rows.Clear();
            foreach (CleanupSuggestion suggestion in _report.CleanupSuggestions)
            {
                int row = _suggestionGrid.Rows.Add(
                    suggestion.Title,
                    suggestion.FileCount.ToString(),
                    suggestion.ActionFiles.Count.ToString(),
                    suggestion.SizeBytes.FormatBytes(),
                    suggestion.Description);
                _suggestionGrid.Rows[row].Tag = suggestion;
            }
        }

        private void RenderCurrentFiles()
        {
            IEnumerable<ScannedFile> source = _activeSuggestion == null ? _report.Files : _activeSuggestion.Files;
            RenderFiles(FilterFiles(source));
        }

        private List<ScannedFile> FilterFiles(IEnumerable<ScannedFile> source)
        {
            string query = (_searchBox.Text ?? "").Trim().ToLowerInvariant();
            CategoryItem categoryItem = _categoryCombo.SelectedItem as CategoryItem;
            FileCategory? category = categoryItem == null ? null : categoryItem.Category;
            IEnumerable<ScannedFile> filtered = source;
            if (category.HasValue)
            {
                filtered = filtered.Where(f => f.Category == category.Value);
            }
            if (!String.IsNullOrWhiteSpace(query))
            {
                filtered = filtered.Where(f => f.SearchText.Contains(query));
            }
            return filtered.OrderByDescending(f => f.SizeBytes).ToList();
        }

        private void RenderFiles(List<ScannedFile> files)
        {
            _fileGrid.Rows.Clear();
            int shown = 0;
            foreach (ScannedFile file in files.Take(MaxDisplayedRows))
            {
                int row = _fileGrid.Rows.Add(
                    file.Name,
                    file.SizeBytes.FormatBytes(),
                    FileCategoryInfo.Title(file.Category),
                    file.ModifiedAt.FormatDateTime(),
                    file.Path);
                _fileGrid.Rows[row].Tag = file;
                shown++;
            }
            string context = _activeSuggestion == null ? "全部文件" : _activeSuggestion.Title;
            SetStatus(context + "：匹配 " + files.Count.ToString() + " 项，显示 " + shown.ToString() + " 项。");
        }

        private void RenderDirectories()
        {
            _directoryGrid.Rows.Clear();
            foreach (DirectoryStat stat in _report.DirectoryStats)
            {
                int row = _directoryGrid.Rows.Add(
                    stat.Path,
                    stat.SizeBytes.FormatBytes(),
                    stat.FileCount.ToString(),
                    stat.IsSensitive ? "是" : "否");
                _directoryGrid.Rows[row].Tag = stat;
            }
        }

        private void RenderRecycle()
        {
            _recycleGrid.Rows.Clear();
            foreach (RecycleEntry entry in _report.RecycleEntries)
            {
                int row = _recycleGrid.Rows.Add(
                    entry.Name,
                    entry.SizeBytes.FormatBytes(),
                    entry.DeletedAt.FormatDateTime(),
                    entry.OriginalPath);
                _recycleGrid.Rows[row].Tag = entry;
            }
        }

        private CleanupSuggestion SelectedSuggestion()
        {
            if (_suggestionGrid.SelectedRows.Count == 0) return null;
            return _suggestionGrid.SelectedRows[0].Tag as CleanupSuggestion;
        }

        private void ReviewSelectedSuggestion()
        {
            CleanupSuggestion suggestion = SelectedSuggestion();
            if (suggestion == null) return;
            _activeSuggestion = suggestion;
            _tabs.SelectedIndex = 1;
            RenderCurrentFiles();
        }

        private void CleanSelectedSuggestion()
        {
            CleanupSuggestion suggestion = SelectedSuggestion() ?? _activeSuggestion;
            if (suggestion == null) return;
            if (suggestion.ActionFiles == null || suggestion.ActionFiles.Count == 0)
            {
                MessageBox.Show(this, "这个建议仅用于核对，不提供一键处理。", "无需处理", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DeleteFilesWithConfirmation(suggestion.ActionFiles, "处理建议：" + suggestion.Title);
        }

        private List<ScannedFile> SelectedFiles()
        {
            return _fileGrid.SelectedRows.Cast<DataGridViewRow>()
                .Select(r => r.Tag as ScannedFile)
                .Where(f => f != null)
                .ToList();
        }

        private List<RecycleEntry> SelectedRecycleEntries()
        {
            return _recycleGrid.SelectedRows.Cast<DataGridViewRow>()
                .Select(r => r.Tag as RecycleEntry)
                .Where(e => e != null)
                .ToList();
        }

        private void DeleteSelectedFiles()
        {
            List<ScannedFile> files = SelectedFiles();
            if (files.Count == 0) return;
            DeleteFilesWithConfirmation(files, "移入回收站");
        }

        private void DeleteFilesWithConfirmation(List<ScannedFile> files, string title)
        {
            if (files == null || files.Count == 0) return;
            string warning = WindowsStorageSafety.WarningFor(files);
            string message = "将把 " + files.Count.ToString() + " 个项目移入应用回收站，可稍后恢复。\n预计占用：" + files.Sum(f => f.SizeBytes).FormatBytes();
            if (!String.IsNullOrWhiteSpace(warning)) message += "\n\n" + warning;
            if (MessageBox.Show(this, message, title, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;

            SetBusy(true, "正在移入回收站...");
            Task.Factory.StartNew(delegate { return _scanner.DeleteFiles(files); })
                .ContinueWith(task =>
                {
                    BeginInvoke((Action)(delegate
                    {
                        SetBusy(false, "操作完成");
                        if (task.IsFaulted)
                        {
                            MessageBox.Show(this, task.Exception.GetBaseException().Message, "操作失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            return;
                        }
                        HashSet<string> removed = new HashSet<string>(task.Result.DeletedFiles.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
                        List<ScannedFile> remaining = _report.Files.Where(f => !removed.Contains(f.Path)).ToList();
                        RebuildReport(remaining, "已移入回收站 " + task.Result.DeletedFiles.Count.ToString() + " 个，失败 " + task.Result.FailedFiles.Count.ToString() + " 个。");
                    }));
                });
        }

        private void RestoreSelectedRecycleEntries()
        {
            List<RecycleEntry> entries = SelectedRecycleEntries();
            if (entries.Count == 0) return;
            SetBusy(true, "正在恢复...");
            Task.Factory.StartNew(delegate { return _scanner.RestoreRecycleEntries(entries); })
                .ContinueWith(task =>
                {
                    BeginInvoke((Action)(delegate
                    {
                        SetBusy(false, "恢复完成");
                        RebuildReport(_report.Files, "已恢复 " + task.Result.CompletedEntries.Count.ToString() + " 个，失败 " + task.Result.FailedEntries.Count.ToString() + " 个。建议重新扫描以更新列表。");
                    }));
                });
        }

        private void PermanentlyDeleteSelectedRecycleEntries()
        {
            List<RecycleEntry> entries = SelectedRecycleEntries();
            if (entries.Count == 0) return;
            if (MessageBox.Show(this, "将彻底删除 " + entries.Count.ToString() + " 个回收站项目，此操作不可恢复。", "彻底删除", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            SetBusy(true, "正在彻底删除...");
            Task.Factory.StartNew(delegate { return _scanner.PermanentlyDeleteRecycleEntries(entries); })
                .ContinueWith(task =>
                {
                    BeginInvoke((Action)(delegate
                    {
                        SetBusy(false, "彻底删除完成");
                        RebuildReport(_report.Files, "已彻底删除 " + task.Result.CompletedEntries.Count.ToString() + " 个，失败 " + task.Result.FailedEntries.Count.ToString() + " 个。");
                    }));
                });
        }

        private void RenameSelectedFiles()
        {
            List<ScannedFile> files = SelectedFiles();
            if (files.Count == 0) return;
            string prefix = Prompt.ShowDialog(this, "将按 前缀_001、前缀_002... 保留原扩展名重命名。", "批量重命名", "文件");
            if (String.IsNullOrWhiteSpace(prefix)) return;
            SetBusy(true, "正在重命名...");
            Task.Factory.StartNew(delegate { return _scanner.RenameFiles(files, prefix); })
                .ContinueWith(task =>
                {
                    BeginInvoke((Action)(delegate
                    {
                        SetBusy(false, "重命名完成");
                        if (task.IsFaulted)
                        {
                            MessageBox.Show(this, task.Exception.GetBaseException().Message, "重命名失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            return;
                        }
                        HashSet<string> oldPaths = new HashSet<string>(files.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
                        List<ScannedFile> next = _report.Files.Where(f => !oldPaths.Contains(f.Path)).ToList();
                        next.AddRange(task.Result.CompletedFiles);
                        RebuildReport(next, "已重命名 " + task.Result.CompletedFiles.Count.ToString() + " 个，失败 " + task.Result.FailedFiles.Count.ToString() + " 个。");
                    }));
                });
        }

        private void OpenSelectedFile()
        {
            ScannedFile file = SelectedFiles().FirstOrDefault();
            if (file == null) return;
            try { _scanner.OpenFile(file); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "打开失败"); }
        }

        private void RevealSelectedFile()
        {
            ScannedFile file = SelectedFiles().FirstOrDefault();
            if (file == null) return;
            try { _scanner.RevealFile(file); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "定位失败"); }
        }

        private void CopyOrMoveSelected(bool move)
        {
            List<ScannedFile> files = SelectedFiles();
            if (files.Count == 0) return;
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = move ? "选择移动目标目录" : "选择复制目标目录";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                SetBusy(true, move ? "正在移动..." : "正在复制...");
                Task.Factory.StartNew(delegate
                {
                    return move ? _scanner.MoveFilesTo(files, dialog.SelectedPath) : _scanner.CopyFilesTo(files, dialog.SelectedPath);
                }).ContinueWith(task =>
                {
                    BeginInvoke((Action)(delegate
                    {
                        SetBusy(false, move ? "移动完成" : "复制完成");
                        if (task.IsFaulted)
                        {
                            MessageBox.Show(this, task.Exception.GetBaseException().Message, "操作失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            return;
                        }
                        if (move)
                        {
                            HashSet<string> moved = new HashSet<string>(files.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
                            List<ScannedFile> next = _report.Files.Where(f => !moved.Contains(f.Path)).ToList();
                            next.AddRange(task.Result.CompletedFiles);
                            RebuildReport(next, "已移动 " + task.Result.CompletedFiles.Count.ToString() + " 个，失败 " + task.Result.FailedFiles.Count.ToString() + " 个。");
                        }
                        else
                        {
                            SetStatus("已复制 " + task.Result.CompletedFiles.Count.ToString() + " 个，失败 " + task.Result.FailedFiles.Count.ToString() + " 个。");
                        }
                    }));
                });
            }
        }

        private void RebuildReport(List<ScannedFile> files, string status)
        {
            _activeSuggestion = null;
            _report = _scanner.CreateReport(files, _report.SkippedDirectories, _options, null);
            RenderAll();
            SetStatus(status);
        }

        private void SetupWatchers()
        {
            foreach (FileSystemWatcher watcher in _watchers)
            {
                try { watcher.EnableRaisingEvents = false; watcher.Dispose(); } catch { }
            }
            _watchers.Clear();

            foreach (string root in _options.IncludedDirectories.Distinct(StringComparer.OrdinalIgnoreCase).Take(12))
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    FileSystemWatcher watcher = new FileSystemWatcher(root);
                    watcher.IncludeSubdirectories = true;
                    watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite;
                    watcher.Created += WatcherChanged;
                    watcher.Changed += WatcherChanged;
                    watcher.Deleted += WatcherChanged;
                    watcher.Renamed += WatcherRenamed;
                    watcher.EnableRaisingEvents = true;
                    _watchers.Add(watcher);
                }
                catch
                {
                }
            }
        }

        private void WatcherChanged(object sender, FileSystemEventArgs e)
        {
            lock (_changedLock)
            {
                _changedPaths.Add(e.FullPath);
            }
            BeginInvoke((Action)(delegate
            {
                _watcherDebounce.Stop();
                _watcherDebounce.Start();
            }));
        }

        private void WatcherRenamed(object sender, RenamedEventArgs e)
        {
            lock (_changedLock)
            {
                _changedPaths.Add(e.OldFullPath);
                _changedPaths.Add(e.FullPath);
            }
            BeginInvoke((Action)(delegate
            {
                _watcherDebounce.Stop();
                _watcherDebounce.Start();
            }));
        }

        private void ApplyWatcherChanges()
        {
            List<string> paths;
            lock (_changedLock)
            {
                paths = _changedPaths.ToList();
                _changedPaths.Clear();
            }
            if (paths.Count == 0 || _scanning) return;
            Dictionary<string, ScannedFile> byPath = _report.Files.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                if (Directory.Exists(path)) continue;
                ScannedFile file = _scanner.InspectFile(path);
                if (file == null)
                {
                    byPath.Remove(path);
                }
                else if (!_options.CustomExtensionsOnly || _options.CustomExtensions.Contains(file.Extension))
                {
                    byPath[path] = file;
                }
            }
            _report = _scanner.CreateReport(byPath.Values.ToList(), _report.SkippedDirectories, _options, null);
            RenderAll();
            SetStatus("检测到文件变化，索引已增量刷新。");
        }

        private void UpdateActionState()
        {
            bool onRecycle = _tabs.SelectedTab != null && _tabs.SelectedTab.Text == "回收站";
            _restoreButton.Enabled = onRecycle;
            _permanentDeleteButton.Enabled = onRecycle;
            _deleteSelectedButton.Enabled = !onRecycle;
            _renameButton.Enabled = !onRecycle;
            _openButton.Enabled = !onRecycle;
            _revealButton.Enabled = !onRecycle;
            _copyToButton.Enabled = !onRecycle;
            _moveToButton.Enabled = !onRecycle;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            foreach (FileSystemWatcher watcher in _watchers)
            {
                try { watcher.Dispose(); } catch { }
            }
            base.OnFormClosing(e);
        }

        private sealed class CategoryItem
        {
            public FileCategory? Category;
            private readonly string _title;

            public CategoryItem(FileCategory? category, string title)
            {
                Category = category;
                _title = title;
            }

            public override string ToString()
            {
                return _title;
            }
        }
    }

    internal static class TextBoxCompat
    {
        public static void SetCueBanner(this TextBox textBox, string text)
        {
            NativeMethods.SendMessage(textBox.Handle, 0x1501, (IntPtr)1, text);
        }
    }

    internal static class NativeMethods
    {
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wp, string lp);
    }

    internal static class Prompt
    {
        public static string ShowDialog(IWin32Window owner, string text, string caption, string defaultValue)
        {
            Form prompt = new Form
            {
                Width = 420,
                Height = 170,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                Text = caption,
                StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false,
                MaximizeBox = false,
                Font = new Font("Microsoft YaHei UI", 9F)
            };
            Label label = new Label { Left = 14, Top = 14, Width = 370, Height = 38, Text = text };
            TextBox input = new TextBox { Left = 14, Top = 58, Width = 374, Text = defaultValue };
            Button confirmation = new Button { Text = "确定", Left = 232, Width = 74, Top = 94, DialogResult = DialogResult.OK };
            Button cancel = new Button { Text = "取消", Left = 314, Width = 74, Top = 94, DialogResult = DialogResult.Cancel };
            prompt.Controls.Add(label);
            prompt.Controls.Add(input);
            prompt.Controls.Add(confirmation);
            prompt.Controls.Add(cancel);
            prompt.AcceptButton = confirmation;
            prompt.CancelButton = cancel;
            return prompt.ShowDialog(owner) == DialogResult.OK ? input.Text : "";
        }
    }
}
