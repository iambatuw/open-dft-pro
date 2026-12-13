using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace OpenDFT
{
    public sealed class MainWindow : Window
    {
        private readonly DeviceService _service = new DeviceService();
        private readonly DispatcherTimer _autoTimer;
        private bool _isScanning = false;
        private bool _isBusy = false;
        private bool _dryRun = false;
        private bool _logHasOperations = false;

        // Navigation state
        private BrandTab _activeBrand = BrandTab.Xiaomi;
        private string _activeSubTab = "Xiaomi Special";
        private string _activeNestedTab = "Diagnostics";

        // Device state
        private List<AdbDevice> _adbDevices = new List<AdbDevice>();
        private List<FastbootDevice> _fastbootDevices = new List<FastbootDevice>();
        private List<ComPortInfo> _comPorts = new List<ComPortInfo>();

        // Left Panel Controls
        private ComboBox _adbCombo;
        private ComboBox _portCombo;
        private Button _scanAdbBtn;
        private Button _scanPortBtn;
        private Button _stopBtn;
        private CheckBox _autoCheck;
        private RichTextBox _logBox;
        private ProgressBar _progressBar;
        private CheckBox _dryRunCheck;

        // Right Panel Controls
        private readonly Dictionary<BrandTab, Border> _brandTabBorders = new Dictionary<BrandTab, Border>();
        private WrapPanel _subTabStrip;
        private Border _rightWorkspace;

        // Interactive inner controls
        private ComboBox _modelCombo;
        private TextBox _modelSearchBox;
        private TextBlock _modelSpecText;
        private ComboBox _rebootTargetCombo;
        private Border _xiaomiMtpBanner;
        private TextBox _propFilterBox;
        private ListBox _propResultsList;
        private TextBox _flashPartBox;
        private TextBox _flashFileBox;
        private ComboBox _erasePartCombo;
        private TextBox _sideloadZipBox;
        private ListBox _pkgListBox;
        private CheckBox _pkgSystemCheck;
        private TextBox _pkgFilterBox;
        private ListView _partListView;
        private List<PackageInfo> _cachedPackages = new List<PackageInfo>();
        private readonly Dictionary<string, RadioButton> _radioOps = new Dictionary<string, RadioButton>();

        // DFT Pro Exact Color Palette
        private const string ColTopBar = "#5A5E63";
        private const string ColTabInactive = "#646A6F";
        private const string ColBluePrimary = "#1575B8";
        private const string ColBlueAccent = "#1A75BB";
        private const string ColOrangeLogo = "#E67E22";
        private const string ColLogBg = "#F0F0F0";
        private const string ColBorder = "#CCCCCC";
        private const string ColBorderDark = "#B5B5B5";

        public MainWindow()
        {
            Title = "OpenDFT v3.0";
            Width = 1160;
            Height = 670;
            MinWidth = 980;
            MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = B("#FFFFFF");
            Foreground = B("#222222");
            FontFamily = new FontFamily("Segoe UI");

            _autoTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
            _autoTimer.Tick += async (s, e) =>
            {
                if (_autoCheck != null && _autoCheck.IsChecked == true && !_isScanning && !_isBusy)
                {
                    await RefreshAllConnectionsAsync(quiet: true);
                }
            };

            BuildLayout();
            Loaded += async (s, e) =>
            {
                ShowDialDiagReference();
                var tools = await Task.Run(() => _service.GetToolsStatus());
                AppendStartupStatus(tools.AdbFound ? "#1B8A5A" : "#D32F2F",
                    tools.AdbFound
                        ? "ADB Ready: " + tools.AdbVersion
                        : "ADB NOT FOUND: Place adb.exe in Android SDK platform-tools.");
                await RefreshAllConnectionsAsync(quiet: true);
                _autoTimer.Start();
            };
        }

        private static Color C(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        private static SolidColorBrush B(string hex)
        {
            var b = new SolidColorBrush(C(hex));
            b.Freeze();
            return b;
        }

        private void BuildLayout()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Full-width dark slate top utility bar (#5A5E63)
            var topBar = BuildTopUtilityBar();
            Grid.SetRow(topBar, 0);
            root.Children.Add(topBar);

            // 2-Column Split Body (Left ~38% Log/Connect | Right ~62% Brand Tabs/Workspace)
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.39, GridUnitType.Star), MinWidth = 400 });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.61, GridUnitType.Star) });

            var leftPanel = BuildLeftPanel();
            Grid.SetColumn(leftPanel, 0);
            body.Children.Add(leftPanel);

            var rightPanel = BuildRightPanel();
            Grid.SetColumn(rightPanel, 1);
            body.Children.Add(rightPanel);

            Grid.SetRow(body, 1);
            root.Children.Add(body);

            Content = root;
        }

        private Border BuildTopUtilityBar()
        {
            var bar = new Border { Background = B(ColTopBar), Padding = new Thickness(6, 0, 10, 0) };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left utility links
            var leftStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            leftStack.Children.Add(CreateTopUtilButton("Screenshot", async () => await CaptureScreenshotAsync()));
            leftStack.Children.Add(CreateTopUtilButton("Install Drivers", () => OpenDriverDiagnostics()));
            leftStack.Children.Add(CreateTopUtilButton("Diagnostics", async () => await ReadFullInfoAdbAsync()));
            leftStack.Children.Add(CreateTopUtilButton("Changelog", () => ShowChangelog()));
            leftStack.Children.Add(CreateTopUtilButton("DIAG Codes", () => ShowDialDiagReference()));
            leftStack.Children.Add(CreateTopUtilButton("Apk Manager", () =>
            {
                _activeBrand = BrandTab.Xiaomi;
                _activeSubTab = "Xiaomi Special";
                _activeNestedTab = "Apk Manager";
                UpdateBrandTabStyles();
                RebuildSubTabs();
                RenderRightWorkspace();
            }));
            Grid.SetColumn(leftStack, 0);
            grid.Children.Add(leftStack);

            // Center title in DFT Pro orange (#E67E22)
            var titlePanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            titlePanel.Children.Add(new TextBlock
            {
                Text = "OpenDFT",
                Foreground = B(ColOrangeLogo),
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold
            });
            titlePanel.Children.Add(new TextBlock
            {
                Text = "  PRO-UI",
                Foreground = B("#CBD5E1"),
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(titlePanel, 1);
            grid.Children.Add(titlePanel);

            // Right utility controls
            var rightStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            _dryRunCheck = new CheckBox
            {
                Content = "Dry-Run (Safe Test)",
                Foreground = Brushes.White,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            _dryRunCheck.Checked += (s, e) => { _dryRun = true; AppendLog(ColBluePrimary, "[MODE] Safe Dry-Run enabled (simulation only)."); };
            _dryRunCheck.Unchecked += (s, e) => { _dryRun = false; AppendLog("#555555", "[MODE] Live execution enabled."); };
            rightStack.Children.Add(_dryRunCheck);
            Grid.SetColumn(rightStack, 2);
            grid.Children.Add(rightStack);

            bar.Child = grid;
            return bar;
        }

        private Button CreateTopUtilButton(string text, Action onClick)
        {
            var btn = new Button
            {
                Content = text,
                Background = Brushes.Transparent,
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 4, 8, 4),
                FontSize = 11.5,
                Cursor = Cursors.Hand
            };
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private Border BuildLeftPanel()
        {
            var outer = new Border
            {
                Background = B("#FFFFFF"),
                BorderBrush = B("#D0D0D0"),
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(8, 6, 8, 6)
            };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Scan ADB row
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Scan PORT row
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Operation Log
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Bottom Progress Bar

            // Row 0: Scan ADB | ComboBox | STOP
            var row0 = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            row0.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
            row0.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row0.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });

            _scanAdbBtn = new Button
            {
                Content = "Scan ADB",
                Height = 24,
                Background = B(ColTopBar),
                Foreground = Brushes.White,
                BorderBrush = B("#474B4F"),
                BorderThickness = new Thickness(1),
                FontSize = 11.5,
                Cursor = Cursors.Hand
            };
            _scanAdbBtn.Click += async (s, e) => await RefreshAllConnectionsAsync(quiet: false);
            Grid.SetColumn(_scanAdbBtn, 0);
            row0.Children.Add(_scanAdbBtn);

            _adbCombo = new ComboBox
            {
                Height = 24,
                Margin = new Thickness(4, 0, 4, 0),
                Background = Brushes.White,
                BorderBrush = B(ColBorderDark),
                FontSize = 11.5
            };
            Grid.SetColumn(_adbCombo, 1);
            row0.Children.Add(_adbCombo);

            var stopContent = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            stopContent.Children.Add(new TextBlock { Text = "✕ ", Foreground = B("#E53935"), FontWeight = FontWeights.Bold, FontSize = 11 });
            stopContent.Children.Add(new TextBlock { Text = "STOP", Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 11 });
            _stopBtn = new Button
            {
                Content = stopContent,
                Height = 24,
                Background = B(ColTopBar),
                BorderBrush = B("#474B4F"),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            _stopBtn.Click += (s, e) =>
            {
                _isBusy = false;
                _progressBar.Value = 0;
                AppendLog("#D32F2F", "Operation halted by user.");
            };
            Grid.SetColumn(_stopBtn, 2);
            row0.Children.Add(_stopBtn);

            Grid.SetRow(row0, 0);
            grid.Children.Add(row0);

            // Row 1: Scan PORT | ComboBox | AUTO checkbox
            var row1 = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
            row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });

            _scanPortBtn = new Button
            {
                Content = "Scan PORT",
                Height = 24,
                Background = B("#F2F2F2"),
                Foreground = B("#444444"),
                BorderBrush = B("#CCCCCC"),
                BorderThickness = new Thickness(1),
                FontSize = 11.5,
                Cursor = Cursors.Hand
            };
            _scanPortBtn.Click += async (s, e) => await RefreshAllConnectionsAsync(quiet: false);
            Grid.SetColumn(_scanPortBtn, 0);
            row1.Children.Add(_scanPortBtn);

            _portCombo = new ComboBox
            {
                Height = 24,
                Margin = new Thickness(4, 0, 4, 0),
                Background = Brushes.White,
                BorderBrush = B(ColBorderDark),
                FontSize = 11.5
            };
            Grid.SetColumn(_portCombo, 1);
            row1.Children.Add(_portCombo);

            _autoCheck = new CheckBox
            {
                Content = "AUTO",
                IsChecked = true,
                Foreground = B("#222222"),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetColumn(_autoCheck, 2);
            row1.Children.Add(_autoCheck);

            Grid.SetRow(row1, 1);
            grid.Children.Add(row1);

            // Row 2: Light Gray Operation Log (#F0F0F0, 1px #BFBFBF border)
            var logBorder = new Border
            {
                Background = B(ColLogBg),
                BorderBrush = B("#BFBFBF"),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 5)
            };
            _logBox = new RichTextBox
            {
                IsReadOnly = true,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = B("#111111"),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(8, 6, 8, 6)
            };
            var ctx = new ContextMenu();
            var mClear = new MenuItem { Header = "Clear Log" };
            mClear.Click += (s, e) => { _logBox.Document.Blocks.Clear(); _logHasOperations = false; };
            var mDiag = new MenuItem { Header = "Show Dial DIAG Codes" };
            mDiag.Click += (s, e) => ShowDialDiagReference();
            var mSave = new MenuItem { Header = "Save Log to .txt..." };
            mSave.Click += (s, e) => SaveLogToFile();
            ctx.Items.Add(mClear);
            ctx.Items.Add(mDiag);
            ctx.Items.Add(mSave);
            _logBox.ContextMenu = ctx;

            logBorder.Child = _logBox;
            Grid.SetRow(logBorder, 2);
            grid.Children.Add(logBorder);

            // Row 3: Slim Progress Bar pinned to bottom of Left Panel
            _progressBar = new ProgressBar
            {
                Height = 14,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Background = B("#E6E6E6"),
                Foreground = B(ColBluePrimary),
                BorderBrush = B("#C0C0C0"),
                BorderThickness = new Thickness(1)
            };
            Grid.SetRow(_progressBar, 3);
            grid.Children.Add(_progressBar);

            outer.Child = grid;
            return outer;
        }

        private Grid BuildRightPanel()
        {
            var grid = new Grid { Background = Brushes.White };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Level 1 Brand Tabs
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Level 2 Mode Sub-Tabs
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Xiaomi MTP hint if active
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Active Workspace

            // Level 1: 10 DFT Pro Brand Tabs
            var level1Bar = new Border
            {
                Background = B(ColTabInactive),
                BorderBrush = B("#DCDCDC"),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            var level1Wrap = new WrapPanel { Orientation = Orientation.Horizontal };
            var brands = new[]
            {
                Tuple.Create(BrandTab.Xiaomi, "Xiaomi"),
                Tuple.Create(BrandTab.Qualcomm, "Qualcomm"),
                Tuple.Create(BrandTab.Huawei, "Huawei"),
                Tuple.Create(BrandTab.OppoRealme, "Oppo/Realme"),
                Tuple.Create(BrandTab.MediaTek, "MediaTek"),
                Tuple.Create(BrandTab.Samsung, "Samsung"),
                Tuple.Create(BrandTab.Vivo, "Vivo"),
                Tuple.Create(BrandTab.Unisoc, "Unisoc"),
                Tuple.Create(BrandTab.Rockchip, "Rockchip"),
                Tuple.Create(BrandTab.GooglePixel, "Google(pixel)")
            };

            foreach (var b in brands)
            {
                var tabEnum = b.Item1;
                var border = new Border
                {
                    Padding = new Thickness(7, 5, 7, 5),
                    BorderThickness = new Thickness(0, 2.5, 1, 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = b.Item2, FontSize = 11 }
                };
                border.MouseLeftButtonDown += (s, e) =>
                {
                    _activeBrand = tabEnum;
                    _activeSubTab = GetSubTabsForBrand(tabEnum)[0];
                    UpdateBrandTabStyles();
                    RebuildSubTabs();
                    RenderRightWorkspace();
                };
                _brandTabBorders[tabEnum] = border;
                level1Wrap.Children.Add(border);
            }
            level1Bar.Child = level1Wrap;
            Grid.SetRow(level1Bar, 0);
            grid.Children.Add(level1Bar);

            // Level 2: Mode Sub-Tab Strip
            var level2Bar = new Border
            {
                Background = B(ColTabInactive),
                BorderBrush = B("#DCDCDC"),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            _subTabStrip = new WrapPanel { Orientation = Orientation.Horizontal };
            level2Bar.Child = _subTabStrip;
            Grid.SetRow(level2Bar, 1);
            grid.Children.Add(level2Bar);

            // Optional Xiaomi MTP/USB ADB Hint Banner
            _xiaomiMtpBanner = new Border
            {
                Visibility = Visibility.Collapsed,
                Background = B("#FFF8E1"),
                BorderBrush = B("#FFB300"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(10, 5, 10, 5),
                Child = new TextBlock
                {
                    Text = "Xiaomi USB (VID_2717 / MTP) detected without ADB: Enable Settings > About Phone > Tap OS/MIUI Version 7x > Developer Options > USB Debugging.",
                    Foreground = B("#78350F"),
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            Grid.SetRow(_xiaomiMtpBanner, 2);
            grid.Children.Add(_xiaomiMtpBanner);

            // Active Right Workspace Host
            _rightWorkspace = new Border
            {
                Background = Brushes.White,
                Padding = new Thickness(8)
            };
            Grid.SetRow(_rightWorkspace, 3);
            grid.Children.Add(_rightWorkspace);

            UpdateBrandTabStyles();
            RebuildSubTabs();
            RenderRightWorkspace();
            return grid;
        }

        private static string[] GetSubTabsForBrand(BrandTab brand)
        {
            switch (brand)
            {
                case BrandTab.Xiaomi:
                    return new[] { "Xiaomi Special", "Adb Services", "MediaTek", "Fastboot", "Mi Assistant", "Make Root / APK" };
                case BrandTab.Qualcomm:
                    return new[] { "Services", "Fastboot / AB", "Ports / 9008", "Partitions" };
                case BrandTab.MediaTek:
                    return new[] { "Services", "Flash / Boot", "Ports / BROM" };
                case BrandTab.Samsung:
                    return new[] { "Adb Services", "App / Debloat", "USB / Download" };
                default:
                    return new[] { "Services", "Adb Services", "Fastboot", "Partitions" };
            }
        }

        private void UpdateBrandTabStyles()
        {
            foreach (var kv in _brandTabBorders)
            {
                bool active = kv.Key == _activeBrand;
                kv.Value.Background = B(active ? "#FFFFFF" : ColTabInactive);
                kv.Value.BorderBrush = active ? B(ColBlueAccent) : B("#52575B");
                kv.Value.BorderThickness = active ? new Thickness(0, 2.5, 1, 0) : new Thickness(0, 2.5, 1, 0);
                var tb = (TextBlock)kv.Value.Child;
                tb.Foreground = B(active ? "#222222" : "#FFFFFF");
                tb.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }

        private void RebuildSubTabs()
        {
            _subTabStrip.Children.Clear();
            foreach (var sub in GetSubTabsForBrand(_activeBrand))
            {
                bool active = sub == _activeSubTab;
                var border = new Border
                {
                    Padding = new Thickness(8, 4, 8, 4),
                    Background = B(active ? "#FFFFFF" : ColTabInactive),
                    BorderBrush = active ? B(ColBlueAccent) : B("#52575B"),
                    BorderThickness = new Thickness(0, 2.5, 1, 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock
                    {
                        Text = sub,
                        FontSize = 11,
                        Foreground = B(active ? "#222222" : "#FFFFFF"),
                        FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal
                    }
                };
                string captured = sub;
                border.MouseLeftButtonDown += (s, e) =>
                {
                    _activeSubTab = captured;
                    RebuildSubTabs();
                    RenderRightWorkspace();
                };
                _subTabStrip.Children.Add(border);
            }
        }

        private void RenderRightWorkspace()
        {
            if (_activeSubTab == "Xiaomi Special" || _activeSubTab == "Make Root / APK")
            {
                RenderXiaomiSpecialWorkspace();
            }
            else if (_activeSubTab == "Fastboot" || _activeSubTab == "Fastboot / AB" || _activeSubTab == "Flash / Boot")
            {
                RenderRadioServiceWorkspace(isFastbootMode: true);
            }
            else if (_activeSubTab == "Mi Assistant")
            {
                RenderMiAssistantWorkspace();
            }
            else if (_activeSubTab == "Partitions")
            {
                RenderPartitionsOnlyWorkspace();
            }
            else
            {
                RenderRadioServiceWorkspace(isFastbootMode: false);
            }
        }

        private void RenderXiaomiSpecialWorkspace()
        {
            var mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Top split (Model/Info Left + Blue Tools Grid Right)
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Bottom Level-3 nested panel

            // Top Split Row (Matching final_step_20.png!)
            var topSplit = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            topSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.45, GridUnitType.Star) });
            topSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            topSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.55, GridUnitType.Star) });

            // Top-Left Card: Legal Note (read-only notice) + Model Selector + Quick Reboot
            var leftCard = new Border
            {
                Background = Brushes.White,
                BorderBrush = B("#D0D0D0"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10)
            };
            var leftStack = new StackPanel();

            var noticeBox = new Border
            {
                Background = B("#FFF8F8"),
                BorderBrush = B("#E5C5C5"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7),
                Margin = new Thickness(0, 0, 0, 8),
                Child = new TextBlock
                {
                    Text = "OpenDFT runs read-only hardware diagnostics, ADB/Fastboot servicing, package management & safe recovery tools. Critical NV/EFS/Preloader erase is locked.",
                    Foreground = B("#B91C1C"),
                    FontSize = 10.5,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            leftStack.Children.Add(noticeBox);

            // Reboot Target Combo + Execute button
            leftStack.Children.Add(new TextBlock { Text = "Mode / Reboot Control", FontSize = 11, Foreground = B("#444444"), Margin = new Thickness(0, 0, 0, 3) });
            _rebootTargetCombo = new ComboBox { Height = 25, Margin = new Thickness(0, 0, 0, 6), FontSize = 11.5 };
            _rebootTargetCombo.Items.Add("Reboot -> Normal System (ADB)");
            _rebootTargetCombo.Items.Add("Reboot -> Recovery / Mi Assistant (ADB)");
            _rebootTargetCombo.Items.Add("Reboot -> Bootloader / Fastboot (ADB)");
            _rebootTargetCombo.Items.Add("Reboot -> Fastbootd Userspace (ADB)");
            _rebootTargetCombo.Items.Add("Reboot -> Qualcomm EDL 9008 (ADB)");
            _rebootTargetCombo.Items.Add("Reboot -> System from Fastboot");
            _rebootTargetCombo.SelectedIndex = 0;
            leftStack.Children.Add(_rebootTargetCombo);

            var execRebootBtn = CreateDftBlueButton("Execute Reboot / Switch Mode", 26);
            execRebootBtn.Click += async (s, e) => await ExecuteSelectedRebootAsync();
            leftStack.Children.Add(execRebootBtn);

            // Model Search + Combo
            leftStack.Children.Add(new TextBlock { Text = "Search & Device Reference", FontSize = 11, Foreground = B("#444444"), Margin = new Thickness(0, 8, 0, 3) });
            var searchGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.45, GridUnitType.Star) });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.55, GridUnitType.Star) });

            _modelSearchBox = new TextBox { Height = 24, FontSize = 11, Padding = new Thickness(4, 2, 4, 2), BorderBrush = B(ColBorderDark), ToolTip = "Search codename e.g. shennong, houji" };
            _modelSearchBox.TextChanged += (s, e) => PopulateModelCombo(_modelSearchBox.Text);
            Grid.SetColumn(_modelSearchBox, 0);
            searchGrid.Children.Add(_modelSearchBox);

            _modelCombo = new ComboBox { Height = 24, FontSize = 11 };
            _modelCombo.SelectionChanged += (s, e) => UpdateModelSpecLabel();
            Grid.SetColumn(_modelCombo, 2);
            searchGrid.Children.Add(_modelCombo);
            leftStack.Children.Add(searchGrid);

            _modelSpecText = new TextBlock { FontSize = 10.5, Foreground = B("#555555"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            leftStack.Children.Add(_modelSpecText);
            PopulateModelCombo("");

            leftCard.Child = leftStack;
            Grid.SetColumn(leftCard, 0);
            topSplit.Children.Add(leftCard);

            // Top-Right Card: Exact DFT Pro GroupBoxes ("Tools" & "Service / Utilities") with 2-col Blue Buttons
            var rightToolsStack = new StackPanel();

            // GroupBox 1: Tools
            var gbTools = CreateDftGroupBox("Tools");
            var g1 = CreateTwoColumnBlueGrid();
            AddGridBtn(g1, 0, 0, "Read Info [adb]", async () => await ReadFullInfoAdbAsync());
            AddGridBtn(g1, 0, 1, "Read Info [Fastboot]", async () => await ReadFullFastbootAsync());
            AddGridBtn(g1, 1, 0, "Screenshot [PNG]", async () => await CaptureScreenshotAsync());
            AddGridBtn(g1, 1, 1, "Logcat Errors [adb]", async () => await ReadLogcatErrorsAsync());
            AddGridBtn(g1, 2, 0, "Check Bootloader / AVB", async () => await ReadBootloaderAndAvbAsync());
            AddGridBtn(g1, 2, 1, "Battery & Charging", async () => await ReadBatteryDetailedAsync());
            gbTools.Content = g1;
            rightToolsStack.Children.Add(gbTools);

            // GroupBox 2: Service & Packages
            var gbService = CreateDftGroupBox("Service & Utilities");
            gbService.Margin = new Thickness(0, 6, 0, 0);
            var g2 = CreateTwoColumnBlueGrid();
            AddGridBtn(g2, 0, 0, "Radio / Baseband Info", async () => await ReadRadioSimAsync());
            AddGridBtn(g2, 0, 1, "DRM / Widevine Info", async () => await ReadDrmInfoAsync());
            AddGridBtn(g2, 1, 0, "Wireless ADB [5555]", async () => await RunGuardedAdbAction("adb_tcpip_5555", "Enable ADB TCP/IP 5555"));
            AddGridBtn(g2, 1, 1, "Install APK [.apk]", async () => await BrowseAndInstallApkAsync());
            AddGridBtn(g2, 2, 0, "Scan Storage [df -h]", async () =>
            {
                _activeNestedTab = "Partition / Slot";
                RenderXiaomiSpecialWorkspace();
                await LoadPartitionsAsync();
            });
            AddGridBtn(g2, 2, 1, "Apk / Debloat Manager", () =>
            {
                _activeNestedTab = "Apk Manager";
                RenderXiaomiSpecialWorkspace();
            });
            gbService.Content = g2;
            rightToolsStack.Children.Add(gbService);

            Grid.SetColumn(rightToolsStack, 2);
            topSplit.Children.Add(rightToolsStack);

            Grid.SetRow(topSplit, 0);
            mainGrid.Children.Add(topSplit);

            // Bottom Level-3 Nested Tabs (#646A6F inactive | #FFFFFF active + blue top)
            var bottomGrid = new Grid();
            bottomGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            bottomGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var nestedStrip = new Border { Background = B(ColTabInactive), BorderBrush = B("#DCDCDC"), BorderThickness = new Thickness(0, 0, 0, 1) };
            var nestedStack = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var nt in new[] { "Diagnostics", "Partition / Slot", "Mi Asistan / Sideload", "Apk Manager" })
            {
                bool active = nt == _activeNestedTab;
                var nb = new Border
                {
                    Padding = new Thickness(12, 5, 12, 5),
                    Background = B(active ? "#FFFFFF" : ColTabInactive),
                    BorderBrush = active ? B(ColBlueAccent) : B("#52575B"),
                    BorderThickness = new Thickness(0, 2.5, 1, 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock
                    {
                        Text = nt,
                        FontSize = 11.5,
                        Foreground = B(active ? "#222222" : "#FFFFFF"),
                        FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal
                    }
                };
                string cap = nt;
                nb.MouseLeftButtonDown += (s, e) => { _activeNestedTab = cap; RenderXiaomiSpecialWorkspace(); };
                nestedStack.Children.Add(nb);
            }
            nestedStrip.Child = nestedStack;
            Grid.SetRow(nestedStrip, 0);
            bottomGrid.Children.Add(nestedStrip);

            var nestedHost = new Border
            {
                BorderBrush = B("#D0D0D0"),
                BorderThickness = new Thickness(1, 0, 1, 1),
                Padding = new Thickness(8),
                Background = Brushes.White
            };

            if (_activeNestedTab == "Diagnostics") nestedHost.Child = BuildNestedDiagnosticsView();
            else if (_activeNestedTab == "Partition / Slot") nestedHost.Child = BuildNestedPartitionsView();
            else if (_activeNestedTab == "Mi Asistan / Sideload") nestedHost.Child = BuildNestedMiAssistantView();
            else nestedHost.Child = BuildNestedApkManagerView();

            Grid.SetRow(nestedHost, 1);
            bottomGrid.Children.Add(nestedHost);

            Grid.SetRow(bottomGrid, 1);
            mainGrid.Children.Add(bottomGrid);

            _rightWorkspace.Child = mainGrid;
        }

        private UIElement BuildNestedDiagnosticsView()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var readPropsBtn = CreateDftBlueButton("Query Live Props (getprop)", 25);
            readPropsBtn.Width = 175;
            readPropsBtn.Click += async (s, e) => await LoadFilteredPropsAsync();
            DockPanel.SetDock(readPropsBtn, Dock.Right);
            top.Children.Add(readPropsBtn);

            _propFilterBox = new TextBox
            {
                Height = 25,
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(6, 3, 6, 3),
                BorderBrush = B(ColBorderDark),
                FontSize = 11.5,
                Text = "miui"
            };
            top.Children.Add(_propFilterBox);
            Grid.SetRow(top, 0);
            grid.Children.Add(top);

            _propResultsList = new ListBox
            {
                Background = B("#FAFAFA"),
                BorderBrush = B("#CCCCCC"),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11
            };
            Grid.SetRow(_propResultsList, 1);
            grid.Children.Add(_propResultsList);
            return grid;
        }

        private UIElement BuildNestedPartitionsView()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var controls = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };

            var row1 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            var scanBtn = CreateDftBlueButton("Scan Partitions (df -h)", 25);
            scanBtn.Width = 160;
            scanBtn.Margin = new Thickness(0, 0, 8, 0);
            scanBtn.Click += async (s, e) => await LoadPartitionsAsync();
            row1.Children.Add(scanBtn);

            var slotA = CreateDftBlueButton("Fastboot Slot A", 25);
            slotA.Width = 115;
            slotA.Margin = new Thickness(0, 0, 6, 0);
            slotA.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_set_active", "Set Active Slot A", targetSlot: "a");
            row1.Children.Add(slotA);

            var slotB = CreateDftBlueButton("Fastboot Slot B", 25);
            slotB.Width = 115;
            slotB.Margin = new Thickness(0, 0, 6, 0);
            slotB.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_set_active", "Set Active Slot B", targetSlot: "b");
            row1.Children.Add(slotB);

            _erasePartCombo = new ComboBox { Width = 100, Height = 25, Margin = new Thickness(6, 0, 6, 0) };
            _erasePartCombo.Items.Add("cache");
            _erasePartCombo.Items.Add("metadata");
            _erasePartCombo.SelectedIndex = 0;
            row1.Children.Add(_erasePartCombo);

            var eraseBtn = new Button
            {
                Content = "Safe Erase",
                Width = 88,
                Height = 25,
                Background = B("#D32F2F"),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            eraseBtn.Click += async (s, e) =>
            {
                string part = Convert.ToString(_erasePartCombo.SelectedItem ?? "cache");
                await RunGuardedFastbootAction("fastboot_erase_partition", "Safe Erase: " + part, partition: part);
            };
            row1.Children.Add(eraseBtn);
            controls.Children.Add(row1);

            // Flash bar
            var row2 = new DockPanel();
            _flashPartBox = new TextBox { Width = 95, Height = 24, Text = "recovery", BorderBrush = B(ColBorderDark), Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(0, 0, 6, 0) };
            DockPanel.SetDock(_flashPartBox, Dock.Left);
            row2.Children.Add(_flashPartBox);

            var flashBtn = CreateDftBlueButton("Flash .img", 24);
            flashBtn.Width = 85;
            flashBtn.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_flash_partition", "Flash: " + _flashPartBox.Text, partition: _flashPartBox.Text, localFile: _flashFileBox.Text);
            DockPanel.SetDock(flashBtn, Dock.Right);
            row2.Children.Add(flashBtn);

            var bootBtn = new Button
            {
                Content = "Boot Temp",
                Width = 78,
                Height = 24,
                Margin = new Thickness(4, 0, 4, 0),
                Background = B(ColTopBar),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontSize = 11,
                Cursor = Cursors.Hand
            };
            bootBtn.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_boot_image", "Fastboot Boot Temporary Image", localFile: _flashFileBox.Text);
            DockPanel.SetDock(bootBtn, Dock.Right);
            row2.Children.Add(bootBtn);

            var browseBtn = new Button { Content = "...", Width = 32, Height = 24, Margin = new Thickness(4, 0, 0, 0), Background = B("#F2F2F2"), BorderBrush = B(ColBorderDark) };
            browseBtn.Click += (s, e) =>
            {
                var dlg = new OpenFileDialog { Filter = "Image Files (*.img)|*.img" };
                if (dlg.ShowDialog() == true) _flashFileBox.Text = dlg.FileName;
            };
            DockPanel.SetDock(browseBtn, Dock.Right);
            row2.Children.Add(browseBtn);

            _flashFileBox = new TextBox { Height = 24, BorderBrush = B(ColBorderDark), Padding = new Thickness(4, 2, 4, 2) };
            row2.Children.Add(_flashFileBox);
            controls.Children.Add(row2);

            Grid.SetRow(controls, 0);
            grid.Children.Add(controls);

            _partListView = new ListView { Background = B("#FAFAFA"), BorderBrush = B("#CCCCCC"), FontSize = 11 };
            var gv = new GridView();
            gv.Columns.Add(new GridViewColumn { Header = "Filesystem", Width = 175, DisplayMemberBinding = new System.Windows.Data.Binding("Filesystem") });
            gv.Columns.Add(new GridViewColumn { Header = "Size", Width = 68, DisplayMemberBinding = new System.Windows.Data.Binding("Size") });
            gv.Columns.Add(new GridViewColumn { Header = "Used", Width = 68, DisplayMemberBinding = new System.Windows.Data.Binding("Used") });
            gv.Columns.Add(new GridViewColumn { Header = "Avail", Width = 68, DisplayMemberBinding = new System.Windows.Data.Binding("Available") });
            gv.Columns.Add(new GridViewColumn { Header = "Use%", Width = 58, DisplayMemberBinding = new System.Windows.Data.Binding("UsePercent") });
            gv.Columns.Add(new GridViewColumn { Header = "Mounted On", Width = 165, DisplayMemberBinding = new System.Windows.Data.Binding("MountedOn") });
            _partListView.View = gv;
            Grid.SetRow(_partListView, 1);
            grid.Children.Add(_partListView);

            return grid;
        }

        private UIElement BuildNestedMiAssistantView()
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = "Mi Assistant / ADB Sideload Official Recovery OTA Update (.zip)",
                FontWeight = FontWeights.SemiBold,
                Foreground = B("#222222"),
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 6)
            });
            sp.Children.Add(new TextBlock
            {
                Text = "Connect phone in Recovery > 'Connect with MiAssistant' (device appears as 'sideload' in Scan ADB), select official signed recovery .zip package and click Sideload Flash.",
                Foreground = B("#555555"),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var browse = new Button { Content = "Browse .zip", Width = 85, Height = 26, Background = B("#F2F2F2"), BorderBrush = B(ColBorderDark), Margin = new Thickness(6, 0, 6, 0) };
            browse.Click += (s, e) =>
            {
                var dlg = new OpenFileDialog { Filter = "Official Recovery ZIP (*.zip)|*.zip" };
                if (dlg.ShowDialog() == true) _sideloadZipBox.Text = dlg.FileName;
            };
            DockPanel.SetDock(browse, Dock.Right);
            dock.Children.Add(browse);

            _sideloadZipBox = new TextBox { Height = 26, BorderBrush = B(ColBorderDark), Padding = new Thickness(5, 3, 5, 3) };
            dock.Children.Add(_sideloadZipBox);
            sp.Children.Add(dock);

            var flashZipBtn = CreateDftBlueButton("Start ADB Sideload Update (.zip)", 28);
            flashZipBtn.Width = 230;
            flashZipBtn.HorizontalAlignment = HorizontalAlignment.Left;
            flashZipBtn.Click += async (s, e) => await RunGuardedAdbAction("adb_sideload_zip", "ADB Sideload OTA ZIP", localFile: _sideloadZipBox.Text);
            sp.Children.Add(flashZipBtn);

            return sp;
        }

        private UIElement BuildNestedApkManagerView()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            _pkgSystemCheck = new CheckBox { Content = "System Apps", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), FontSize = 11 };
            top.Children.Add(_pkgSystemCheck);

            _pkgFilterBox = new TextBox { Width = 140, Height = 24, Margin = new Thickness(0, 0, 6, 0), BorderBrush = B(ColBorderDark), FontSize = 11, ToolTip = "Filter packages (e.g. miui, msa)" };
            _pkgFilterBox.TextChanged += (s, e) => ApplyPackageFilter();
            top.Children.Add(_pkgFilterBox);

            var listBtn = CreateDftBlueButton("List Packages", 24);
            listBtn.Width = 100;
            listBtn.Margin = new Thickness(0, 0, 6, 0);
            listBtn.Click += async (s, e) => await LoadPackagesAsync();
            top.Children.Add(listBtn);

            var installBtn = CreateDftBlueButton("Install APK", 24);
            installBtn.Width = 90;
            installBtn.Click += async (s, e) => await BrowseAndInstallApkAsync();
            top.Children.Add(installBtn);

            Grid.SetRow(top, 0);
            grid.Children.Add(top);

            _pkgListBox = new ListBox { Background = B("#FAFAFA"), BorderBrush = B("#CCCCCC"), FontFamily = new FontFamily("Consolas"), FontSize = 11 };
            Grid.SetRow(_pkgListBox, 1);
            grid.Children.Add(_pkgListBox);

            var bottom = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            var disBtn = CreateDftBlueButton("Disable (User 0)", 24);
            disBtn.Width = 115;
            disBtn.Margin = new Thickness(0, 0, 6, 0);
            disBtn.Click += async (s, e) =>
            {
                string pkg = SelectedPackageName();
                if (pkg != null) await RunGuardedAdbAction("adb_disable_package", "Disable Package: " + pkg, packageName: pkg);
            };
            bottom.Children.Add(disBtn);

            var enBtn = CreateDftBlueButton("Enable", 24);
            enBtn.Width = 78;
            enBtn.Margin = new Thickness(0, 0, 6, 0);
            enBtn.Click += async (s, e) =>
            {
                string pkg = SelectedPackageName();
                if (pkg != null) await RunGuardedAdbAction("adb_enable_package", "Enable Package: " + pkg, packageName: pkg);
            };
            bottom.Children.Add(enBtn);

            var pullBtn = new Button { Content = "Backup APK to PC", Width = 115, Height = 24, Margin = new Thickness(0, 0, 6, 0), Background = B(ColTopBar), Foreground = Brushes.White, BorderThickness = new Thickness(0), FontSize = 11, Cursor = Cursors.Hand };
            pullBtn.Click += async (s, e) => await BackupSelectedApkAsync();
            bottom.Children.Add(pullBtn);

            var unBtn = new Button { Content = "Uninstall (User 0)", Width = 115, Height = 24, Background = B("#D32F2F"), Foreground = Brushes.White, BorderThickness = new Thickness(0), FontSize = 11, Cursor = Cursors.Hand };
            unBtn.Click += async (s, e) =>
            {
                string pkg = SelectedPackageName();
                if (pkg != null) await RunGuardedAdbAction("adb_uninstall_user0", "Uninstall (User 0): " + pkg, packageName: pkg);
            };
            bottom.Children.Add(unBtn);

            Grid.SetRow(bottom, 2);
            grid.Children.Add(bottom);
            return grid;
        }

        // MediaTek / Fastboot / Adb Services 2-Column RadioButton + Full-Width Start Button (Matching screen_mediatek.png!)
        private void RenderRadioServiceWorkspace(bool isFastbootMode)
        {
            _radioOps.Clear();
            var stack = new StackPanel();

            var gb = CreateDftGroupBox(_activeBrand + " > " + _activeSubTab + "  —  Service");
            var inner = new StackPanel();

            var grid = new Grid { Margin = new Thickness(6, 4, 6, 10) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var ops = isFastbootMode
                ? new[]
                {
                    Tuple.Create("fb_read", "Read Information (Fastboot getvar)"),
                    Tuple.Create("fb_slot_a", "Set Active Slot -> A"),
                    Tuple.Create("fb_slot_b", "Set Active Slot -> B"),
                    Tuple.Create("fb_reb_sys", "Reboot System"),
                    Tuple.Create("fb_reb_bl", "Reboot Bootloader"),
                    Tuple.Create("fb_reb_fbd", "Reboot Fastbootd (Userspace)"),
                    Tuple.Create("fb_erase_cache", "Safe Erase Partition (cache)"),
                    Tuple.Create("ports_scan", "Scan Windows USB / COM Ports")
                }
                : new[]
                {
                    Tuple.Create("adb_read", "Read Information (Full ADB)"),
                    Tuple.Create("adb_avb", "Check Bootloader & Verified Boot"),
                    Tuple.Create("adb_radio", "Check Baseband / SIM Status"),
                    Tuple.Create("adb_battery", "Battery & Charging Telemetry"),
                    Tuple.Create("adb_drm", "DRM / Widevine Status"),
                    Tuple.Create("adb_shot", "Capture Screenshot (PNG)"),
                    Tuple.Create("adb_logcat", "Read Logcat Errors (Last 60)"),
                    Tuple.Create("adb_parts", "Dump Partitions (df -h)"),
                    Tuple.Create("adb_wifi", "Enable Wireless ADB (tcpip 5555)"),
                    Tuple.Create("adb_reb_rec", "Reboot Recovery / Mi Assistant"),
                    Tuple.Create("adb_reb_bl", "Reboot Fastboot / Bootloader"),
                    Tuple.Create("adb_reb_edl", "Reboot Qualcomm EDL (9008)")
                };

            int rows = (ops.Length + 1) / 2;
            for (int r = 0; r < rows; r++)
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            for (int i = 0; i < ops.Length; i++)
            {
                var rb = new RadioButton
                {
                    Content = ops[i].Item2,
                    GroupName = "ServiceOp",
                    IsChecked = (i == 0),
                    FontSize = 12,
                    Foreground = B("#222222"),
                    Margin = new Thickness(4, 6, 4, 6),
                    Cursor = Cursors.Hand
                };
                _radioOps[ops[i].Item1] = rb;
                Grid.SetRow(rb, i % rows);
                Grid.SetColumn(rb, i / rows);
                grid.Children.Add(rb);
            }

            inner.Children.Add(grid);

            var startBtn = CreateDftBlueButton("Start", 30);
            startBtn.FontSize = 12.5;
            startBtn.Click += async (s, e) => await ExecuteSelectedRadioOpAsync();
            inner.Children.Add(startBtn);

            gb.Content = inner;
            stack.Children.Add(gb);

            _rightWorkspace.Child = stack;
        }

        private void RenderMiAssistantWorkspace()
        {
            _rightWorkspace.Child = BuildNestedMiAssistantView();
        }

        private void RenderPartitionsOnlyWorkspace()
        {
            _rightWorkspace.Child = BuildNestedPartitionsView();
        }

        private async Task ExecuteSelectedRadioOpAsync()
        {
            string selected = _radioOps.FirstOrDefault(kv => kv.Value.IsChecked == true).Key;
            if (string.IsNullOrEmpty(selected)) return;

            switch (selected)
            {
                case "adb_read": await ReadFullInfoAdbAsync(); break;
                case "adb_avb": await ReadBootloaderAndAvbAsync(); break;
                case "adb_radio": await ReadRadioSimAsync(); break;
                case "adb_battery": await ReadBatteryDetailedAsync(); break;
                case "adb_drm": await ReadDrmInfoAsync(); break;
                case "adb_shot": await CaptureScreenshotAsync(); break;
                case "adb_logcat": await ReadLogcatErrorsAsync(); break;
                case "adb_parts": await DumpPartitionsToLogAsync(); break;
                case "adb_wifi": await RunGuardedAdbAction("adb_tcpip_5555", "Enable Wireless ADB 5555"); break;
                case "adb_reb_rec": await RunGuardedAdbAction("adb_reboot_recovery", "Reboot Recovery"); break;
                case "adb_reb_bl": await RunGuardedAdbAction("adb_reboot_bootloader", "Reboot Bootloader"); break;
                case "adb_reb_edl": await RunGuardedAdbAction("adb_reboot_edl", "Reboot EDL (9008)"); break;
                case "fb_read": await ReadFullFastbootAsync(); break;
                case "fb_slot_a": await RunGuardedFastbootAction("fastboot_set_active", "Set Active Slot A", targetSlot: "a"); break;
                case "fb_slot_b": await RunGuardedFastbootAction("fastboot_set_active", "Set Active Slot B", targetSlot: "b"); break;
                case "fb_reb_sys": await RunGuardedFastbootAction("fastboot_reboot", "Fastboot -> Reboot System"); break;
                case "fb_reb_bl": await RunGuardedFastbootAction("fastboot_reboot_bootloader", "Fastboot -> Reboot Bootloader"); break;
                case "fb_reb_fbd": await RunGuardedFastbootAction("fastboot_reboot_fastbootd", "Fastboot -> Fastbootd"); break;
                case "fb_erase_cache": await RunGuardedFastbootAction("fastboot_erase_partition", "Safe Erase cache", partition: "cache"); break;
                case "ports_scan": await RefreshAllConnectionsAsync(quiet: false); break;
            }
        }

        private async Task ExecuteSelectedRebootAsync()
        {
            int idx = _rebootTargetCombo.SelectedIndex;
            if (idx == 0) await RunGuardedAdbAction("adb_reboot_system", "Reboot System");
            else if (idx == 1) await RunGuardedAdbAction("adb_reboot_recovery", "Reboot Recovery / Mi Assistant");
            else if (idx == 2) await RunGuardedAdbAction("adb_reboot_bootloader", "Reboot Bootloader");
            else if (idx == 3) await RunGuardedAdbAction("adb_reboot_fastbootd", "Reboot Fastbootd");
            else if (idx == 4) await RunGuardedAdbAction("adb_reboot_edl", "Reboot Qualcomm EDL (9008)");
            else if (idx == 5) await RunGuardedFastbootAction("fastboot_reboot", "Fastboot -> Normal System");
        }

        private void PopulateModelCombo(string search)
        {
            if (_modelCombo == null) return;
            var models = DeviceDatabase.FilterModels(_activeBrand.ToString(), search);
            _modelCombo.Items.Clear();
            foreach (var m in models) _modelCombo.Items.Add(m);
            _modelCombo.DisplayMemberPath = "DisplayText";
            if (_modelCombo.Items.Count > 0) _modelCombo.SelectedIndex = 0;
        }

        private void UpdateModelSpecLabel()
        {
            if (_modelSpecText == null || _modelCombo == null) return;
            var spec = _modelCombo.SelectedItem as DeviceModelSpec;
            _modelSpecText.Text = spec != null
                ? string.Format("Code: {0} | SoC: {1}\n{2}", spec.ModelCode, spec.Chipset, spec.BootloaderKeys)
                : "";
        }

        private static GroupBox CreateDftGroupBox(string title)
        {
            return new GroupBox
            {
                Header = new TextBlock { Text = title, Foreground = B("#444444"), FontSize = 11.5, FontWeight = FontWeights.SemiBold },
                BorderBrush = B("#D0D0D0"),
                BorderThickness = new Thickness(1),
                Background = Brushes.White,
                Padding = new Thickness(6)
            };
        }

        private static Grid CreateTwoColumnBlueGrid()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            return g;
        }

        private static Button CreateDftBlueButton(string text, double height)
        {
            return new Button
            {
                Content = text,
                Height = height,
                Background = B(ColBluePrimary),
                Foreground = Brushes.White,
                BorderBrush = B("#0F5E96"),
                BorderThickness = new Thickness(1),
                FontSize = 11.5,
                Cursor = Cursors.Hand
            };
        }

        private static void AddGridBtn(Grid g, int row, int col, string text, Action onClick)
        {
            while (g.RowDefinitions.Count <= row)
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var btn = CreateDftBlueButton(text, 24);
            btn.FontSize = 10.5;
            btn.Padding = new Thickness(4, 1, 4, 1);
            btn.Margin = new Thickness(0, 0, 0, 4);
            btn.Click += (s, e) => onClick();
            Grid.SetRow(btn, row);
            Grid.SetColumn(btn, col == 0 ? 0 : 2);
            g.Children.Add(btn);
        }

        private async Task RefreshAllConnectionsAsync(bool quiet)
        {
            if (_isScanning) return;
            _isScanning = true;
            try
            {
                var adbT = Task.Run(() => _service.ListAdbDevices());
                var fbT = Task.Run(() => _service.ListFastbootDevices());
                var comT = Task.Run(() => _service.ListComPorts());
                await Task.WhenAll(adbT, fbT, comT);

                bool changed = adbT.Result.Count != _adbDevices.Count ||
                               fbT.Result.Count != _fastbootDevices.Count ||
                               comT.Result.Count != _comPorts.Count;

                _adbDevices = adbT.Result;
                _fastbootDevices = fbT.Result;
                _comPorts = comT.Result;

                int prevAdb = _adbCombo.SelectedIndex;
                _adbCombo.Items.Clear();
                if (_adbDevices.Count == 0) _adbCombo.Items.Add("No ADB Device");
                else foreach (var d in _adbDevices) _adbCombo.Items.Add(d.DisplayLabel);
                _adbCombo.SelectedIndex = (prevAdb >= 0 && prevAdb < _adbCombo.Items.Count) ? prevAdb : 0;

                _portCombo.Items.Clear();
                foreach (var f in _fastbootDevices) _portCombo.Items.Add("[FASTBOOT] " + f.DisplayLabel);
                foreach (var c in _comPorts) _portCombo.Items.Add(c.DisplayLabel);
                if (_portCombo.Items.Count == 0) _portCombo.Items.Add("No Fastboot / COM / USB Port");
                _portCombo.SelectedIndex = 0;

                bool xiaomiMtp = _adbDevices.Count == 0 && _comPorts.Any(p => p.IsXiaomiMtpWithoutAdb);
                if (_xiaomiMtpBanner != null)
                    _xiaomiMtpBanner.Visibility = xiaomiMtp ? Visibility.Visible : Visibility.Collapsed;

                if (!quiet || changed)
                {
                    if (_adbDevices.Count > 0 || _fastbootDevices.Count > 0 || _comPorts.Count > 0)
                    {
                        AppendLog("#1B8A5A", string.Format("Scan: ADB={0} | Fastboot={1} | USB/COM={2}",
                            _adbDevices.Count, _fastbootDevices.Count, _comPorts.Count));
                    }
                    else if (!quiet)
                    {
                        AppendLog("#D32F2F", "Waiting for device... No ADB, Fastboot or COM port found.");
                    }
                }
            }
            finally
            {
                _isScanning = false;
            }
        }

        private string SelectedAdbSerial()
        {
            if (_adbDevices.Count == 0 || _adbCombo.SelectedIndex < 0 || _adbCombo.SelectedIndex >= _adbDevices.Count)
                return null;
            return _adbDevices[_adbCombo.SelectedIndex].Serial;
        }

        private string SelectedFastbootSerial()
        {
            if (_fastbootDevices.Count == 0) return null;
            return _fastbootDevices[0].Serial;
        }

        private string SelectedPackageName()
        {
            if (_pkgListBox == null || _pkgListBox.SelectedItem == null)
            {
                AppendLog("#D32F2F", "Select a package from the list first.");
                return null;
            }
            string raw = _pkgListBox.SelectedItem.ToString();
            int idx = raw.IndexOf(' ');
            return idx > 0 ? raw.Substring(0, idx) : raw;
        }

        private async Task ReadFullInfoAdbAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected! Enable USB Debugging first."); return; }

            var sw = Stopwatch.StartNew();
            StartOperation("Reading full device info via ADB...");
            try
            {
                var info = await Task.Run(() => _service.ReadDeviceDetailedInfo(serial));
                sw.Stop();

                AppendLog(ColBluePrimary, "Connecting to device via ADB......................... Ok");
                AppendLogField("Model", string.Format("{0} ({1})", info.Model, info.MarketName));
                AppendLogField("Brand / Mfg", string.Format("{0} / {1}", info.Brand, info.Manufacturer));
                AppendLogField("Codename / SoC", string.Format("{0} / {1} ({2})", info.Codename, info.Board, info.Hardware));
                AppendLogField("CPU ABI", info.CpuAbi);
                AppendLogField("Android Ver", string.Format("{0} (SDK {1})", info.AndroidVersion, info.SdkVersion));
                AppendLogField("OS / MIUI Ver", info.MiuiOrOsVersion);
                AppendLogField("Build / Incr", string.Format("{0} / {1}", info.BuildId, info.IncrementalVersion));
                AppendLogField("Security Patch", info.SecurityPatch);
                AppendLogField("Region / SKU", info.RegionSku);
                AppendLogField("Baseband", info.Baseband);
                AppendLogField("SIM / Operator", string.Format("{0} / {1}", info.SimState, info.OperatorName));
                AppendLogField("Bootloader", string.Format("{0} (AVB: {1}, vbmeta: {2})", info.FlashLocked, info.VerifiedBootState, info.VbmetaState));
                AppendLogField("A/B & Dynamic", string.Format("Slot: {0} | Dynamic: {1}", info.AbSlot, info.DynamicPartitions));
                AppendLogField("Crypto / SELinux", string.Format("{0} | {1}", info.EncryptionState, info.Selinux));
                AppendLogField("Display", string.Format("{0} @ {1}", info.DisplayResolution, info.DisplayDensity));
                AppendLogField("RAM Total", info.RamTotal);
                AppendLogField("Data Storage", info.DataStorageSummary);
                AppendLogField("Battery", string.Format("{0} | {1} | {2} | {3} ({4})", info.BatteryLevel, info.BatteryStatus, info.BatteryTemp, info.BatteryHealth, info.BatteryVoltage));
                AppendLogField("USB Config", info.UsbConfig);
                AppendLogField("Root Status", info.RootStatus);
                AppendLog("#1B8A5A", string.Format("Operation: Read Info [adb] -> Finished (Time: {0:0.00}s)", sw.Elapsed.TotalSeconds));
            }
            catch (Exception ex)
            {
                AppendLog("#D32F2F", "Error reading ADB info: " + ex.Message);
            }
            EndOperation();
        }

        private async Task ReadFullFastbootAsync()
        {
            string serial = SelectedFastbootSerial();
            if (serial == null) { AppendLog("#D32F2F", "No Fastboot device connected! Boot to Fastboot first."); return; }

            var sw = Stopwatch.StartNew();
            StartOperation("Reading Fastboot variables...");
            var info = await Task.Run(() => _service.ReadFastbootInfo(serial));
            sw.Stop();

            AppendLog(ColBluePrimary, "Connecting via Fastboot [" + serial + "]................... Ok");
            AppendLogField("Product", info.Product ?? "-");
            AppendLogField("Variant", info.Variant ?? "-");
            AppendLogField("Unlocked", info.BootloaderUnlocked ?? "-");
            AppendLogField("Secure", info.Secure ?? "-");
            AppendLogField("Current Slot", string.Format("{0} (Slots: {1})", info.CurrentSlot ?? "-", info.SlotCount ?? "-"));
            AppendLogField("Anti-Rollback", info.AntiVersion ?? "-");
            foreach (var kv in info.RawVars.Take(25))
            {
                AppendLogField("var." + kv.Key, kv.Value);
            }
            AppendLog("#1B8A5A", string.Format("Operation: Read Info [Fastboot] -> Finished (Time: {0:0.00}s)", sw.Elapsed.TotalSeconds));
            EndOperation();
        }

        private async Task ReadBootloaderAndAvbAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }

            StartOperation("Checking Bootloader & AVB Verified Boot...");
            var info = await Task.Run(() => _service.ReadDeviceDetailedInfo(serial));
            AppendLog(ColBluePrimary, "=== Bootloader & Verified Boot Audit ===");
            AppendLogField("Flash Locked", info.FlashLocked);
            AppendLogField("Verified Boot", info.VerifiedBootState);
            AppendLogField("VBMeta State", info.VbmetaState);
            AppendLogField("Encryption", info.EncryptionState);
            AppendLogField("SELinux Mode", info.Selinux);
            AppendLogField("Root State", info.RootStatus);
            AppendLog("#1B8A5A", "Bootloader audit complete.");
            EndOperation();
        }

        private async Task ReadRadioSimAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }

            StartOperation("Reading Baseband / Radio / SIM telemetry...");
            var info = await Task.Run(() => _service.ReadDeviceDetailedInfo(serial));
            var rSim = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "getprop | grep -E 'gsm|ril|baseband' | head -n 20"));
            AppendLog(ColBluePrimary, "=== Baseband & Radio Telemetry (Read-Only) ===");
            AppendLogField("Baseband", info.Baseband);
            AppendLogField("SIM State", info.SimState);
            AppendLogField("Operator", info.OperatorName);
            if (!string.IsNullOrWhiteSpace(rSim.Stdout))
            {
                foreach (var line in rSim.Stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    AppendLog("#333333", "  " + line);
            }
            AppendLog("#1B8A5A", "Radio check complete.");
            EndOperation();
        }

        private async Task ReadBatteryDetailedAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }

            StartOperation("Reading dumpsys battery...");
            var res = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "dumpsys battery"));
            AppendLog(ColBluePrimary, "=== Battery Telemetry ===");
            foreach (var line in (res.Stdout ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                AppendLog("#222222", "  " + line);
            AppendLog("#1B8A5A", "Battery readout complete.");
            EndOperation();
        }

        private async Task ReadDrmInfoAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }

            StartOperation("Querying MediaDRM / Keymaster...");
            var res = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "dumpsys media.drm | head -n 35"));
            var tee = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "getprop | grep -iE 'widevine|keymaster|tee|keystore' | head -n 15"));
            AppendLog(ColBluePrimary, "=== DRM / Widevine / Keystore Status ===");
            if (!string.IsNullOrWhiteSpace(tee.Stdout))
                foreach (var l in tee.Stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)) AppendLog("#222222", "  " + l);
            if (!string.IsNullOrWhiteSpace(res.Stdout))
                foreach (var l in res.Stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Take(15)) AppendLog("#444444", "  " + l);
            AppendLog("#1B8A5A", "DRM query complete.");
            EndOperation();
        }

        private async Task ReadLogcatErrorsAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }

            StartOperation("Pulling recent Logcat Errors (*:E)...");
            var res = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "logcat -d -t 50 *:E"));
            AppendLog(ColBluePrimary, "=== Recent Android Error Log (last 50 lines) ===");
            foreach (var l in (res.Stdout ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Take(40))
                AppendLog("#7F1D1D", l);
            AppendLog("#1B8A5A", "Logcat pull complete.");
            EndOperation();
        }

        private async Task DumpPartitionsToLogAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }

            StartOperation("Reading storage partitions (df -h)...");
            var parts = await Task.Run(() => _service.ListPartitions(serial));
            AppendLog(ColBluePrimary, "=== Storage & Partitions (df -h) ===");
            foreach (var p in parts)
                AppendLog("#222222", string.Format("{0,-26} {1,6} {2,6} {3,6} ({4}) -> {5}", p.Filesystem, p.Size, p.Used, p.Available, p.UsePercent, p.MountedOn));
            AppendLog("#1B8A5A", parts.Count + " partitions listed.");
            EndOperation();
        }

        private async Task LoadFilteredPropsAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }

            string filter = (_propFilterBox.Text ?? "").Trim();
            StartOperation("Querying getprop...");
            var res = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "getprop"));
            var map = OutputParsers.ParseGetprop(res.Stdout);

            _propResultsList.Items.Clear();
            foreach (var kv in map.OrderBy(k => k.Key))
            {
                if (string.IsNullOrEmpty(filter) ||
                    kv.Key.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    kv.Value.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _propResultsList.Items.Add(string.Format("[{0}] = {1}", kv.Key, kv.Value));
                }
            }
            AppendLog("#1B8A5A", string.Format("Property filter '{0}' -> {1} matches.", filter, _propResultsList.Items.Count));
            EndOperation();
        }

        private async Task CaptureScreenshotAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }

            var dlg = new SaveFileDialog
            {
                Filter = "PNG Image (*.png)|*.png",
                FileName = "OpenDFT_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png"
            };
            if (dlg.ShowDialog() != true) return;

            StartOperation("Capturing device screenshot...");
            var res = await Task.Run(() => _service.CaptureScreenshot(serial, dlg.FileName));
            AppendLog(res.Success ? "#1B8A5A" : "#D32F2F",
                res.Success ? "Screenshot saved: " + dlg.FileName : "Screenshot failed: " + res.Error);
            EndOperation();
        }

        private async Task LoadPartitionsAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }

            StartOperation("Scanning partitions (df -h)...");
            var parts = await Task.Run(() => _service.ListPartitions(serial));
            _partListView.ItemsSource = parts;
            AppendLog("#1B8A5A", parts.Count + " partitions loaded.");
            EndOperation();
        }

        private async Task LoadPackagesAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }

            bool sys = _pkgSystemCheck != null && _pkgSystemCheck.IsChecked == true;
            StartOperation("Listing installed packages...");
            _cachedPackages = await Task.Run(() => _service.ListPackages(serial, sys));
            ApplyPackageFilter();
            AppendLog("#1B8A5A", _cachedPackages.Count + " packages loaded.");
            EndOperation();
        }

        private void ApplyPackageFilter()
        {
            if (_pkgListBox == null) return;
            string q = (_pkgFilterBox != null ? _pkgFilterBox.Text : "").Trim();
            _pkgListBox.Items.Clear();
            foreach (var p in _cachedPackages)
            {
                if (string.IsNullOrEmpty(q) || p.PackageName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    _pkgListBox.Items.Add(p.PackageName + (p.IsDisabled ? " [DISABLED]" : ""));
            }
        }

        private async Task BrowseAndInstallApkAsync()
        {
            var dlg = new OpenFileDialog { Filter = "Android APK (*.apk)|*.apk" };
            if (dlg.ShowDialog() == true)
                await RunGuardedAdbAction("adb_install_apk", "Install APK", localFile: dlg.FileName);
        }

        private async Task BackupSelectedApkAsync()
        {
            string serial = SelectedAdbSerial();
            string pkg = SelectedPackageName();
            if (serial == null || pkg == null) return;

            string dstFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "OpenDFT_APK_Backups");
            StartOperation("Backing up APK: " + pkg);
            var res = await Task.Run(() => _service.BackupPackageApk(serial, pkg, dstFolder));
            AppendLog(res.Success ? "#1B8A5A" : "#D32F2F",
                res.Success ? "APK backed up:\n" + res.Stdout : "APK backup failed: " + res.Error);
            EndOperation();
        }

        private async Task RunGuardedAdbAction(string actionId, string title, string packageName = null, string localFile = null)
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }

            await ExecuteGuarded(new SafeActionRequest
            {
                ActionId = actionId,
                Title = title,
                Mode = ActionTargetMode.Adb,
                Serial = serial,
                PackageName = packageName,
                LocalFilePath = localFile,
                DryRun = _dryRun
            });
        }

        private async Task RunGuardedFastbootAction(string actionId, string title, string partition = null, string localFile = null, string targetSlot = null)
        {
            string serial = SelectedFastbootSerial();
            if (serial == null) { AppendLog("#D32F2F", "No Fastboot device connected."); return; }

            await ExecuteGuarded(new SafeActionRequest
            {
                ActionId = actionId,
                Title = title,
                Mode = ActionTargetMode.Fastboot,
                Serial = serial,
                Partition = partition,
                LocalFilePath = localFile,
                TargetSlot = targetSlot,
                DryRun = _dryRun
            });
        }

        private async Task ExecuteGuarded(SafeActionRequest req)
        {
            var preview = SafetyGuard.EvaluateActionSafety(req);
            if (!ConfirmDialog.Show(this, preview, _dryRun))
            {
                if (preview.Blocked) AppendLog("#D32F2F", preview.BlockReason);
                else AppendLog("#555555", "Cancelled: " + req.Title);
                return;
            }

            StartOperation(req.Title + "...");
            var res = await Task.Run(() => _service.ExecuteSafeAction(req));

            if (res.DryRun) AppendLog(ColBluePrimary, res.Stdout);
            else if (res.Success) AppendLog("#1B8A5A", string.IsNullOrEmpty(res.Stdout) ? req.Title + " -> OK" : res.Stdout);
            else AppendLog("#D32F2F", !string.IsNullOrEmpty(res.Error) ? res.Error : res.Stderr);

            EndOperation();
        }

        private void OpenDriverDiagnostics()
        {
            AppendLog(ColBluePrimary, "=== Windows Driver & Platform-Tools Audit ===");
            var tools = _service.GetToolsStatus();
            AppendLogField("ADB Path", tools.AdbFound ? tools.AdbPath : "MISSING");
            AppendLogField("Fastboot Path", tools.FastbootFound ? tools.FastbootPath : "MISSING");
            foreach (var c in _comPorts)
                AppendLogField("USB/COM", string.Format("{0} | {1} | {2}", c.ChipHint, c.Name, c.PnpDeviceId));
            try { Process.Start("devmgmt.msc"); } catch { }
        }

        private void ShowChangelog()
        {
            AppendLog(ColBluePrimary, "=== OpenDFT v3.0 Changelog ===");
            AppendLog("#222222", "• Native C# WPF UI matched to classic DFT Pro layout & color scheme");
            AppendLog("#222222", "• Full 22-field ADB Hardware/OS/Baseband/AVB/Battery/Storage telemetry");
            AppendLog("#222222", "• Auto WMI USB/COM & ADB/Fastboot port polling");
            AppendLog("#222222", "• Official Mi Assistant / ADB Sideload (.zip), APK Backup, Live Logcat, Query getprop");
        }

        private void ShowDialDiagReference()
        {
            _logBox.Document.Blocks.Clear();
            _logHasOperations = false;

            var title = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 2, 0, 8) };
            title.Inlines.Add(new Run("Dial DIAG PORT Code") { Foreground = B("#D32F2F"), FontWeight = FontWeights.SemiBold, FontSize = 12 });
            _logBox.Document.Blocks.Add(title);

            foreach (var entry in DeviceDatabase.DiagPortCodes)
            {
                var pHead = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 1) };
                pHead.Inlines.Add(new Run(entry.Item1) { Foreground = B("#1B8A5A"), FontWeight = FontWeights.SemiBold, FontSize = 11.5 });
                _logBox.Document.Blocks.Add(pHead);

                foreach (var codeLine in entry.Item2)
                {
                    var pCode = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 2) };
                    pCode.Inlines.Add(new Run(codeLine) { Foreground = B("#111111"), FontSize = 11 });
                    _logBox.Document.Blocks.Add(pCode);
                }
            }
        }

        private void EnsureLogOperationMode()
        {
            if (!_logHasOperations)
            {
                _logBox.Document.Blocks.Clear();
                _logHasOperations = true;
            }
        }

        private void AppendStartupStatus(string colorHex, string message)
        {
            var p = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
            p.Inlines.Add(new Run(message) { Foreground = B(colorHex), FontWeight = FontWeights.SemiBold, FontSize = 11 });
            _logBox.Document.Blocks.Add(p);
        }

        private void AppendLog(string colorHex, string message)
        {
            EnsureLogOperationMode();
            var p = new Paragraph { Margin = new Thickness(0, 1, 0, 1) };
            p.Inlines.Add(new Run("[" + DateTime.Now.ToString("HH:mm:ss") + "] ") { Foreground = B("#666666") });
            p.Inlines.Add(new Run(message) { Foreground = B(colorHex), FontWeight = colorHex == ColBluePrimary || colorHex == "#1B8A5A" ? FontWeights.SemiBold : FontWeights.Normal });
            _logBox.Document.Blocks.Add(p);
            _logBox.ScrollToEnd();
        }

        private void AppendLogField(string key, string val)
        {
            EnsureLogOperationMode();
            var p = new Paragraph { Margin = new Thickness(0, 0, 0, 1) };
            p.Inlines.Add(new Run(string.Format("{0,-16}: ", key)) { Foreground = B("#444444"), FontWeight = FontWeights.SemiBold });
            p.Inlines.Add(new Run(string.IsNullOrEmpty(val) ? "-" : val) { Foreground = B("#111111") });
            _logBox.Document.Blocks.Add(p);
            _logBox.ScrollToEnd();
        }

        private void SaveLogToFile()
        {
            var dlg = new SaveFileDialog { Filter = "Text Log (*.txt)|*.txt", FileName = "OpenDFT_Log.txt" };
            if (dlg.ShowDialog() == true)
            {
                var range = new TextRange(_logBox.Document.ContentStart, _logBox.Document.ContentEnd);
                File.WriteAllText(dlg.FileName, range.Text);
            }
        }

        private void StartOperation(string msg)
        {
            _isBusy = true;
            _progressBar.IsIndeterminate = true;
            AppendLog("#444444", msg);
        }

        private void EndOperation()
        {
            _isBusy = false;
            _progressBar.IsIndeterminate = false;
            _progressBar.Value = 100;
        }
    }
}
