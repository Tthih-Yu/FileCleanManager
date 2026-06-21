using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Threading.Tasks;
using ShapePath = System.Windows.Shapes.Path;
using WinForms = System.Windows.Forms;

namespace CleanWin
{
    public static class ModernProgram
    {
        [STAThread]
        public static void Main()
        {
            Application app = new Application();
            app.Run(new ModernMainWindow());
        }
    }

    public sealed class ModernMainWindow : Window
    {
        private const int ResultLimit = 3000;
        private const int PieSegmentLimit = 10;

        private readonly FileSystemScanner _scanner = new FileSystemScanner();
        private ScanOptions _options = new ScanOptions();
        private ScanReport _report = ScanReport.Empty();

        private ListBox _rootList;
        private DataGrid _categoryList;
        private TextBox _searchBox;
        private TextBox _extensionBox;
        private CheckBox _allDrivesCheck;
        private CheckBox _extensionOnlyCheck;
        private CheckBox _duplicateCheck;
        private CheckBox _imageQualityCheck;
        private CheckBox _hardLinkCheck;
        private Button _scanButton;
        private Button _addRootButton;
        private Button _removeRootButton;
        private Button _defaultRootsButton;
        private Button _settingsButton;
        private Button _selectVisibleButton;
        private Button _clearSelectionButton;
        private Button _openButton;
        private Button _revealButton;
        private Button _trashButton;
        private Button _pieBackButton;
        private Button _openPieRootButton;
        private Border _selectionBadge;
        private TextBlock _selectionBadgeText;
        private TextBlock _statusText;
        private TextBlock _selectionText;
        private TextBlock _pageTitleText;
        private TextBlock _scanRangeLabel;
        private TextBlock _fileCountLabel;
        private TextBlock _totalSizeLabel;
        private TextBlock _categoryMetricLabel;
        private TextBlock _pieHeadingText;
        private TextBlock _fileCountText;
        private TextBlock _totalSizeText;
        private TextBlock _categoryCountText;
        private TextBlock _pieTitle;
        private TextBlock _pieValue;
        private ProgressBar _progress;
        private DataGrid _fileGrid;
        private DataGrid _suggestionGrid;
        private DataGrid _cleanupFileGrid;
        private DataGrid _directoryGrid;
        private DataGrid _softwareGrid;
        private DataGrid _environmentGrid;
        private Canvas _pieCanvas;
        private StackPanel _pieLegend;
        private TabControl _tabs;
        private TabItem _categoryTab;
        private TabItem _cleanupTab;
        private TabItem _pieTab;
        private TabItem _directoryTab;
        private TabItem _softwareTab;
        private TabItem _environmentTab;

        private Brush _pageBrush = BrushFrom("#F5F7FA");
        private Brush _surfaceBrush = Brushes.White;
        private Brush _softBrush = BrushFrom("#EEF4F3");
        private Brush _lineBrush = BrushFrom("#E2E8EE");
        private Brush _textBrush = BrushFrom("#1F2933");
        private Brush _mutedBrush = BrushFrom("#72808D");
        private Brush _accentBrush = BrushFrom("#0F766E");
        private Brush _accentHoverBrush = BrushFrom("#0B615B");
        private Brush _softHoverBrush = BrushFrom("#E3ECEA");
        private string _pieRootPath = "";
        private string _themeKey = "Teal";
        private string _languageCode = "zh-CN";
        private bool _showSoftwareUsage = true;
        private bool _showEnvironmentUsage = true;
        private bool _enablePieAnimation = true;
        private bool _defaultAllDrives;
        private bool _isFileDragSelecting;
        private bool _dragSelectionAdditive;
        private int _fileSelectionAnchorIndex = -1;
        private int _dragSelectionAnchorIndex = -1;
        private HashSet<FileRow> _dragSelectionSeed = new HashSet<FileRow>();
        private readonly List<Button> _styledButtons = new List<Button>();
        private readonly Brush[] _pieBrushes =
        {
            BrushFrom("#0F766E"),
            BrushFrom("#2563EB"),
            BrushFrom("#E11D48"),
            BrushFrom("#C97706"),
            BrushFrom("#7C3AED"),
            BrushFrom("#0891B2"),
            BrushFrom("#16A34A"),
            BrushFrom("#DB2777"),
            BrushFrom("#475569"),
            BrushFrom("#EA580C"),
            BrushFrom("#94A3B8")
        };

        public ModernMainWindow()
        {
            Title = "CleanWin";
            Width = 1360;
            Height = 840;
            MinWidth = 1120;
            MinHeight = 700;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            LoadUiSettings();
            ApplyWindowIcon();
            Background = _pageBrush;
            FontFamily = new FontFamily("Microsoft YaHei UI");
            Foreground = _textBrush;

            BuildUi();
            RegisterShortcuts();
            LoadDefaults();
            LoadCachedReport();
        }

        private void BuildUi()
        {
            Grid root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(316), MinWidth = 250, MaxWidth = 520 });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Content = root;

            Border sidebar = PanelBorder(_surfaceBrush, 0, new Thickness(0, 0, 1, 0));
            sidebar.Padding = new Thickness(24, 24, 22, 22);
            Grid.SetColumn(sidebar, 0);
            root.Children.Add(sidebar);

            GridSplitter appSplitter = VerticalSplitter();
            Grid.SetColumn(appSplitter, 1);
            root.Children.Add(appSplitter);

            Grid sideGrid = new Grid();
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sidebar.Child = sideGrid;

            StackPanel brand = new StackPanel { Margin = new Thickness(0, 0, 0, 22) };
            brand.Children.Add(new TextBlock
            {
                Text = "CleanWin",
                FontSize = 30,
                FontWeight = FontWeights.SemiBold,
                Foreground = _textBrush
            });
            sideGrid.Children.Add(brand);

            StackPanel scanArea = new StackPanel();
            Grid.SetRow(scanArea, 1);
            sideGrid.Children.Add(scanArea);

            _scanButton = ModernButton(UiText("scan"), true);
            _scanButton.Height = 44;
            _scanButton.Margin = new Thickness(0, 0, 0, 18);
            _scanButton.Click += delegate { StartScan(); };
            scanArea.Children.Add(_scanButton);

            _scanRangeLabel = SectionLabel(UiText("scanRange"));
            scanArea.Children.Add(_scanRangeLabel);
            DockPanel rootActions = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 10) };
            _addRootButton = SmallButton(UiText("add"));
            _removeRootButton = SmallButton(UiText("remove"));
            _defaultRootsButton = SmallButton(UiText("defaults"));
            _addRootButton.Click += delegate { AddRoot(); };
            _removeRootButton.Click += delegate { RemoveRoot(); };
            _defaultRootsButton.Click += delegate { LoadDefaultRoots(); };
            rootActions.Children.Add(_addRootButton);
            rootActions.Children.Add(_removeRootButton);
            rootActions.Children.Add(_defaultRootsButton);
            scanArea.Children.Add(rootActions);

            _rootList = new ListBox
            {
                Height = 154,
                BorderBrush = _lineBrush,
                BorderThickness = new Thickness(1),
                Background = BrushFrom("#FBFCFD"),
                Padding = new Thickness(6),
                Margin = new Thickness(0, 0, 0, 18),
                FontSize = 12.5
            };
            scanArea.Children.Add(_rootList);

            _allDrivesCheck = ModernCheck(UiText("allDrives"));
            _allDrivesCheck.IsChecked = _defaultAllDrives;
            _extensionOnlyCheck = ModernCheck(UiText("extensionOnly"));
            _duplicateCheck = ModernCheck(UiText("duplicateAnalysis"));
            _imageQualityCheck = ModernCheck(UiText("imageAnalysis"));
            _hardLinkCheck = ModernCheck(UiText("hardLinkAnalysis"));
            _extensionBox = ModernTextBox(UiText("extensionHint"));
            _extensionBox.Margin = new Thickness(0, 4, 0, 16);
            _extensionBox.TextChanged += delegate { RefreshFiles(); };
            _extensionOnlyCheck.Checked += delegate { RefreshFiles(); };
            _extensionOnlyCheck.Unchecked += delegate { RefreshFiles(); };
            scanArea.Children.Add(_allDrivesCheck);
            scanArea.Children.Add(_extensionOnlyCheck);
            scanArea.Children.Add(_extensionBox);
            scanArea.Children.Add(_duplicateCheck);
            scanArea.Children.Add(_imageQualityCheck);
            scanArea.Children.Add(_hardLinkCheck);

            StackPanel statusPanel = new StackPanel();
            Grid.SetRow(statusPanel, 3);
            sideGrid.Children.Add(statusPanel);
            _selectionText = new TextBlock
            {
                Text = UiText("selectedNone"),
                Foreground = _mutedBrush,
                FontSize = 12.5,
                Margin = new Thickness(0, 0, 0, 8)
            };
            _progress = new ProgressBar { Height = 7, Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed };
            _statusText = new TextBlock
            {
                Text = UiText("ready"),
                Foreground = _mutedBrush,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12.5
            };
            statusPanel.Children.Add(_selectionText);
            statusPanel.Children.Add(_progress);
            statusPanel.Children.Add(_statusText);

            Grid main = new Grid { Margin = new Thickness(28, 24, 28, 24) };
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(main, 2);
            root.Children.Add(main);

            BuildHeader(main);
            BuildMetrics(main);

            _tabs = new TabControl
            {
                BorderThickness = new Thickness(0),
                Background = _pageBrush,
                ItemContainerStyle = ModernTabStyle()
            };
            _tabs.SelectionChanged += delegate { UpdateActionButtons(); };
            Grid.SetRow(_tabs, 2);
            main.Children.Add(_tabs);

            BuildCategoryTab();
            BuildCleanupTab();
            BuildPieTab();
            BuildDirectoryTab();
            BuildSoftwareTab();
            BuildEnvironmentTab();
        }

        private void ApplyWindowIcon()
        {
            try
            {
                using (System.Drawing.Icon icon = System.Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName))
                {
                    if (icon == null) return;
                    BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    source.Freeze();
                    Icon = source;
                }
            }
            catch
            {
            }
        }

        private void RegisterShortcuts()
        {
            PreviewKeyDown += HandleWindowShortcut;
        }

        private void HandleWindowShortcut(object sender, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            bool editingText = IsTextEditingTarget(e.OriginalSource);

            if (ctrl && e.Key == Key.F)
            {
                _searchBox.Focus();
                _searchBox.SelectAll();
                e.Handled = true;
                return;
            }

            if (editingText) return;

            if (e.Key == Key.Delete)
            {
                MoveSelectedToSystemRecycle();
                e.Handled = true;
                return;
            }
            if (ctrl && e.Key == Key.C)
            {
                CopyActiveSelection();
                e.Handled = true;
                return;
            }
            if (ctrl && e.Key == Key.V)
            {
                PastePathsToScanRoots();
                e.Handled = true;
                return;
            }
            if (ctrl && e.Key == Key.A)
            {
                SelectVisibleFiles(true);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.F5)
            {
                StartScan();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Enter)
            {
                OpenActiveSelection();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape)
            {
                SelectVisibleFiles(false);
                DataGrid grid = ActiveFileGrid();
                if (grid != null) grid.SelectedItems.Clear();
                UpdateSelectionText();
                e.Handled = true;
                return;
            }
        }

        private bool IsTextEditingTarget(object source)
        {
            DependencyObject current = source as DependencyObject;
            while (current != null)
            {
                if (current is TextBox || current is PasswordBox || current is ComboBox) return true;
                current = VisualTreeHelper.GetParent(current);
            }
            return false;
        }

        private void OpenActiveSelection()
        {
            TabItem item = _tabs == null ? null : _tabs.SelectedItem as TabItem;
            if (item == null) return;
            if (Object.ReferenceEquals(item, _categoryTab) || Object.ReferenceEquals(item, _cleanupTab)) RevealSelectedFile();
            else if (Object.ReferenceEquals(item, _softwareTab)) OpenSelectedSoftware();
            else if (Object.ReferenceEquals(item, _environmentTab)) OpenSelectedEnvironment();
            else OpenSelectedDirectory();
        }

        private void CopyActiveSelection()
        {
            TabItem item = _tabs == null ? null : _tabs.SelectedItem as TabItem;
            if (item == null) return;
            if (Object.ReferenceEquals(item, _categoryTab) || Object.ReferenceEquals(item, _cleanupTab))
            {
                List<FileRow> rows = SelectedFileRows();
                if (rows.Count == 0) return;
                Clipboard.SetText(String.Join(Environment.NewLine, rows.Select(r => r.File.Path).ToArray()));
                SetStatus(String.Format(UiText("copiedPaths"), rows.Count));
                return;
            }
            if (Object.ReferenceEquals(item, _softwareTab))
            {
                CopySelectedSoftwarePath();
                return;
            }
            if (Object.ReferenceEquals(item, _environmentTab))
            {
                CopySelectedEnvironmentPath();
                return;
            }
            CopySelectedDirectoryPath();
        }

        private void PastePathsToScanRoots()
        {
            List<string> paths = new List<string>();
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    foreach (string item in Clipboard.GetFileDropList()) paths.Add(item);
                }
                if (Clipboard.ContainsText())
                {
                    paths.AddRange((Clipboard.GetText() ?? "").Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
                }
            }
            catch
            {
            }

            int added = 0;
            foreach (string raw in paths.Select(p => (p ?? "").Trim().Trim('"')).Where(p => p.Length > 0))
            {
                string path = raw;
                if (File.Exists(path)) path = System.IO.Path.GetDirectoryName(path);
                if (String.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) continue;
                bool exists = _rootList.Items.Cast<object>().Any(item => String.Equals(Convert.ToString(item), path, StringComparison.OrdinalIgnoreCase));
                if (!exists)
                {
                    _rootList.Items.Add(path);
                    added++;
                }
            }
            if (added > 0) SetStatus(String.Format(UiText("pastedRoots"), added));
        }

        private void BuildHeader(Grid main)
        {
            Grid top = new Grid { Margin = new Thickness(0, 0, 0, 18) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            main.Children.Add(top);

            StackPanel heading = new StackPanel();
            _pageTitleText = new TextBlock
            {
                Text = UiText("pageTitle"),
                FontSize = 26,
                FontWeight = FontWeights.SemiBold,
                Foreground = _textBrush
            };
            heading.Children.Add(_pageTitleText);
            top.Children.Add(heading);

            StackPanel tools = new StackPanel { Orientation = Orientation.Vertical };
            Grid.SetColumn(tools, 1);
            top.Children.Add(tools);

            _searchBox = ModernTextBox(UiText("searchHint"));
            _searchBox.Width = 390;
            _searchBox.TextChanged += delegate { RefreshSearchDependentViews(); };
            tools.Children.Add(_searchBox);

            StackPanel actionBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 9, 0, 0)
            };
            _selectionBadgeText = new TextBlock
            {
                Text = UiText("selectedNone"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            _selectionBadge = new Border
            {
                Background = _accentBrush,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Visibility = Visibility.Collapsed,
                Child = _selectionBadgeText
            };
            _selectVisibleButton = SmallButton(UiText("selectVisible"));
            _clearSelectionButton = SmallButton(UiText("clearSelection"));
            _openButton = SmallButton(UiText("open"));
            _revealButton = SmallButton(UiText("reveal"));
            _trashButton = ModernButton(UiText("recycle"), false);
            _settingsButton = SmallButton(UiText("settings"));
            _trashButton.Height = 30;
            _trashButton.MinWidth = 96;
            _trashButton.Margin = new Thickness(0, 0, 8, 0);
            _selectVisibleButton.Click += delegate { SelectVisibleFiles(true); };
            _clearSelectionButton.Click += delegate { SelectVisibleFiles(false); };
            _openButton.Click += delegate { OpenSelectedFile(); };
            _revealButton.Click += delegate { RevealSelectedFile(); };
            _trashButton.Click += delegate { MoveSelectedToSystemRecycle(); };
            _settingsButton.Click += delegate { OpenSettingsCenter(); };
            actionBar.Children.Add(_selectionBadge);
            actionBar.Children.Add(_selectVisibleButton);
            actionBar.Children.Add(_clearSelectionButton);
            actionBar.Children.Add(_openButton);
            actionBar.Children.Add(_revealButton);
            actionBar.Children.Add(_trashButton);
            actionBar.Children.Add(_settingsButton);
            tools.Children.Add(actionBar);
        }

        private void BuildMetrics(Grid main)
        {
            UniformGrid stats = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 18) };
            Grid.SetRow(stats, 1);
            main.Children.Add(stats);
            _fileCountText = AddMetric(stats, UiText("metricFiles"), "0", out _fileCountLabel);
            _totalSizeText = AddMetric(stats, UiText("metricTotal"), "0 B", out _totalSizeLabel);
            _categoryCountText = AddMetric(stats, UiText("metricCategories"), "0", out _categoryMetricLabel);
        }

        private void BuildCategoryTab()
        {
            TabItem tab = new TabItem { Header = UiText("tabCategory") };
            _categoryTab = tab;
            Grid layout = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300), MinWidth = 240, MaxWidth = 520 });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 520 });
            tab.Content = layout;

            Border categoryPanel = PanelBorder(_surfaceBrush, 8, new Thickness(1));
            categoryPanel.Padding = new Thickness(0);
            _categoryList = CreateCategoryGrid();
            _categoryList.SelectionChanged += delegate { RefreshFiles(); };
            categoryPanel.Child = _categoryList;
            layout.Children.Add(categoryPanel);

            GridSplitter resultSplitter = VerticalSplitter();
            Grid.SetColumn(resultSplitter, 1);
            layout.Children.Add(resultSplitter);

            Border filePanel = PanelBorder(_surfaceBrush, 8, new Thickness(1));
            Grid.SetColumn(filePanel, 2);
            _fileGrid = CreateGrid();
            _fileGrid.MouseDoubleClick += delegate { RevealSelectedFile(); };
            _fileGrid.SelectionChanged += FileGridSelectionChanged;
            _fileGrid.PreviewMouseLeftButtonDown += FileGridPreviewMouseLeftButtonDown;
            _fileGrid.PreviewMouseMove += FileGridPreviewMouseMove;
            _fileGrid.PreviewMouseLeftButtonUp += FileGridPreviewMouseLeftButtonUp;
            _fileGrid.PreviewMouseRightButtonDown += SelectRowOnRightClick;
            _fileGrid.ContextMenu = BuildFileMenu();
            filePanel.Child = _fileGrid;
            layout.Children.Add(filePanel);

            _tabs.Items.Add(tab);
        }

        private void BuildCleanupTab()
        {
            TabItem tab = new TabItem { Header = UiText("tabCleanup") };
            _cleanupTab = tab;
            Grid layout = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360), MinWidth = 280, MaxWidth = 580 });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 520 });
            tab.Content = layout;

            Border suggestionPanel = PanelBorder(_surfaceBrush, 8, new Thickness(1));
            _suggestionGrid = CreateGrid();
            _suggestionGrid.SelectionMode = DataGridSelectionMode.Single;
            _suggestionGrid.SelectionChanged += delegate { RefreshCleanupFiles(); };
            _suggestionGrid.MouseDoubleClick += delegate { RefreshCleanupFiles(); };
            suggestionPanel.Child = _suggestionGrid;
            layout.Children.Add(suggestionPanel);

            GridSplitter splitter = VerticalSplitter();
            Grid.SetColumn(splitter, 1);
            layout.Children.Add(splitter);

            Border filePanel = PanelBorder(_surfaceBrush, 8, new Thickness(1));
            Grid.SetColumn(filePanel, 2);
            _cleanupFileGrid = CreateGrid();
            _cleanupFileGrid.MouseDoubleClick += delegate { RevealSelectedFile(); };
            _cleanupFileGrid.SelectionChanged += FileGridSelectionChanged;
            _cleanupFileGrid.PreviewMouseRightButtonDown += SelectRowOnRightClick;
            _cleanupFileGrid.ContextMenu = BuildFileMenu();
            filePanel.Child = _cleanupFileGrid;
            layout.Children.Add(filePanel);

            _tabs.Items.Add(tab);
        }

        private void BuildPieTab()
        {
            TabItem tab = new TabItem { Header = UiText("tabPie") };
            _pieTab = tab;
            Border panel = PanelBorder(_surfaceBrush, 8, new Thickness(1));
            panel.Margin = new Thickness(0, 14, 0, 0);
            panel.Padding = new Thickness(24);

            Grid layout = new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(520), MinWidth = 400, MaxWidth = 720 });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 300 });
            panel.Child = layout;

            Grid pieHost = new Grid { Width = 480, Height = 480, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _pieCanvas = new Canvas { Width = 480, Height = 480 };
            Border center = new Border
            {
                Width = 190,
                Height = 190,
                CornerRadius = new CornerRadius(95),
                Background = Brushes.White,
                BorderBrush = _lineBrush,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel centerText = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _pieTitle = new TextBlock
            {
                Text = UiText("spaceUsage"),
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = _textBrush,
                TextAlignment = TextAlignment.Center
            };
            _pieValue = new TextBlock
            {
                Text = "—",
                FontSize = 13,
                Foreground = _mutedBrush,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0)
            };
            centerText.Children.Add(_pieTitle);
            centerText.Children.Add(_pieValue);
            center.Child = centerText;
            pieHost.Children.Add(_pieCanvas);
            pieHost.Children.Add(center);
            layout.Children.Add(pieHost);

            StackPanel right = new StackPanel { Margin = new Thickness(20, 8, 0, 0) };
            Grid.SetColumn(right, 2);
            _pieHeadingText = new TextBlock
            {
                Text = UiText("pieHeading"),
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                Foreground = _textBrush,
                Margin = new Thickness(0, 0, 0, 16)
            };
            right.Children.Add(_pieHeadingText);
            DockPanel pieActions = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 14) };
            _pieBackButton = SmallButton(UiText("pieBack"));
            _pieBackButton.Click += delegate { NavigatePieBack(); };
            _openPieRootButton = SmallButton(UiText("openCurrent"));
            _openPieRootButton.Click += delegate { if (!String.IsNullOrWhiteSpace(_pieRootPath)) OpenDirectory(_pieRootPath); };
            pieActions.Children.Add(_pieBackButton);
            pieActions.Children.Add(_openPieRootButton);
            right.Children.Add(pieActions);
            _pieLegend = new StackPanel();
            right.Children.Add(_pieLegend);
            layout.Children.Add(right);

            GridSplitter pieSplitter = VerticalSplitter();
            Grid.SetColumn(pieSplitter, 1);
            layout.Children.Add(pieSplitter);

            tab.Content = panel;
            _tabs.Items.Add(tab);
        }

        private void BuildDirectoryTab()
        {
            TabItem tab = new TabItem { Header = UiText("tabDirectories") };
            _directoryTab = tab;
            Border panel = PanelBorder(_surfaceBrush, 8, new Thickness(1));
            panel.Margin = new Thickness(0, 14, 0, 0);
            _directoryGrid = CreateGrid();
            _directoryGrid.MouseDoubleClick += delegate { OpenSelectedDirectory(); };
            _directoryGrid.PreviewMouseRightButtonDown += SelectRowOnRightClick;
            _directoryGrid.ContextMenu = BuildDirectoryMenu();
            panel.Child = _directoryGrid;
            tab.Content = panel;
            _tabs.Items.Add(tab);
        }

        private void BuildSoftwareTab()
        {
            TabItem tab = new TabItem { Header = UiText("tabSoftware") };
            _softwareTab = tab;
            Border panel = PanelBorder(_surfaceBrush, 8, new Thickness(1));
            panel.Margin = new Thickness(0, 14, 0, 0);
            _softwareGrid = CreateGrid();
            _softwareGrid.MouseDoubleClick += delegate { OpenSelectedSoftware(); };
            _softwareGrid.PreviewMouseRightButtonDown += SelectRowOnRightClick;
            _softwareGrid.ContextMenu = BuildSoftwareMenu();
            panel.Child = _softwareGrid;
            tab.Content = panel;
            _tabs.Items.Add(tab);
        }

        private void BuildEnvironmentTab()
        {
            TabItem tab = new TabItem { Header = UiText("tabEnvironment") };
            _environmentTab = tab;
            Border panel = PanelBorder(_surfaceBrush, 8, new Thickness(1));
            panel.Margin = new Thickness(0, 14, 0, 0);
            _environmentGrid = CreateGrid();
            _environmentGrid.MouseDoubleClick += delegate { OpenSelectedEnvironment(); };
            _environmentGrid.PreviewMouseRightButtonDown += SelectRowOnRightClick;
            _environmentGrid.ContextMenu = BuildEnvironmentMenu();
            panel.Child = _environmentGrid;
            tab.Content = panel;
            _tabs.Items.Add(tab);
        }

        private DataGrid CreateGrid()
        {
            DataGrid grid = new DataGrid
            {
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                IsReadOnly = false,
                SelectionMode = DataGridSelectionMode.Extended,
                SelectionUnit = DataGridSelectionUnit.FullRow,
                GridLinesVisibility = DataGridGridLinesVisibility.None,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                BorderThickness = new Thickness(0),
                Background = Brushes.White,
                RowBackground = Brushes.White,
                AlternatingRowBackground = BrushFrom("#FAFBFC"),
                FontSize = 12.5,
                RowHeight = 30,
                ColumnHeaderHeight = 32,
                CanUserResizeColumns = true,
                CanUserReorderColumns = true,
                CanUserSortColumns = true,
                EnableRowVirtualization = true,
                EnableColumnVirtualization = true
            };
            ApplyGridChrome(grid);
            VirtualizingPanel.SetIsVirtualizing(grid, true);
            VirtualizingPanel.SetVirtualizationMode(grid, VirtualizationMode.Recycling);
            return grid;
        }

        private DataGrid CreateCategoryGrid()
        {
            DataGrid grid = CreateGrid();
            grid.IsReadOnly = true;
            grid.SelectionMode = DataGridSelectionMode.Single;
            ConfigureCategoryColumns(grid);
            return grid;
        }

        private void ConfigureCategoryColumns(DataGrid grid)
        {
            if (grid == null) return;
            grid.Columns.Clear();
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = UiText("categoryType"),
                Binding = new Binding("Title"),
                Width = new DataGridLength(1.2, DataGridLengthUnitType.Star),
                IsReadOnly = true
            });
            AddRightColumn(grid, UiText("categoryCount"), "CountText", 0.8);
            AddRightColumn(grid, UiText("categorySize"), "Size", 0.8);
        }

        private void ApplyGridChrome(DataGrid grid)
        {
            if (grid == null) return;
            Brush selectedBrush = AccentSelectionBrush();
            Style headerStyle = new Style(typeof(DataGridColumnHeader));
            headerStyle.Setters.Add(new Setter(Control.BackgroundProperty, BrushFrom("#F8FAFC")));
            headerStyle.Setters.Add(new Setter(Control.ForegroundProperty, _mutedBrush));
            headerStyle.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            headerStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 0, 10, 0)));
            headerStyle.Setters.Add(new Setter(Control.BorderBrushProperty, _lineBrush));
            headerStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 1, 1)));
            grid.ColumnHeaderStyle = headerStyle;

            Style rowStyle = new Style(typeof(DataGridRow));
            rowStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            Trigger selected = new Trigger { Property = DataGridRow.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.BackgroundProperty, selectedBrush));
            selected.Setters.Add(new Setter(Control.ForegroundProperty, _textBrush));
            selected.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            rowStyle.Triggers.Add(selected);
            grid.RowStyle = rowStyle;

            Style cellStyle = new Style(typeof(DataGridCell));
            cellStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            cellStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 0, 10, 0)));
            Trigger selectedCell = new Trigger { Property = DataGridCell.IsSelectedProperty, Value = true };
            selectedCell.Setters.Add(new Setter(Control.BackgroundProperty, selectedBrush));
            selectedCell.Setters.Add(new Setter(Control.ForegroundProperty, _textBrush));
            cellStyle.Triggers.Add(selectedCell);
            grid.CellStyle = cellStyle;
        }

        private Brush AccentSelectionBrush()
        {
            SolidColorBrush accent = _accentBrush as SolidColorBrush;
            if (accent == null) return BrushFrom("#CDEDEA");
            Color color = accent.Color;
            return new SolidColorBrush(Color.FromRgb(
                (byte)((color.R * 0.22) + (255 * 0.78)),
                (byte)((color.G * 0.22) + (255 * 0.78)),
                (byte)((color.B * 0.22) + (255 * 0.78))));
        }

        private void ConfigureColumns()
        {
            ConfigureFileColumns(_fileGrid);
            ConfigureFileColumns(_cleanupFileGrid);

            if (_suggestionGrid != null)
            {
                _suggestionGrid.Columns.Clear();
                AddColumn(_suggestionGrid, UiText("colSuggestion"), "Title", 1.1);
                AddColumn(_suggestionGrid, UiText("colFiles"), "Count", 0.5);
                AddColumn(_suggestionGrid, UiText("colUsage"), "Size", 0.7);
                AddColumn(_suggestionGrid, UiText("colDescription"), "Description", 1.8);
            }

            _directoryGrid.Columns.Clear();
            AddColumn(_directoryGrid, UiText("colDirectory"), "Path", 3.4);
            AddColumn(_directoryGrid, UiText("colSize"), "Size", 0.8);
            AddColumn(_directoryGrid, UiText("colFiles"), "Count", 0.7);
            AddColumn(_directoryGrid, UiText("colSensitive"), "Sensitive", 0.8);

            _softwareGrid.Columns.Clear();
            AddColumn(_softwareGrid, UiText("colSoftware"), "Name", 1.8);
            AddColumn(_softwareGrid, UiText("colUsage"), "Size", 0.7);
            AddColumn(_softwareGrid, UiText("colFiles"), "Count", 0.6);
            AddColumn(_softwareGrid, UiText("colVersion"), "Version", 0.8);
            AddColumn(_softwareGrid, UiText("colPublisher"), "Publisher", 1.0);
            AddColumn(_softwareGrid, UiText("colDirectory"), "InstallLocation", 2.4);
            AddColumn(_softwareGrid, UiText("colSource"), "Source", 0.7);

            _environmentGrid.Columns.Clear();
            AddColumn(_environmentGrid, UiText("colEnvironment"), "Name", 1.3);
            AddColumn(_environmentGrid, UiText("colType"), "Kind", 1.2);
            AddColumn(_environmentGrid, UiText("colUsage"), "Size", 0.7);
            AddColumn(_environmentGrid, UiText("colFiles"), "Count", 0.6);
            AddColumn(_environmentGrid, UiText("colAttribute"), "CacheLabel", 0.6);
            AddColumn(_environmentGrid, UiText("colAdvice"), "Advice", 1.2);
            AddColumn(_environmentGrid, UiText("colLocation"), "Path", 2.6);
        }

        private void ConfigureFileColumns(DataGrid grid)
        {
            if (grid == null) return;
            grid.Columns.Clear();
            AddCheckColumn(grid, "Selected");
            AddColumn(grid, UiText("colName"), "Name", 2.0);
            AddColumn(grid, UiText("colSize"), "Size", 0.7);
            AddColumn(grid, UiText("colCategory"), "Category", 0.9);
            AddColumn(grid, UiText("colModified"), "Modified", 1.0);
            AddColumn(grid, UiText("colPath"), "Path", 3.2);
        }

        private void AddCheckColumn(DataGrid grid, string path)
        {
            grid.Columns.Add(new DataGridCheckBoxColumn
            {
                Header = UiText("colSelect"),
                Binding = new Binding(path) { Mode = BindingMode.OneWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
                Width = new DataGridLength(42),
                IsReadOnly = true
            });
        }

        private void AddColumn(DataGrid grid, string header, string path, double width)
        {
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = header,
                Binding = new Binding(path),
                Width = new DataGridLength(width, DataGridLengthUnitType.Star),
                IsReadOnly = true
            });
        }

        private void AddRightColumn(DataGrid grid, string header, string path, double width)
        {
            Style right = new Style(typeof(TextBlock));
            right.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
            right.Setters.Add(new Setter(TextBlock.MarginProperty, new Thickness(0, 0, 8, 0)));
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = header,
                Binding = new Binding(path),
                Width = new DataGridLength(width, DataGridLengthUnitType.Star),
                IsReadOnly = true,
                ElementStyle = right
            });
        }

        private ContextMenu BuildFileMenu()
        {
            ContextMenu menu = new ContextMenu();
            menu.Items.Add(MenuItem(UiText("menuReveal"), delegate { RevealSelectedFile(); }));
            menu.Items.Add(MenuItem(UiText("menuOpenFile"), delegate { OpenSelectedFile(); }));
            menu.Items.Add(MenuItem(UiText("menuRecycle"), delegate { MoveSelectedToSystemRecycle(); }));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuItem(UiText("menuCopyPath"), delegate { CopySelectedFilePath(false); }));
            menu.Items.Add(MenuItem(UiText("menuCopyFolder"), delegate { CopySelectedFilePath(true); }));
            return menu;
        }

        private ContextMenu BuildDirectoryMenu()
        {
            ContextMenu menu = new ContextMenu();
            menu.Items.Add(MenuItem(UiText("menuOpenExplorer"), delegate { OpenSelectedDirectory(); }));
            menu.Items.Add(MenuItem(UiText("menuCopyDirectory"), delegate { CopySelectedDirectoryPath(); }));
            menu.Items.Add(MenuItem(UiText("menuRescanDirectory"), delegate { ScanSelectedDirectoryOnly(); }));
            return menu;
        }

        private ContextMenu BuildSoftwareMenu()
        {
            ContextMenu menu = new ContextMenu();
            menu.Items.Add(MenuItem(UiText("menuOpenInstall"), delegate { OpenSelectedSoftware(); }));
            menu.Items.Add(MenuItem(UiText("menuCopyInstall"), delegate { CopySelectedSoftwarePath(); }));
            menu.Items.Add(MenuItem(UiText("menuCopySoftware"), delegate { CopySelectedSoftwareName(); }));
            menu.Items.Add(MenuItem(UiText("menuRescanDirectory"), delegate { ScanSelectedSoftwareDirectoryOnly(); }));
            return menu;
        }

        private ContextMenu BuildEnvironmentMenu()
        {
            ContextMenu menu = new ContextMenu();
            menu.Items.Add(MenuItem(UiText("menuOpenLocation"), delegate { OpenSelectedEnvironment(); }));
            menu.Items.Add(MenuItem(UiText("menuCopyLocation"), delegate { CopySelectedEnvironmentPath(); }));
            menu.Items.Add(MenuItem(UiText("menuRescanLocation"), delegate { ScanSelectedEnvironmentOnly(); }));
            return menu;
        }

        private MenuItem MenuItem(string header, RoutedEventHandler handler)
        {
            MenuItem item = new MenuItem { Header = header };
            item.Click += handler;
            return item;
        }

        private void SelectRowOnRightClick(object sender, MouseButtonEventArgs e)
        {
            DataGrid grid = sender as DataGrid;
            if (grid == null) return;
            DependencyObject current = e.OriginalSource as DependencyObject;
            while (current != null && !(current is DataGridRow))
            {
                current = VisualTreeHelper.GetParent(current);
            }
            DataGridRow row = current as DataGridRow;
            if (row != null)
            {
                row.IsSelected = true;
                grid.SelectedItem = row.Item;
            }
        }

        private void FileGridSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            foreach (object item in e.AddedItems)
            {
                FileRow row = item as FileRow;
                if (row != null) row.Selected = true;
            }
            foreach (object item in e.RemovedItems)
            {
                FileRow row = item as FileRow;
                if (row != null) row.Selected = false;
            }
            UpdateSelectionText();
        }

        private void FileGridPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount > 1) return;
            DataGridRow row = FileRowFromMouse(e);
            if (row == null) return;

            FileRow fileRow = row.Item as FileRow;
            if (fileRow == null) return;
            int index = IndexOfVisibleFileRow(fileRow);
            if (index < 0) return;

            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

            if (shift)
            {
                int anchor = _fileSelectionAnchorIndex >= 0 ? _fileSelectionAnchorIndex : index;
                SelectFileRange(anchor, index, ctrl);
            }
            else if (ctrl)
            {
                ToggleFileRowSelection(fileRow);
                _fileSelectionAnchorIndex = index;
            }
            else
            {
                _fileGrid.SelectedItems.Clear();
                _fileGrid.SelectedItems.Add(fileRow);
                _fileSelectionAnchorIndex = index;
            }

            _fileGrid.Focus();
            _fileGrid.CurrentItem = fileRow;
            _isFileDragSelecting = !shift;
            _dragSelectionAdditive = ctrl;
            _dragSelectionAnchorIndex = index;
            _dragSelectionSeed = new HashSet<FileRow>(_fileGrid.SelectedItems.Cast<object>().Select(item => item as FileRow).Where(item => item != null));
            _fileGrid.CaptureMouse();
            UpdateSelectionText();
            e.Handled = true;
        }

        private void FileGridPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isFileDragSelecting || e.LeftButton != MouseButtonState.Pressed || _fileGrid == null) return;
            DataGridRow row = FileRowFromMouse(e);
            if (row == null) return;
            FileRow fileRow = row.Item as FileRow;
            if (fileRow == null) return;
            int index = IndexOfVisibleFileRow(fileRow);
            if (index < 0 || index == _dragSelectionAnchorIndex && _fileGrid.SelectedItems.Count == _dragSelectionSeed.Count) return;

            SelectFileRange(_dragSelectionAnchorIndex, index, _dragSelectionAdditive, _dragSelectionSeed);
            _fileGrid.CurrentItem = fileRow;
            UpdateSelectionText();
        }

        private void FileGridPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isFileDragSelecting) return;
            _isFileDragSelecting = false;
            _dragSelectionAnchorIndex = -1;
            _dragSelectionSeed.Clear();
            if (_fileGrid != null && _fileGrid.IsMouseCaptured) _fileGrid.ReleaseMouseCapture();
            UpdateSelectionText();
        }

        private void ToggleFileRowSelection(FileRow row)
        {
            if (_fileGrid.SelectedItems.Contains(row)) _fileGrid.SelectedItems.Remove(row);
            else _fileGrid.SelectedItems.Add(row);
        }

        private void SelectFileRange(int startIndex, int endIndex, bool additive)
        {
            SelectFileRange(startIndex, endIndex, additive, null);
        }

        private void SelectFileRange(int startIndex, int endIndex, bool additive, HashSet<FileRow> seed)
        {
            List<FileRow> visible = VisibleFileRows();
            if (visible.Count == 0) return;
            int start = Math.Max(0, Math.Min(startIndex, endIndex));
            int end = Math.Min(visible.Count - 1, Math.Max(startIndex, endIndex));
            List<FileRow> preserved = additive
                ? (seed == null ? _fileGrid.SelectedItems.Cast<object>().Select(item => item as FileRow).Where(row => row != null).ToList() : seed.ToList())
                : new List<FileRow>();

            _fileGrid.SelectedItems.Clear();
            if (additive)
            {
                foreach (FileRow row in preserved)
                {
                    if (!_fileGrid.SelectedItems.Contains(row)) _fileGrid.SelectedItems.Add(row);
                }
            }
            for (int i = start; i <= end; i++)
            {
                FileRow row = visible[i];
                if (!_fileGrid.SelectedItems.Contains(row)) _fileGrid.SelectedItems.Add(row);
            }
        }

        private int IndexOfVisibleFileRow(FileRow row)
        {
            List<FileRow> visible = VisibleFileRows();
            for (int i = 0; i < visible.Count; i++)
            {
                if (Object.ReferenceEquals(visible[i], row)) return i;
            }
            return -1;
        }

        private List<FileRow> VisibleFileRows()
        {
            IEnumerable<FileRow> rows = _fileGrid == null ? null : _fileGrid.ItemsSource as IEnumerable<FileRow>;
            return rows == null ? new List<FileRow>() : rows.ToList();
        }

        private DataGridRow FileRowFromMouse(MouseEventArgs e)
        {
            DependencyObject source = e.OriginalSource as DependencyObject;
            if (_fileGrid != null)
            {
                DependencyObject hit = _fileGrid.InputHitTest(e.GetPosition(_fileGrid)) as DependencyObject;
                if (hit != null) source = hit;
            }
            return FindAncestor<DataGridRow>(source);
        }

        private T FindAncestor<T>(DependencyObject current) where T : DependencyObject
        {
            while (current != null)
            {
                T match = current as T;
                if (match != null) return match;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private void LoadDefaults()
        {
            LoadDefaultRoots();
            ConfigureColumns();
            _extensionBox.Text = "";
            _searchBox.Text = "";
            RefreshCategoryList();
            UpdateActionButtons();
        }

        private void LoadDefaultRoots()
        {
            _rootList.Items.Clear();
            foreach (string root in FileSystemScanner.DefaultRoots())
            {
                _rootList.Items.Add(root);
            }
        }

        private void AddRoot()
        {
            using (WinForms.FolderBrowserDialog dialog = new WinForms.FolderBrowserDialog())
            {
                dialog.Description = UiText("chooseScanFolder");
                if (dialog.ShowDialog() == WinForms.DialogResult.OK)
                {
                    bool exists = _rootList.Items.Cast<object>().Any(item => String.Equals(item.ToString(), dialog.SelectedPath, StringComparison.OrdinalIgnoreCase));
                    if (!exists) _rootList.Items.Add(dialog.SelectedPath);
                }
            }
        }

        private void RemoveRoot()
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
            options.ScanAllFixedDrives = _allDrivesCheck.IsChecked == true;
            options.ScanDuplicateFiles = _duplicateCheck.IsChecked == true;
            options.ScanImageQuality = _imageQualityCheck.IsChecked == true;
            options.ScanHardLinks = _hardLinkCheck.IsChecked == true;
            options.CustomExtensionsOnly = _extensionOnlyCheck.IsChecked == true;
            foreach (object item in _rootList.Items)
            {
                options.IncludedDirectories.Add(item.ToString());
            }
            string[] extensions = (_extensionBox.Text ?? "").Split(new[] { ',', ';', ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < extensions.Length; i++)
            {
                options.CustomExtensions.Add(Formatters.CleanExtension(extensions[i]));
            }
            return options;
        }

        private void StartScan()
        {
            _options = ReadOptions();
            SetBusy(true, UiText("scanWorking"));
            Task.Factory.StartNew(delegate
            {
                return _scanner.Scan(_options, delegate(ScanProgress progress)
                {
                    Dispatcher.BeginInvoke((Action)(delegate { UpdateProgress(progress); }));
                });
            }).ContinueWith(task =>
            {
                Dispatcher.BeginInvoke((Action)(delegate
                {
                    SetBusy(false, UiText("scanDone"));
                    if (task.IsFaulted)
                    {
                        MessageBox.Show(task.Exception.GetBaseException().Message, UiText("scanFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                    _report = task.Result;
                    RenderReport();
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
                    Dispatcher.BeginInvoke((Action)(delegate
                    {
                        _report = task.Result;
                        RenderReport();
                        SetStatus(UiText("cacheLoaded"));
                    }));
                });
        }

        private void RenderReport()
        {
            _fileCountText.Text = _report.TotalFiles.ToString("N0");
            _totalSizeText.Text = _report.TotalBytes.FormatBytes();
            _categoryCountText.Text = _report.Summaries.Count(s => s.FileCount > 0).ToString();
            RefreshCategoryList();
            RefreshSuggestions();
            RefreshFiles();
            _pieRootPath = "";
            RenderPie();
            RenderDirectories();
            RenderSoftware();
            RenderEnvironments();
            ApplyFeatureVisibility();
            UpdateActionButtons();
        }

        private void RefreshSearchDependentViews()
        {
            RefreshFiles();
            RefreshSuggestions();
            RenderDirectories();
            RenderSoftware();
            RenderEnvironments();
        }

        private void RefreshCategoryList()
        {
            if (_categoryList == null) return;
            int selectedIndex = _categoryList.SelectedIndex;
            List<CategoryRow> rows = new List<CategoryRow>();
            rows.Add(new CategoryRow { Title = UiText("allFiles"), Count = _report.TotalFiles, Size = _report.TotalBytes.FormatBytes(), Category = null });
            foreach (CategorySummary summary in _report.Summaries.Where(s => s.FileCount > 0))
            {
                rows.Add(new CategoryRow
                {
                    Title = FileCategoryInfo.Title(summary.Category),
                    Count = summary.FileCount,
                    Size = summary.SizeBytes.FormatBytes(),
                    Category = summary.Category
                });
            }
            _categoryList.ItemsSource = rows;
            if (selectedIndex >= 0 && selectedIndex < rows.Count)
            {
                _categoryList.SelectedIndex = selectedIndex;
            }
            else if (_categoryList.SelectedIndex < 0 && rows.Count > 0)
            {
                _categoryList.SelectedIndex = 0;
            }
        }

        private void RefreshFiles()
        {
            IEnumerable<ScannedFile> source = _report.Files;
            CategoryRow category = _categoryList == null ? null : _categoryList.SelectedItem as CategoryRow;
            if (category != null && category.Category.HasValue)
            {
                source = source.Where(f => f.Category == category.Category.Value);
            }
            string query = _searchBox == null ? "" : (_searchBox.Text ?? "").Trim().ToLowerInvariant();
            if (query.Length > 0)
            {
                source = source.Where(f => f.SearchText.Contains(query));
            }
            if (_extensionOnlyCheck != null && _extensionOnlyCheck.IsChecked == true)
            {
                HashSet<string> extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string[] parts = (_extensionBox.Text ?? "").Split(new[] { ',', ';', ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++) extensions.Add(Formatters.CleanExtension(parts[i]));
                source = source.Where(f => extensions.Contains(f.Extension));
            }
            List<FileRow> rows = source
                .OrderByDescending(f => f.SizeBytes)
                .Take(ResultLimit)
                .Select(f => new FileRow(f))
                .ToList();
            _fileGrid.ItemsSource = rows;
            UpdateSelectionText();
            SetStatus(String.Format(UiText("showingRows"), rows.Count.ToString("N0")));
        }

        private void RefreshSuggestions()
        {
            if (_suggestionGrid == null) return;
            int selectedIndex = _suggestionGrid.SelectedIndex;
            string query = SearchQuery();
            IEnumerable<CleanupSuggestion> source = _report.CleanupSuggestions;
            if (query.Length > 0)
            {
                source = source.Where(s =>
                    ((s.Title ?? "") + " " + (s.Description ?? "") + " " + String.Join(" ", s.Files.Take(40).Select(f => f.Path).ToArray()))
                        .ToLowerInvariant()
                        .Contains(query));
            }

            List<SuggestionRow> rows = source
                .OrderByDescending(s => s.SizeBytes)
                .Select(s => new SuggestionRow(s))
                .ToList();
            _suggestionGrid.ItemsSource = rows;
            if (selectedIndex >= 0 && selectedIndex < rows.Count)
            {
                _suggestionGrid.SelectedIndex = selectedIndex;
            }
            else if (rows.Count > 0)
            {
                _suggestionGrid.SelectedIndex = 0;
            }
            else
            {
                RefreshCleanupFiles();
            }
            RefreshCleanupFiles();
        }

        private void RefreshCleanupFiles()
        {
            if (_cleanupFileGrid == null) return;
            SuggestionRow row = _suggestionGrid == null ? null : _suggestionGrid.SelectedItem as SuggestionRow;
            IEnumerable<ScannedFile> source = row == null ? new List<ScannedFile>() : row.Suggestion.Files;
            string query = SearchQuery();
            if (query.Length > 0)
            {
                source = source.Where(f => f.SearchText.Contains(query));
            }
            _cleanupFileGrid.ItemsSource = source
                .OrderByDescending(f => f.SizeBytes)
                .Take(ResultLimit)
                .Select(f => new FileRow(f))
                .ToList();
            UpdateSelectionText();
        }

        private void RenderDirectories()
        {
            string query = SearchQuery();
            IEnumerable<DirectoryStat> source = _report.DirectoryStats;
            if (query.Length > 0)
            {
                source = source.Where(d => (d.Path ?? "").ToLowerInvariant().Contains(query));
            }
            _directoryGrid.ItemsSource = source
                .Take(600)
                .Select(d => new DirectoryRow(d))
                .ToList();
        }

        private void RenderSoftware()
        {
            if (_softwareGrid == null) return;
            if (!_showSoftwareUsage)
            {
                _softwareGrid.ItemsSource = new List<SoftwareRow>();
                return;
            }
            string query = SearchQuery();
            IEnumerable<InstalledSoftwareInfo> source = _report.InstalledSoftware;
            if (query.Length > 0)
            {
                source = source.Where(s =>
                    ((s.Name ?? "") + " " + (s.Publisher ?? "") + " " + (s.InstallLocation ?? "")).ToLowerInvariant().Contains(query));
            }
            _softwareGrid.ItemsSource = source
                .OrderByDescending(s => s.SizeBytes)
                .Take(600)
                .Select(s => new SoftwareRow(s))
                .ToList();
        }

        private void RenderEnvironments()
        {
            if (_environmentGrid == null) return;
            if (!_showEnvironmentUsage)
            {
                _environmentGrid.ItemsSource = new List<EnvironmentRow>();
                return;
            }
            string query = SearchQuery();
            IEnumerable<EnvironmentUsageInfo> source = _report.EnvironmentUsages;
            if (query.Length > 0)
            {
                source = source.Where(e =>
                    ((e.Name ?? "") + " " + (e.Kind ?? "") + " " + (e.Path ?? "")).ToLowerInvariant().Contains(query));
            }
            _environmentGrid.ItemsSource = source
                .OrderByDescending(e => e.SizeBytes)
                .Take(600)
                .Select(e => new EnvironmentRow(e))
                .ToList();
        }

        private string SearchQuery()
        {
            return _searchBox == null ? "" : (_searchBox.Text ?? "").Trim().ToLowerInvariant();
        }

        private void RenderPie()
        {
            _pieCanvas.Children.Clear();
            _pieLegend.Children.Clear();
            if (_pieBackButton != null) _pieBackButton.IsEnabled = !String.IsNullOrWhiteSpace(_pieRootPath);
            if (_report.DirectoryStats.Count == 0)
            {
                _pieTitle.Text = UiText("spaceUsage");
                _pieValue.Text = UiText("afterScan");
                _pieLegend.Children.Add(new TextBlock { Text = UiText("pieEmpty"), Foreground = _mutedBrush, FontSize = 13 });
                return;
            }

            List<PieSlice> slices = BuildPieSlices();
            if (slices.Count == 0)
            {
                SetPieCenterToCurrent();
                _pieLegend.Children.Add(new TextBlock { Text = UiText("pieNoChildren"), Foreground = _mutedBrush, FontSize = 13 });
                return;
            }
            double total = Math.Max(1.0, slices.Sum(s => (double)s.SizeBytes));
            double start = -90.0;
            int index = 0;
            foreach (PieSlice slice in slices)
            {
                double sweep = slice.SizeBytes / total * 360.0;
                if (sweep < 1.2) sweep = 1.2;
                ShapePath path = CreatePiePath(240, 240, 214, 116, start, sweep, _pieBrushes[index % _pieBrushes.Length]);
                path.Tag = slice;
                path.ToolTip = slice.Name + "\n" + slice.SizeBytes.FormatBytes() + " · " + slice.FileCount.ToString("N0") + " " + UiText("filesUnit") + "\n" + slice.Path;
                path.MouseEnter += PieMouseEnter;
                path.MouseLeave += PieMouseLeave;
                path.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
                {
                    PieSlice clicked = (sender as ShapePath).Tag as PieSlice;
                    DrillIntoPie(clicked);
                };
                _pieCanvas.Children.Add(path);
                AddLegendRow(slice, _pieBrushes[index % _pieBrushes.Length], slice.SizeBytes / total);
                start += sweep;
                index++;
            }
            SetPieCenterToCurrent();
        }

        private List<PieSlice> BuildPieSlices()
        {
            if (!String.IsNullOrWhiteSpace(_pieRootPath))
            {
                DirectoryStat current = FindDirectoryStat(_pieRootPath);
                long total = current == null ? 0L : current.SizeBytes;
                List<DirectoryStat> children = _report.DirectoryStats
                    .Where(d => IsDirectChildPath(_pieRootPath, d.Path))
                    .OrderByDescending(d => d.SizeBytes)
                    .ToList();
                if (children.Count == 0 && current != null)
                {
                    return new List<PieSlice>
                    {
                        new PieSlice
                        {
                            Name = UiText("currentDirectoryFiles"),
                            Path = "",
                            SizeBytes = current.SizeBytes,
                            FileCount = current.FileCount
                        }
                    };
                }
                return BuildPieSlicesFromStats(children, total, UiText("currentLayerOther"));
            }

            List<DirectoryStat> rootStats = GetRootPieStats();
            if (rootStats.Count == 0) rootStats = _report.DirectoryStats.Take(PieSegmentLimit).ToList();
            return BuildPieSlicesFromStats(rootStats, _report.TotalBytes, UiText("otherDirectories"));
        }

        private List<PieSlice> BuildPieSlicesFromStats(List<DirectoryStat> stats, long total, string otherName)
        {
            List<DirectoryStat> top = stats.Take(PieSegmentLimit).ToList();
            long topBytes = top.Sum(d => d.SizeBytes);
            List<PieSlice> slices = top.Select(d => new PieSlice
            {
                Name = SafeDirectoryName(d.Path),
                Path = d.Path,
                SizeBytes = d.SizeBytes,
                FileCount = d.FileCount
            }).ToList();
            long other = Math.Max(0L, total - topBytes);
            if (other > 0)
            {
                slices.Add(new PieSlice { Name = otherName, Path = "", SizeBytes = other, FileCount = 0 });
            }
            return slices.Where(s => s.SizeBytes > 0).ToList();
        }

        private List<DirectoryStat> GetRootPieStats()
        {
            List<string> roots = new List<string>();
            if (_options != null && _options.ScanAllFixedDrives)
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    if (drive.DriveType == DriveType.Fixed && drive.IsReady) roots.Add(drive.RootDirectory.FullName);
                }
            }
            else if (_options != null)
            {
                roots.AddRange(_options.IncludedDirectories);
            }

            List<string> normalized = roots
                .Where(r => !String.IsNullOrWhiteSpace(r))
                .Select(r => NormalizePiePath(r))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            normalized = normalized
                .Where(r => !normalized.Any(other => !IsSamePath(other, r) && IsUnderPath(other, r)))
                .ToList();

            List<DirectoryStat> result = new List<DirectoryStat>();
            foreach (string root in normalized)
            {
                DirectoryStat stat = FindDirectoryStat(root);
                if (stat != null && !result.Any(d => IsSamePath(d.Path, stat.Path))) result.Add(stat);
            }
            return result.OrderByDescending(d => d.SizeBytes).ToList();
        }

        private void DrillIntoPie(PieSlice clicked)
        {
            if (clicked == null || String.IsNullOrWhiteSpace(clicked.Path) || !Directory.Exists(clicked.Path)) return;
            _pieRootPath = clicked.Path;
            RenderPie();
        }

        private void NavigatePieBack()
        {
            if (String.IsNullOrWhiteSpace(_pieRootPath)) return;
            DirectoryInfo parent = null;
            try { parent = Directory.GetParent(_pieRootPath); }
            catch { parent = null; }
            if (parent != null && FindDirectoryStat(parent.FullName) != null)
            {
                _pieRootPath = parent.FullName;
            }
            else
            {
                _pieRootPath = "";
            }
            RenderPie();
        }

        private void SetPieCenterToCurrent()
        {
            if (String.IsNullOrWhiteSpace(_pieRootPath))
            {
                _pieTitle.Text = UiText("spaceTotal");
                _pieValue.Text = _report.TotalBytes.FormatBytes();
                return;
            }
            DirectoryStat current = FindDirectoryStat(_pieRootPath);
            _pieTitle.Text = SafeDirectoryName(_pieRootPath);
            _pieValue.Text = current == null ? "" : current.SizeBytes.FormatBytes();
        }

        private DirectoryStat FindDirectoryStat(string path)
        {
            string normalized = NormalizePiePath(path);
            return _report.DirectoryStats.FirstOrDefault(d => IsSamePath(d.Path, normalized));
        }

        private bool IsDirectChildPath(string parentPath, string childPath)
        {
            if (String.IsNullOrWhiteSpace(parentPath) || String.IsNullOrWhiteSpace(childPath)) return false;
            string child = NormalizePiePath(childPath);
            if (IsSamePath(parentPath, child)) return false;
            try
            {
                DirectoryInfo parent = Directory.GetParent(child);
                return parent != null && IsSamePath(parent.FullName, parentPath);
            }
            catch
            {
                return false;
            }
        }

        private bool IsUnderPath(string parentPath, string childPath)
        {
            if (String.IsNullOrWhiteSpace(parentPath) || String.IsNullOrWhiteSpace(childPath)) return false;
            string parent = NormalizePiePath(parentPath);
            string child = NormalizePiePath(childPath);
            if (String.IsNullOrWhiteSpace(parent) || String.IsNullOrWhiteSpace(child)) return false;
            if (IsSamePath(parent, child)) return true;
            string prefix = parent;
            if (!prefix.EndsWith(System.IO.Path.DirectorySeparatorChar.ToString())) prefix += System.IO.Path.DirectorySeparatorChar;
            return child.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private bool IsSamePath(string left, string right)
        {
            return String.Equals(NormalizePiePath(left), NormalizePiePath(right), StringComparison.OrdinalIgnoreCase);
        }

        private string NormalizePiePath(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return "";
            try
            {
                string full = System.IO.Path.GetFullPath(path);
                string root = System.IO.Path.GetPathRoot(full);
                if (!String.Equals(full, root, StringComparison.OrdinalIgnoreCase))
                {
                    full = full.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
                }
                return full;
            }
            catch
            {
                return path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
            }
        }

        private ShapePath CreatePiePath(double cx, double cy, double outerRadius, double innerRadius, double startAngle, double sweepAngle, Brush fill)
        {
            Point outerStart = PointOnCircle(cx, cy, outerRadius, startAngle);
            Point outerEnd = PointOnCircle(cx, cy, outerRadius, startAngle + sweepAngle);
            Point innerEnd = PointOnCircle(cx, cy, innerRadius, startAngle + sweepAngle);
            Point innerStart = PointOnCircle(cx, cy, innerRadius, startAngle);
            bool largeArc = sweepAngle > 180.0;

            PathFigure figure = new PathFigure { StartPoint = outerStart, IsClosed = true };
            figure.Segments.Add(new ArcSegment(outerEnd, new Size(outerRadius, outerRadius), 0, largeArc, SweepDirection.Clockwise, true));
            figure.Segments.Add(new LineSegment(innerEnd, true));
            figure.Segments.Add(new ArcSegment(innerStart, new Size(innerRadius, innerRadius), 0, largeArc, SweepDirection.Counterclockwise, true));
            figure.Segments.Add(new LineSegment(outerStart, true));
            PathGeometry geometry = new PathGeometry();
            geometry.Figures.Add(figure);

            return new ShapePath
            {
                Data = geometry,
                Fill = fill,
                Stroke = Brushes.White,
                StrokeThickness = 3,
                Cursor = Cursors.Hand,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(1.0, 1.0),
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 10,
                    ShadowDepth = 0,
                    Opacity = 0.10
                }
            };
        }

        private Point PointOnCircle(double cx, double cy, double radius, double angle)
        {
            double radians = angle * Math.PI / 180.0;
            return new Point(cx + Math.Cos(radians) * radius, cy + Math.Sin(radians) * radius);
        }

        private void PieMouseEnter(object sender, MouseEventArgs e)
        {
            ShapePath path = sender as ShapePath;
            PieSlice slice = path == null ? null : path.Tag as PieSlice;
            if (path == null || slice == null) return;
            path.Opacity = 0.90;
            ScaleTransform scale = path.RenderTransform as ScaleTransform;
            if (scale != null && _enablePieAnimation)
            {
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 1.045, TimeSpan.FromMilliseconds(140)));
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 1.045, TimeSpan.FromMilliseconds(140)));
            }
            _pieTitle.Text = slice.Name;
            _pieValue.Text = slice.SizeBytes.FormatBytes();
        }

        private void PieMouseLeave(object sender, MouseEventArgs e)
        {
            ShapePath path = sender as ShapePath;
            if (path != null)
            {
                path.Opacity = 1.0;
                ScaleTransform scale = path.RenderTransform as ScaleTransform;
                if (scale != null && _enablePieAnimation)
                {
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(scale.ScaleX, 1.0, TimeSpan.FromMilliseconds(140)));
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(scale.ScaleY, 1.0, TimeSpan.FromMilliseconds(140)));
                }
            }
            SetPieCenterToCurrent();
        }

        private void AddLegendRow(PieSlice slice, Brush brush, double ratio)
        {
            Grid row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            row.Tag = slice;
            if (!String.IsNullOrWhiteSpace(slice.Path))
            {
                row.Cursor = Cursors.Hand;
                row.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
                {
                    DrillIntoPie((sender as Grid).Tag as PieSlice);
                };
            }
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border swatch = new Border
            {
                Width = 12,
                Height = 12,
                CornerRadius = new CornerRadius(6),
                Background = brush,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(swatch);

            TextBlock name = new TextBlock
            {
                Text = slice.Name,
                Foreground = _textBrush,
                FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = slice.Path
            };
            Grid.SetColumn(name, 1);
            row.Children.Add(name);

            TextBlock size = new TextBlock
            {
                Text = slice.SizeBytes.FormatBytes() + "  " + ratio.ToString("P1"),
                Foreground = _mutedBrush,
                FontSize = 12.5,
                Margin = new Thickness(12, 0, 0, 0)
            };
            Grid.SetColumn(size, 2);
            row.Children.Add(size);
            _pieLegend.Children.Add(row);
        }

        private void SelectVisibleFiles(bool selected)
        {
            DataGrid grid = ActiveFileGrid();
            if (grid == null) return;
            if (selected)
            {
                grid.SelectAll();
            }
            else
            {
                grid.UnselectAll();
                _fileSelectionAnchorIndex = -1;
            }
            UpdateSelectionText();
        }

        private void OpenSelectedFile()
        {
            FileRow row = SelectedFileRows().FirstOrDefault();
            if (row == null) return;
            try { _scanner.OpenFile(row.File); }
            catch (Exception ex) { MessageBox.Show(ex.Message, UiText("openFailed"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void RevealSelectedFile()
        {
            FileRow row = SelectedFileRows().FirstOrDefault();
            if (row == null) return;
            try { _scanner.RevealFile(row.File); }
            catch (Exception ex) { MessageBox.Show(ex.Message, UiText("revealFailed"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void MoveSelectedToSystemRecycle()
        {
            List<ScannedFile> files = SelectedFileRows().Select(r => r.File).ToList();
            if (files.Count == 0) return;
            string warning = WindowsStorageSafety.WarningFor(files);
            if (!String.IsNullOrWhiteSpace(warning))
            {
                string message = String.Format(UiText("recycleConfirm"), files.Count.ToString("N0"), files.Sum(f => f.SizeBytes).FormatBytes()) + "\n\n" + warning;
                if (MessageBox.Show(message, UiText("recycle"), MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            }

            SetRecycleBusy(true, UiText("recycleWorking"));
            Task.Factory.StartNew(delegate
            {
                DeleteResult result = _scanner.DeleteFilesToSystemRecycle(files);
                return result;
            }).ContinueWith(task =>
            {
                Dispatcher.BeginInvoke((Action)(delegate
                {
                    SetRecycleBusy(false, UiText("recycleDone"));
                    if (task.IsFaulted)
                    {
                        MessageBox.Show(task.Exception.GetBaseException().Message, UiText("operationFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                    DeleteResult result = task.Result;
                    ApplyDeletedFilesToReport(result.DeletedFiles);
                    SetStatus(String.Format(UiText("recycleResult"), result.DeletedFiles.Count.ToString("N0"), result.FailedFiles.Count.ToString("N0")));
                }));
            });
        }

        private void OpenSelectedDirectory()
        {
            DirectoryRow row = SelectedDirectoryRow();
            if (row == null) return;
            OpenDirectory(row.Stat.Path);
        }

        private void OpenDirectory(string path)
        {
            try
            {
                if (!String.IsNullOrWhiteSpace(path) && Directory.Exists(path))
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, UiText("openDirectoryFailed"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void CopySelectedFilePath(bool folder)
        {
            FileRow row = SelectedFileRows().FirstOrDefault();
            if (row == null) return;
            string path = folder ? System.IO.Path.GetDirectoryName(row.File.Path) : row.File.Path;
            Clipboard.SetText(path ?? "");
            SetStatus(UiText("copiedPath"));
        }

        private void CopySelectedDirectoryPath()
        {
            DirectoryRow row = SelectedDirectoryRow();
            if (row == null) return;
            Clipboard.SetText(row.Stat.Path);
            SetStatus(UiText("copiedDirectory"));
        }

        private void ScanSelectedDirectoryOnly()
        {
            DirectoryRow row = SelectedDirectoryRow();
            if (row == null) return;
            _rootList.Items.Clear();
            _rootList.Items.Add(row.Stat.Path);
            StartScan();
        }

        private void OpenSelectedSoftware()
        {
            SoftwareRow row = SelectedSoftwareRow();
            if (row == null) return;
            OpenDirectory(row.Software.InstallLocation);
        }

        private void CopySelectedSoftwarePath()
        {
            SoftwareRow row = SelectedSoftwareRow();
            if (row == null) return;
            Clipboard.SetText(row.Software.InstallLocation ?? "");
            SetStatus(UiText("copiedSoftware"));
        }

        private void CopySelectedSoftwareName()
        {
            SoftwareRow row = SelectedSoftwareRow();
            if (row == null) return;
            Clipboard.SetText(row.Software.Name ?? "");
            SetStatus(UiText("copiedSoftwareName"));
        }

        private void ScanSelectedSoftwareDirectoryOnly()
        {
            SoftwareRow row = SelectedSoftwareRow();
            if (row == null || String.IsNullOrWhiteSpace(row.Software.InstallLocation)) return;
            _rootList.Items.Clear();
            _rootList.Items.Add(row.Software.InstallLocation);
            StartScan();
        }

        private void OpenSelectedEnvironment()
        {
            EnvironmentRow row = SelectedEnvironmentRow();
            if (row == null) return;
            OpenDirectory(row.Environment.Path);
        }

        private void CopySelectedEnvironmentPath()
        {
            EnvironmentRow row = SelectedEnvironmentRow();
            if (row == null) return;
            Clipboard.SetText(row.Environment.Path ?? "");
            SetStatus(UiText("copiedEnvironment"));
        }

        private void ScanSelectedEnvironmentOnly()
        {
            EnvironmentRow row = SelectedEnvironmentRow();
            if (row == null || String.IsNullOrWhiteSpace(row.Environment.Path)) return;
            _rootList.Items.Clear();
            _rootList.Items.Add(row.Environment.Path);
            StartScan();
        }

        private FileRow SelectedSingleFile()
        {
            return SelectedFileRows().FirstOrDefault();
        }

        private List<FileRow> SelectedFileRows()
        {
            DataGrid grid = ActiveFileGrid();
            if (grid == null) return new List<FileRow>();
            return grid.SelectedItems.Cast<object>().Select(item => item as FileRow).Where(row => row != null).ToList();
        }

        private DataGrid ActiveFileGrid()
        {
            TabItem item = _tabs == null ? null : _tabs.SelectedItem as TabItem;
            if (item != null && Object.ReferenceEquals(item, _cleanupTab)) return _cleanupFileGrid;
            return _fileGrid;
        }

        private DirectoryRow SelectedDirectoryRow()
        {
            return _directoryGrid == null ? null : _directoryGrid.SelectedItem as DirectoryRow;
        }

        private SoftwareRow SelectedSoftwareRow()
        {
            return _softwareGrid == null ? null : _softwareGrid.SelectedItem as SoftwareRow;
        }

        private EnvironmentRow SelectedEnvironmentRow()
        {
            return _environmentGrid == null ? null : _environmentGrid.SelectedItem as EnvironmentRow;
        }

        private void UpdateSelectionText()
        {
            if (_selectionText == null) return;
            List<FileRow> rows = SelectedFileRows();
            long bytes = rows.Sum(row => row.File.SizeBytes);
            string text = rows.Count == 0 ? UiText("selectedNone") : UiText("selectedPrefix") + " " + rows.Count.ToString("N0") + " " + UiText("items") + " · " + bytes.FormatBytes();
            _selectionText.Text = text;
            if (_selectionBadge != null && _selectionBadgeText != null)
            {
                _selectionBadgeText.Text = text;
                _selectionBadge.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        private void UpdateActionButtons()
        {
            if (_tabs == null || _openButton == null) return;
            TabItem item = _tabs.SelectedItem as TabItem;
            bool fileTab = item != null && (Object.ReferenceEquals(item, _categoryTab) || Object.ReferenceEquals(item, _cleanupTab));
            _openButton.IsEnabled = fileTab;
            _revealButton.IsEnabled = fileTab;
            _trashButton.IsEnabled = fileTab;
            _selectVisibleButton.IsEnabled = fileTab;
            _clearSelectionButton.IsEnabled = fileTab;
            UpdateSelectionText();
        }

        private void UpdateProgress(ScanProgress progress)
        {
            SetStatus(progress.CurrentPath + "\n" + String.Format(UiText("progressCounts"), progress.FilesScanned.ToString("N0"), progress.DirectoriesScanned.ToString("N0")));
        }

        private void SetBusy(bool busy, string status)
        {
            _scanButton.IsEnabled = !busy;
            _scanButton.Content = busy ? UiText("processing") : UiText("scan");
            _openButton.IsEnabled = !busy;
            _revealButton.IsEnabled = !busy;
            _trashButton.IsEnabled = !busy;
            _selectVisibleButton.IsEnabled = !busy;
            _clearSelectionButton.IsEnabled = !busy;
            _progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _progress.IsIndeterminate = busy;
            SetStatus(status);
            if (!busy) UpdateActionButtons();
        }

        private void SetRecycleBusy(bool busy, string status)
        {
            _trashButton.IsEnabled = !busy;
            _trashButton.Content = busy ? UiText("recycleShortWorking") : UiText("recycle");
            _progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _progress.IsIndeterminate = busy;
            SetStatus(status);
            if (!busy) UpdateActionButtons();
        }

        private void SetStatus(string text)
        {
            _statusText.Text = text;
        }

        private void ApplyDeletedFilesToReport(List<ScannedFile> deletedFiles)
        {
            if (deletedFiles == null || deletedFiles.Count == 0) return;
            HashSet<string> removed = new HashSet<string>(deletedFiles.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
            _report.Files = _report.Files.Where(f => !removed.Contains(f.Path)).ToList();
            _report.TotalBytes = Math.Max(0L, _report.TotalBytes - deletedFiles.Sum(f => f.SizeBytes));
            _report.Summaries = _report.Files
                .GroupBy(f => f.Category)
                .Select(g => new CategorySummary { Category = g.Key, FileCount = g.Count(), SizeBytes = g.Sum(f => f.SizeBytes) })
                .OrderBy(s => FileCategoryInfo.Title(s.Category))
                .ToList();
            ApplySuggestionDelta(removed);
            ApplyDirectoryDelta(deletedFiles);
            ApplyUsageDelta(deletedFiles);

            _fileCountText.Text = _report.TotalFiles.ToString("N0");
            _totalSizeText.Text = _report.TotalBytes.FormatBytes();
            _categoryCountText.Text = _report.Summaries.Count(s => s.FileCount > 0).ToString();
            RefreshCategoryList();
            RefreshSuggestions();
            RefreshFiles();
            RenderPie();
            RenderDirectories();
            RenderSoftware();
            RenderEnvironments();
            UpdateSelectionText();
        }

        private void ApplySuggestionDelta(HashSet<string> removed)
        {
            if (removed == null || removed.Count == 0 || _report.CleanupSuggestions == null) return;
            List<CleanupSuggestion> updated = new List<CleanupSuggestion>();
            foreach (CleanupSuggestion suggestion in _report.CleanupSuggestions)
            {
                suggestion.Files = suggestion.Files
                    .Where(f => !removed.Contains(f.Path))
                    .OrderByDescending(f => f.SizeBytes)
                    .ToList();
                suggestion.ActionFiles = suggestion.ActionFiles
                    .Where(f => !removed.Contains(f.Path))
                    .OrderByDescending(f => f.SizeBytes)
                    .ToList();
                if (suggestion.Files.Count > 0) updated.Add(suggestion);
            }
            _report.CleanupSuggestions = updated
                .OrderByDescending(s => s.SizeBytes)
                .ToList();
        }

        private void ApplyDirectoryDelta(List<ScannedFile> deletedFiles)
        {
            Dictionary<string, long> sizeDelta = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> countDelta = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (ScannedFile file in deletedFiles)
            {
                string current = "";
                try { current = System.IO.Path.GetDirectoryName(file.Path); }
                catch { current = ""; }
                while (!String.IsNullOrWhiteSpace(current))
                {
                    if (!sizeDelta.ContainsKey(current))
                    {
                        sizeDelta[current] = 0L;
                        countDelta[current] = 0;
                    }
                    sizeDelta[current] += file.SizeBytes;
                    countDelta[current] += 1;
                    DirectoryInfo parent = null;
                    try { parent = Directory.GetParent(current); }
                    catch { parent = null; }
                    if (parent == null) break;
                    current = parent.FullName;
                }
            }

            foreach (DirectoryStat stat in _report.DirectoryStats)
            {
                long bytes;
                int count;
                if (sizeDelta.TryGetValue(stat.Path, out bytes))
                {
                    stat.SizeBytes = Math.Max(0L, stat.SizeBytes - bytes);
                    stat.FileCount = Math.Max(0, stat.FileCount - (countDelta.TryGetValue(stat.Path, out count) ? count : 0));
                    stat.Files = stat.Files.Where(f => !deletedFiles.Any(d => String.Equals(d.Path, f.Path, StringComparison.OrdinalIgnoreCase))).ToList();
                }
            }
            _report.DirectoryStats = _report.DirectoryStats.Where(d => d.SizeBytes > 0L).OrderByDescending(d => d.SizeBytes).ToList();
        }

        private void ApplyUsageDelta(List<ScannedFile> deletedFiles)
        {
            foreach (InstalledSoftwareInfo software in _report.InstalledSoftware)
            {
                long bytes = deletedFiles.Where(f => IsUnderPath(software.InstallLocation, f.Path)).Sum(f => f.SizeBytes);
                int count = deletedFiles.Count(f => IsUnderPath(software.InstallLocation, f.Path));
                if (bytes > 0)
                {
                    software.SizeBytes = Math.Max(0L, software.SizeBytes - bytes);
                    software.FileCount = Math.Max(0, software.FileCount - count);
                }
            }
            foreach (EnvironmentUsageInfo environment in _report.EnvironmentUsages)
            {
                long bytes = deletedFiles.Where(f => IsUnderPath(environment.Path, f.Path)).Sum(f => f.SizeBytes);
                int count = deletedFiles.Count(f => IsUnderPath(environment.Path, f.Path));
                if (bytes > 0)
                {
                    environment.SizeBytes = Math.Max(0L, environment.SizeBytes - bytes);
                    environment.FileCount = Math.Max(0, environment.FileCount - count);
                }
            }
        }

        private void OpenSettingsCenter()
        {
            Window dialog = new Window
            {
                Title = UiText("settingsCenter"),
                Width = 560,
                Height = 560,
                MinWidth = 520,
                MinHeight = 500,
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = _pageBrush,
                Foreground = _textBrush
            };

            ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            StackPanel root = new StackPanel { Margin = new Thickness(24) };
            scroll.Content = root;
            dialog.Content = scroll;

            root.Children.Add(new TextBlock
            {
                Text = UiText("settingsCenter"),
                FontSize = 24,
                FontWeight = FontWeights.SemiBold,
                Foreground = _textBrush,
                Margin = new Thickness(0, 0, 0, 22)
            });

            root.Children.Add(SectionLabel(UiText("language")));
            ComboBox language = ModernCombo(new[] { "简体中文", "繁體中文", "English" });
            language.SelectedIndex = _languageCode == "en-US" ? 2 : (_languageCode == "zh-TW" ? 1 : 0);
            root.Children.Add(language);

            root.Children.Add(SectionSpacer());
            root.Children.Add(SectionLabel(UiText("theme")));
            ComboBox theme = ModernCombo(ThemeChoices().Select(t => t.Name).ToArray());
            int themeIndex = ThemeChoices().FindIndex(t => String.Equals(t.Key, _themeKey, StringComparison.OrdinalIgnoreCase));
            theme.SelectedIndex = themeIndex < 0 ? 0 : themeIndex;
            root.Children.Add(theme);

            root.Children.Add(SectionSpacer());
            root.Children.Add(SectionLabel(UiText("featureModules")));
            CheckBox showSoftware = ModernCheck(UiText("showSoftware"));
            showSoftware.IsChecked = _showSoftwareUsage;
            CheckBox showEnvironment = ModernCheck(UiText("showEnvironment"));
            showEnvironment.IsChecked = _showEnvironmentUsage;
            CheckBox pieAnimation = ModernCheck(UiText("pieAnimation"));
            pieAnimation.IsChecked = _enablePieAnimation;
            CheckBox allDrives = ModernCheck(UiText("defaultAllDrives"));
            allDrives.IsChecked = _allDrivesCheck.IsChecked == true;
            root.Children.Add(showSoftware);
            root.Children.Add(showEnvironment);
            root.Children.Add(pieAnimation);
            root.Children.Add(allDrives);

            DockPanel footer = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 22, 0, 0) };
            Button cancelButton = SmallButton(UiText("cancel"));
            Button applyButton = ModernButton(UiText("apply"), true);
            applyButton.Height = 32;
            applyButton.MinWidth = 82;
            cancelButton.Click += delegate { dialog.Close(); };
            applyButton.Click += delegate
            {
                _languageCode = language.SelectedIndex == 2 ? "en-US" : (language.SelectedIndex == 1 ? "zh-TW" : "zh-CN");
                ApplyLanguageChoice();
                List<ThemeChoice> choices = ThemeChoices();
                if (theme.SelectedIndex >= 0 && theme.SelectedIndex < choices.Count) ApplyTheme(choices[theme.SelectedIndex]);
                _showSoftwareUsage = showSoftware.IsChecked == true;
                _showEnvironmentUsage = showEnvironment.IsChecked == true;
                _enablePieAnimation = pieAnimation.IsChecked == true;
                _defaultAllDrives = allDrives.IsChecked == true;
                _allDrivesCheck.IsChecked = _defaultAllDrives;
                SaveUiSettings();
                ApplyFeatureVisibility();
                RenderSoftware();
                RenderEnvironments();
                RenderPie();
                SetStatus(LanguageStatus());
                dialog.Close();
            };
            footer.Children.Add(cancelButton);
            footer.Children.Add(applyButton);
            root.Children.Add(footer);

            dialog.ShowDialog();
        }

        private ComboBox ModernCombo(string[] values)
        {
            ComboBox combo = new ComboBox
            {
                Height = 34,
                FontSize = 13,
                Background = Brushes.White,
                BorderBrush = _lineBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 0, 2)
            };
            foreach (string value in values) combo.Items.Add(value);
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
            return combo;
        }

        private FrameworkElement SectionSpacer()
        {
            return new Border { Height = 18, Background = Brushes.Transparent };
        }

        private void ShowSizeDifferenceHelp()
        {
            MessageBox.Show(
                UiText("sizeHelpBody"),
                UiText("sizeHelpTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private string LanguageStatus()
        {
            if (_languageCode == "en-US") return "Settings applied. Language: English.";
            if (_languageCode == "zh-TW") return "設定已套用。語言：繁體中文。";
            return "设置已应用。语言：简体中文。";
        }

        private void LoadUiSettings()
        {
            string path = SettingsFilePath();
            if (!File.Exists(path)) return;
            try
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    int index = line.IndexOf('=');
                    if (index <= 0) continue;
                    string key = line.Substring(0, index).Trim();
                    string value = line.Substring(index + 1).Trim();
                    if (String.Equals(key, "Language", StringComparison.OrdinalIgnoreCase)) _languageCode = value;
                    else if (String.Equals(key, "Theme", StringComparison.OrdinalIgnoreCase)) _themeKey = value;
                    else if (String.Equals(key, "ShowSoftware", StringComparison.OrdinalIgnoreCase)) _showSoftwareUsage = String.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                    else if (String.Equals(key, "ShowEnvironment", StringComparison.OrdinalIgnoreCase)) _showEnvironmentUsage = String.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                    else if (String.Equals(key, "PieAnimation", StringComparison.OrdinalIgnoreCase)) _enablePieAnimation = String.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                    else if (String.Equals(key, "DefaultAllDrives", StringComparison.OrdinalIgnoreCase)) _defaultAllDrives = String.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                }
                ThemeChoice theme = ThemeChoices().FirstOrDefault(t => String.Equals(t.Key, _themeKey, StringComparison.OrdinalIgnoreCase));
                ApplyTheme(theme);
            }
            catch
            {
            }
        }

        private void SaveUiSettings()
        {
            try
            {
                string path = SettingsFilePath();
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                File.WriteAllLines(path, new[]
                {
                    "Language=" + _languageCode,
                    "Theme=" + _themeKey,
                    "ShowSoftware=" + (_showSoftwareUsage ? "true" : "false"),
                    "ShowEnvironment=" + (_showEnvironmentUsage ? "true" : "false"),
                    "PieAnimation=" + (_enablePieAnimation ? "true" : "false"),
                    "DefaultAllDrives=" + (_defaultAllDrives ? "true" : "false")
                });
            }
            catch
            {
            }
        }

        private string SettingsFilePath()
        {
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CleanWin", "settings.ini");
        }

        private void ApplyLanguageChoice()
        {
            if (_pageTitleText != null) _pageTitleText.Text = UiText("pageTitle");
            if (_scanRangeLabel != null) _scanRangeLabel.Text = UiText("scanRange");
            if (_fileCountLabel != null) _fileCountLabel.Text = UiText("metricFiles");
            if (_totalSizeLabel != null) _totalSizeLabel.Text = UiText("metricTotal");
            if (_categoryMetricLabel != null) _categoryMetricLabel.Text = UiText("metricCategories");
            if (_pieHeadingText != null) _pieHeadingText.Text = UiText("pieHeading");
            if (_scanButton != null) _scanButton.Content = UiText("scan");
            if (_addRootButton != null) _addRootButton.Content = UiText("add");
            if (_removeRootButton != null) _removeRootButton.Content = UiText("remove");
            if (_defaultRootsButton != null) _defaultRootsButton.Content = UiText("defaults");
            if (_allDrivesCheck != null) _allDrivesCheck.Content = UiText("allDrives");
            if (_extensionOnlyCheck != null) _extensionOnlyCheck.Content = UiText("extensionOnly");
            if (_duplicateCheck != null) _duplicateCheck.Content = UiText("duplicateAnalysis");
            if (_imageQualityCheck != null) _imageQualityCheck.Content = UiText("imageAnalysis");
            if (_hardLinkCheck != null) _hardLinkCheck.Content = UiText("hardLinkAnalysis");
            if (_selectVisibleButton != null) _selectVisibleButton.Content = UiText("selectVisible");
            if (_clearSelectionButton != null) _clearSelectionButton.Content = UiText("clearSelection");
            if (_openButton != null) _openButton.Content = UiText("open");
            if (_revealButton != null) _revealButton.Content = UiText("reveal");
            if (_trashButton != null) _trashButton.Content = UiText("recycle");
            if (_settingsButton != null) _settingsButton.Content = UiText("settings");
            if (_pieBackButton != null) _pieBackButton.Content = UiText("pieBack");
            if (_openPieRootButton != null) _openPieRootButton.Content = UiText("openCurrent");
            if (_categoryTab != null) _categoryTab.Header = UiText("tabCategory");
            if (_cleanupTab != null) _cleanupTab.Header = UiText("tabCleanup");
            if (_pieTab != null) _pieTab.Header = UiText("tabPie");
            if (_directoryTab != null) _directoryTab.Header = UiText("tabDirectories");
            if (_softwareTab != null) _softwareTab.Header = UiText("tabSoftware");
            if (_environmentTab != null) _environmentTab.Header = UiText("tabEnvironment");
            ConfigureCategoryColumns(_categoryList);
            if (_fileGrid != null && _directoryGrid != null && _softwareGrid != null && _environmentGrid != null) ConfigureColumns();
            if (_fileGrid != null) _fileGrid.ContextMenu = BuildFileMenu();
            if (_directoryGrid != null) _directoryGrid.ContextMenu = BuildDirectoryMenu();
            if (_softwareGrid != null) _softwareGrid.ContextMenu = BuildSoftwareMenu();
            if (_environmentGrid != null) _environmentGrid.ContextMenu = BuildEnvironmentMenu();
            RefreshCategoryList();
            UpdateSelectionText();
            UpdateActionButtons();
        }

        private string UiText(string key)
        {
            if (_languageCode == "en-US")
            {
                switch (key)
                {
                    case "pageTitle": return "File Categories";
                    case "scanRange": return "Scan Scope";
                    case "add": return "Add";
                    case "remove": return "Remove";
                    case "defaults": return "Default";
                    case "allDrives": return "Scan all fixed drives";
                    case "extensionOnly": return "Only scan specified extensions";
                    case "duplicateAnalysis": return "Find duplicate files";
                    case "imageAnalysis": return "Analyze similar/low-res images";
                    case "hardLinkAnalysis": return "Detect hard links";
                    case "extensionHint": return "Example: jpg, png, zip, log";
                    case "ready": return "Ready";
                    case "searchHint": return "Search file name, extension or path";
                    case "metricFiles": return "Files";
                    case "metricTotal": return "Total Usage";
                    case "metricCategories": return "Categories";
                    case "pieHeading": return "Directory Space Distribution";
                    case "openCurrent": return "Open Current";
                    case "scan": return "Start Scan";
                    case "processing": return "Working...";
                    case "recycleShortWorking": return "Recycling...";
                    case "selectVisible": return "Select Visible";
                    case "clearSelection": return "Clear";
                    case "open": return "Open";
                    case "reveal": return "Reveal";
                    case "recycle": return "Recycle";
                    case "settings": return "Settings";
                    case "pieBack": return "Back";
                    case "selectedNone": return "No file selected";
                    case "selectedPrefix": return "Selected";
                    case "items": return "items";
                    case "tabCategory": return "Categories";
                    case "tabCleanup": return "Cleanup";
                    case "tabPie": return "Space Pie";
                    case "tabDirectories": return "Directories";
                    case "tabSoftware": return "Software";
                    case "tabEnvironment": return "Environments";
                    case "categoryType": return "Category";
                    case "categoryCount": return "Count";
                    case "categorySize": return "Size";
                    case "allFiles": return "All files";
                    case "colSelect": return "Sel";
                    case "colName": return "Name";
                    case "colSize": return "Size";
                    case "colCategory": return "Category";
                    case "colModified": return "Modified";
                    case "colPath": return "Path";
                    case "colSuggestion": return "Suggestion";
                    case "colDescription": return "Description";
                    case "colDirectory": return "Directory";
                    case "colFiles": return "Files";
                    case "colSensitive": return "Protection";
                    case "colSoftware": return "Software";
                    case "colUsage": return "Usage";
                    case "colVersion": return "Version";
                    case "colPublisher": return "Publisher";
                    case "colSource": return "Source";
                    case "colEnvironment": return "Env/Cache";
                    case "colType": return "Type";
                    case "colAttribute": return "Attribute";
                    case "colAdvice": return "Advice";
                    case "colLocation": return "Location";
                    case "menuReveal": return "Reveal in File Explorer";
                    case "menuOpenFile": return "Open File";
                    case "menuRecycle": return "Move to Windows Recycle Bin";
                    case "menuCopyPath": return "Copy Path";
                    case "menuCopyFolder": return "Copy Folder Path";
                    case "menuOpenExplorer": return "Open in File Explorer";
                    case "menuCopyDirectory": return "Copy Directory Path";
                    case "menuRescanDirectory": return "Rescan This Directory";
                    case "menuOpenInstall": return "Open Install Folder";
                    case "menuCopyInstall": return "Copy Install Folder";
                    case "menuCopySoftware": return "Copy Software Name";
                    case "menuOpenLocation": return "Open Location";
                    case "menuCopyLocation": return "Copy Location";
                    case "menuRescanLocation": return "Rescan This Location";
                    case "chooseScanFolder": return "Choose a folder to scan";
                    case "scanWorking": return "Scanning and classifying...";
                    case "scanDone": return "Scan complete";
                    case "scanFailed": return "Scan failed";
                    case "cacheLoaded": return "Loaded the previous cache. You can search or scan again.";
                    case "showingRows": return "{0} items";
                    case "spaceUsage": return "Space Usage";
                    case "afterScan": return "—";
                    case "pieEmpty": return "No data";
                    case "pieNoChildren": return "No expandable subfolders in this layer.";
                    case "filesUnit": return "files";
                    case "currentDirectoryFiles": return "Files in current folder";
                    case "currentLayerOther": return "Other files in this layer";
                    case "otherDirectories": return "Other directories";
                    case "spaceTotal": return "Total Space";
                    case "openFailed": return "Open failed";
                    case "revealFailed": return "Reveal failed";
                    case "openDirectoryFailed": return "Failed to open directory";
                    case "recycleConfirm": return "Move {0} items to Windows Recycle Bin?\nEstimated usage: {1}";
                    case "recycleWorking": return "Sending to Windows Recycle Bin...";
                    case "recycleDone": return "Recycle operation complete";
                    case "operationFailed": return "Operation failed";
                    case "recycleResult": return "Moved {0} items to Windows Recycle Bin, {1} failed.";
                    case "copiedPath": return "Path copied.";
                    case "copiedDirectory": return "Directory path copied.";
                    case "copiedSoftware": return "Software directory copied.";
                    case "copiedSoftwareName": return "Software name copied.";
                    case "copiedEnvironment": return "Environment location copied.";
                    case "copiedPaths": return "Copied {0} paths.";
                    case "pastedRoots": return "Added {0} scan folders from clipboard.";
                    case "progressCounts": return "Files {0}, directories {1}";
                    case "settingsCenter": return "Settings Center";
                    case "language": return "Language";
                    case "theme": return "Theme";
                    case "featureModules": return "Feature Modules";
                    case "showSoftware": return "Show software usage";
                    case "showEnvironment": return "Show environment usage";
                    case "pieAnimation": return "Enable pie hover animation";
                    case "defaultAllDrives": return "Default to scanning all fixed drives";
                    case "sizeHelp": return "Size Difference";
                    case "sizeHelpTitle": return "Why Sizes Differ";
                    case "sizeHelpBody": return "CleanWin counts readable logical file sizes in the current scan scope.\n\nFile Explorer disk usage can also include cluster allocation, restore points, Recycle Bin, pagefile/hiberfil, protected folders, hard links/reparse points, cloud placeholders and sparse files.\n\nUse CleanWin to find which files or folders take space; use File Explorer to check total disk usage.";
                    case "cancel": return "Cancel";
                    case "apply": return "Apply";
                }
            }
            if (_languageCode == "zh-TW")
            {
                switch (key)
                {
                    case "pageTitle": return "檔案分類";
                    case "scanRange": return "掃描範圍";
                    case "add": return "新增";
                    case "remove": return "移除";
                    case "defaults": return "預設";
                    case "allDrives": return "掃描所有固定磁碟";
                    case "extensionOnly": return "只掃描指定副檔名";
                    case "duplicateAnalysis": return "識別重複檔案";
                    case "imageAnalysis": return "分析相似/低解析圖片";
                    case "hardLinkAnalysis": return "偵測硬連結";
                    case "extensionHint": return "例如：jpg, png, zip, log";
                    case "ready": return "準備就緒";
                    case "searchHint": return "搜尋檔名、副檔名或路徑";
                    case "metricFiles": return "檔案數量";
                    case "metricTotal": return "總占用";
                    case "metricCategories": return "已識別分類";
                    case "pieHeading": return "目錄空間分布";
                    case "openCurrent": return "開啟目前";
                    case "scan": return "開始掃描";
                    case "processing": return "處理中...";
                    case "recycleShortWorking": return "回收中...";
                    case "selectVisible": return "全選目前";
                    case "clearSelection": return "清空選擇";
                    case "open": return "開啟";
                    case "reveal": return "定位";
                    case "recycle": return "系統回收站";
                    case "settings": return "設定";
                    case "pieBack": return "返回上層";
                    case "selectedNone": return "未選擇檔案";
                    case "selectedPrefix": return "已選擇";
                    case "items": return "項";
                    case "tabCategory": return "分類瀏覽";
                    case "tabCleanup": return "清理建議";
                    case "tabPie": return "空間圓餅圖";
                    case "tabDirectories": return "目錄排行";
                    case "tabSoftware": return "軟體占用";
                    case "tabEnvironment": return "環境占用";
                    case "categoryType": return "分類";
                    case "categoryCount": return "數量";
                    case "categorySize": return "大小";
                    case "allFiles": return "全部檔案";
                    case "colSelect": return "選";
                    case "colName": return "名稱";
                    case "colSize": return "大小";
                    case "colCategory": return "分類";
                    case "colModified": return "修改時間";
                    case "colPath": return "路徑";
                    case "colSuggestion": return "建議";
                    case "colDescription": return "說明";
                    case "colDirectory": return "目錄";
                    case "colFiles": return "檔案數";
                    case "colSensitive": return "保護狀態";
                    case "colSoftware": return "軟體";
                    case "colUsage": return "占用";
                    case "colVersion": return "版本";
                    case "colPublisher": return "發布者";
                    case "colSource": return "來源";
                    case "colEnvironment": return "環境/快取";
                    case "colType": return "類型";
                    case "colAttribute": return "屬性";
                    case "colAdvice": return "建議";
                    case "colLocation": return "位置";
                    case "menuReveal": return "在檔案總管中定位";
                    case "menuOpenFile": return "開啟檔案";
                    case "menuRecycle": return "移入 Windows 回收站";
                    case "menuCopyPath": return "複製路徑";
                    case "menuCopyFolder": return "複製所在資料夾路徑";
                    case "menuOpenExplorer": return "用檔案總管開啟";
                    case "menuCopyDirectory": return "複製目錄路徑";
                    case "menuRescanDirectory": return "按此目錄重新掃描";
                    case "menuOpenInstall": return "開啟安裝目錄";
                    case "menuCopyInstall": return "複製安裝目錄";
                    case "menuCopySoftware": return "複製軟體名稱";
                    case "menuOpenLocation": return "開啟位置";
                    case "menuCopyLocation": return "複製位置";
                    case "menuRescanLocation": return "按此位置重新掃描";
                    case "chooseScanFolder": return "選擇要掃描的目錄";
                    case "scanWorking": return "正在掃描並分類...";
                    case "scanDone": return "掃描完成";
                    case "scanFailed": return "掃描失敗";
                    case "cacheLoaded": return "已載入上次分類快取，可直接搜尋或重新掃描。";
                    case "showingRows": return "{0} 項";
                    case "spaceUsage": return "空間占用";
                    case "afterScan": return "—";
                    case "pieEmpty": return "無資料";
                    case "pieNoChildren": return "目前層沒有可展開的子目錄。";
                    case "filesUnit": return "個檔案";
                    case "currentDirectoryFiles": return "目前目錄檔案";
                    case "currentLayerOther": return "目前層其他檔案";
                    case "otherDirectories": return "其他目錄";
                    case "spaceTotal": return "空間總量";
                    case "openFailed": return "開啟失敗";
                    case "revealFailed": return "定位失敗";
                    case "openDirectoryFailed": return "開啟目錄失敗";
                    case "recycleConfirm": return "將 {0} 個項目移入 Windows 回收站？\n預估占用：{1}";
                    case "recycleWorking": return "正在移入 Windows 回收站...";
                    case "recycleDone": return "回收站操作完成";
                    case "operationFailed": return "操作失敗";
                    case "recycleResult": return "已移入 Windows 回收站 {0} 個，失敗 {1} 個。";
                    case "copiedPath": return "已複製路徑。";
                    case "copiedDirectory": return "已複製目錄路徑。";
                    case "copiedSoftware": return "已複製軟體目錄。";
                    case "copiedSoftwareName": return "已複製軟體名稱。";
                    case "copiedEnvironment": return "已複製環境位置。";
                    case "copiedPaths": return "已複製 {0} 個路徑。";
                    case "pastedRoots": return "已從剪貼簿加入 {0} 個掃描目錄。";
                    case "progressCounts": return "檔案 {0}，目錄 {1}";
                    case "settingsCenter": return "設定中心";
                    case "language": return "語言";
                    case "theme": return "主題色彩";
                    case "featureModules": return "功能模組";
                    case "showSoftware": return "顯示軟體占用";
                    case "showEnvironment": return "顯示環境占用";
                    case "pieAnimation": return "啟用圓餅圖懸停動畫";
                    case "defaultAllDrives": return "預設掃描所有固定磁碟";
                    case "sizeHelp": return "大小差異說明";
                    case "sizeHelpTitle": return "為什麼大小不同";
                    case "sizeHelpBody": return "CleanWin 統計的是目前掃描範圍內、程式有權限讀取到的檔案邏輯大小。\n\nWindows 檔案總管裡的磁碟已用空間還會包含：叢集占用差異、系統還原點、回收站、pagefile/hiberfil、權限受保護目錄、硬連結/重解析點、雲端占位檔、稀疏檔案等。\n\n所以 CleanWin 更適合回答「哪些檔案/目錄占空間」，檔案總管更適合回答「整塊磁碟實際已用多少」。";
                    case "cancel": return "取消";
                    case "apply": return "套用";
                }
            }
            switch (key)
            {
                case "pageTitle": return "文件分类";
                case "scanRange": return "扫描范围";
                case "add": return "添加";
                case "remove": return "移除";
                case "defaults": return "默认";
                case "allDrives": return "扫描所有固定磁盘";
                case "extensionOnly": return "只扫描指定扩展名";
                case "duplicateAnalysis": return "识别重复文件";
                case "imageAnalysis": return "分析相似/低分辨率图片";
                case "hardLinkAnalysis": return "检测硬链接";
                case "extensionHint": return "例如：jpg, png, zip, log";
                case "ready": return "准备就绪";
                case "searchHint": return "搜索文件名、扩展名或路径";
                case "metricFiles": return "文件数量";
                case "metricTotal": return "总占用";
                case "metricCategories": return "已识别分类";
                case "pieHeading": return "目录空间分布";
                case "openCurrent": return "打开当前";
                case "scan": return "开始扫描";
                case "processing": return "处理中...";
                case "recycleShortWorking": return "回收中...";
                case "selectVisible": return "全选当前";
                case "clearSelection": return "清空选择";
                case "open": return "打开";
                case "reveal": return "定位";
                case "recycle": return "系统回收站";
                case "settings": return "设置";
                case "pieBack": return "返回上层";
                case "selectedNone": return "未选择文件";
                case "selectedPrefix": return "已选择";
                case "items": return "项";
                case "tabCategory": return "分类浏览";
                case "tabCleanup": return "清理建议";
                case "tabPie": return "空间饼图";
                case "tabDirectories": return "目录排行";
                case "tabSoftware": return "软件占用";
                case "tabEnvironment": return "环境占用";
                case "categoryType": return "分类";
                case "categoryCount": return "数量";
                case "categorySize": return "大小";
                case "allFiles": return "全部文件";
                case "colSelect": return "选";
                case "colName": return "名称";
                case "colSize": return "大小";
                case "colCategory": return "分类";
                case "colModified": return "修改时间";
                case "colPath": return "路径";
                case "colSuggestion": return "建议";
                case "colDescription": return "说明";
                case "colDirectory": return "目录";
                case "colFiles": return "文件数";
                case "colSensitive": return "保护状态";
                case "colSoftware": return "软件";
                case "colUsage": return "占用";
                case "colVersion": return "版本";
                case "colPublisher": return "发布者";
                case "colSource": return "来源";
                case "colEnvironment": return "环境/缓存";
                case "colType": return "类型";
                case "colAttribute": return "属性";
                case "colAdvice": return "建议";
                case "colLocation": return "位置";
                case "menuReveal": return "在资源管理器中定位";
                case "menuOpenFile": return "打开文件";
                case "menuRecycle": return "移入 Windows 回收站";
                case "menuCopyPath": return "复制路径";
                case "menuCopyFolder": return "复制所在文件夹路径";
                case "menuOpenExplorer": return "用资源管理器打开";
                case "menuCopyDirectory": return "复制目录路径";
                case "menuRescanDirectory": return "按此目录重新扫描";
                case "menuOpenInstall": return "打开安装目录";
                case "menuCopyInstall": return "复制安装目录";
                case "menuCopySoftware": return "复制软件名";
                case "menuOpenLocation": return "打开位置";
                case "menuCopyLocation": return "复制位置";
                case "menuRescanLocation": return "按此位置重新扫描";
                case "chooseScanFolder": return "选择要扫描的目录";
                case "scanWorking": return "正在扫描并分类...";
                case "scanDone": return "扫描完成";
                case "scanFailed": return "扫描失败";
                case "cacheLoaded": return "已载入上次分类缓存，可直接搜索或重新扫描。";
                case "showingRows": return "{0} 项";
                case "spaceUsage": return "空间占用";
                case "afterScan": return "—";
                case "pieEmpty": return "暂无数据";
                case "pieNoChildren": return "当前层没有可展开的子目录。";
                case "filesUnit": return "个文件";
                case "currentDirectoryFiles": return "当前目录文件";
                case "currentLayerOther": return "当前层其他文件";
                case "otherDirectories": return "其他目录";
                case "spaceTotal": return "空间总量";
                case "openFailed": return "打开失败";
                case "revealFailed": return "定位失败";
                case "openDirectoryFailed": return "打开目录失败";
                case "recycleConfirm": return "将把 {0} 个项目移入 Windows 回收站。\n预计占用：{1}";
                case "recycleWorking": return "正在移入 Windows 回收站...";
                case "recycleDone": return "系统回收站操作完成";
                case "operationFailed": return "操作失败";
                case "recycleResult": return "已移入 Windows 回收站 {0} 个，失败 {1} 个。";
                case "copiedPath": return "已复制路径。";
                case "copiedDirectory": return "已复制目录路径。";
                case "copiedSoftware": return "已复制软件目录。";
                case "copiedSoftwareName": return "已复制软件名。";
                case "copiedEnvironment": return "已复制环境位置。";
                case "copiedPaths": return "已复制 {0} 个路径。";
                case "pastedRoots": return "已从剪贴板添加 {0} 个扫描目录。";
                case "progressCounts": return "文件 {0}，目录 {1}";
                case "settingsCenter": return "设置中心";
                case "language": return "语言";
                case "theme": return "主题色彩";
                case "featureModules": return "功能模块";
                case "showSoftware": return "显示软件占用";
                case "showEnvironment": return "显示环境占用";
                case "pieAnimation": return "启用饼图悬停动画";
                case "defaultAllDrives": return "默认扫描所有固定磁盘";
                case "sizeHelp": return "大小差异说明";
                case "sizeHelpTitle": return "为什么大小不同";
                case "sizeHelpBody": return "CleanWin 统计的是当前扫描范围内、程序有权限读取到的文件逻辑大小。\n\nWindows 资源管理器里的磁盘已用空间还会包含：簇占用差异、系统还原点、回收站、pagefile/hiberfil、权限受保护目录、硬链接/重解析点、云盘占位文件、稀疏文件等。\n\n所以 CleanWin 更适合回答“哪些文件/目录占空间”，资源管理器更适合回答“整块磁盘实际已用多少”。";
                case "cancel": return "取消";
                case "apply": return "应用";
            }
            return key;
        }

        private void ApplyFeatureVisibility()
        {
            if (_softwareTab != null) _softwareTab.Visibility = _showSoftwareUsage ? Visibility.Visible : Visibility.Collapsed;
            if (_environmentTab != null) _environmentTab.Visibility = _showEnvironmentUsage ? Visibility.Visible : Visibility.Collapsed;
            if (_tabs != null)
            {
                TabItem selected = _tabs.SelectedItem as TabItem;
                if (selected != null && selected.Visibility != Visibility.Visible && _tabs.Items.Count > 0)
                {
                    _tabs.SelectedIndex = 0;
                }
            }
        }

        private List<ThemeChoice> ThemeChoices()
        {
            return new List<ThemeChoice>
            {
                new ThemeChoice { Key = "Teal", Name = "松石绿", Accent = "#0F766E", AccentHover = "#0B615B", Soft = "#EEF4F3", SoftHover = "#E3ECEA", Page = "#F5F7FA" },
                new ThemeChoice { Key = "Blue", Name = "清澈蓝", Accent = "#2563EB", AccentHover = "#1D4ED8", Soft = "#EEF4FF", SoftHover = "#DBEAFE", Page = "#F7F9FD" },
                new ThemeChoice { Key = "Rose", Name = "玫瑰红", Accent = "#E11D48", AccentHover = "#BE123C", Soft = "#FFF1F3", SoftHover = "#FFE4E8", Page = "#FDF7F8" },
                new ThemeChoice { Key = "Amber", Name = "琥珀黄", Accent = "#C97706", AccentHover = "#A16207", Soft = "#FFF7E6", SoftHover = "#FEF0C7", Page = "#FAF8F3" },
                new ThemeChoice { Key = "Slate", Name = "石墨灰", Accent = "#475569", AccentHover = "#334155", Soft = "#F1F5F9", SoftHover = "#E2E8F0", Page = "#F7F8FA" }
            };
        }

        private void ApplyTheme(ThemeChoice theme)
        {
            if (theme == null) return;
            _themeKey = theme.Key;
            _accentBrush = BrushFrom(theme.Accent);
            _accentHoverBrush = BrushFrom(theme.AccentHover);
            _softBrush = BrushFrom(theme.Soft);
            _softHoverBrush = BrushFrom(theme.SoftHover);
            _pageBrush = BrushFrom(theme.Page);
            Background = _pageBrush;
            if (_tabs != null)
            {
                _tabs.Background = _pageBrush;
                _tabs.ItemContainerStyle = ModernTabStyle();
            }
            foreach (Button button in _styledButtons.ToList())
            {
                bool primary = String.Equals(Convert.ToString(button.Tag), "primary", StringComparison.OrdinalIgnoreCase);
                ApplyButtonChrome(button, primary);
            }
            if (_selectionBadge != null) _selectionBadge.Background = _accentBrush;
            ApplyGridChrome(_fileGrid);
            ApplyGridChrome(_suggestionGrid);
            ApplyGridChrome(_cleanupFileGrid);
            ApplyGridChrome(_directoryGrid);
            ApplyGridChrome(_softwareGrid);
            ApplyGridChrome(_environmentGrid);
            ApplyGridChrome(_categoryList);
        }

        private string SafeDirectoryName(string path)
        {
            try
            {
                string name = new DirectoryInfo(path).Name;
                return String.IsNullOrWhiteSpace(name) ? path : name;
            }
            catch
            {
                return path;
            }
        }

        private TextBlock AddMetric(Panel parent, string label, string value, out TextBlock labelText)
        {
            Border border = PanelBorder(_surfaceBrush, 8, new Thickness(1));
            border.Margin = new Thickness(0, 0, 14, 0);
            border.Padding = new Thickness(20, 16, 20, 16);
            StackPanel stack = new StackPanel();
            labelText = new TextBlock { Text = label, Foreground = _mutedBrush, FontSize = 12.5 };
            stack.Children.Add(labelText);
            TextBlock number = new TextBlock
            {
                Text = value,
                FontSize = 25,
                FontWeight = FontWeights.SemiBold,
                Foreground = _textBrush,
                Margin = new Thickness(0, 4, 0, 0)
            };
            stack.Children.Add(number);
            border.Child = stack;
            parent.Children.Add(border);
            return number;
        }

        private TextBox ModernTextBox(string tooltip)
        {
            return new TextBox
            {
                Height = 38,
                Padding = new Thickness(12, 8, 12, 8),
                BorderBrush = _lineBrush,
                BorderThickness = new Thickness(1),
                Background = Brushes.White,
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = tooltip
            };
        }

        private Button ModernButton(string text, bool primary)
        {
            Button button = new Button
            {
                Content = text,
                Padding = new Thickness(14, 8, 14, 8),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal
            };
            button.Tag = primary ? "primary" : "secondary";
            _styledButtons.Add(button);
            ApplyButtonChrome(button, primary);
            return button;
        }

        private void ApplyButtonChrome(Button button, bool primary)
        {
            if (button == null) return;
            button.Background = primary ? _accentBrush : _softBrush;
            button.Foreground = primary ? Brushes.White : _textBrush;
            button.BorderThickness = new Thickness(0);
            button.Template = ButtonTemplate(primary ? _accentBrush : _softBrush, primary ? _accentHoverBrush : _softHoverBrush);
        }

        private Button SmallButton(string text)
        {
            Button button = ModernButton(text, false);
            button.Height = 30;
            button.MinWidth = 62;
            button.Margin = new Thickness(0, 0, 8, 0);
            button.FontSize = 12;
            return button;
        }

        private CheckBox ModernCheck(string text)
        {
            return new CheckBox
            {
                Content = text,
                Height = 28,
                Foreground = _textBrush,
                FontSize = 12.5,
                Margin = new Thickness(0, 0, 0, 3)
            };
        }

        private TextBlock SectionLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = _mutedBrush,
                Margin = new Thickness(0, 0, 0, 8)
            };
        }

        private Border PanelBorder(Brush background, double radius, Thickness borderThickness)
        {
            return new Border
            {
                Background = background,
                CornerRadius = new CornerRadius(radius),
                BorderBrush = _lineBrush,
                BorderThickness = borderThickness
            };
        }

        private GridSplitter VerticalSplitter()
        {
            return new GridSplitter
            {
                Width = 8,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = Brushes.Transparent,
                ShowsPreview = true,
                ResizeBehavior = GridResizeBehavior.PreviousAndNext
            };
        }

        private Style ModernTabStyle()
        {
            Style style = new Style(typeof(TabItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, _mutedBrush));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 13.0));
            style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            style.Setters.Add(new Setter(Control.MarginProperty, new Thickness(0, 0, 4, 0)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 7, 12, 7)));

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "Chrome";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8, 8, 0, 0));
            border.SetValue(Border.BackgroundProperty, _softBrush);
            border.SetValue(Border.BorderBrushProperty, _lineBrush);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1, 1, 1, 0));
            border.SetValue(Border.PaddingProperty, new Thickness(12, 7, 12, 7));

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);

            ControlTemplate template = new ControlTemplate(typeof(TabItem));
            template.VisualTree = border;
            Trigger selected = new Trigger { Property = TabItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.ForegroundProperty, _textBrush));
            selected.Setters.Add(new Setter(Border.BackgroundProperty, _surfaceBrush, "Chrome"));
            Trigger hover = new Trigger { Property = TabItem.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, _softHoverBrush, "Chrome"));
            template.Triggers.Add(hover);
            template.Triggers.Add(selected);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private ControlTemplate ButtonTemplate(Brush normal, Brush hover)
        {
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);

            ControlTemplate template = new ControlTemplate(typeof(Button));
            template.VisualTree = border;
            Trigger trigger = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
            trigger.Setters.Add(new Setter(Button.BackgroundProperty, hover));
            template.Triggers.Add(trigger);
            Trigger disabled = new Trigger { Property = Button.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(Button.OpacityProperty, 0.55));
            template.Triggers.Add(disabled);
            return template;
        }

        private static Brush BrushFrom(string hex)
        {
            return (Brush)new BrushConverter().ConvertFromString(hex);
        }
    }

    public sealed class DeleteOperationResult
    {
        public DeleteResult DeleteResult { get; set; }
        public ScanReport Report { get; set; }
    }

    public sealed class PieSlice
    {
        public string Name { get; set; }
        public string Path { get; set; }
        public long SizeBytes { get; set; }
        public int FileCount { get; set; }
    }

    public sealed class ThemeChoice
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string Accent { get; set; }
        public string AccentHover { get; set; }
        public string Soft { get; set; }
        public string SoftHover { get; set; }
        public string Page { get; set; }
    }

    public sealed class CategoryRow
    {
        public string Title { get; set; }
        public int Count { get; set; }
        public string Size { get; set; }
        public FileCategory? Category { get; set; }
        public string CountText
        {
            get { return Count.ToString("N0"); }
        }
    }

    public sealed class SuggestionRow
    {
        public CleanupSuggestion Suggestion { get; private set; }
        public string Title { get; private set; }
        public string Count { get; private set; }
        public string Size { get; private set; }
        public string Description { get; private set; }

        public SuggestionRow(CleanupSuggestion suggestion)
        {
            Suggestion = suggestion;
            Title = suggestion.Title;
            Count = suggestion.FileCount.ToString("N0");
            Size = suggestion.SizeBytes.FormatBytes();
            Description = suggestion.ActionFiles.Count == 0
                ? suggestion.Description + "（仅查看）"
                : suggestion.Description;
        }
    }

    public sealed class FileRow : INotifyPropertyChanged
    {
        private bool _selected;
        public event PropertyChangedEventHandler PropertyChanged;

        public bool Selected
        {
            get { return _selected; }
            set
            {
                if (_selected == value) return;
                _selected = value;
                OnPropertyChanged("Selected");
            }
        }
        public ScannedFile File { get; private set; }
        public string Name { get; private set; }
        public string Size { get; private set; }
        public string Category { get; private set; }
        public string Modified { get; private set; }
        public string Path { get; private set; }

        public FileRow(ScannedFile file)
        {
            File = file;
            Name = file.Name;
            Size = file.SizeBytes.FormatBytes();
            Category = FileCategoryInfo.Title(file.Category);
            Modified = file.ModifiedAt.FormatDateTime();
            Path = file.Path;
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public sealed class DirectoryRow
    {
        public DirectoryStat Stat { get; private set; }
        public string Path { get; private set; }
        public string Size { get; private set; }
        public string Count { get; private set; }
        public string Sensitive { get; private set; }

        public DirectoryRow(DirectoryStat stat)
        {
            Stat = stat;
            Path = stat.Path;
            Size = stat.SizeBytes.FormatBytes();
            Count = stat.FileCount.ToString("N0");
            Sensitive = stat.IsSensitive ? "受保护" : "普通";
        }
    }

    public sealed class SoftwareRow
    {
        public InstalledSoftwareInfo Software { get; private set; }
        public string Name { get; private set; }
        public string Size { get; private set; }
        public string Count { get; private set; }
        public string Version { get; private set; }
        public string Publisher { get; private set; }
        public string InstallLocation { get; private set; }
        public string Source { get; private set; }

        public SoftwareRow(InstalledSoftwareInfo software)
        {
            Software = software;
            Name = software.Name;
            Size = software.SizeBytes > 0 ? software.SizeBytes.FormatBytes() + (software.SizeEstimated ? " 估算" : "") : "未知";
            Count = software.FileCount > 0 ? software.FileCount.ToString("N0") : "-";
            Version = software.Version;
            Publisher = software.Publisher;
            InstallLocation = software.InstallLocation;
            Source = software.Source;
        }
    }

    public sealed class EnvironmentRow
    {
        public EnvironmentUsageInfo Environment { get; private set; }
        public string Name { get; private set; }
        public string Kind { get; private set; }
        public string Size { get; private set; }
        public string Count { get; private set; }
        public string CacheLabel { get; private set; }
        public string Advice { get; private set; }
        public string Path { get; private set; }

        public EnvironmentRow(EnvironmentUsageInfo environment)
        {
            Environment = environment;
            Name = environment.Name;
            Kind = environment.Kind;
            Size = environment.SizeBytes > 0 ? environment.SizeBytes.FormatBytes() : "未扫描";
            Count = environment.FileCount > 0 ? environment.FileCount.ToString("N0") : "-";
            CacheLabel = environment.IsCache ? "缓存" : "环境";
            Advice = AdviceFor(environment);
            Path = environment.Path;
        }

        private static string AdviceFor(EnvironmentUsageInfo environment)
        {
            string kind = (environment.Kind ?? "").ToLowerInvariant();
            if (kind.Contains("pip cache") || kind.Contains("npm cache") || kind.Contains("gradle cache") ||
                kind.Contains("conda package cache") || kind.Contains("maven") || kind.Contains("cargo"))
            {
                return "可清理：会自动重建";
            }
            if (kind.Contains("node.js dependencies"))
            {
                return "可重建：确认项目后删除";
            }
            if (kind.Contains("conda environment") || kind.Contains("python virtual environment"))
            {
                return "谨慎：不用的环境可整套删除";
            }
            if (kind.Contains("android sdk") || kind.Contains("docker"))
            {
                return "谨慎：会影响开发工具";
            }
            if (environment.IsCache)
            {
                return "可清理：先关闭相关程序";
            }
            return "先确认用途";
        }
    }
}
