using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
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
    public sealed partial class MainWindow : Window
    {
        private readonly DeviceService _service = new DeviceService();
        private readonly DispatcherTimer _autoTimer;
        private readonly Func<FileDialog, bool> _pickFile;
        private readonly Action<string, bool> _openExternal;
        private bool _isScanning = false;
        private bool _replacingDeviceLists;
        private bool _chooseAdb, _choosePort, _showingUsbOnly;
        private bool _isBusy = false;
        private bool _recoveryWriteActive;
        private bool _logHasOperations = false;

        // Navigation state
        private BrandTab _activeBrand = BrandTab.Xiaomi;
        private string _activeSubTab = "Xiaomi Special";
        private string _activeNestedTab = "Security Tools";
        private string _huaweiNestedTab = "Services";
        private string _mtkNestedTab = "Services";
        private Action _updatePortStatus;
        private Action _clearTargetInputs;
        private int _adbSelectionVersion, _portSelectionVersion;
        private string _xiaomiFastbootNestedTab = "Services";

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
        private TextBlock _progressText;

        // Right Panel Controls
        private readonly Dictionary<BrandTab, Border> _brandTabBorders = new Dictionary<BrandTab, Border>();
        private WrapPanel _subTabStrip;
        private Border _rightWorkspace;

        // Dynamic Interactive Controls
        private ComboBox _modelCombo;
        private TextBox _modelSearchBox;
        private TextBlock _modelSpecText;
        private Border _xiaomiMtpBanner;
        private TextBox _flashPartBox;
        private TextBox _flashFileBox;
        private RootObservation _rootBaseline;
        private ComboBox _erasePartCombo;
        private TextBox _sideloadZipBox;
        private ListBox _pkgListBox;
        private ComboBox _packageType;
        private TextBox _pkgFilterBox;
        private ListView _partListView;
        private List<PackageInfo> _cachedPackages = new List<PackageInfo>();
        private string _packageDevice;
        private string _lastApkDir;
        private string _lastDriverDir;
        private readonly Dictionary<string, RadioButton> _radioOps = new Dictionary<string, RadioButton>();

        // DFT Pro Colors
        private const string ColTopBar = "#626A6F";
        private const string ColTabInactive = "#626A6F";
        private const string ColTabBorder = "#CCCCCC";
        private const string ColBluePrimary = "#1575B8";
        private const string ColBorderDark = "#B5B5B5";

        private static readonly Style StyleBlue = ConfirmDialog.CreateButtonStyle("#1C7BB9", "#1A90DB", "#176FAE", "#4089B9", "#FFFFFF", 2, "#1A90DB");
        private static readonly Style StyleSlate = ConfirmDialog.CreateButtonStyle("#596267", "#49565B", "#404A4F", "#5C666B", "#FFFFFF", 2, "#687379");
        private static readonly Style StyleTopUtil = ConfirmDialog.CreateButtonStyle(ColTopBar, "#485358", "#354147", ColTopBar, "#FFFFFF", 0);
        private static readonly Style StyleGray = ConfirmDialog.CreateButtonStyle("#F2F2F2", "#E2E2E2", "#D4D4D4", "#CCCCCC", "#333333", 2);
        private static readonly Style StyleDanger = ConfirmDialog.CreateButtonStyle("#D32F2F", "#E53935", "#B71C1C", "#B71C1C", "#FFFFFF", 2);

        public MainWindow() : this(null, null) { }

        internal MainWindow(Func<FileDialog, bool> pickFile, Action<string, bool> openExternal)
        {
            _pickFile = pickFile ?? (dialog => dialog.ShowDialog(this) == true);
            _openExternal = openExternal ?? OpenExternal;
            Title = "OpenDFT v4.0";
            Width = 1230;
            Height = 700;
            MinWidth = 780;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = B("#FFFFFF");
            Foreground = B("#222222");
            FontFamily = new FontFamily("Tahoma");
            FontSize = 12;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

            _autoTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
            _autoTimer.Tick += async (s, e) =>
            {
                if (_autoCheck != null && _autoCheck.IsChecked == true && !_isScanning && !_isBusy && !_service.IsCancelled &&
                    !_adbCombo.IsDropDownOpen && !_portCombo.IsDropDownOpen)
                    await RefreshAllConnectionsAsync(quiet: true);
            };

            BuildLayout();
            Closing += (s, e) =>
            {
                if (!_recoveryWriteActive) return;
                e.Cancel = true;
                AppendLogRaw("#964308", "Wait for recovery restore and verification to finish before closing.");
            };
            Loaded += async (s, e) =>
            {
                _isScanning = true;
                try
                {
                    var tools = await Task.Run(() => _service.GetToolsStatus());
                    if (tools.AdbFound) AppendLogField("ADB", tools.AdbVersion);
                }
                catch (Exception ex) { AppendLogRaw("#D32F2F", "Platform tools: " + ex.Message); }
                finally { _isScanning = false; }
                await RefreshAllConnectionsAsync(quiet: true);
                if (IsLoaded) _autoTimer.Start();
            };
            Closed += (s, e) => { _autoTimer.Stop(); _operationVersion++; };
        }

        private static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        private static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }

        private void BuildLayout()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topBar = BuildTopUtilityBar();
            Grid.SetRow(topBar, 0);
            root.Children.Add(topBar);

            var body = new Grid { Margin = new Thickness(6, 2, 4, 4) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.40, GridUnitType.Star), MinWidth = 310 });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.60, GridUnitType.Star) });

            var leftPanel = BuildLeftPanel();
            Grid.SetColumn(leftPanel, 0);
            body.Children.Add(leftPanel);

            var rightPanel = BuildRightPanel();
            Grid.SetColumn(rightPanel, 2);
            body.Children.Add(rightPanel);

            Grid.SetRow(body, 1);
            root.Children.Add(body);

            Content = root;
        }

        private static void OpenExternal(string target, bool createFolder)
        {
            if (createFolder) Directory.CreateDirectory(target);
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }

        private Border BuildTopUtilityBar()
        {
            var bar = new Border { Background = B(ColTopBar), Padding = new Thickness(6, 0, 10, 0) };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var leftStack = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            leftStack.Children.Add(CreateTopUtilButton("Screenshot", async () => await CaptureScreenshotAsync()));
            var drvBtn = CreateTopUtilButton("Install Drivers ▾", () => { });
            var drvMenu = new ContextMenu();
            AddMenuItem(drvMenu, "Google USB Driver (ADB / Fastboot)...", async () => await PrepareGoogleDriverAsync());
            AddMenuItem(drvMenu, "Open Drivers Folder", () =>
            {
                try { _openExternal(GoogleUsbDriver.Folder, true); }
                catch (Exception ex) { AppendLog("#D32F2F", "Cannot open drivers folder: " + ex.Message); }
            });
            AddMenuItem(drvMenu, "Install Driver (.inf / .zip)...", async () => await InstallLocalDriverPackageAsync());
            AddMenuItem(drvMenu, "Install Local SDK / drivers\\ INF", async () => await InstallDetectedLocalDriversAsync());
            AddMenuItem(drvMenu, "Scan USB / Missing Drivers", async () => await ScanDriversAsync());
            AddMenuItem(drvMenu, "Open Device Manager (devmgmt.msc)", () =>
            {
                try { _openExternal(Path.Combine(Environment.SystemDirectory, "devmgmt.msc"), false); }
                catch (Exception ex) { AppendLogRaw("#D32F2F", "Cannot open Device Manager: " + ex.Message); }
            });
            AddMenuItem(drvMenu, "Official Google USB Driver Page", () =>
            {
                try { _openExternal(GoogleUsbDriver.Terms, false); }
                catch (Exception ex) { AppendLog("#D32F2F", "Could not open URL: " + ex.Message); }
            });
            drvBtn.ContextMenu = drvMenu;
            drvBtn.Click += (s, e) => { drvMenu.PlacementTarget = drvBtn; drvMenu.IsOpen = true; };
            leftStack.Children.Add(drvBtn);
            leftStack.Children.Add(CreateTopUtilButton("Changelog", () => ShowChangelog()));
            Action<string> showTool = name =>
            {
                if (_isBusy) return;
                _activeBrand = BrandTab.Xiaomi;
                _activeSubTab = "Xiaomi Special";
                _activeNestedTab = name;
                UpdateBrandTabStyles();
                RebuildSubTabs();
                RenderRightWorkspace();
            };
            leftStack.Children.Add(CreateTopUtilButton("Apk Manager", () => showTool("Apk Manager")));
            var settings = new ContextMenu();
            AddMenuItem(settings, "Partition / Slot", () => showTool("Partition / Slot"));
            AddMenuItem(settings, "Open Backups", ShowBackups);
            AddMenuItem(settings, "Save Log", SaveLogToFile);
            AddMenuItem(settings, "DIAG Codes", ShowDialDiagReference);
            var settingsButton = CreateTopUtilButton("Settings", () => settings.IsOpen = true);
            settings.PlacementTarget = settingsButton;
            settingsButton.ContextMenu = settings;
            settings.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            leftStack.Children.Add(settingsButton);
            Grid.SetColumn(leftStack, 0);
            grid.Children.Add(leftStack);

            var titleTb = new TextBlock
            {
                Text = "OpenDFT",
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                Margin = new Thickness(10, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetColumn(titleTb, 1);
            grid.Children.Add(titleTb);

            var verTb = new TextBlock
            {
                Text = "v4.0",
                Foreground = B("#CBD5E1"),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Grid.SetColumn(verTb, 2);
            grid.Children.Add(verTb);

            bar.Child = grid;
            return bar;
        }

        private Button CreateTopUtilButton(string text, Action onClick)
        {
            var btn = new Button
            {
                Content = text,
                Style = StyleTopUtil,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(10, 4, 10, 4),
                FontSize = 12.5
            };
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private Grid BuildLeftPanel()
        {
            var grid = new Grid { Background = Brushes.White };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var row0 = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            row0.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            row0.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row0.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });

            _scanAdbBtn = new Button { Content = "Scan ADB", Height = 29, Style = StyleSlate, FontSize = 12.75 };
            _scanAdbBtn.Click += async (s, e) => await RefreshAllConnectionsAsync(quiet: false);
            Grid.SetColumn(_scanAdbBtn, 0);
            row0.Children.Add(_scanAdbBtn);

            _adbCombo = new ComboBox { Height = 27, Margin = new Thickness(5, 0, 5, 0), Background = Brushes.White, BorderBrush = B(ColBorderDark), FontSize = 11.5 };
            _adbCombo.SetBinding(ToolTipProperty, new System.Windows.Data.Binding("Text") { Source = _adbCombo });
            _adbCombo.SelectionChanged += (sender, args) =>
            {
                if (!_replacingDeviceLists) ClearDeviceViews();
            };
            Grid.SetColumn(_adbCombo, 1);
            row0.Children.Add(_adbCombo);

            var stopContent = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            stopContent.Children.Add(new TextBlock { Text = "✕ ", Foreground = B("#E53935"), FontWeight = FontWeights.Bold, FontSize = 10 });
            stopContent.Children.Add(new TextBlock { Text = "STOP", FontSize = 11.5 });
            _stopBtn = new Button { Content = stopContent, Height = 28, Style = StyleSlate, IsEnabled = false };
            _stopBtn.Click += (s, e) => { _service.CancelCurrentOperation(); _stopBtn.IsEnabled = false; AppendLog("#D32F2F", "Stopping current operation..."); };
            Grid.SetColumn(_stopBtn, 2);
            row0.Children.Add(_stopBtn);
            Grid.SetRow(row0, 0);
            grid.Children.Add(row0);

            var row1 = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            grid.SizeChanged += (s,e) =>
            {
                if (!e.WidthChanged) return;
                foreach (var row in new[] { row0, row1 })
                {
                    row.ColumnDefinitions[0].Width = new GridLength(e.NewSize.Width < 400 ? 83 : 100);
                    row.ColumnDefinitions[2].Width = new GridLength(e.NewSize.Width < 400 ? 68 : 100);
                }
            };

            _scanPortBtn = new Button { Content = "Scan PORT", Height = 29, Style = StyleSlate, FontSize = 12.75 };
            _scanPortBtn.Click += async (s, e) => await RefreshAllConnectionsAsync(quiet: false);
            Grid.SetColumn(_scanPortBtn, 0);
            row1.Children.Add(_scanPortBtn);

            _portCombo = new ComboBox { Height = 27, Margin = new Thickness(5, 0, 5, 0), Background = Brushes.White, BorderBrush = B(ColBorderDark), FontSize = 11.5 };
            _portCombo.SetBinding(ToolTipProperty, new System.Windows.Data.Binding("Text") { Source = _portCombo });
            _portCombo.SelectionChanged += (sender, args) =>
            {
                if (_replacingDeviceLists) return;
                _showingUsbOnly = false;
                ClearPortViews();
            };
            Grid.SetColumn(_portCombo, 1);
            row1.Children.Add(_portCombo);

            _autoCheck = new CheckBox { Content = "AUTO", IsChecked = true, Foreground = B("#222222"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            Grid.SetColumn(_autoCheck, 2);
            row1.Children.Add(_autoCheck);
            Grid.SetRow(row1, 1);
            grid.Children.Add(row1);

            var logBorder = new Border { Background = B("#FDFDFD"), BorderBrush = B("#788187"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 2) };
            _logBox = new RichTextBox
            {
                IsReadOnly = true,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = B("#222222"),
                FontFamily = new FontFamily("Tahoma"),
                FontSize = 13,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(4, 4, 4, 4)
            };
            _logBox.SizeChanged += (s, e) =>
            {
                if (_logBox.ActualWidth > 40)
                    _logBox.Document.PageWidth = _logBox.ActualWidth - 20;
            };
            var ctx = new ContextMenu();
            AddMenuItem(ctx, "Clear Log", () => { _logBox.Document.Blocks.Clear(); _logHasOperations = false; });
            AddMenuItem(ctx, "Show Dial DIAG Codes", () => ShowDialDiagReference());
            AddMenuItem(ctx, "Save Log (.txt)...", () => SaveLogToFile());
            _logBox.ContextMenu = ctx;
            logBorder.Child = _logBox;
            Grid.SetRow(logBorder, 2);
            grid.Children.Add(logBorder);

            var progGrid = new Grid { Height = 13 };
            _progressBar = new ProgressBar { Height = 13, Minimum = 0, Maximum = 100, Value = 0, Background = B("#E6E6E6"), Foreground = new LinearGradientBrush(C("#54ADFA"), C("#05EAF5"), 0), BorderThickness = new Thickness(0) };
            _progressText = new TextBlock { Text = "0%", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = B("#111111"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            progGrid.Children.Add(_progressBar);
            progGrid.Children.Add(_progressText);
            Grid.SetRow(progGrid, 3);
            grid.Children.Add(progGrid);

            return grid;
        }

        private Grid BuildRightPanel()
        {
            var grid = new Grid { Background = Brushes.White };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var level1Wrap = new WrapPanel { Orientation = Orientation.Horizontal, Background = Brushes.White, Margin = new Thickness(0, 0, 0, 2) };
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
                var border = NavigationTab(b.Item2, false, 8, () =>
                {
                    if (_activeBrand == tabEnum) return;
                    _activeBrand = tabEnum;
                    _activeSubTab = GetSubTabsForBrand(tabEnum)[0];
                    UpdateBrandTabStyles();
                    RebuildSubTabs();
                    RenderRightWorkspace();
                });
                _brandTabBorders[tabEnum] = border;
                level1Wrap.Children.Add(border);
            }
            Grid.SetRow(level1Wrap, 0);
            level1Wrap.SizeChanged += (s, e) =>
            {
                if (!e.WidthChanged) return;
                int pad = e.NewSize.Width < 590 ? 3 : e.NewSize.Width < 650 ? 4 : e.NewSize.Width < 716 ? 7 : 10;
                foreach (Border tab in level1Wrap.Children) tab.Padding = new Thickness(pad, 10, pad, 10);
            };
            grid.Children.Add(level1Wrap);

            _subTabStrip = new WrapPanel { Orientation = Orientation.Horizontal, Background = Brushes.White };
            Grid.SetRow(_subTabStrip, 1);
            grid.Children.Add(_subTabStrip);

            _xiaomiMtpBanner = new Border
            {
                Visibility = Visibility.Collapsed,
                Background = B("#FFF8E1"),
                BorderBrush = B("#FFB300"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 3, 0, 0),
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

            _rightWorkspace = new Border { Background = Brushes.White, BorderBrush = B(ColTabBorder), BorderThickness = new Thickness(1), Padding = new Thickness(8) };
            Grid.SetRow(_rightWorkspace, 3);
            grid.Children.Add(_rightWorkspace);

            UpdateBrandTabStyles();
            RebuildSubTabs();
            RenderRightWorkspace();
            return grid;
        }

        // UNIQUE SUB-TABS FOR EVERY SINGLE ONE OF THE 10 BRANDS (matching real DFT Pro!)
        private static string[] GetSubTabsForBrand(BrandTab brand)
        {
            switch (brand)
            {
                case BrandTab.Xiaomi:
                    return new[] { "Xiaomi Special", "Adb Services", "MediaTek", "Flash EDL", "Service EDL", "Root / Boot", "Fastboot" };
                case BrandTab.Qualcomm:
                    return new[] { "General", "Diag & QCN", "EDL Service", "Adb Toolkit", "Fastboot Toolkit", "Sideload Toolkit" };
                case BrandTab.Huawei:
                    return new[] { "MediaTek", "HiSilicon", "Service EDL" };
                case BrandTab.OppoRealme:
                    return new[] { "Services", "Diag (*#801#)", "ADB / MTP Tools", "Flash / Scatter" };
                case BrandTab.MediaTek:
                    return new[] { "Services", "Flash (Scatter)", "BROM / Preloader", "ADB / Fastboot" };
                case BrandTab.Samsung:
                    return new[] { "Flash (Odin)", "Download / CSC", "Service EDL", "Adb Tools / MTP" };
                case BrandTab.Vivo:
                    return new[] { "Services", "Diag (*#558#)", "Fastboot / ADB" };
                case BrandTab.Unisoc:
                    return new[] { "DIAG Tools", "Services", "Flash (.pac)" };
                case BrandTab.Rockchip:
                    return new[] { "Services", "Loader / Fastboot" };
                case BrandTab.GooglePixel:
                    return new[] { "Fastboot / Factory", "Root / Boot", "ADB Services" };
                default:
                    return new[] { "Services" };
            }
        }

        private static Border NavigationTab(string label, bool active, int padding, Action select)
        {
            var tab = new Border
            {
                Padding = new Thickness(padding, 10, padding, 10), Margin = new Thickness(0, 0, 1, 1),
                BorderThickness = new Thickness(1, 1, 1, 2), Cursor = Cursors.Hand, Focusable = true,
                Child = new TextBlock { Text = label, FontSize = 12.25, VerticalAlignment = VerticalAlignment.Center }
            };
            System.Windows.Automation.AutomationProperties.SetName(tab, label);
            tab.MouseLeftButtonDown += (s, e) => { tab.Focus(); select(); e.Handled = true; };
            tab.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter && e.Key != Key.Space) return;
                e.Handled = true;
                select();
            };
            tab.IsKeyboardFocusedChanged += (s, e) => ((TextBlock)tab.Child).TextDecorations =
                tab.IsKeyboardFocused ? TextDecorations.Underline : null;
            PaintTab(tab, active);
            return tab;
        }

        private static void PaintTab(Border tab, bool active)
        {
            tab.Background = active ? Brushes.White : B(ColTabInactive);
            tab.BorderBrush = active ? (Brush)new LinearGradientBrush(new GradientStopCollection {
                new GradientStop(C("#BFC8CD"), 0.92), new GradientStop(C("#1687C9"), 0.93) }, 90) : B(ColTabInactive);
            ((TextBlock)tab.Child).Foreground = active ? B("#151B20") : Brushes.White;
        }

        private void UpdateBrandTabStyles()
        {
            foreach (var kv in _brandTabBorders)
            {
                PaintTab(kv.Value, kv.Key == _activeBrand);
            }
        }

        private void RebuildSubTabs()
        {
            _subTabStrip.Children.Clear();
            foreach (var sub in GetSubTabsForBrand(_activeBrand))
            {
                bool active = sub == _activeSubTab;
                string captured = sub;
                var border = NavigationTab(sub, active, 11, () =>
                {
                    if (_activeSubTab == captured) return;
                    _activeSubTab = captured;
                    foreach (Border other in _subTabStrip.Children) PaintTab(other, ((TextBlock)other.Child).Text == captured);
                    RenderRightWorkspace();
                });
                _subTabStrip.Children.Add(border);
            }
        }

        private void SetWorkspace(UIElement content, bool reflow = false)
        {
            _rightWorkspace.Child = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = reflow ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto,
                Content = content
            };
        }

        private void RenderRightWorkspace()
        {
            _updatePortStatus = null;
            _clearTargetInputs = null;
            _fastbootTable = null;
            if (_activeBrand == BrandTab.Qualcomm && _activeSubTab == "General") { RenderQualcommGeneral(); return; }
            if (_activeBrand == BrandTab.Xiaomi && _activeSubTab == "Xiaomi Special") { RenderXiaomiSpecialWorkspace(); return; }
            if (_activeBrand == BrandTab.Xiaomi && _activeSubTab == "Fastboot") { RenderXiaomiFastbootWorkspace(); return; }
            if (_activeBrand == BrandTab.Huawei && _activeSubTab != "Service EDL") { RenderHuaweiWorkspace(); return; }
            if (_activeBrand == BrandTab.MediaTek && _activeSubTab == "BROM / Preloader")
            {
                SetWorkspace(BuildPortScanner(true), true);
                return;
            }
            if ((_activeBrand == BrandTab.MediaTek && _activeSubTab == "Services") || (_activeBrand == BrandTab.Xiaomi && _activeSubTab == "MediaTek")) { RenderMediaTekWorkspace(); return; }
            if (_activeSubTab == "Adb Toolkit" || _activeSubTab == "Fastboot Toolkit" ||
                _activeSubTab == "ADB / Fastboot" || _activeSubTab == "Fastboot / ADB")
            {
                RenderTransportToolkit(_activeSubTab.StartsWith("Fastboot"), _activeSubTab.Contains("/"));
                return;
            }
            if (_activeSubTab == "Sideload Toolkit") { SetWorkspace(BuildNestedMiAssistantView(), true); return; }
            if (_activeSubTab == "EDL Service" || _activeSubTab == "Service EDL")
            {
                var edl = new StackPanel();
                edl.Children.Add(BuildPortScanner(false));
                edl.Children.Add(BuildScatterOrXmlInspector(false));
                SetWorkspace(edl, true);
                return;
            }
            if (_activeSubTab == "Root / Boot") { RenderRootWorkspace(); return; }
            if (_activeSubTab.Contains("XML") || _activeSubTab == "Flash EDL" || _activeSubTab.Contains("Scatter")) { RenderFirmwareInspectorWorkspace(_activeSubTab.Contains("Scatter")); return; }
            if (_activeSubTab == "Flash (Odin)") { RenderSamsungOdinInspectorWorkspace(); return; }
            if (_activeSubTab == "Flash (.pac)") { RenderUnisocPacWorkspace(); return; }
            if (_activeSubTab == "Download / CSC") { RenderSamsungCscDownloadWorkspace(); return; }
            if (_activeSubTab.Contains("DIAG") || _activeSubTab.Contains("Diag")) { RenderDiagBrandWorkspace(); return; }
            if (_activeSubTab.Contains("Fastboot")) { RenderTransportToolkit(true, false); return; }

            RenderBrandSpecificRadioWorkspace();
        }

        private void RenderXiaomiSpecialWorkspace()
        {
            var mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topSplit = new Grid { Margin = new Thickness(0, 10, 0, 3) };
            topSplit.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            topSplit.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            topSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(264) });
            topSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            topSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var leftCard = new Border { BorderBrush = B("#D0D0D0"), BorderThickness = new Thickness(1), Background = Brushes.White, Padding = new Thickness(6) };
            var imeiPanel = new StackPanel();
            var originalCheck = new CheckBox
            {
                Content = new TextBlock { Text = "I confirm the original factory IMEI", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = B("#964308") },
                Margin = new Thickness(0, 2, 0, 15),
                ToolTip = "Only restore this device's own original factory IMEI. Pre-write NV 550 backup is saved automatically."
            };
            imeiPanel.Children.Add(originalCheck);

            var qcomModeCombo = new ComboBox { Height = 25, Margin = new Thickness(0, 0, 0, 7), FontSize = 12 };
            qcomModeCombo.Items.Add("QCOM (NV 1 / NV 2)");
            qcomModeCombo.Items.Add("QCOM (Legacy / Default)");
            qcomModeCombo.ToolTip = "NV array names do not identify physical SIM slots.";
            qcomModeCombo.SelectedIndex = 0;
            imeiPanel.Children.Add(qcomModeCombo);

            TextBox imei1Box, imei2Box;
            TextBlock imei1Count, imei2Count;
            CheckBox imei1Chk, imei2Chk;
            Border imei1Border, imei2Border;

            imeiPanel.Children.Add(CreateDiagImeiRow("IMEI (NV 1)", out imei1Box, out imei1Count, out imei1Chk, out imei1Border));
            imeiPanel.Children.Add(CreateDiagImeiRow("IMEI (NV 2)", out imei2Box, out imei2Count, out imei2Chk, out imei2Border));

            var imeiHint = new TextBlock { FontSize = 11, Foreground = B("#B91C1C"), TextWrapping = TextWrapping.Wrap };
            imeiPanel.Children.Add(imeiHint);

            var wrenchIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M14.7,6.3a1,1 0 0,0 0,1.4l1.6,1.6a1,1 0 0,0 1.4,0l3.77,-3.77a6,6 0 0,1 -7.94,7.94l-6.91,6.91a2.12,2.12 0 0,1 -3,-3l6.91,-6.91a6,6 0 0,1 7.94,-7.94l-3.76,3.76z"),
                Fill = B("#888888"),
                Width = 12,
                Height = 12,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var repairContent = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            repairContent.Children.Add(wrenchIcon);
            repairContent.Children.Add(new TextBlock { Text = "Repair [Diag]", VerticalAlignment = VerticalAlignment.Center });
            var repairButton = new Button { Content = repairContent, Height = 27, Style = StyleBlue, FontSize = 12.25, Padding = new Thickness(6, 1, 6, 1), IsEnabled = false };

            Action updateRepair = () =>
            {
                bool legacyMode = qcomModeCombo.SelectedIndex == 1;
                imei2Chk.IsEnabled = !legacyMode;
                if (legacyMode) imei2Chk.IsChecked = false;

                imei1Box.IsEnabled = imei1Chk.IsChecked == true;
                imei2Box.IsEnabled = !legacyMode && imei2Chk.IsChecked == true;

                var errors = new List<string>();
                Func<TextBox, TextBlock, CheckBox, Border, bool> updateRow = (box, cnt, chk, bdr) =>
                {
                    string raw = box.Text ?? "";
                    cnt.Text = raw.Length + "/15";
                    bool ok = OutputParsers.IsValidImei(raw);
                    bool active = chk.IsChecked == true && chk.IsEnabled;
                    string error = active ? OutputParsers.ImeiInputError(raw) : "";
                    box.Foreground = active ? B("#111111") : B("#9CA3AF");
                    if (!active)
                    {
                        bdr.Background = B("#F3F4F6");
                        bdr.BorderBrush = B("#D1D5DB");
                        cnt.Foreground = B("#9CA3AF");
                    }
                    else if (error.Length > 0)
                    {
                        errors.Add(box.ToolTip + ": " + error);
                        bdr.Background = Brushes.White;
                        bdr.BorderBrush = B("#D32F2F");
                        cnt.Foreground = B("#B91C1C");
                    }
                    else if (ok)
                    {
                        bdr.Background = Brushes.White;
                        bdr.BorderBrush = B("#1B8A5A");
                        cnt.Foreground = B("#1B8A5A");
                    }
                    else
                    {
                        bdr.Background = Brushes.White;
                        bdr.BorderBrush = B(ColBluePrimary);
                        cnt.Foreground = B("#888888");
                    }
                    return !active || ok;
                };

                bool row1Valid = updateRow(imei1Box, imei1Count, imei1Chk, imei1Border);
                bool row2Valid = updateRow(imei2Box, imei2Count, imei2Chk, imei2Border);
                int checkedCount = (imei1Chk.IsChecked == true ? 1 : 0) + (imei2Chk.IsEnabled && imei2Chk.IsChecked == true ? 1 : 0);
                bool termsOk = originalCheck.IsChecked == true;
                bool duplicate = checkedCount == 2 && imei1Box.Text == imei2Box.Text;
                bool ready = termsOk && qcomModeCombo.SelectedIndex >= 0 && checkedCount > 0 && row1Valid && row2Valid && !duplicate;
                repairButton.IsEnabled = ready;
                wrenchIcon.Fill = ready ? Brushes.White : B("#888888");

                imeiHint.Text = duplicate && row1Valid ? "The two IMEIs must differ." : string.Join(Environment.NewLine, errors);
                imeiHint.Visibility = imeiHint.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            };

            Action clearInputs = () =>
            {
                originalCheck.IsChecked = false;
                imei1Chk.IsChecked = false;
                imei2Chk.IsChecked = false;
                imei1Box.Clear();
                imei2Box.Clear();
                // Undo must not recover a previous device's identifiers.
                imei1Box.IsUndoEnabled = imei2Box.IsUndoEnabled = false;
                imei1Box.IsUndoEnabled = imei2Box.IsUndoEnabled = true;
                updateRepair();
            };
            _clearTargetInputs = clearInputs;
            qcomModeCombo.SelectionChanged += (s, e) =>
            {
                imei1Box.ToolTip = imei1Chk.ToolTip = qcomModeCombo.SelectedIndex == 1 ? "IMEI (Default)" : "IMEI (NV 1)";
                clearInputs();
            };
            originalCheck.Checked += (s, e) => updateRepair();
            originalCheck.Unchecked += (s, e) => updateRepair();
            imei1Box.TextChanged += (s, e) => updateRepair();
            imei2Box.TextChanged += (s, e) => updateRepair();
            imei1Chk.Checked += (s, e) => { updateRepair(); imei1Box.Focus(); };
            imei1Chk.Unchecked += (s, e) => updateRepair();
            imei2Chk.Checked += (s, e) => { updateRepair(); imei2Box.Focus(); };
            imei2Chk.Unchecked += (s, e) => updateRepair();
            updateRepair();

            repairButton.Click += async (s, e) =>
            {
                if (!repairButton.IsEnabled || originalCheck.IsChecked != true)
                {
                    AppendLogRaw("#D32F2F", "Repair blocked. Check the selected fields and confirmation.");
                    return;
                }
                var slots = new List<KeyValuePair<int, string>>();
                bool legacyMode = qcomModeCombo.SelectedIndex == 1;
                if (imei1Chk.IsChecked == true)
                    slots.Add(new KeyValuePair<int, string>(legacyMode ? -1 : 0, imei1Box.Text));
                if (!legacyMode && imei2Chk.IsChecked == true)
                    slots.Add(new KeyValuePair<int, string>(1, imei2Box.Text));
                await RepairOriginalImeiSlotsAsync(slots);
            };
            var cardContent = new DockPanel();
            var hardwareTest = CreateDftBlueButton("Hardware Test (CIT)", 26, "\uE90F");
            hardwareTest.Click += async (s, e) => await OpenHardwareTestAsync();
            hardwareTest.Margin = new Thickness(0, 6, 0, 5);
            DockPanel.SetDock(repairButton, Dock.Bottom);
            cardContent.Children.Add(repairButton);
            DockPanel.SetDock(hardwareTest, Dock.Bottom);
            cardContent.Children.Add(hardwareTest);
            cardContent.Children.Add(imeiPanel);
            leftCard.Child = cardContent;
            Grid.SetColumn(leftCard, 0);
            topSplit.Children.Add(leftCard);

            var rightToolsStack = new StackPanel();
            rightToolsStack.Children.Add(BuildOperationMode());

            var gbTools = CreateDftGroupBox("Tools");
            gbTools.Margin = new Thickness(0, 4, 0, 0);
            var g1 = CreateTwoColumnBlueGrid();
            AddSmartTestButton(g1);
            AddGridBtn(g1, 0, 1, "Enable Diag(new)", async () => await RunGuardedAdbAction("adb_enable_diag_new", "Enable Diag(new)"), "\uE7E8");
            var noRootMenu = new ContextMenu();
            var noRootDiag = AddGridBtn(g1, 1, 0, "Enable Diag(No Root)  ▾", () => noRootMenu.IsOpen = true, "\uE7E8");
            noRootDiag.ToolTip = "Open Xiaomi hardware tests or use a local helper.";
            noRootMenu.PlacementTarget = noRootDiag;
            noRootMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            AddMenuItem(noRootMenu, "Hardware Test (CIT)", async () => await OpenHardwareTestAsync());
            AddMenuItem(noRootMenu, "Smart Test Config", async () => await OpenSmartTestAsync());
            AddMenuItem(noRootMenu, "Auto (MIUI / HyperOS)", async () => await OpenSmartTestAsync());
            AddMenuItem(noRootMenu, "Install local MiDiag APK...", async () => await InstallLocalMiDiagAsync());
            AddMenuItem(noRootMenu, "Open *#*#717717#*#*", async () => await RunGuardedAdbAction("adb_enable_diag_dialer", "Open Xiaomi DIAG dialer"));
            AddMenuItem(noRootMenu, "Open *#*#73694364#*#*", async () => await RunGuardedAdbAction("adb_enable_diag_hyperos_dialer", "Open HyperOS DIAG dialer"));
            noRootDiag.ContextMenu = noRootMenu;

            var rebootBtn = CreateDftBlueButton("Reboot Options  ▾", 26, "\uE72C");
            rebootBtn.Margin = new Thickness(0, 0, 0, 4);
            var rebootMenu = new ContextMenu();
            AddMenuItem(rebootMenu, "Reboot Normal System (ADB)", async () => await RunGuardedAdbAction("adb_reboot_system", "Reboot System"));
            AddMenuItem(rebootMenu, "Reboot Recovery / Mi Assistant (ADB)", async () => await RunGuardedAdbAction("adb_reboot_recovery", "Reboot Recovery"));
            AddMenuItem(rebootMenu, "Reboot Bootloader / Fastboot (ADB)", async () => await RunGuardedAdbAction("adb_reboot_bootloader", "Reboot Bootloader"));
            AddMenuItem(rebootMenu, "Reboot Fastbootd (ADB)", async () => await RunGuardedAdbAction("adb_reboot_fastbootd", "Reboot Fastbootd"));
            AddMenuItem(rebootMenu, "Reboot Sideload (ADB)", async () => await RunGuardedAdbAction("adb_reboot_sideload", "Reboot Sideload"));
            AddMenuItem(rebootMenu, "Reboot Qualcomm EDL [9008] (ADB)", async () => await RunGuardedAdbAction("adb_reboot_edl", "Reboot EDL 9008"));
            AddMenuItem(rebootMenu, "Reboot System from Fastboot", async () => await RunGuardedFastbootAction("fastboot_reboot", "Fastboot -> Reboot System"));
            rebootBtn.ContextMenu = rebootMenu;
            rebootBtn.Click += (s, e) => { rebootMenu.PlacementTarget = rebootBtn; rebootMenu.IsOpen = true; };
            Grid.SetRow(rebootBtn, 1);
            Grid.SetColumn(rebootBtn, 2);
            g1.Children.Add(rebootBtn);

            gbTools.Content = g1;
            rightToolsStack.Children.Add(gbTools);

            var gbTwrp = CreateDftGroupBox("TWRP Mode");
            gbTwrp.Margin = new Thickness(0, 5, 0, 0);
            var g2 = CreateTwoColumnBlueGrid();
            var wipe = AddGridBtn(g2, 0, 0, "Wipe EFS", null, "\uE74D");
            var wipeAdb = AddGridBtn(g2, 1, 0, "Wipe EFS(adb) New", null, "\uE74D");
            foreach (var unsupported in new[] { wipe, wipeAdb })
            {
                unsupported.IsEnabled = false;
                unsupported.ToolTip = "Unavailable. OpenDFT has no verified EFS reset method for this device.";
                ToolTipService.SetShowOnDisabled(unsupported, true);
            }
            AddGridBtn(g2, 0, 1, "Root / Boot", () => { _activeSubTab = "Root / Boot"; RebuildSubTabs(); RenderRightWorkspace(); }, "\uE90F");
            AddGridBtn(g2, 1, 1, "Backup EFS", async () => await RecoveryImageAsync(false), "\uE74E");
            AddGridBtn(g2, 2, 0, "Backup Device Props", async () => await ExportDiagnosticSnapshotAsync(), "\uE74E")
                .ToolTip = "Saves raw system properties to Backups. May include personal identifiers.";
            AddGridBtn(g2, 2, 1, "Restore EFS", async () => await RecoveryImageAsync(true), "\uE896");
            gbTwrp.Content = g2;
            rightToolsStack.Children.Add(gbTwrp);

            Grid.SetColumn(rightToolsStack, 2);
            topSplit.Children.Add(rightToolsStack);
            topSplit.SizeChanged += (s, e) =>
            {
                bool stacked = e.NewSize.Width < 562;
                topSplit.ColumnDefinitions[0].Width = new GridLength(e.NewSize.Width < 612 ? 236 : e.NewSize.Width < 660 ? 264 : 280);
                Grid.SetColumnSpan(leftCard, stacked ? 3 : 1);
                Grid.SetRow(rightToolsStack, stacked ? 1 : 0);
                Grid.SetColumn(rightToolsStack, stacked ? 0 : 2);
                Grid.SetColumnSpan(rightToolsStack, stacked ? 3 : 1);
            };

            Grid.SetRow(topSplit, 0);
            mainGrid.Children.Add(topSplit);

            var bottomGrid = new Grid();
            bottomGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            bottomGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var nestedWrap = new WrapPanel { Orientation = Orientation.Horizontal, Background = Brushes.White };
            var nestedHost = new Border { BorderBrush = B(ColTabBorder), BorderThickness = new Thickness(1), Padding = new Thickness(8), Background = Brushes.White };
            var tabNames = new List<string> { "Security Tools", "QCN Tool", "Mi Asistan" };
            if (!tabNames.Contains(_activeNestedTab)) tabNames.Add(_activeNestedTab);
            foreach (var nt in tabNames)
            {
                bool active = nt == _activeNestedTab;
                string cap = nt;
                var nb = NavigationTab(nt, active, 14, () =>
                {
                    if (_activeNestedTab == cap) return;
                    _activeNestedTab = cap;
                    foreach (Border other in nestedWrap.Children) PaintTab(other, ((TextBlock)other.Child).Text == cap);
                    ShowNestedView(nestedHost);
                });
                nestedWrap.Children.Add(nb);
            }
            Grid.SetRow(nestedWrap, 0);
            bottomGrid.Children.Add(nestedWrap);

            ShowNestedView(nestedHost);

            Grid.SetRow(nestedHost, 1);
            bottomGrid.Children.Add(nestedHost);
            Grid.SetRow(bottomGrid, 1);
            mainGrid.Children.Add(bottomGrid);

            SetWorkspace(mainGrid, true);
        }

        private void ShowNestedView(Border nestedHost)
        {
            if (_activeNestedTab == "Security Tools") nestedHost.Child = BuildNestedSecurityToolsView();
            else if (_activeNestedTab == "QCN Tool") nestedHost.Child = BuildNestedQcnToolView();
            else if (_activeNestedTab == "Mi Asistan") nestedHost.Child = BuildNestedMiAssistantView();
            else if (_activeNestedTab == "Partition / Slot") nestedHost.Child = BuildNestedPartitionsView();
            else nestedHost.Child = BuildNestedApkManagerView();
        }

        private void RenderXiaomiFastbootWorkspace()
        {
            var root = new StackPanel();
            var tabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            foreach (var name in new[] { "Services", "Fastboot Flash" })
            {
                bool active = name == _xiaomiFastbootNestedTab;
                string selected = name;
                var tab = NavigationTab(name, active, 12, () =>
                {
                    if (_xiaomiFastbootNestedTab == selected) return;
                    _xiaomiFastbootNestedTab = selected;
                    RenderXiaomiFastbootWorkspace();
                });
                tabs.Children.Add(tab);
            }
            root.Children.Add(tabs);
            if (_xiaomiFastbootNestedTab == "Services")
            {
                var services = new Grid();
                services.ColumnDefinitions.Add(new ColumnDefinition());
                services.ColumnDefinitions.Add(new ColumnDefinition());
                services.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                services.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var imagePanel = new StackPanel { Margin = new Thickness(0, 0, 8, 4) };
                var recovery = CreateDftGroupBox("Flash Recovery");
                var recoveryPanel = new StackPanel();
                var fileRow = new DockPanel { Margin = new Thickness(0, 2, 0, 7) };
                var selectFile = CreateDftBlueButton("Browse…", 26);
                selectFile.Width = 72;
                DockPanel.SetDock(selectFile, Dock.Right);
                fileRow.Children.Add(selectFile);
                var recoveryFile = new TextBox { IsReadOnly = true, Height = 26, Margin = new Thickness(0, 0, 5, 0), VerticalContentAlignment = VerticalAlignment.Center };
                fileRow.Children.Add(recoveryFile);
                recoveryPanel.Children.Add(fileRow);
                var flashRecovery = CreateDftBlueButton("Flash recovery", 27, "\uE898");
                string recoveryPath = null;
                flashRecovery.IsEnabled = false;
                _clearTargetInputs = () =>
                {
                    recoveryPath = null;
                    recoveryFile.Clear();
                    recoveryFile.ToolTip = null;
                    flashRecovery.IsEnabled = false;
                };
                selectFile.Click += (s, e) =>
                {
                    var dialog = new OpenFileDialog { Filter = "Recovery image (*.img)|*.img" };
                    if (!ChooseTargetFile(dialog, ActionTargetMode.Fastboot)) return;
                    recoveryFile.Text = Path.GetFileName(dialog.FileName);
                    recoveryPath = dialog.FileName;
                    recoveryFile.ToolTip = recoveryPath;
                    flashRecovery.IsEnabled = true;
                };
                flashRecovery.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_flash_partition",
                    "Flash recovery", partition: "recovery", localFile: recoveryPath);
                recoveryPanel.Children.Add(flashRecovery);
                recoveryPanel.Children.Add(new TextBlock { Text = "Use only on devices with a dedicated recovery partition.", TextWrapping = TextWrapping.Wrap, Foreground = B("#505960"), FontSize = 11, Margin = new Thickness(0, 5, 0, 0) });
                recovery.Content = recoveryPanel;
                imagePanel.Children.Add(recovery);
                var erase = CreateDftGroupBox("Erase partitions");
                var eraseRow = CreateTwoColumnBlueGrid();
                AddGridBtn(eraseRow, 0, 0, "Erase cache…", async () => await RunGuardedFastbootAction("fastboot_erase_partition", "Erase cache", partition: "cache")).Style = StyleGray;
                AddGridBtn(eraseRow, 0, 1, "Factory reset…", async () => await RunGuardedFastbootAction("fastboot_erase_partition", "Erase all userdata", partition: "userdata")).Style = StyleDanger;
                erase.Content = eraseRow;
                imagePanel.Children.Add(erase);
                services.Children.Add(imagePanel);
                var panel = CreateTwoColumnBlueGrid();
                AddGridBtn(panel, 0, 0, "Read Info", async () => await ReadFullFastbootAsync(), "\uE946");
                AddGridBtn(panel, 0, 1, "Scan PORT", async () => await RefreshAllConnectionsAsync(false), "\uE721");
                AddGridBtn(panel, 1, 0, "Fastboot reboot", async () => await RunGuardedFastbootAction("fastboot_reboot", "Reboot System"), "\uE72C");
                AddGridBtn(panel, 1, 1, "Reboot bootloader", async () => await RunGuardedFastbootAction("fastboot_reboot_bootloader", "Reboot Bootloader"), "\uE72C");
                AddGridBtn(panel, 2, 0, "Reboot recovery", async () => await RunGuardedFastbootAction("fastboot_reboot_recovery", "Reboot Recovery"), "\uE72C");
                AddGridBtn(panel, 2, 1, "Reboot fastbootd", async () => await RunGuardedFastbootAction("fastboot_reboot_fastbootd", "Reboot Fastbootd"), "\uE72C");
                AddGridBtn(panel, 3, 0, "Set Active slot A", async () => await RunGuardedFastbootAction("fastboot_set_active", "Set Active Slot A", targetSlot: "a"), "\uE90F");
                AddGridBtn(panel, 3, 1, "Set Active slot B", async () => await RunGuardedFastbootAction("fastboot_set_active", "Set Active Slot B", targetSlot: "b"), "\uE90F");
                AddGridBtn(panel, 4, 0, "Temp Boot (RAM)", async () => await BrowseAndTempBootImgAsync(), "\uE768");
                AddGridBtn(panel, 4, 1, "Fastboot Flash", () => { _xiaomiFastbootNestedTab = "Fastboot Flash"; RenderXiaomiFastbootWorkspace(); }, "\uE8B7");
                services.Children.Add(panel);
                services.SizeChanged += (s, e) =>
                {
                    bool stacked = e.NewSize.Width < 630;
                    Grid.SetColumnSpan(imagePanel, stacked ? 2 : 1);
                    Grid.SetRow(panel, stacked ? 1 : 0);
                    Grid.SetColumn(panel, stacked ? 0 : 1);
                    Grid.SetColumnSpan(panel, stacked ? 2 : 1);
                };
                root.Children.Add(services);
                SetWorkspace(root, true);
                return;
            }

            var flashBox = CreateDftGroupBox("Write firmware");
            var flashPanel = new StackPanel();
            flashPanel.Children.Add(new TextBlock { Text = "Firmware folder", FontSize = 11, Margin = new Thickness(0, 0, 0, 4) });
            var pathRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var choose = CreateDftBlueButton("...", 25);
            choose.Width = 42;
            DockPanel.SetDock(choose, Dock.Right);
            pathRow.Children.Add(choose);
            var pathBox = new TextBox { Height = 25, IsReadOnly = true, BorderBrush = B(ColBorderDark), Margin = new Thickness(0, 0, 5, 0) };
            pathRow.Children.Add(pathBox);
            flashPanel.Children.Add(pathRow);

            var fileList = new ListView { Height = 300, SelectionMode = SelectionMode.Single, BorderBrush = B(ColTabBorder), FontSize = 11 };
            var columns = new GridView();
            columns.Columns.Add(new GridViewColumn { Header = "Partition", Width = 135, DisplayMemberBinding = new System.Windows.Data.Binding("PartitionName") });
            columns.Columns.Add(new GridViewColumn { Header = "Type", Width = 65, DisplayMemberBinding = new System.Windows.Data.Binding("TypeOrSector") });
            columns.Columns.Add(new GridViewColumn { Header = "Path", Width = 310, DisplayMemberBinding = new System.Windows.Data.Binding("FileName") });
            columns.Columns.Add(new GridViewColumn { Header = "Size", Width = 70, DisplayMemberBinding = new System.Windows.Data.Binding("SizeOrSectors") });
            fileList.View = columns;
            choose.Click += (s, e) =>
            {
                var dialog = new OpenFileDialog { Filter = "Firmware files (*.img;*.bin;*.elf)|*.img;*.bin;*.elf|All files (*.*)|*.*", Title = "Select any file in the firmware folder" };
                if (!_pickFile(dialog)) return;
                fileList.Items.Clear();
                pathBox.Clear();
                try
                {
                    string folder = Path.GetDirectoryName(dialog.FileName);
                    var imagesSubdir = Path.Combine(folder, "images");
                    var files = Directory.EnumerateFiles(folder);
                    if (Directory.Exists(imagesSubdir)) files = files.Concat(Directory.EnumerateFiles(imagesSubdir));
                    pathBox.Text = folder;
                    foreach (var file in files.Where(p => new[] { ".img", ".bin", ".elf" }.Contains(Path.GetExtension(p).ToLowerInvariant())).OrderBy(p => p))
                    {
                        var info = new FileInfo(file);
                        fileList.Items.Add(new FirmwarePartEntry
                        {
                            PartitionName = Path.GetFileNameWithoutExtension(file),
                            TypeOrSector = info.Extension.TrimStart('.').ToUpperInvariant(),
                            FileName = file,
                            SizeOrSectors = string.Format("{0:0.0} MB", info.Length / 1048576.0)
                        });
                    }
                    AppendLogRaw(ColBluePrimary, "Firmware folder inspected: " + fileList.Items.Count + " files");
                }
                catch (Exception ex) { fileList.Items.Clear(); AppendLog("#D32F2F", "Firmware folder cannot be read: " + ex.Message); }
            };
            flashPanel.Children.Add(fileList);
            var flash = CreateDftBlueButton("Flash Selected Image", 27);
            flash.IsEnabled = false;
            _clearTargetInputs = () => fileList.SelectedIndex = -1;
            fileList.SelectionChanged += (s, e) =>
            {
                var item = fileList.SelectedItem as FirmwarePartEntry;
                flash.IsEnabled = item != null && string.Equals(Path.GetExtension(item.FileName), ".img", StringComparison.OrdinalIgnoreCase) &&
                    !SafetyGuard.IsCriticalPartition(item.PartitionName);
                flash.ToolTip = flash.IsEnabled ? "Confirm the image and destination before writing." : "Select one supported .img file. Critical partitions are protected.";
                ToolTipService.SetShowOnDisabled(flash, true);
            };
            flash.Margin = new Thickness(0, 6, 0, 0);
            flash.Click += async (s, e) =>
            {
                var selected = fileList.SelectedItems.Cast<FirmwarePartEntry>().ToList();
                if (selected.Count != 1) { AppendLog("#D32F2F", "Select exactly one .img file to flash."); return; }
                var item = selected[0];
                if (!string.Equals(Path.GetExtension(item.FileName), ".img", StringComparison.OrdinalIgnoreCase))
                { AppendLog("#D32F2F", "Only .img files can be flashed from this view."); return; }
                await RunGuardedFastbootAction("fastboot_flash_partition", "Flash " + item.PartitionName, partition: item.PartitionName, localFile: item.FileName);
            };
            flashPanel.Children.Add(flash);
            flashBox.Content = flashPanel;
            root.Children.Add(flashBox);
            SetWorkspace(root, true);
        }

        // Exact layout from screen_huawei.png (final_step_10.png)!
        private void RenderHuaweiWorkspace()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Nested Services | Flash
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Phone Model : Auto
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // GroupBox Service

            var nestedWrap = new WrapPanel { Orientation = Orientation.Horizontal, Background = Brushes.White, Margin = new Thickness(0, 0, 0, 8) };
            foreach (var nt in new[] { "Services", "Flash" })
            {
                bool active = nt == _huaweiNestedTab;
                var nb = new Border { Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 2, 0), Background = B(active ? "#FFFFFF" : ColTabInactive), BorderBrush = active ? B(ColTabBorder) : B(ColTabInactive), BorderThickness = new Thickness(1, 1, 1, 0), Cursor = Cursors.Hand, Child = new TextBlock { Text = nt, FontSize = 11, Foreground = B(active ? "#222222" : "#FFFFFF") } };
                string cap = nt;
                nb.MouseLeftButtonDown += (s, e) => { _huaweiNestedTab = cap; RenderHuaweiWorkspace(); };
                nestedWrap.Children.Add(nb);
            }
            Grid.SetRow(nestedWrap, 0);
            grid.Children.Add(nestedWrap);

            if (_huaweiNestedTab == "Flash")
            {
                grid.RowDefinitions[1].Height = new GridLength(1, GridUnitType.Star);
                var p = BuildNestedPartitionsView();
                Grid.SetRow(p, 1);
                grid.Children.Add(p);
                SetWorkspace(grid);
                return;
            }

            var modelRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            modelRow.Children.Add(new TextBlock { Text = "Phone Model :  ", VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 });
            var hwCombo = new ComboBox { Height = 24, FontSize = 11 };
            hwCombo.Items.Add("Auto");
            foreach (var m in DeviceDatabase.FilterModels("Huawei", "")) hwCombo.Items.Add(m.DisplayText);
            hwCombo.SelectedIndex = 0;
            modelRow.Children.Add(hwCombo);
            Grid.SetRow(modelRow, 1);
            grid.Children.Add(modelRow);

            var gb = CreateDftGroupBox("Service");
            var inner = new StackPanel();
            inner.Children.Add(CreateRadioOperationGrid(new[]
            {
                Tuple.Create("adb_read", "Read Information"),
                Tuple.Create("fb_read", "Fastboot Read Info"),
                Tuple.Create("adb_avb", "Read Bootloader State"),
                Tuple.Create("hw_diag", "Enable Diag (*#*#2846579#*#*)"),
                Tuple.Create("adb_radio", "Read Baseband / SIM"),
                Tuple.Create("adb_parts", "Read Partitions (df -h)"),
                Tuple.Create("fb_slot_a", "Set Slot (A)"),
                Tuple.Create("fb_slot_b", "Set Slot (B)"),
                Tuple.Create("adb_reb_rec", "Reboot Recovery / eRecovery"),
                Tuple.Create("adb_reb_bl", "Reboot Bootloader"),
                Tuple.Create("adb_reb_edl", "Reboot EDL (Qualcomm)"),
                Tuple.Create("ports_scan", "Scan COM / USB Ports")
            }));

            var startBtn = CreateDftBlueButton("Start", 30);
            startBtn.Margin = new Thickness(0, 8, 0, 0);
            startBtn.Click += async (s, e) => await ExecuteSelectedRadioOpAsync();
            inner.Children.Add(startBtn);
            gb.Content = inner;
            Grid.SetRow(gb, 2);
            grid.Children.Add(gb);

            SetWorkspace(grid);
        }

        // Exact layout from screen_mediatek.png!
        private void RenderMediaTekWorkspace()
        {
            _fastbootTable = null;
            var stack = new StackPanel();

            var nestedWrap = new WrapPanel { Orientation = Orientation.Horizontal, Background = Brushes.White, Margin = new Thickness(0, 0, 0, 8) };
            foreach (var nt in new[] { "Services", "Flash" })
            {
                bool active = nt == _mtkNestedTab;
                var nb = new Border { Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 2, 0), Background = B(active ? "#FFFFFF" : ColTabInactive), BorderBrush = active ? B(ColTabBorder) : B(ColTabInactive), BorderThickness = new Thickness(1, 1, 1, 0), Cursor = Cursors.Hand, Child = new TextBlock { Text = nt, FontSize = 11, Foreground = B(active ? "#222222" : "#FFFFFF") } };
                string cap = nt;
                nb.MouseLeftButtonDown += (s, e) => { _mtkNestedTab = cap; RenderMediaTekWorkspace(); };
                nestedWrap.Children.Add(nb);
            }
            if (_activeBrand == BrandTab.Xiaomi) stack.Children.Add(nestedWrap);

            if (_activeBrand == BrandTab.Xiaomi && _mtkNestedTab == "Flash")
            {
                _updatePortStatus = null;
                stack.Children.Add(BuildScatterOrXmlInspector(isScatter: true));
                SetWorkspace(stack);
                return;
            }

            var gbSet = CreateDftGroupBox("Settings");
            gbSet.Margin = new Thickness(0, 0, 0, 8);
            var setStack = new StackPanel();
            setStack.Children.Add(BuildPortScanner(true));

            var modRow = new DockPanel();
            modRow.Children.Add(new TextBlock { Text = "Phone Model: ", VerticalAlignment = VerticalAlignment.Center, FontSize = 11 });
            var search = new TextBox { Width = 94, Height = 23, FontSize = 11, Margin = new Thickness(0, 0, 5, 0),
                VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Search model, code or chipset" };
            modRow.Children.Add(search);
            var mtkCombo = new ComboBox { Height = 23, FontSize = 11, DisplayMemberPath = "DisplayText" };
            var modelInfo = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
            mtkCombo.SelectionChanged += (s, e) =>
            {
                var match = mtkCombo.SelectedItem as DeviceModelSpec;
                modelInfo.Text = match == null ? "" : match.Chipset + "  |  " + match.BootloaderKeys;
            };
            Action filter = () =>
            {
                var models = DeviceDatabase.MediaTekModels(_activeBrand == BrandTab.Xiaomi, search.Text);
                var items = models.Select(m => (object)m).ToList();
                if (string.IsNullOrWhiteSpace(search.Text)) items.Insert(0, new { DisplayText = "Auto" });
                mtkCombo.ItemsSource = items;
                mtkCombo.IsEnabled = items.Count != 0;
                if (items.Count == 0) modelInfo.Text = "No matching MediaTek model.";
                else mtkCombo.SelectedIndex = 0;
            };
            search.TextChanged += (s, e) => filter();
            filter();
            modRow.Children.Add(mtkCombo);
            setStack.Children.Add(modRow);
            setStack.Children.Add(modelInfo);
            gbSet.Content = setStack;
            stack.Children.Add(gbSet);

            var gbOps = CreateDftGroupBox("Services");
            var opsStack = new StackPanel();
            opsStack.Children.Add(CreateRadioOperationGrid(new[]
            {
                Tuple.Create("adb_read", "Read Information (ADB)"),
                Tuple.Create("fb_read", "Read Information (Fastboot)"),
                Tuple.Create("ports_scan", "Scan MTK BROM / Preloader Port"),
                Tuple.Create("adb_boot_layout", "Check Boot Layout"),
                Tuple.Create("adb_avb", "Check Bootloader / Vbmeta State"),
                Tuple.Create("adb_radio", "Read Baseband / SIM Status"),
                Tuple.Create("adb_parts", "Mounted Storage (ADB)"),
                Tuple.Create("fb_parts", "Partition Manager (Fastboot)"),
                Tuple.Create("fb_slots", "Slot Status (Fastboot)"),
                Tuple.Create("adb_reb_rec", "Reboot Recovery"),
                Tuple.Create("adb_reb_bl", "Reboot Bootloader"),
                Tuple.Create("adb_shot", "Capture Screenshot"),
                Tuple.Create("adb_logcat", "Logcat Crash Errors"),
                Tuple.Create("nvpair_backup", "Backup NVRAM + NVDATA"),
                Tuple.Create("nvpair_restore", "Restore NVRAM + NVDATA"),
                Tuple.Create("nvpair_verify", "Verify NVRAM + NVDATA"),
                Tuple.Create("nvram_backup", "Backup NVRAM (TWRP)"),
                Tuple.Create("nvram_restore", "Restore NVRAM (TWRP)"),
                Tuple.Create("nvram_verify", "Verify NVRAM Backup"),
                Tuple.Create("nvdata_backup", "Backup NVDATA (TWRP)"),
                Tuple.Create("nvdata_restore", "Restore NVDATA (TWRP)"),
                Tuple.Create("nvdata_verify", "Verify NVDATA Backup"),
                Tuple.Create("adb_dis_upd", "Disable Update (Xiaomi)"),
                Tuple.Create("adb_en_upd", "Enable Update (Xiaomi)"),
                Tuple.Create("fb_slot_a", "Set Slot (A)"),
                Tuple.Create("fb_slot_b", "Set Slot (B)")
            }));
            _radioOps["nvram_backup"].ToolTip = "Requires a rooted TWRP recovery with a standalone NVRAM image.";
            _radioOps["nvram_restore"].ToolTip = "Restore this phone's OpenDFT NVRAM .ab and .binding in TWRP. A recovery copy is saved first.";
            _radioOps["nvram_verify"].ToolTip = "Check the .ab and .binding files on this PC without connecting a phone.";
            _radioOps["nvdata_backup"].ToolTip = "Requires root ADB in TWRP and a standalone NVDATA image or uncompressed EXT4 file backup.";
            _radioOps["nvdata_restore"].ToolTip = "Restore this phone's NVDATA from its OpenDFT .ab and .binding files. A recovery copy is saved first.";
            _radioOps["nvdata_verify"].ToolTip = _radioOps["nvram_verify"].ToolTip;
            _radioOps["nvpair_backup"].ToolTip = "Save NVRAM and NVDATA together. Supports raw images and uncompressed EXT4 NVDATA.";
            _radioOps["nvpair_restore"].ToolTip = "Restore both partitions from one same-device archive. Saves a recovery copy first.";
            _radioOps["nvpair_verify"].ToolTip = _radioOps["nvram_verify"].ToolTip;
            Action updateServices = () =>
            {
                var model = mtkCombo.SelectedItem as DeviceModelSpec;
                bool xiaomi = model != null ? model.Brand == "Xiaomi" : _activeBrand == BrandTab.Xiaomi && mtkCombo.IsEnabled;
                foreach (var key in new[] { "adb_dis_upd", "adb_en_upd" })
                {
                    if (!xiaomi && _radioOps[key].IsChecked == true) _radioOps["adb_read"].IsChecked = true;
                    _radioOps[key].IsEnabled = xiaomi;
                }
            };
            mtkCombo.SelectionChanged += (s, e) => updateServices();
            search.TextChanged += (s, e) => updateServices();
            updateServices();
            var startBtn = CreateDftBlueButton("Start", 29);
            startBtn.Margin = new Thickness(0, 8, 0, 0);
            startBtn.Click += async (s, e) => await ExecuteSelectedRadioOpAsync();
            opsStack.Children.Add(startBtn);
            gbOps.Content = opsStack;
            stack.Children.Add(gbOps);
            _fastbootTable = new ListView { Height = 196, Visibility = Visibility.Collapsed };
            stack.Children.Add(_fastbootTable);
            SetWorkspace(stack, true);
        }

        private void RenderSamsungOdinInspectorWorkspace()
        {
            var stack = new StackPanel();
            var gb = CreateDftGroupBox("Odin Package (BL / AP / CP / CSC)");
            var sp = new StackPanel();
            var results = new ListBox { Height = 280, FontSize = 12 };

            var btnRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var browseTar = CreateDftBlueButton("Inspect TAR / TAR.MD5", 26);
            browseTar.Width = 220;
            browseTar.Margin = new Thickness(0, 0, 8, 0);
            browseTar.Click += async (s, e) => await InspectFirmwareAsync(results, false);
            btnRow.Children.Add(browseTar);

            var rebDl = CreateDftBlueButton("Reboot Download Mode (ADB)", 25);
            rebDl.Width = 190;
            rebDl.Click += async (s, e) => await RunGuardedAdbAction("adb_reboot_download", "Samsung Reboot Download Mode");
            btnRow.Children.Add(rebDl);
            sp.Children.Add(btnRow);

            sp.Children.Add(results);

            gb.Content = sp;
            stack.Children.Add(gb);
            SetWorkspace(stack, true);
        }

        private void RenderSamsungCscDownloadWorkspace()
        {
            var stack = new StackPanel();
            var gb = CreateDftGroupBox("Samsung Download / CSC / Knox State");
            var sp = new StackPanel();

            var modRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            modRow.Children.Add(new TextBlock { Text = "Samsung Model :  ", VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 });
            var samCombo = new ComboBox { Height = 24, FontSize = 11 };
            foreach (var m in DeviceDatabase.FilterModels("Samsung", "")) samCombo.Items.Add(m.DisplayText);
            samCombo.SelectedIndex = 0;
            modRow.Children.Add(samCombo);
            sp.Children.Add(modRow);

            var btnRow = new WrapPanel { Orientation = Orientation.Horizontal };
            var readSamBtn = CreateDftBlueButton("Read Samsung CSC & Knox State (ADB)", 26);
            readSamBtn.Width = 240;
            readSamBtn.Margin = new Thickness(0, 0, 8, 6);
            readSamBtn.Click += async (s, e) => await ReadFullInfoAdbAsync();
            btnRow.Children.Add(readSamBtn);

            var testMenuBtn = CreateDftBlueButton("Open Samsung *#0*# Test Menu (ADB)", 26);
            testMenuBtn.Width = 240;
            testMenuBtn.Margin = new Thickness(0, 0, 8, 6);
            testMenuBtn.Click += async (s, e) => await RunGuardedAdbAction("adb_samsung_test_menu", "Open Samsung *#0*# Test Menu");
            btnRow.Children.Add(testMenuBtn);

            var rebDlBtn = CreateDftBlueButton("Reboot Odin Download Mode (ADB)", 26);
            rebDlBtn.Width = 220;
            rebDlBtn.Margin = new Thickness(0, 0, 8, 6);
            rebDlBtn.Click += async (s, e) => await RunGuardedAdbAction("adb_reboot_download", "Reboot Samsung Download Mode");
            btnRow.Children.Add(rebDlBtn);
            sp.Children.Add(btnRow);

            gb.Content = sp;
            stack.Children.Add(gb);
            SetWorkspace(stack);
        }

        private void RenderUnisocPacWorkspace()
        {
            var stack = new StackPanel();
            var gb = CreateDftGroupBox("Unisoc Firmware (.pac)");
            var sp = new StackPanel();

            var results = new ListBox { Height = 280, FontSize = 12 };
            var pacBtn = CreateDftBlueButton("Inspect PAC / Check CRC", 26);
            pacBtn.Margin = new Thickness(0, 0, 0, 8);
            pacBtn.Click += async (s, e) => await InspectFirmwareAsync(results, true);
            sp.Children.Add(pacBtn);
            sp.Children.Add(results);
            gb.Content = sp;
            stack.Children.Add(gb);
            SetWorkspace(stack, true);
        }

        private async Task InspectFirmwareAsync(ListBox results, bool pac)
        {
            if (_isBusy || _isScanning) return;
            var dialog = new OpenFileDialog { Filter = pac ? "Unisoc PAC (*.pac)|*.pac" : "Samsung Odin TAR (*.tar;*.tar.md5)|*.tar;*.tar.md5" };
            if (!_pickFile(dialog) || _isBusy || _isScanning) return;
            string path = dialog.FileName;
            results.ItemsSource = null;
            StartOperationRaw(pac ? "Inspect PAC" : "Inspect Odin TAR", true);
            bool complete = false;
            try
            {
                var lines = await Task.Run(() =>
                {
                    if (!pac) return _service.InspectOdinTarHeaders(path);
                    using (var input = File.OpenRead(path)) return FirmwareInspector.InspectPac(input, () => _service.IsCancelled);
                });
                if (_service.IsCancelled) return;
                results.ItemsSource = lines;
                AppendLogField("File", Path.GetFileName(path));
                AppendLogField("Checks passed", pac ? "Header, file table, CRC1, CRC2" :
                    path.EndsWith(".tar.md5", StringComparison.OrdinalIgnoreCase) ? "TAR structure, MD5" : "TAR structure");
                complete = true;
            }
            catch (OperationCanceledException) { AppendLogRaw("#555555", "Inspection stopped."); }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private void RenderDiagBrandWorkspace()
        {
            var stack = new StackPanel();
            var gb = CreateDftGroupBox(_activeBrand + " — " + _activeSubTab);
            var sp = new StackPanel();
            if (_activeBrand == BrandTab.Qualcomm)
            {
                stack.Children.Add(BuildOperationMode());
                var tools = CreateTwoColumnBlueGrid();
                AddSmartTestButton(tools);
                AddGridBtn(tools, 0, 1, "Enable Diag(new)", async () => await RunGuardedAdbAction("adb_enable_diag_new", "Enable Diag(new)"), "\uE7E8");
                AddGridBtn(tools, 1, 0, "Hardware Test (Xiaomi)", async () => await OpenHardwareTestAsync(), "\uE90F");
                AddGridBtn(tools, 1, 1, "Scan PORT", async () => await RefreshAllConnectionsAsync(false), "\uE721");
                gb.Content = tools;
                stack.Children.Add(gb);
                stack.Children.Add(BuildNestedQcnToolView());
                SetWorkspace(stack, true);
                return;
            }

            var row = new WrapPanel { Orientation = Orientation.Horizontal };
            var rBtn = CreateDftBlueButton("Read Baseband & Parsed Telephony", 26);
            rBtn.Width = 220;
            rBtn.Margin = new Thickness(0, 0, 8, 6);
            rBtn.Click += async (s, e) => await ReadRadioDiagAsync(requireDiag: false);
            row.Children.Add(rBtn);

            if (_activeBrand == BrandTab.OppoRealme)
            {
                var bOp = CreateDftBlueButton("Open *#801# Engineer Diag", 26);
                bOp.Width = 190;
                bOp.Margin = new Thickness(0, 0, 8, 6);
                bOp.Click += async (s, e) => await RunGuardedAdbAction("adb_enable_diag_oppo", "Open Oppo/OnePlus *#801# Diag");
                row.Children.Add(bOp);
            }
            else if (_activeBrand == BrandTab.Vivo)
            {
                var bVi = CreateDftBlueButton("Open *#558# Debug Port", 26);
                bVi.Width = 190;
                bVi.Margin = new Thickness(0, 0, 8, 6);
                bVi.Click += async (s, e) => await RunGuardedAdbAction("adb_enable_diag_vivo", "Open Vivo *#558# Diag");
                row.Children.Add(bVi);
            }
            if (_activeBrand == BrandTab.Unisoc)
                sp.Children.Add(BuildUsbScanner("Unisoc USB", "VID_1782"));
            else
            {
                var scanP = CreateDftBlueButton("Scan Windows COM Ports", 26);
                scanP.Width = 180;
                scanP.Margin = new Thickness(0, 0, 8, 6);
                scanP.Click += async (s, e) => await RefreshAllConnectionsAsync(quiet: false);
                row.Children.Add(scanP);
            }

            sp.Children.Add(row);
            gb.Content = sp;
            stack.Children.Add(gb);
            SetWorkspace(stack, true);
        }

        private UIElement BuildPortScanner(bool mediaTek)
        {
            return mediaTek ? BuildUsbScanner("MediaTek USB", "VID_0E8D")
                            : BuildUsbScanner("Qualcomm EDL (9008)", "VID_05C6&PID_9008");
        }

        private UIElement BuildUsbScanner(string label, string hardwareId)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var scan = CreateDftBlueButton("Scan " + label, 27, "\uE721");
            var status = new TextBlock { FontSize = 11.5, Margin = new Thickness(2, 5, 0, 2), TextWrapping = TextWrapping.Wrap };
            Action report = () =>
            {
                var ports = _comPorts.Where(port =>
                    (port.PnpDeviceId ?? "").IndexOf(hardwareId, StringComparison.OrdinalIgnoreCase) >= 0)
                    .Select(port => port.DisplayLabel).ToList();
                status.Text = _scanErrors[2] != null ? "USB scan failed" :
                    ports.Count > 0 ? string.Join(Environment.NewLine, ports) : "No " + label + " device";
            };
            scan.Click += async (s, e) =>
            {
                if (OperationBlocked()) return;
                await RefreshAllConnectionsAsync(true);
                AppendLogField(label, status.Text);
            };
            panel.Children.Add(scan);
            panel.Children.Add(status);
            _updatePortStatus = report;
            report();
            return panel;
        }

        private void RenderFirmwareInspectorWorkspace(bool isScatter)
        {
            SetWorkspace(BuildScatterOrXmlInspector(isScatter));
        }

        private UIElement BuildScatterOrXmlInspector(bool isScatter)
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var top = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var list = new ListView { Height = 284, Background = B("#FAFAFA"), BorderBrush = B("#CCCCCC"), FontSize = 11.5 };
            var entries = new List<FirmwarePartEntry>();
            var loadBtn = CreateDftBlueButton(isScatter ? "Inspect MTK Scatter (.txt)" : "Open rawprogram XML", 26);
            loadBtn.Width = 168;
            loadBtn.Margin = new Thickness(0, 0, 8, 0);
            var filter = new TextBox { Width = 144, Height = 26, VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0), ToolTip = "Filter by partition or file" };
            System.Windows.Automation.AutomationProperties.SetName(filter, "Search partition");
            Action refresh = () => {
                var term = filter.Text.Trim();
                list.ItemsSource = entries.Where(part => string.IsNullOrEmpty(term) ||
                    (part.PartitionName + " " + part.FileName).IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            };
            filter.TextChanged += (s, e) => refresh();
            loadBtn.Click += async (s, e) =>
            {
                var dlg = new OpenFileDialog { Multiselect = !isScatter, Filter = isScatter ? "MTK Scatter (*.txt)|*.txt" : "Qualcomm rawprogram XML (*.xml)|*.xml" };
                if (_pickFile(dlg))
                {
                    loadBtn.IsEnabled = false;
                    entries.Clear();
                    refresh();
                    try
                    {
                        string[] paths = dlg.FileNames;
                        entries = await Task.Run(() => OutputParsers.LoadPartitionTables(paths, isScatter));
                        filter.Clear();
                        refresh();
                        AppendLogField("Partition entries", entries.Count + " (" + paths.Length + " files)");
                    }
                    catch (Exception ex) { AppendLog("#D32F2F", "Parse error: " + ex.Message); }
                    finally { loadBtn.IsEnabled = true; }
                }
            };
            top.Children.Add(loadBtn);
            top.Children.Add(new TextBlock { Text = "Search", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) });
            top.Children.Add(filter);

            if (!isScatter)
            {
                var edlBtn = CreateDftBlueButton("Reboot EDL [adb]", 26);
                edlBtn.Width = 138;
                edlBtn.Click += async (s, e) => await RunGuardedAdbAction("adb_reboot_edl", "Reboot Qualcomm EDL 9008");
                top.Children.Add(edlBtn);
            }
            Grid.SetRow(top, 0);
            grid.Children.Add(top);

            var gv = new GridView();
            gv.Columns.Add(new GridViewColumn { Header = "Partition", Width = 110, DisplayMemberBinding = new System.Windows.Data.Binding("PartitionName") });
            if (!isScatter) gv.Columns.Add(new GridViewColumn { Header = "LUN", Width = 44, DisplayMemberBinding = new System.Windows.Data.Binding("Lun") });
            gv.Columns.Add(new GridViewColumn { Header = "Filename", Width = 140, DisplayMemberBinding = new System.Windows.Data.Binding("FileName") });
            gv.Columns.Add(new GridViewColumn { Header = isScatter ? "Type" : "Start sector", Width = 100, DisplayMemberBinding = new System.Windows.Data.Binding("TypeOrSector") });
            gv.Columns.Add(new GridViewColumn { Header = isScatter ? "Size" : "Sectors", Width = 92, DisplayMemberBinding = new System.Windows.Data.Binding("SizeOrSectors") });
            if (!isScatter) gv.Columns.Add(new GridViewColumn { Header = "Source", Width = 125, DisplayMemberBinding = new System.Windows.Data.Binding("Source") });
            double[] widths = gv.Columns.Select(column => column.Width).ToArray();
            list.SizeChanged += (sender, args) =>
            {
                if (!args.WidthChanged) return;
                double scale = Math.Max(0.77, (args.NewSize.Width - 22) / widths.Sum());
                for (int i = 0; i < widths.Length; i++) gv.Columns[i].Width = Math.Floor(widths[i] * scale);
            };
            list.View = gv;
            Grid.SetRow(list, 1);
            grid.Children.Add(list);
            return grid;
        }

        private void RenderRootWorkspace()
        {
            var stack = new StackPanel();
            var root = CreateDftGroupBox("Root Access [ADB]");
            var rootGrid = CreateTwoColumnBlueGrid();
            AddGridBtn(rootGrid, 0, 0, "Check Root", async () => await CheckRootAsync(false), "\uE946")
                .ToolTip = "Check current access. Your root manager may ask for permission.";
            AddGridBtn(rootGrid, 0, 1, "Verify After Reboot", async () => await CheckRootAsync(true), "\uE72C")
                .ToolTip = "Compare access after a normal reboot of the same phone. This button does not reboot it.";
            root.Content = rootGrid;
            stack.Children.Add(root);

            var loader = CreateDftGroupBox("Bootloader");
            loader.Margin = new Thickness(0, 6, 0, 6);
            var loaderGrid = CreateTwoColumnBlueGrid();
            AddGridBtn(loaderGrid, 0, 0, "OEM Unlock Check", async () => await ReadBootloaderAndAvbAsync(), "\uE72E");
            AddGridBtn(loaderGrid, 0, 1, "Developer Options", async () => await OpenDeveloperOptionsAsync(), "\uE713");
            AddGridBtn(loaderGrid, 1, 0, "Check Layout [ADB]", async () => await ReadBootLayoutAsync(), "\uE946");
            AddGridBtn(loaderGrid, 1, 1, "Check Fastboot", async () => await ReadFullFastbootAsync(), "\uE946")
                .ToolTip = "Read the selected Fastboot target without booting an image.";
            loader.Content = loaderGrid;
            stack.Children.Add(loader);

            var temp = CreateDftGroupBox("Temporary Boot [Fastboot]");
            var panel = new StackPanel();
            var picker = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var path = new TextBox { Height = 26, FontSize = 11.5, VerticalContentAlignment = VerticalAlignment.Center,
                IsReadOnly = true, BorderBrush = B(ColBorderDark), Padding = new Thickness(4, 0, 4, 0) };
            System.Windows.Automation.AutomationProperties.SetName(path, "Boot image");
            var browse = CreateDftBlueButton("Browse .img", 26);
            browse.Width = 104;
            browse.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(browse, Dock.Right);
            picker.Children.Add(browse);
            picker.Children.Add(path);
            panel.Children.Add(picker);
            var start = CreateDftBlueButton("Temp Boot (RAM)", 26, "\uE768");
            start.Click += async (s, e) => await ConfirmTempBootAsync(path.Text);
            start.IsEnabled = false;
            browse.Click += (s, e) =>
            {
                if (_isBusy || _isScanning) return;
                string file = SelectBootImage();
                if (file == null) return;
                path.Clear();
                start.IsEnabled = false;
                try
                {
                    SafetyGuard.CheckBootImage(file);
                    path.Text = file;
                    path.CaretIndex = path.Text.Length;
                    start.IsEnabled = true;
                }
                catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            };
            _clearTargetInputs = () => { path.Clear(); start.IsEnabled = false; };
            panel.Children.Add(start);
            panel.Children.Add(new TextBlock { Text = "Requires an unlocked bootloader and a compatible boot image. Root access is checked separately.",
                TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = B("#505960"), Margin = new Thickness(0, 2, 0, 0) });
            temp.Content = panel;
            stack.Children.Add(temp);
            SetWorkspace(stack, true);
        }

        private async Task CheckRootAsync(bool compare)
        {
            if (_isBusy || _isScanning) return;
            string serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;
            if (compare && (_rootBaseline == null || _rootBaseline.Serial != serial))
            {
                AppendLogRaw("#D32F2F", "Run Check Root on this device first.");
                return;
            }
            string transport = _adbDevices[_adbCombo.SelectedIndex].TransportId;
            bool complete = false;
            StartOperationRaw(compare ? "Verify After Reboot [ADB]" : "Check Root [ADB]", true);
            try
            {
                if (!compare) _rootBaseline = null;
                var current = await Task.Run(() => _service.ReadRootObservation(serial));
                if (_service.IsCancelled) return;
                if (!HasAndroid(serial) || transport != _adbDevices[_adbCombo.SelectedIndex].TransportId)
                    throw new IOException("ADB selection changed. Repeat the root check.");
                AppendLogField("Product", current.Product);
                AppendLogField("Root access", current.Access);
                if (current.Access == "Unknown") throw new IOException("No reliable root response. Check the device prompt.");
                if (compare) AppendLogField("Reboot check", current.Compare(_rootBaseline));
                else if (current.CanCompare)
                {
                    _rootBaseline = current;
                    AppendLogField("Reboot check", "Baseline recorded for this session.");
                }
                else AppendLogField("Reboot check", "Boot ID or stable device identity unavailable.");
                complete = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private void RenderBrandSpecificRadioWorkspace()
        {
            var stack = new StackPanel();
            var gb = CreateDftGroupBox(_activeBrand + " > " + _activeSubTab);
            var inner = new StackPanel();

            // Model reference dropdown specific to selected brand
            var brandModels = DeviceDatabase.FilterModels(_activeBrand.ToString(), "");
            if (brandModels.Count > 0)
            {
                var mRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                mRow.Children.Add(new TextBlock { Text = _activeBrand + " Model :  ", VerticalAlignment = VerticalAlignment.Center, FontSize = 11 });
                var cb = new ComboBox { Height = 23, FontSize = 11 };
                foreach (var bm in brandModels) cb.Items.Add(bm.DisplayText);
                cb.SelectedIndex = 0;
                mRow.Children.Add(cb);
                inner.Children.Add(mRow);
            }

            inner.Children.Add(CreateRadioOperationGrid(new[]
            {
                Tuple.Create("adb_read", "Read Info [adb]"),
                Tuple.Create("fb_read", "Read Info [Fastboot]"),
                Tuple.Create("adb_boot_layout", "Check Boot Layout"),
                Tuple.Create("adb_root_status", "Check Root"),
                Tuple.Create("adb_root_recheck", "Verify After Reboot"),
                Tuple.Create("adb_avb", "OEM Unlock Check"),
                Tuple.Create("adb_dev_settings", "Developer Options"),
                Tuple.Create("adb_radio", "Read Baseband / Telephony"),
                Tuple.Create("adb_dis_upd", "Disable Update(adb)"),
                Tuple.Create("adb_battery", "Battery & Charging Telemetry"),
                Tuple.Create("efs_backup", "Backup EFS"),
                Tuple.Create("efs_restore", "Restore EFS"),
                Tuple.Create("efs_verify", "Verify EFS Backup"),
                Tuple.Create("adb_drm", "DRM / Widevine Info"),
                Tuple.Create("adb_shot", "Capture Screenshot (PNG)"),
                Tuple.Create("adb_logcat", "Logcat Errors (*:E)"),
                Tuple.Create("adb_parts", "Dump Partitions (df -h)"),
                Tuple.Create("adb_wifi", "Wireless ADB (tcpip 5555)"),
                Tuple.Create("adb_reb_rec", "Reboot Recovery"),
                Tuple.Create("adb_reb_bl", "Reboot Bootloader"),
                Tuple.Create("adb_reb_sys", "Reboot System"),
                Tuple.Create("adb_reb_side", "Reboot Sideload"),
                Tuple.Create("adb_reb_fbd", "Reboot Fastbootd"),
                Tuple.Create("adb_hw_test", "Hardware Test (Xiaomi)"),
                Tuple.Create("adb_en_upd", "Enable Update(adb)"),
                Tuple.Create("adb_foreground", "Foreground App")
            }.Where(op => _activeBrand == BrandTab.Xiaomi ||
                (!op.Item1.StartsWith("efs_") && op.Item1 != "adb_hw_test" && op.Item1 != "adb_en_upd" && op.Item1 != "adb_dis_upd")).ToArray()));

            var startBtn = CreateDftBlueButton("Start", 29);
            startBtn.Margin = new Thickness(0, 8, 0, 0);
            startBtn.Click += async (s, e) => await ExecuteSelectedRadioOpAsync();
            inner.Children.Add(startBtn);

            gb.Content = inner;
            stack.Children.Add(gb);
            SetWorkspace(stack);
        }

        private Grid CreateRadioOperationGrid(Tuple<string, string>[] ops)
        {
            _radioOps.Clear();
            var grid = new Grid { Margin = new Thickness(6, 4, 6, 4) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            int rows = (ops.Length + 1) / 2;
            for (int r = 0; r < rows; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            for (int i = 0; i < ops.Length; i++)
            {
                var rb = new RadioButton { Content = ops[i].Item2, GroupName = "ServiceOp", IsChecked = (i == 0), FontSize = 11.5, Foreground = B("#222222"), Margin = new Thickness(4, 4, 4, 4), Cursor = Cursors.Hand };
                _radioOps[ops[i].Item1] = rb;
                if (ops[i].Item1 == "efs_backup" || ops[i].Item1 == "efs_restore")
                    rb.ToolTip = "Requires a compatible TWRP recovery with root ADB.";
                if (ops[i].Item1 == "efs_verify")
                    rb.ToolTip = "Check an OpenDFT .ab file and its .binding on this PC. No phone required.";
                Grid.SetRow(rb, i % rows);
                Grid.SetColumn(rb, i / rows);
                grid.Children.Add(rb);
            }
            return grid;
        }

        private UIElement BuildNestedSecurityToolsView()
        {
            var grid = new Grid();
            grid.Margin = new Thickness(3);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            grid.SizeChanged += (s, e) =>
            {
                if (e.WidthChanged) grid.ColumnDefinitions[0].Width = new GridLength(e.NewSize.Width < 500 ? 1.35 : 2, GridUnitType.Star);
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            var leftStack = new StackPanel();
            var searchRow = new StackPanel { Margin = new Thickness(0, 0, 0, 5) };

            var searchBorder = new Border { BorderBrush = B(ColBorderDark), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2), Background = Brushes.White, Height = 25 };
            var sDock = new DockPanel();
            sDock.Children.Add(new TextBlock { Text = "\uE721", FontFamily = new FontFamily("Segoe MDL2 Assets"), Margin = new Thickness(7, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 14 });
            var searchField = new Grid();
            var hint = new TextBlock { Text = "Search model", Margin = new Thickness(4,0,0,0), FontSize = 11.5, Foreground = B("#626D76"), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            _modelSearchBox = new TextBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center, FontSize = 11 };
            System.Windows.Automation.AutomationProperties.SetName(_modelSearchBox, "Search model");
            _modelSearchBox.TextChanged += (s, e) =>
            {
                hint.Visibility = _modelSearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                PopulateModelCombo(_modelSearchBox.Text);
            };
            searchField.Children.Add(hint);
            searchField.Children.Add(_modelSearchBox);
            sDock.Children.Add(searchField);
            searchBorder.Child = sDock;
            Grid.SetColumn(searchBorder, 0);
            searchRow.Children.Add(searchBorder);

            _modelCombo = new ComboBox { Height = 26, FontSize = 12, Margin = new Thickness(0, 9, 0, 0) };
            _modelCombo.SelectionChanged += (s, e) => UpdateModelSpecLabel();
            Grid.SetColumn(_modelCombo, 2);
            searchRow.Children.Add(_modelCombo);
            leftStack.Children.Add(searchRow);

            _modelSpecText = new TextBlock { FontSize = 11, Foreground = B("#444444"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6) };
            leftStack.Children.Add(_modelSpecText);
            PopulateModelCombo("");

            Grid.SetColumn(leftStack, 0);
            grid.Children.Add(leftStack);

            var rightStack = new StackPanel();
            var bNet = CreateDftBlueButton("Check Network", 26, "\uE701");
            bNet.Margin = new Thickness(0, 0, 0, 8);
            bNet.Click += async (s, e) => await ReadRadioDiagAsync(requireDiag: false);
            rightStack.Children.Add(bNet);

            var bDisUpd = CreateDftBlueButton("Disable Update(adb)", 26, "\uE711");
            bDisUpd.Margin = new Thickness(0, 0, 0, 8);
            bDisUpd.Click += async (s, e) => await DisableXiaomiUpdatesAsync();
            rightStack.Children.Add(bDisUpd);

            var bRestoreUpd = CreateDftBlueButton("Enable Update(adb)", 26, "\uE73E");
            bRestoreUpd.Margin = new Thickness(0, 0, 0, 8);
            bRestoreUpd.Click += async (s, e) => await RestoreXiaomiUpdatesAsync();
            rightStack.Children.Add(bRestoreUpd);

            var bBlStatus = CreateDftBlueButton("Bootloader & AVB", 26, "\uE72E");
            bBlStatus.Click += async (s, e) => await ReadBootloaderAndAvbAsync();
            rightStack.Children.Add(bBlStatus);

            Grid.SetColumn(rightStack, 2);
            grid.Children.Add(rightStack);
            return grid;
        }

        private static FrameworkElement CreateDiagImeiRow(string target, out TextBox box, out TextBlock counter, out CheckBox check, out Border boxBorder)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            boxBorder = new Border { BorderBrush = B("#D1D5DB"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Background = B("#F3F4F6"), Height = 27 };
            var inner = new Grid();
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var ph = new TextBlock { Foreground = B("#808080"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 4, 0), IsHitTestVisible = false };
            // Leave room for an excess character: silently truncating a pasted number to 15 can validate the wrong input.
            var tb = new TextBox { ToolTip = target, MaxLength = 16, IsEnabled = false, BorderThickness = new Thickness(0), Background = Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center, FontSize = 12, Padding = new Thickness(5, 0, 2, 0) };
            ph.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("ToolTip") { Source = tb });
            tb.PreviewTextInput += (s, e) => { e.Handled = e.Text.Any(c => c < '0' || c > '9'); };
            tb.TextChanged += (s, e) => ph.Visibility = string.IsNullOrEmpty(tb.Text) ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetColumn(ph, 0);
            Grid.SetColumn(tb, 0);
            inner.Children.Add(ph);
            inner.Children.Add(tb);

            var cnt = new TextBlock { Text = "0/15", Foreground = B("#9CA3AF"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0) };
            Grid.SetColumn(cnt, 1);
            inner.Children.Add(cnt);

            boxBorder.Child = inner;
            Grid.SetColumn(boxBorder, 0);
            row.Children.Add(boxBorder);

            check = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), ToolTip = target };
            Grid.SetColumn(check, 1);
            row.Children.Add(check);

            box = tb;
            counter = cnt;
            return row;
        }

        private static ComboBox CreateSubscriptionCombo()
        {
            var combo = new ComboBox { Height = 24, Width = 90, FontSize = 12, Margin = new Thickness(0, 0, 12, 0) };
            for (int sub = -1; sub <= 1; sub++) combo.Items.Add(DiagNvSession.ArrayLabel(sub));
            combo.SelectedIndex = 0;
            return combo;
        }

        private UIElement BuildNestedQcnToolView()
        {
            var group = CreateDftGroupBox("Read & Write Security");
            var panel = new StackPanel();
            var options = new WrapPanel { Margin = new Thickness(0, 2, 0, 8), VerticalAlignment = VerticalAlignment.Center };
            var xml = new CheckBox { Content = "XQCN", IsChecked = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 2), FontSize = 11 };
            var skip = new CheckBox { Content = "Skip IMEI Restore", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 2), FontSize = 11 };
            var subscription = CreateSubscriptionCombo();
            subscription.ToolTip = "Array for range scan, compare and restore. Reference reads include every array in the file.";
            var identityOnly = new CheckBox { Content = "Original IMEI only", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 2), FontSize = 11 };
            identityOnly.Checked += (sender, args) => skip.IsChecked = false;
            skip.Checked += (sender, args) => identityOnly.IsChecked = false;
            var rangeLabel = new TextBlock { Text = "NV 0–", VerticalAlignment = VerticalAlignment.Center, FontSize = 11, Margin = new Thickness(0, 0, 4, 0) };
            var maxId = new TextBox { Text = "8191", Width = 58, Height = 24, VerticalContentAlignment = VerticalAlignment.Center, FontSize = 11 };
            options.Children.Add(xml);
            options.Children.Add(skip);
            options.Children.Add(identityOnly);
            options.Children.Add(subscription);
            var reference = new CheckBox
            {
                Content = "Read by reference", IsChecked = true, VerticalAlignment = VerticalAlignment.Center,
                FontSize = 11, Margin = new Thickness(0, 0, 12, 2),
                ToolTip = "READ QCN uses a previous backup from this phone to request every listed NV record and radio file. Clear to scan a single NV range."
            };
            options.Children.Add(reference);
            options.Children.Add(rangeLabel);
            options.Children.Add(maxId);
            reference.Checked += (s, e) => rangeLabel.Visibility = maxId.Visibility = Visibility.Collapsed;
            reference.Unchecked += (s, e) => rangeLabel.Visibility = maxId.Visibility = Visibility.Visible;
            rangeLabel.Visibility = maxId.Visibility = Visibility.Collapsed;
            panel.Children.Add(options);
            var buttons = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(-3,0,-3,0) };
            buttons.SizeChanged += (s, e) => buttons.Columns = e.NewSize.Width < 500 ? 2 : 3;
            AddToolButton(buttons, "READ QCN", "\uE74E", async () =>
            {
                if (reference.IsChecked == true)
                {
                    await ReadReferenceQcnAsync(xml.IsChecked == true);
                    return;
                }
                int limit;
                if (!int.TryParse(maxId.Text, out limit) || limit < 0 || limit > 65535) { AppendLog("#D32F2F", "Enter a maximum NV ID from 0 to 65535."); return; }
                await RunQcnOperationAsync(false, xml.IsChecked == true, skip.IsChecked == true, subscription.SelectedIndex - 1, limit);
            });
            AddToolButton(buttons, "Inspect QCN / XQCN", "\uE946", async () => await InspectBackupAsync(false));
            AddToolButton(buttons, "WRITE QCN", "\uE898", async () => await RunQcnOperationAsync(true, xml.IsChecked == true, skip.IsChecked == true, subscription.SelectedIndex - 1, 0, identityOnly.IsChecked == true));
            AddToolButton(buttons, "Compare with phone", "\uE721", async () => await RunQcnOperationAsync(true, false, skip.IsChecked == true, subscription.SelectedIndex - 1, 0, identityOnly.IsChecked == true, true));
            AddToolButton(buttons, "Open Backups", "\uE8B7", ShowBackups);
            AddToolButton(buttons, "Export EFS from QCN", "\uE896", async () => await InspectBackupAsync(true));
            panel.Children.Add(buttons);
            group.Content = panel;
            return group;
        }

        private static void AddToolButton(Panel panel, string label, string glyph, Action action)
        {
            var button = CreateDftBlueButton(label, 27, glyph);
            button.Margin = new Thickness(3, 0, 3, 6);
            button.Click += (s, e) => action();
            panel.Children.Add(button);
        }

        private async Task InspectBackupAsync(bool export)
        {
            var dialog = new OpenFileDialog { Filter = "Qualcomm NV backups (*.qcn;*.xqcn)|*.qcn;*.xqcn" };
            if (!_pickFile(dialog)) return;
            string path = dialog.FileName;
            try
            {
                var backup = await Task.Run(() => QcnFile.Inspect(path));
                AppendLogField("Numbered NV records", backup.Records.Count.ToString());
                for (int sub = -1; sub <= 1; sub++)
                {
                    var group = backup.Records.Where(r => r.Subscription == sub).ToList();
                    var record = group.SingleOrDefault(r => r.Item == 550);
                    string state = record == null ? "absent" : OutputParsers.IsValidImei(DiagImeiRepair.DecodeImei(record.Data)) ? "valid checksum" : "invalid or empty";
                    AppendLogField(DiagNvSession.ArrayLabel(sub), group.Count + " records, NV 550 " + state);
                }
                AppendLogField("EFS file pairs", backup.EfsPairs.ToString());
                AppendLogField("Provisioning file pairs", backup.ProvisioningPairs.ToString());
                if (!export)
                {
                    try
                    {
                        var plan = new ReferenceQcn(backup);
                        AppendLogField("Read by reference", plan.RecordCount + " NV records, " +
                            (plan.EfsCount + plan.ProvisioningCount) + " file pairs. Modem access untested.");
                    }
                    catch (InvalidDataException ex) { AppendLogRaw("#964308", "Reference unavailable. " + ex.Message); }
                }
                AppendLogField("SHA-256", await Task.Run(() => ComputeFileSha256(path)));
                AppendLogRaw("#555555", "Array names alone cannot confirm physical SIM order.");
                if (!export) return;
                if (backup.EfsPairs == 0) { AppendLog("#D32F2F", "No embedded EFS files found."); return; }
                var save = new SaveFileDialog
                {
                    Title = "Save sensitive EFS files to a private location (unencrypted ZIP)",
                    FileName = "EFS_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".zip",
                    Filter = "ZIP archive (*.zip)|*.zip", DefaultExt = ".zip", OverwritePrompt = false
                };
                if (!_pickFile(save)) return;
                string destination = save.FileName;
                await Task.Run(() => backup.ExportEfs(destination));
                AppendLogRaw("#1B8A5A", "Verified " + backup.EfsPairs + " embedded EFS pairs. This is a partial file archive, not a partition image.");
                OpenBackupFolder("EFS export folder", Path.GetDirectoryName(destination));
            }
            catch (Exception ex) { AppendLog("#D32F2F", "QCN inspection/export failed: " + ex.Message); }
        }

        private UIElement BuildNestedPartitionsView()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var controls = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            var row1 = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
            var scanBtn = CreateDftBlueButton("Scan Partitions (df -h)", 24);
            scanBtn.Width = 150; scanBtn.Margin = new Thickness(0, 0, 6, 0);
            scanBtn.Click += async (s, e) => await LoadPartitionsAsync();
            row1.Children.Add(scanBtn);

            var slotA = CreateDftBlueButton("Slot -> A", 24);
            slotA.Width = 72; slotA.Margin = new Thickness(0, 0, 5, 0);
            slotA.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_set_active", "Set Active Slot A", targetSlot: "a");
            row1.Children.Add(slotA);

            var slotB = CreateDftBlueButton("Slot -> B", 24);
            slotB.Width = 72; slotB.Margin = new Thickness(0, 0, 5, 0);
            slotB.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_set_active", "Set Active Slot B", targetSlot: "b");
            row1.Children.Add(slotB);

            _erasePartCombo = new ComboBox { Width = 92, Height = 24, Margin = new Thickness(4, 0, 5, 0) };
            _erasePartCombo.Items.Add("cache"); _erasePartCombo.Items.Add("metadata"); _erasePartCombo.Items.Add("userdata"); _erasePartCombo.SelectedIndex = 0;
            row1.Children.Add(_erasePartCombo);

            var eraseBtn = new Button { Content = "Erase…", Width = 80, Height = 24, Style = StyleDanger, FontSize = 11 };
            eraseBtn.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_erase_partition", "Erase " + _erasePartCombo.SelectedItem, partition: Convert.ToString(_erasePartCombo.SelectedItem));
            row1.Children.Add(eraseBtn);
            controls.Children.Add(row1);

            var row2 = new DockPanel();
            _flashPartBox = new TextBox { Width = 88, Height = 24, Text = "recovery", BorderBrush = B(ColBorderDark), Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(0, 0, 6, 0) };
            DockPanel.SetDock(_flashPartBox, Dock.Left); row2.Children.Add(_flashPartBox);
            var flashBtn = CreateDftBlueButton("Flash .img", 24); flashBtn.Width = 78;
            flashBtn.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_flash_partition", "Flash: " + _flashPartBox.Text, partition: _flashPartBox.Text, localFile: _flashFileBox.Text);
            DockPanel.SetDock(flashBtn, Dock.Right); row2.Children.Add(flashBtn);
            var browseBtn = new Button { Content = "...", Width = 30, Height = 24, Margin = new Thickness(4, 0, 4, 0), Style = StyleGray };
            browseBtn.Click += (s, e) =>
            {
                var dlg = new OpenFileDialog { Filter = "Image Files (*.img)|*.img" };
                if (ChooseTargetFile(dlg, ActionTargetMode.Fastboot)) _flashFileBox.Text = dlg.FileName;
            };
            DockPanel.SetDock(browseBtn, Dock.Right); row2.Children.Add(browseBtn);
            _flashFileBox = new TextBox { Height = 24, BorderBrush = B(ColBorderDark), Padding = new Thickness(4, 2, 4, 2) };
            row2.Children.Add(_flashFileBox);
            controls.Children.Add(row2);

            Grid.SetRow(controls, 0); grid.Children.Add(controls);

            _partListView = new ListView { Height = 190, Background = B("#FAFAFA"), BorderBrush = B("#CCCCCC"), FontSize = 11 };
            var gv = new GridView();
            gv.Columns.Add(new GridViewColumn { Header = "Filesystem", Width = 175, DisplayMemberBinding = new System.Windows.Data.Binding("Filesystem") });
            gv.Columns.Add(new GridViewColumn { Header = "Size", Width = 65, DisplayMemberBinding = new System.Windows.Data.Binding("Size") });
            gv.Columns.Add(new GridViewColumn { Header = "Used", Width = 65, DisplayMemberBinding = new System.Windows.Data.Binding("Used") });
            gv.Columns.Add(new GridViewColumn { Header = "Avail", Width = 65, DisplayMemberBinding = new System.Windows.Data.Binding("Available") });
            gv.Columns.Add(new GridViewColumn { Header = "Use%", Width = 55, DisplayMemberBinding = new System.Windows.Data.Binding("UsePercent") });
            gv.Columns.Add(new GridViewColumn { Header = "Mounted On", Width = 160, DisplayMemberBinding = new System.Windows.Data.Binding("MountedOn") });
            _partListView.View = gv;
            Grid.SetRow(_partListView, 1); grid.Children.Add(_partListView);
            return grid;
        }

        private UIElement BuildNestedMiAssistantView()
        {
            var sp = new StackPanel();
            var operations = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            var choices = new List<RadioButton>();
            foreach (string name in new[] { "Read Info [adb]", "Check Sideload Connection", "Reboot Recovery", "Reboot System",
                "Inspect QCN / EFS", "ADB Sideload (.zip)", "Reboot Bootloader", "Reboot Fastbootd", "Reboot Sideload", "Inspect OTA ZIP" })
            {
                var option = new RadioButton { Content = name, Margin = new Thickness(4, 3, 4, 6), FontSize = 11.5 };
                choices.Add(option);
                operations.Children.Add(option);
            }
            sp.Children.Add(operations);
            sp.Children.Add(new Separator { Margin = new Thickness(0, 2, 0, 8) });
            var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var browse = new Button { Content = "Browse .zip", Width = 85, Height = 25, Style = StyleGray, Margin = new Thickness(6, 0, 0, 0) };
            browse.Click += (s, e) =>
            {
                var dlg = new OpenFileDialog { Filter = "Official Recovery ZIP (*.zip)|*.zip" };
                if (ChooseTargetFile(dlg, ActionTargetMode.Adb)) _sideloadZipBox.Text = dlg.FileName;
            };
            DockPanel.SetDock(browse, Dock.Right); dock.Children.Add(browse);
            _sideloadZipBox = new TextBox { Height = 25, BorderBrush = B(ColBorderDark), Padding = new Thickness(5, 2, 5, 2) };
            dock.Children.Add(_sideloadZipBox);
            sp.Children.Add(dock);
            var start = CreateDftBlueButton("Start", 29, "\uE90F");
            foreach (var choice in choices)
                choice.Checked += (s, e) =>
                {
                    int selected = choices.IndexOf((RadioButton)s);
                    dock.Visibility = selected == 5 || selected == 9 ? Visibility.Visible : Visibility.Collapsed;
                };
            choices[0].IsChecked = true;
            start.Click += async (s, e) =>
            {
                if (OperationBlocked()) return;
                switch (choices.FindIndex(r => r.IsChecked == true))
                {
                    case 0: await ReadFullInfoAdbAsync(); break;
                    case 1:
                        await RefreshAllConnectionsAsync(false);
                        if (_scanErrors[0] != null) return;
                        var ready = _adbDevices.Where(d => d.State == "sideload").ToList();
                        if (ready.Count == 0) AppendLog("#555555", "No sideload connection found.");
                        foreach (var device in ready) AppendLogField("ADB sideload", device.DisplayLabel);
                        break;
                    case 2: await RunGuardedAdbAction("adb_reboot_recovery", "Reboot Recovery"); break;
                    case 3: await RunGuardedAdbAction("adb_reboot_system", "Reboot System"); break;
                    case 4: await InspectBackupAsync(false); break;
                    case 5:
                        if (SelectedAdbSerial() == null || _adbDevices[_adbCombo.SelectedIndex].State != "sideload")
                        {
                            AppendLog("#D32F2F", "Select a device in sideload mode first.");
                            return;
                        }
                        await RunGuardedAdbAction("adb_sideload_zip", "ADB Sideload OTA ZIP", localFile: _sideloadZipBox.Text);
                        break;
                    case 6: await RunGuardedAdbAction("adb_reboot_bootloader", "Reboot Bootloader"); break;
                    case 7: await RunGuardedAdbAction("adb_reboot_fastbootd", "Reboot Fastbootd"); break;
                    case 8: await RunGuardedAdbAction("adb_reboot_sideload", "Reboot Sideload"); break;
                    case 9: await InspectOtaAsync(_sideloadZipBox.Text); break;
                }
            };
            sp.Children.Add(start);
            return sp;
        }

        private UIElement BuildNestedApkManagerView()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var top = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
            _packageType = new ComboBox { Width = 92, Height = 23, ItemsSource = new[] { "All", "User", "System", "Disabled" },
                SelectedIndex = 0, Margin = new Thickness(0, 0, 6, 0) };
            _packageType.SelectionChanged += (s, e) => ApplyPackageFilter();
            top.Children.Add(_packageType);
            _pkgFilterBox = new TextBox { Width = 140, Height = 23, Margin = new Thickness(0, 0, 6, 0), BorderBrush = B(ColBorderDark), FontSize = 11 };
            _pkgFilterBox.TextChanged += (s, e) => ApplyPackageFilter();
            top.Children.Add(_pkgFilterBox);
            var listBtn = CreateDftBlueButton("List Packages", 23); listBtn.Width = 96; listBtn.Margin = new Thickness(0, 0, 6, 0);
            listBtn.Click += async (s, e) => await LoadPackagesAsync();
            top.Children.Add(listBtn);
            var installBtn = CreateDftBlueButton("Install APK", 23); installBtn.Width = 84;
            installBtn.Click += async (s, e) => await BrowseAndInstallApkAsync();
            top.Children.Add(installBtn);
            var foreground = CreateDftBlueButton("Foreground App", 23);
            foreground.Margin = new Thickness(6, 0, 0, 0);
            foreground.Click += async (s, e) => await ReadForegroundAsync();
            top.Children.Add(foreground);
            Grid.SetRow(top, 0); grid.Children.Add(top);

            _pkgListBox = new ListBox { Height = 165, Background = B("#FAFAFA"), BorderBrush = B("#CCCCCC"), FontSize = 12,
                SelectionMode = SelectionMode.Extended, ToolTip = "Use Ctrl or Shift to select multiple apps for backup." };
            Grid.SetRow(_pkgListBox, 1); grid.Children.Add(_pkgListBox);

            var bottom = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
            var disBtn = CreateDftBlueButton("Disable (User 0)", 23); disBtn.Width = 108; disBtn.Margin = new Thickness(0, 0, 5, 0);
            disBtn.Click += async (s, e) => { string pkg = SelectedPackageName(); if (pkg != null) await RunGuardedAdbAction("adb_disable_package", "Disable: " + pkg, packageName: pkg); };
            bottom.Children.Add(disBtn);
            var enBtn = CreateDftBlueButton("Enable", 23); enBtn.Width = 70; enBtn.Margin = new Thickness(0, 0, 5, 0);
            enBtn.Click += async (s, e) => { string pkg = SelectedPackageName(); if (pkg != null) await RunGuardedAdbAction("adb_enable_package", "Enable: " + pkg, packageName: pkg); };
            bottom.Children.Add(enBtn);
            var pullBtn = new Button { Content = "Backup APK", MinWidth = 100, Height = 23, Padding = new Thickness(6,0,6,0),
                Margin = new Thickness(0, 0, 5, 0), Style = StyleSlate, FontSize = 12, IsEnabled = false,
                ToolTip = "Back up selected APK files, including splits. App data is excluded." };
            pullBtn.Click += async (s, e) => await BackupSelectedApkAsync();
            bottom.Children.Add(pullBtn);
            var unBtn = new Button { Content = "Uninstall", Width = 78, Height = 23, Style = StyleDanger, FontSize = 11 };
            unBtn.Click += async (s, e) => { string pkg = SelectedPackageName(); if (pkg != null) await RunGuardedAdbAction("adb_uninstall_user0", "Uninstall: " + pkg, packageName: pkg); };
            bottom.Children.Add(unBtn);
            var list = _pkgListBox;
            Action updateSelection = () =>
            {
                int count = list.SelectedItems.Count;
                disBtn.IsEnabled = enBtn.IsEnabled = unBtn.IsEnabled = count == 1;
                pullBtn.IsEnabled = count > 0;
                pullBtn.Content = count > 1 ? "Backup Mass App (" + count + ")" : "Backup APK";
            };
            list.SelectionChanged += (s, e) => updateSelection();
            if (HasAndroid(_packageDevice)) ApplyPackageFilter();
            updateSelection();
            Grid.SetRow(bottom, 2); grid.Children.Add(bottom);
            return grid;
        }

        private async Task ExecuteSelectedRadioOpAsync()
        {
            if (OperationBlocked()) return;
            var selection = _radioOps.Where(kv => kv.Value.IsChecked == true).ToList();
            if (selection.Count != 1 || !selection[0].Value.IsEnabled)
            {
                AppendLog("#D32F2F", "Choose one available service.");
                return;
            }
            string selected = selection[0].Key;

            switch (selected)
            {
                case "adb_read": await ReadFullInfoAdbAsync(); break;
                case "adb_dev_settings": await OpenDeveloperOptionsAsync(); break;
                case "diag_menu": await OpenSmartTestAsync(); break;
                case "efs_backup": await RecoveryImageAsync(false); break;
                case "efs_restore": await RecoveryImageAsync(true); break;
                case "efs_verify": await VerifyRecoveryBackupAsync(); break;
                case "nvram_backup": await RecoveryImageAsync(false, RecoveryPartition.NVRAM); break;
                case "nvram_restore": await RecoveryImageAsync(true, RecoveryPartition.NVRAM); break;
                case "nvram_verify": await VerifyRecoveryBackupAsync(RecoveryPartition.NVRAM); break;
                case "nvdata_backup": await RecoveryImageAsync(false, RecoveryPartition.NVDATA); break;
                case "nvdata_restore": await RecoveryImageAsync(true, RecoveryPartition.NVDATA); break;
                case "nvdata_verify": await VerifyRecoveryBackupAsync(RecoveryPartition.NVDATA); break;
                case "nvpair_backup": await RecoveryImageAsync(false, RecoveryPartition.NVRAM_NVDATA); break;
                case "nvpair_restore": await RecoveryImageAsync(true, RecoveryPartition.NVRAM_NVDATA); break;
                case "nvpair_verify": await VerifyRecoveryBackupAsync(RecoveryPartition.NVRAM_NVDATA); break;
                case "qcn_inspect": await InspectBackupAsync(false); break;
                case "open_backups": ShowBackups(); break;
                case "adb_props": await ExportDiagnosticSnapshotAsync(); break;
                case "adb_reb_sys": await RunGuardedAdbAction("adb_reboot_system", "Reboot System"); break;
                case "adb_reb_fbd": await RunGuardedAdbAction("adb_reboot_fastbootd", "Reboot Fastbootd"); break;
                case "adb_reb_side": await RunGuardedAdbAction("adb_reboot_sideload", "Reboot Sideload"); break;
                case "adb_hw_test": await OpenHardwareTestAsync(); break;
                case "adb_foreground": await ReadForegroundAsync(); break;
                case "adb_en_upd": await RestoreXiaomiUpdatesAsync(); break;
                case "fb_parts": await ShowFastbootTableAsync(false); break;
                case "fb_slots": await ShowFastbootTableAsync(true); break;
                case "adb_boot_layout": await ReadBootLayoutAsync(); break;
                case "adb_root_status": await CheckRootAsync(false); break;
                case "adb_root_recheck": await CheckRootAsync(true); break;
                case "adb_avb": await ReadBootloaderAndAvbAsync(); break;
                case "adb_radio": await ReadRadioDiagAsync(requireDiag: false); break;
                case "adb_dis_upd": await DisableXiaomiUpdatesAsync(); break;
                case "adb_battery": await ReadBatteryDetailedAsync(); break;
                case "adb_drm": await ReadDrmInfoAsync(); break;
                case "adb_shot": await CaptureScreenshotAsync(); break;
                case "adb_logcat": await ReadLogcatErrorsAsync(); break;
                case "adb_parts": await DumpPartitionsToLogAsync(); break;
                case "adb_wifi": await RunGuardedAdbAction("adb_tcpip_5555", "Enable Wireless ADB 5555"); break;
                case "adb_reb_rec": await RunGuardedAdbAction("adb_reboot_recovery", "Reboot Recovery"); break;
                case "adb_reb_bl": await RunGuardedAdbAction("adb_reboot_bootloader", "Reboot Bootloader"); break;
                case "adb_reb_edl": await RunGuardedAdbAction("adb_reboot_edl", "Reboot EDL (9008)"); break;
                case "hw_diag": await RunGuardedAdbAction("adb_enable_diag_huawei", "Enable Huawei *#*#2846579#*#* Diag"); break;
                case "fb_read": await ReadFullFastbootAsync(); break;
                case "fb_slot_a": await RunGuardedFastbootAction("fastboot_set_active", "Set Active Slot A", targetSlot: "a"); break;
                case "fb_slot_b": await RunGuardedFastbootAction("fastboot_set_active", "Set Active Slot B", targetSlot: "b"); break;
                case "fb_reb_sys": await RunGuardedFastbootAction("fastboot_reboot", "Fastboot -> Reboot System"); break;
                case "fb_reb_bl": await RunGuardedFastbootAction("fastboot_reboot_bootloader", "Fastboot -> Reboot Bootloader"); break;
                case "fb_reb_fbd": await RunGuardedFastbootAction("fastboot_reboot_fastbootd", "Fastboot -> Fastbootd"); break;
                case "fb_reb_rec": await RunGuardedFastbootAction("fastboot_reboot_recovery", "Fastboot -> Reboot Recovery"); break;
                case "fb_erase_cache": await RunGuardedFastbootAction("fastboot_erase_partition", "Erase cache", partition: "cache"); break;
                case "ports_scan": await RefreshAllConnectionsAsync(quiet: false); break;
            }
        }

        private static Border CreateReadonlyRowBox(string label)
        {
            return new Border { Background = B("#F2F2F2"), BorderBrush = B("#C6C6C6"), BorderThickness = new Thickness(1), Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 0, 4), Child = new TextBlock { Text = label, FontSize = 10.5, Foreground = B("#444444") } };
        }

        private void PopulateModelCombo(string search)
        {
            if (_modelCombo == null) return;
            var models = DeviceDatabase.FilterModels(_activeBrand.ToString(), search);
            _modelCombo.Items.Clear();
            foreach (var m in models) _modelCombo.Items.Add(m);
            _modelCombo.DisplayMemberPath = "DisplayText";
            _modelSpecText.Visibility = _modelCombo.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_modelCombo.Items.Count > 0) _modelCombo.SelectedIndex = 0;
            else _modelSpecText.Text = "No matching model. Try another name or codename.";
        }

        private void UpdateModelSpecLabel()
        {
            if (_modelSpecText == null || _modelCombo == null) return;
            var spec = _modelCombo.SelectedItem as DeviceModelSpec;
            _modelCombo.ToolTip = spec != null ? string.Format("Model: {0}  |  SoC: {1}\nKeys: {2}", spec.ModelCode, spec.Chipset, spec.BootloaderKeys) : null;
        }

        private static GroupBox CreateDftGroupBox(string title)
        {
            return new GroupBox { Header = new TextBlock { Text = title, Foreground = B("#333333"), FontSize = 11.5 }, BorderBrush = B("#CCCCCC"), BorderThickness = new Thickness(1), Background = Brushes.White, Padding = new Thickness(6, 5, 6, 5) };
        }

        private static Grid CreateTwoColumnBlueGrid()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            return g;
        }

        private static Button CreateDftBlueButton(string text, double height, string glyph = null)
        {
            var button = new Button { Content = text, Height = height, Style = StyleBlue, FontSize = 12.25, Padding = new Thickness(4, 1, 4, 1) };
            System.Windows.Automation.AutomationProperties.SetName(button, text);
            if (glyph != null)
            {
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"),
                    FontSize = 12, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
                content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
                button.Content = content;
            }
            return button;
        }

        private static Button AddGridBtn(Grid g, int row, int col, string text, Action onClick, string glyph = null)
        {
            while (g.RowDefinitions.Count <= row) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var btn = CreateDftBlueButton(text, 26, glyph);
            btn.Margin = new Thickness(0, 0, 0, 4);
            if (onClick != null) btn.Click += (s, e) => onClick();
            else btn.IsEnabled = false;
            Grid.SetRow(btn, row); Grid.SetColumn(btn, col == 0 ? 0 : 2);
            g.Children.Add(btn);
            return btn;
        }

        private static void AddMenuItem(ContextMenu menu, string header, Action onClick)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (s, e) => onClick();
            menu.Items.Add(mi);
        }

        private bool OperationBlocked()
        {
            if (!_isBusy && !_isScanning) return false;
            AppendLogRaw("#964308", _isBusy ? "Wait for the current operation to finish." : "Checking platform tools. Please wait.");
            return true;
        }

        private Task RefreshAllConnectionsAsync(bool quiet)
        {
            if (_isScanning || _isBusy)
            {
                if (!quiet) OperationBlocked();
                return Task.FromResult(false);
            }
            if (_pendingScan != null && !_pendingScan.IsCompleted)
            {
                if (!quiet) _reportScan = true;
                return _pendingScan;
            }
            _reportScan = !quiet;
            return _pendingScan = ApplyScanAsync(ConnectionScan.Start(_scanner), _operationVersion);
        }

        private async Task ApplyScanAsync(ConnectionScan scan, int version)
        {
            await Task.WhenAll(scan.Adb, scan.Fastboot, scan.Usb);
            // A new action invalidates this snapshot even if the action already finished.
            if (version != _operationVersion || _isBusy) return;
            bool quiet = !_reportScan;
            if (quiet && (_adbCombo.IsDropDownOpen || _portCombo.IsDropDownOpen)) return;
            var errors = scan.Errors;
            for (int i = 0; i < errors.Length; i++)
                if (errors[i] != null && (!quiet || errors[i] != _scanErrors[i])) AppendLogRaw("#D32F2F", errors[i]);
            bool scanStateChanged = !_scanErrors.SequenceEqual(errors);
            _scanErrors = errors;

            // WMI and adb can change enumeration order on every poll.
            var adb = scan.Adb.Result.OrderBy(d => d.Serial, StringComparer.Ordinal).ThenBy(d => d.TransportId, StringComparer.Ordinal).ToList();
            var fastboot = scan.Fastboot.Result.OrderBy(d => d.Serial, StringComparer.Ordinal).ToList();
            var ports = scan.Usb.Result.OrderBy(d => d.PnpDeviceId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(d => d.ComPort, StringComparer.OrdinalIgnoreCase).ToList();
            bool changed = scanStateChanged ||
                !adb.Select(d => new { d.Serial, d.State, d.TransportId, d.DisplayLabel }).SequenceEqual(
                 _adbDevices.Select(d => new { d.Serial, d.State, d.TransportId, d.DisplayLabel })) ||
                !fastboot.Select(d => d.DisplayLabel).SequenceEqual(_fastbootDevices.Select(d => d.DisplayLabel)) ||
                !ports.Select(d => new { d.PnpDeviceId, d.ComPort, d.DisplayLabel, d.Description }).SequenceEqual(
                 _comPorts.Select(d => new { d.PnpDeviceId, d.ComPort, d.DisplayLabel, d.Description }));
            if (changed || _adbCombo.Items.Count == 0 || _portCombo.Items.Count == 0)
            {
                var newDiag = ports.Where(p => DiagPortProbe.IsCandidate(p) &&
                    !_comPorts.Any(old => DiagPortProbe.IsCandidate(old) && old.PnpDeviceId == p.PnpDeviceId && old.ComPort == p.ComPort)).ToList();
                ApplyDeviceLists(adb, fastboot, ports);
                if (_updatePortStatus != null) _updatePortStatus();
                foreach (var port in newDiag) AppendLogField("Diagnostics port", port.DisplayLabel);
                bool xiaomiMtp = errors[0] == null && adb.Count == 0 && ports.Any(p => p.IsXiaomiMtpWithoutAdb);
                if (_xiaomiMtpBanner != null) _xiaomiMtpBanner.Visibility = xiaomiMtp ? Visibility.Visible : Visibility.Collapsed;
            }
            if (quiet && !changed) return;
            if (adb.Count + fastboot.Count + ports.Count > 0)
                AppendLog(ColBluePrimary, string.Format("ADB: {0} ({1} ready) | Fastboot: {2} | USB/COM: {3} | DIAG: {4}",
                    adb.Count, adb.Count(d => d.State == "device"), fastboot.Count, ports.Count,
                    ports.Count(p => DeviceService.IsUniqueDiagTarget(ports, p))));
            else if (!quiet && errors.All(error => error == null))
                AppendLog("#964308", "No ADB, Fastboot or USB device detected.");
        }

        private void ClearDeviceViews()
        {
            _adbSelectionVersion++;
            if (_sideloadZipBox != null) _sideloadZipBox.Clear();
            _packageDevice = null;
            _cachedPackages.Clear();
            if (_pkgListBox != null) _pkgListBox.Items.Clear();
            if (_partListView != null) _partListView.ItemsSource = null;
        }

        private void ClearPortViews()
        {
            _portSelectionVersion++;
            if (_fastbootTable != null) _fastbootTable.Visibility = Visibility.Collapsed;
            if (_flashFileBox != null) _flashFileBox.Clear();
            if (_flashPartBox != null) _flashPartBox.Clear();
            if (_erasePartCombo != null) _erasePartCombo.SelectedIndex = -1;
            if (_clearTargetInputs != null) _clearTargetInputs();
        }

        private bool ChooseTargetFile(OpenFileDialog dialog, ActionTargetMode mode)
        {
            if (_isBusy) return false;
            // AUTO can replace the target while a modal file picker is open.
            int version = mode == ActionTargetMode.Adb ? _adbSelectionVersion : _portSelectionVersion;
            if (!_pickFile(dialog)) return false;
            if (!_isBusy && version == (mode == ActionTargetMode.Adb ? _adbSelectionVersion : _portSelectionVersion)) return true;
            AppendLogRaw("#D32F2F", "Device selection changed. Select the file again.");
            return false;
        }

        // Display names and COM numbers can be reused after a disconnect.
        // Once a selected target disappears, keep the list unselected across AUTO scans.
        private void ApplyDeviceLists(List<AdbDevice> adb, List<FastbootDevice> fastboot, List<ComPortInfo> ports)
        {
            // Only the synchronous list rebuild generates selection events that may be ignored.
            _replacingDeviceLists = true;
            try { ReplaceDeviceLists(adb, fastboot, ports); }
            finally { _replacingDeviceLists = false; }
        }

        private void ReplaceDeviceLists(List<AdbDevice> adb, List<FastbootDevice> fastboot, List<ComPortInfo> ports)
        {
            int a = _adbCombo.SelectedIndex;
            int p = _portCombo.SelectedIndex;
            int c = p - _fastbootDevices.Count;
            var priorAdb = a >= 0 && a < _adbDevices.Count ? _adbDevices[a] : null;
            var priorFb = p >= 0 && p < _fastbootDevices.Count ? _fastbootDevices[p] : null;
            var priorPort = c >= 0 && c < _comPorts.Count ? _comPorts[c] : null;

            int ai = -1, pi = -1;
            if (priorAdb != null)
            {
                if (adb.Count(d => d.Serial == priorAdb.Serial) == 1)
                    ai = adb.FindIndex(d => d.Serial == priorAdb.Serial && d.TransportId == priorAdb.TransportId);
                _chooseAdb = ai < 0;
                if (_chooseAdb) AppendLogRaw("#B45309", "ADB target changed. Select the device again.");
            }
            else if (!_chooseAdb && adb.Count == 1) ai = 0;
            if (ai < 0 && adb.Count > 1) _chooseAdb = true;

            // An automatically displayed ADB/MTP interface has no COM target. When
            // Windows enumerates Diagnostics later it must not pin that placeholder.
            bool hadTarget = priorFb != null || (priorPort != null && !_showingUsbOnly);
            if (hadTarget)
            {
                if (priorFb != null && fastboot.Count(d => d.Serial == priorFb.Serial) == 1)
                    pi = fastboot.FindIndex(d => d.Serial == priorFb.Serial);
                if (priorPort != null && !string.IsNullOrWhiteSpace(priorPort.PnpDeviceId))
                {
                    int match = ports.FindIndex(d => string.Equals(d.ComPort, priorPort.ComPort, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(d.PnpDeviceId, priorPort.PnpDeviceId, StringComparison.OrdinalIgnoreCase));
                    if (match >= 0 && (!DiagPortProbe.IsCandidate(priorPort) || DeviceService.IsUniqueDiagTarget(ports, priorPort)))
                        pi = fastboot.Count + match;
                }
                _choosePort = pi < 0;
                if (_choosePort) AppendLogRaw("#B45309", "USB target changed. Select the port again.");
            }
            else if (!_choosePort)
            {
                int serialPorts = ports.Count(d => !string.IsNullOrWhiteSpace(d.ComPort));
                if (fastboot.Count + ports.Count == 1) pi = 0;
                else if (fastboot.Count == 1 && !ports.Any(DiagPortProbe.IsCandidate)) pi = 0;
                else if (fastboot.Count == 0 && serialPorts == 1 && adb.Count <= 1)
                    pi = ports.FindIndex(d => DeviceService.IsUniqueDiagTarget(ports, d));
                else if (fastboot.Count + serialPorts > 1) _choosePort = true;
            }
            _showingUsbOnly = !hadTarget && pi >= fastboot.Count && string.IsNullOrWhiteSpace(ports[pi - fastboot.Count].ComPort);

            _adbDevices = adb;
            _fastbootDevices = fastboot;
            _comPorts = ports;
            SetTargetLabels(_adbCombo, adb.Select(d => d.DisplayLabel), ai,
                _scanErrors[0] == null ? "No ADB Device" : "ADB scan failed");
            if (priorAdb == null ? ai >= 0 : ai < 0 || priorAdb.State != adb[ai].State) ClearDeviceViews();

            SetTargetLabels(_portCombo, fastboot.Select(f => "[FASTBOOT] " + f.DisplayLabel).Concat(ports.Select(d => d.DisplayLabel)),
                pi, _scanErrors[1] == null && _scanErrors[2] == null ? "No port" : "Port scan failed");
            if (hadTarget ? pi < 0 : pi >= 0 && !_showingUsbOnly) ClearPortViews();
        }

        private static void SetTargetLabels(ComboBox combo, IEnumerable<string> items, int selected, string empty)
        {
            var labels = items.ToList();
            if (labels.Count == 0) { labels.Add(empty); selected = 0; }
            if (!combo.Items.Cast<object>().SequenceEqual(labels.Cast<object>()))
            {
                combo.Items.Clear();
                foreach (string label in labels) combo.Items.Add(label);
            }
            if (combo.SelectedIndex != selected) combo.SelectedIndex = selected;
        }

        private string SelectedAdbSerial()
        {
            if (_adbDevices.Count == 0 || _adbCombo.SelectedIndex < 0 || _adbCombo.SelectedIndex >= _adbDevices.Count) return null;
            string serial = _adbDevices[_adbCombo.SelectedIndex].Serial;
            return _adbDevices.Count(d => d.Serial == serial) == 1 ? serial : null;
        }

        private string SelectedFastbootSerial()
        {
            if (_fastbootDevices.Count == 0) return null;
            int index = _portCombo.SelectedIndex;
            if (index >= 0 && index < _fastbootDevices.Count)
            {
                string serial = _fastbootDevices[index].Serial;
                if (_fastbootDevices.Count(d => d.Serial == serial) == 1) return serial;
            }
            return null;
        }

        private string SelectedPackageName()
        {
            if (_pkgListBox == null || _pkgListBox.SelectedItems.Count != 1) { AppendLog("#D32F2F", "Select one package first."); return null; }
            if (_packageDevice != SelectedAdbSerial()) { AppendLog("#D32F2F", "Reload packages for the selected device."); return null; }
            string raw = _pkgListBox.SelectedItem.ToString();
            int idx = raw.IndexOf(' ');
            return idx > 0 ? raw.Substring(0, idx) : raw;
        }

        private void AppendRadioFields(DeviceDetailedInfo info, List<string> summary)
        {
            AppendLogField("IMEI 1", info.Imei1ReadOnly);
            AppendLogField("IMEI 2", info.Imei2ReadOnly);
            AppendLogField("Modem", info.Baseband);
            AppendLogField("SIM / Operator", string.Format("{0} ({1})", info.SimState, info.OperatorName));
            if (summary.Count == 0) AppendLogField("Telephony registry", "Unavailable");
            foreach (string line in summary)
            {
                int split = line.IndexOf(':');
                if (split > 0) AppendLogField(line.Substring(0, split), line.Substring(split + 1).Trim());
            }
        }

        private async Task ReadFullInfoAdbAsync()
        {
            if (OperationBlocked()) return;
            string serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;

            var sw = Stopwatch.StartNew();
            StartOperationRaw("Read Information [adb]", isHeader: true);
            bool completed = false;
            try
            {
                var info = await Task.Run(() => _service.ReadDeviceDetailedInfo(serial));
                var summary = await Task.Run(() => _service.ReadTelephonySummary(serial));
                sw.Stop();
                if (_service.IsCancelled || !HasAndroid(serial)) return;

                AppendLogField("Brand", info.Brand);
                AppendLogField("Model", info.Model);
                AppendLogField("Product", info.Codename);
                AppendLogField("Marketname", info.MarketName);
                AppendLogField("Region", info.RegionSku);
                AppendLogField("Hardware", info.Hardware);
                AppendLogField("Soc manufacturer", info.SocManufacturer);
                AppendLogField("Soc model", info.SocModel);
                AppendLogField("Serialno", info.BootSerialNo);
                if (info.BtMac != "-") AppendLogField("BTMAC", info.BtMac);
                if (info.WifiMac != "-") AppendLogField("WIFIMAC", info.WifiMac);
                if (info.CpuId != "-") AppendLogField("CPUID", info.CpuId);
                AppendLogField("Hardware Info", info.HardwareInfo);
                AppendLogField("Version", info.AndroidVersion);
                AppendLogField("SdkVersion", info.SdkVersion);
                AppendLogField("Android Cpu", info.CpuAbi);
                AppendLogField("Android platform", info.Board);
                AppendLogField("Board name", info.Codename);
                AppendLogField("Security patch", info.SecurityPatch);
                AppendLogField("Software version", info.IncrementalVersion);
                AppendLogField("Business version", info.BusinessVersion);
                AppendLogField("Time Zone", info.TimeZone);
                AppendLogField("Root Access", info.RootStatus);
                if (info.FrpPst != "-") AppendLogField("FRP PST", info.FrpPst);
                AppendLogField("Bootloader state", info.FlashLocked);
                AppendLogField("Crypto State", info.EncryptionState);
                AppendLogField("Activated slot", info.AbSlot);
                AppendRadioFields(info, summary);
                if (info.SamsungCsc != "-" || info.KnoxWarrantyBit != "-")
                    AppendLogField("Samsung CSC / Knox", string.Format("{0} / {1} (OneUI: {2})", info.SamsungCsc, info.KnoxWarrantyBit, info.OneUiVersion));
                AppendLogField("RAM / Storage", string.Format("{0} | {1}", info.RamTotal, info.DataStorageSummary));
                AppendLogField("Battery", string.Format("{0} | {1} | {2}", info.BatteryLevel, info.BatteryStatus, info.BatteryTemp));
                AppendLogField("Operation time", string.Format("{0:00}:{1:00}", sw.Elapsed.Minutes, sw.Elapsed.Seconds));
                AppendLogRaw("#1B8A5A", "Operation: Read Info [Success]");
                completed = true;
            }
            catch (Exception ex) { AppendLog("#D32F2F", "Error: " + ex.Message); }
            finally { EndOperation(!completed); }
        }

        private async Task ReadFullFastbootAsync()
        {
            if (OperationBlocked()) return;
            string serial = SelectedFastbootSerial();
            if (serial == null) { AppendLog("#D32F2F", "Select the Fastboot device in the PORT list."); return; }

            var sw = Stopwatch.StartNew();
            StartOperationRaw("Connecting via Fastboot [" + serial + "]...");
            bool completed = false;
            _rightWorkspace.IsEnabled = false;
            try
            {
                var info = await Task.Run(() => _service.ReadFastbootInfo(serial));
                sw.Stop();
                if (_service.IsCancelled) return;
                if (serial != SelectedFastbootSerial()) throw new IOException("Fastboot selection changed. Read again.");
                AppendLogField("Product", info.Product ?? "-");
                AppendLogField("Variant", info.Variant ?? "-");
                AppendLogField("Unlocked", info.BootloaderUnlocked ?? "-");
                AppendLogField("Secure", info.Secure ?? "-");
                AppendLogField("Current Slot", string.Format("{0} (Count: {1})", info.CurrentSlot ?? "-", info.SlotCount ?? "-"));
                AppendLogField("Anti-Rollback", info.AntiVersion ?? "-");
                string userspace;
                if (info.RawVars.TryGetValue("is-userspace", out userspace))
                    AppendLogField("Mode", userspace == "yes" ? "Fastbootd" : userspace == "no" ? "Bootloader" : userspace);
                AppendLogField("Temp boot", DeviceService.TempBootStatus(info));
                var shown = new HashSet<string>(new[] { "product", "variant", "unlocked", "secure", "current-slot", "slot-count", "anti", "is-userspace" }, StringComparer.OrdinalIgnoreCase);
                foreach (var kv in info.RawVars.Where(p => !shown.Contains(p.Key) && !p.Key.Contains(":")).Take(25))
                    AppendLogField(kv.Key, kv.Value);
                AppendLogField("Operation time", string.Format("{0:00}:{1:00}", sw.Elapsed.Minutes, sw.Elapsed.Seconds));
                AppendLogRaw("#1B8A5A", "Operation: Read Info [Fastboot] [Success]");
                completed = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Fastboot read failed: " + ex.Message); }
            finally { _rightWorkspace.IsEnabled = true; EndOperation(!completed); }
        }

        private void AppendDiagResult(DiagDeviceInfo info, TimeSpan elapsed)
        {
            AppendLogField("Connect Device", "OK (" + info.ComPort + ")");
            if (!string.IsNullOrEmpty(info.CompileDate)) AppendLogField("Compile Date", info.CompileDate);
            if (!string.IsNullOrEmpty(info.CompileTime)) AppendLogField("Compile Time", info.CompileTime);
            if (!string.IsNullOrEmpty(info.ModemModel)) AppendLogField("Modem model", info.ModemModel);
            if (!string.IsNullOrEmpty(info.MsmVersion)) AppendLogField("MSM Version", info.MsmVersion);
            if (!string.IsNullOrEmpty(info.MobileModel)) AppendLogField("Mobile Model", info.MobileModel);
            AppendLogField("IMEI (Default)", info.LegacyImei);
            AppendLogField("IMEI (NV 1)", info.Imei1);
            AppendLogField("IMEI (NV 2)", info.Imei2);
            AppendLogField("WIFI MAC", info.WifiMac);
            AppendLogField("BT MAC", info.BtMac);
            AppendLogField("Operation time", elapsed.ToString(@"mm\:ss"));
            if (info.UnavailableFields == 0) AppendLogRaw("#1B8A5A", "Operation: Read Info [Diag] [Success]");
            else AppendLogRaw("#964308", "Operation: Read Info [Diag] [Partial] " + info.UnavailableFields + " of 5 NV fields unavailable.");
        }

        private async Task ReadRadioDiagAsync(bool requireDiag)
        {
            if (OperationBlocked()) return;
            string serial = SelectedAdbSerial();
            if (requireDiag)
            {
                var diagPort = SelectedDiagPort();
                if (diagPort == null)
                {
                    ExplainDiagSelection();
                    return;
                }
                var swDiag = Stopwatch.StartNew();
                bool diagComplete = false;
                bool partial = false;
                StartOperationRaw("Read Information [Diag] (" + diagPort.ComPort + ")");
                try
                {
                    string diagErr = null;
                    var diagInfo = await Task.Run(() =>
                    {
                        CheckDiagPort(diagPort);
                        var result = DiagPortProbe.ReadDiagDeviceInfo(diagPort.ComPort, out diagErr, () => _service.IsCancelled);
                        if (result != null) CheckDiagPort(diagPort);
                        return result;
                    });
                    swDiag.Stop();
                    if (_service.IsCancelled) return;
                    if (diagInfo == null)
                    {
                        AppendLogRaw("#D32F2F", diagErr ?? "DIAG read failed.");
                        return;
                    }
                    AppendDiagResult(diagInfo, swDiag.Elapsed);
                    partial = diagInfo.UnavailableFields != 0;
                    diagComplete = !partial;
                }
                catch (OperationCanceledException) { AppendLogRaw("#964308", "DIAG read stopped."); }
                catch (Exception ex) { AppendLogRaw("#D32F2F", "DIAG read failed: " + ex.Message); }
                finally
                {
                    EndOperation(!diagComplete);
                    if (partial)
                    {
                        _progressText.Text = "Partial read";
                        _progressText.Foreground = B("#964308");
                    }
                }
                return;
            }

            if (!RequireAndroid(serial)) return;
            StartOperationRaw("Reading Radio / Baseband / Telephony...");
            bool radioComplete = false;
            try
            {
                var info = await Task.Run(() => _service.ReadDeviceDetailedInfo(serial));
                var summary = await Task.Run(() => _service.ReadTelephonySummary(serial));
                if (_service.IsCancelled || !HasAndroid(serial)) return;
                AppendRadioFields(info, summary);
                if (summary.Count == 0)
                {
                    AppendLogRaw("#964308", "Operation: Read Info [ADB Radio] incomplete. Registration data unavailable.");
                    return;
                }
                AppendLogRaw("#1B8A5A", "Operation: Read Info [ADB Radio] [Success]");
                radioComplete = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Radio read failed: " + ex.Message); }
            finally { EndOperation(!radioComplete); }
        }

        private async Task VerifyRecoveryBackupAsync(RecoveryPartition partition = RecoveryPartition.EFS)
        {
            if (_isBusy || _isScanning) return;
            string kind = TwrpEfs.Label(partition);
            var dialog = new OpenFileDialog { Title = "Verify " + kind + " Backup", Filter = "OpenDFT TWRP " + kind + " (*.ab)|*.ab" };
            if (Directory.Exists(BackupRoot)) dialog.InitialDirectory = BackupRoot;
            if (!_pickFile(dialog) || _isBusy || _isScanning) return;
            string source = dialog.FileName;
            StartOperationRaw(dialog.Title, true);
            bool success = false;
            try
            {
                long length = await Task.Run(() => TwrpEfs.VerifyBackup(source, () => _service.IsCancelled, partition));
                if (_service.IsCancelled) throw new OperationCanceledException();
                AppendLogField("Archive size", length.ToString("N0") + " bytes");
                AppendLogRaw("#1B8A5A", "SHA-256 matches the local backup receipt. Phone compatibility unchecked.");
                success = true;
            }
            catch (OperationCanceledException) { AppendLogRaw("#D32F2F", "Verification cancelled."); }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Verification failed. " + ex.Message); }
            finally { EndOperation(!success); }
        }

        private async Task RecoveryImageAsync(bool restore, RecoveryPartition partition = RecoveryPartition.EFS)
        {
            if (OperationBlocked()) return;
            string serial = SelectedAdbSerial();
            string kind = TwrpEfs.Label(partition);
            string title = (restore ? "Restore " : "Backup ") + kind;
            if (serial == null || _adbDevices[_adbCombo.SelectedIndex].State != "recovery")
            {
                AppendLogRaw("#964308", title + " requires TWRP recovery with root ADB. A Diagnostics COM port cannot run this operation.");
                return;
            }
            string fileStem = partition.ToString().ToLowerInvariant();
            string source = null;
            if (restore)
            {
                var dialog = new OpenFileDialog { Title = title, Filter = "OpenDFT TWRP " + kind + " (*.ab)|*.ab" };
                if (Directory.Exists(BackupRoot)) dialog.InitialDirectory = BackupRoot;
                if (!ChooseTargetFile(dialog, ActionTargetMode.Adb)) return;
                source = dialog.FileName;
            }
            if (_isBusy || _isScanning || SelectedAdbSerial() != serial || _adbDevices[_adbCombo.SelectedIndex].State != "recovery")
            {
                AppendLog("#D32F2F", "Recovery selection changed. Check the target and try again.");
                return;
            }
            StartOperationRaw(title, true);
            _rightWorkspace.IsEnabled = false;
            bool success = false;
            string folder = null;
            try
            {
                var recovery = _service.RecoveryEfs(serial);
                var profile = await Task.Run(() => recovery.Probe(partition));
                string members = string.Join(", ", profile.Members);
                AppendLogField("TWRP " + kind, members);
                if (profile.Ext4Mount != null) AppendLogField("NVDATA", "EXT4 (TAR) " + profile.Ext4Mount);
                string notice = restore
                    ? "Restore this phone's " + kind + " from " + source + "?\nOpenDFT will save an unencrypted recovery copy first. An interrupted restore may disable cellular service. Keep the phone connected until verification finishes."
                    : "Save an unencrypted " + kind + " backup to Documents\\OpenDFT\\Backups? Keep the archive and .binding file private and together.";
                if (restore && partition == RecoveryPartition.NVRAM_NVDATA)
                    notice += "\nBoth partitions will be restored. An interruption can leave only one partition updated.";
                if (restore && profile.Ext4Mount != null)
                    notice += "\nTWRP may erase current NVDATA files before restoring the EXT4 backup. Verification compares files and permissions.";
                if (MessageBox.Show(this, notice + "\n\nDevice: " + serial + "\nPartitions: " + members, title,
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    _service.CancelCurrentOperation();
                    return;
                }
                if (_service.IsCancelled) throw new OperationCanceledException();
                folder = CreateBackupFolder("TWRP", fileStem + (restore ? "_restore" : ""));
                if (restore)
                {
                    bool changed = await Task.Run(() => recovery.Restore(profile, source, folder,
                        message => Dispatcher.Invoke(new Action(() => AppendLogRaw(ColBluePrimary, message))),
                        () => Dispatcher.Invoke(new Action(() =>
                        {
                            if (_service.IsCancelled || !IsLoaded || SelectedAdbSerial() != serial)
                                throw new OperationCanceledException();
                            _recoveryWriteActive = true;
                            _stopBtn.IsEnabled = false;
                        }))));
                    AppendLogRaw("#1B8A5A", kind + (changed ? " restored and verified by read-back." : " already matches. No writes."));
                }
                else
                {
                    string path = Path.Combine(folder, fileStem + ".ab");
                    await Task.Run(() => recovery.Backup(profile, path));
                    AppendLogRaw("#1B8A5A", "TWRP " + kind + " backup verified. Keep both files together.");
                }
                success = true;
            }
            catch (OperationCanceledException) { AppendLogRaw("#D32F2F", title + " cancelled."); }
            catch (Exception ex) { AppendLogRaw("#D32F2F", title + " failed. " + ex.Message); }
            finally
            {
                _recoveryWriteActive = false;
                _rightWorkspace.IsEnabled = true;
                EndOperation(!success);
                try
                {
                    if (folder != null && Directory.Exists(folder) && Directory.EnumerateFiles(folder).Any())
                        OpenBackupFolder(kind + " backups", folder);
                }
                catch (Exception ex) { AppendLogRaw("#D32F2F", "Cannot list recovery files: " + ex.Message); }
            }
        }

        private static string BackupRoot
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OpenDFT", "Backups"); }
        }

        private void ShowBackups()
        {
            OpenBackupFolder("OpenDFT backups", BackupRoot, true);
        }

        private static string CreateBackupFolder(string port, string tag)
        {
            string dir = Path.Combine(BackupRoot,
                DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + port + "_" + tag + "_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private void OpenBackupFolder(string label, string backupFolder, bool createFolder = false)
        {
            if (string.IsNullOrEmpty(backupFolder)) return;
            AppendLogField(label, backupFolder);
            try { _openExternal(backupFolder, createFolder); }
            catch (Exception ex) { AppendLog("#555555", "Could not open backup folder: " + ex.Message); }
        }

        private static string ComputeFileSha256(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        private void SetProgressPercent(int current, int total)
        {
            if (total <= 0) return;
            double pct = Math.Min(100.0, Math.Max(0.0, (100.0 * current) / total));
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_isBusy) return;
                _progressBar.IsIndeterminate = false;
                _progressBar.Value = pct;
                _progressText.Foreground = B("#111111");
                _progressText.Text = string.Format("{0:0}% ({1}/{2})", current < total ? Math.Min(99, pct) : pct, current, total);
            }));
        }

        private ComPortInfo SelectedDiagPort()
        {
            int index = _portCombo.SelectedIndex - _fastbootDevices.Count;
            if (index < 0 || index >= _comPorts.Count) return null;
            return DeviceService.IsUniqueDiagTarget(_comPorts, _comPorts[index]) ? _comPorts[index] : null;
        }

        private void ExplainDiagSelection()
        {
            var candidates = _comPorts.Where(DiagPortProbe.IsCandidate).ToList();
            if (_scanErrors[2] != null)
                AppendLogRaw("#D32F2F", "Windows USB scan failed. Retry Scan PORT.");
            else if (candidates.Count == 0)
                AppendLogRaw("#964308", "No Diagnostics COM port detected. Check the phone's USB mode and driver, then use Scan PORT.");
            else if (!candidates.Any(port => DeviceService.IsUniqueDiagTarget(_comPorts, port)))
                AppendLogRaw("#964308", "Diagnostics COM port identity is missing or duplicated. Check Device Manager and use Scan PORT.");
            else
                AppendLogRaw("#964308", "Select the Diagnostics COM port in the PORT list: " +
                    string.Join(", ", candidates.Where(port => DeviceService.IsUniqueDiagTarget(_comPorts, port)).Select(port => port.ComPort)));
        }

        private bool SelectionMatches(ComPortInfo selected, int version)
        {
            var current = SelectedDiagPort();
            if (!_isBusy && !_isScanning && version == _portSelectionVersion && current != null &&
                string.Equals(current.ComPort, selected.ComPort, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(current.PnpDeviceId, selected.PnpDeviceId, StringComparison.OrdinalIgnoreCase)) return true;
            AppendLog("#D32F2F", "Port selection or scan state changed. Check the target and try again.");
            return false;
        }

        private void CheckDiagPort(ComPortInfo selected)
        {
            if (!DeviceService.IsUniqueDiagTarget(_service.ListComPorts(), selected))
                throw new IOException("Cannot confirm the selected Diagnostics port. Scan ports again.");
            if (_service.IsCancelled) throw new OperationCanceledException();
        }

        private async Task ReadReferenceQcnAsync(bool useXml)
        {
            if (OperationBlocked()) return;
            var selected = SelectedDiagPort();
            int portVersion = _portSelectionVersion;
            if (selected == null) { ExplainDiagSelection(); return; }
            var dialog = new OpenFileDialog
            {
                Filter = "Qualcomm NV backups (*.qcn;*.xqcn)|*.qcn;*.xqcn",
                Title = "Choose a previous QCN from this phone as the read list"
            };
            if (!_pickFile(dialog)) return;
            string input = dialog.FileName;
            ReferenceQcn plan;
            try { plan = await Task.Run(() => new ReferenceQcn(QcnFile.Inspect(input))); }
            catch (Exception ex) { AppendLog("#D32F2F", "Invalid reference QCN. " + ex.Message); return; }
            if (!SelectionMatches(selected, portVersion)) return;
            string scope = plan.RecordCount + " NV records, " + plan.EfsCount + " EFS pairs, " +
                plan.ProvisioningCount + " provisioning pairs" +
                (plan.EfsCount + plan.ProvisioningCount == 0 ? " (numbered NV only)" : "");
            string message = "Read from " + selected.DisplayLabel + " using this phone's previous QCN?\n\n" +
                scope + ". All listed arrays will be read. The restore filters do not apply.\n\n" +
                "The new backup contains private data. Only the listed entries are covered. " +
                "Any missing entry stops the backup. No data is written to the phone.";
            if (MessageBox.Show(this, message, "READ QCN", MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes || !SelectionMatches(selected, portVersion)) return;

            var sw = Stopwatch.StartNew();
            bool complete = false;
            string folder = null;
            StartOperationRaw("READ QCN on " + selected.ComPort + " [Reference]");
            AppendLogField("Requested", scope);
            _rightWorkspace.IsEnabled = false;
            try
            {
                var backup = await Task.Run(() =>
                {
                    CheckDiagPort(selected);
                    QcnFile.Archive result;
                    using (var session = new DiagNvSession(selected.ComPort))
                        result = plan.Read(session.Exchange, () => _service.IsCancelled, (current, total) =>
                        {
                            if (current == 1 || current % 8 == 0 || current == total)
                                SetProgressPercent(current, total + 1);
                        });
                    CheckDiagPort(selected);
                    return result;
                });
                if (_service.IsCancelled) throw new OperationCanceledException();
                folder = CreateBackupFolder(selected.ComPort, "qcn_reference");
                string path = Path.Combine(folder, "qcn_reference_" + selected.ComPort + (useXml ? ".xqcn" : ".qcn"));
                await Task.Run(() => QcnFile.SaveArchive(path, backup, () => _service.IsCancelled));
                complete = true;
                AppendLogField("Saved path", path);
                string sha = await Task.Run(() => ComputeFileSha256(path));
                File.WriteAllText(Path.Combine(folder, "manifest.txt"),
                    "Scope: all entries listed in the reference. Additional modem data was not scanned.\r\n" +
                    "Read and verified: " + scope + "\r\nPort: " + selected.ComPort + "\r\nFile: " +
                    Path.GetFileName(path) + "\r\nSHA256: " + sha + "\r\nUTC: " + DateTime.UtcNow.ToString("o"));
                AppendLogField("SHA-256", sha);
                AppendLogField("Operation time", sw.Elapsed.ToString(@"hh\:mm\:ss"));
                AppendLogRaw("#1B8A5A", "All reference entries read and verified.");
            }
            catch (OperationCanceledException) { AppendLogRaw("#D32F2F", "READ QCN cancelled before saving."); }
            catch (Exception ex)
            {
                AppendLogRaw(complete ? "#964308" : "#D32F2F", (complete ?
                    "QCN verified. Could not finish the manifest. " : "No QCN saved. ") + ex.Message);
            }
            finally
            {
                _rightWorkspace.IsEnabled = true;
                EndOperation(!complete);
                if (complete) OpenBackupFolder("QCN backup folder", folder);
            }
        }

        private async Task RunQcnOperationAsync(bool write, bool useXml, bool skipImei, int subscription, int maxId,
            bool identityOnly = false, bool compare = false)
        {
            if (OperationBlocked()) return;
            var selected = SelectedDiagPort();
            int portVersion = _portSelectionVersion;
            if (selected == null) { ExplainDiagSelection(); return; }

            string backupFolder = null;
            if (!write)
            {
                var swReadQcn = Stopwatch.StartNew();
                var rejected = new List<int>();
                var commandErrors = new List<int>();
                bool readComplete = false;
                StartOperationRaw("READ QCN (" + (useXml ? "XQCN" : "QCN") + ") on " + selected.ComPort + " [" + DiagNvSession.ArrayLabel(subscription) + "]");
                AppendLogRaw("#964308", "NV range only. Other arrays, EFS and provisioning files are excluded.");
                _rightWorkspace.IsEnabled = false;
                try
                {
                    int lastUi = -64;
                    var records = await Task.Run(() =>
                    {
                        CheckDiagPort(selected);
                        using (var session = new DiagNvSession(selected.ComPort))
                        {
                            return NvBackupService.Scan(session.Exchange, subscription, maxId, () => _service.IsCancelled, (cur, tot) =>
                            {
                                if (cur - lastUi >= 64 || cur == tot) { lastUi = cur; SetProgressPercent(cur, tot); }
                            }, rejected.Add, commandErrors.Add);
                        }
                    });
                    if (_service.IsCancelled) throw new OperationCanceledException();
                    bool partial = rejected.Count + commandErrors.Count > 0;
                    backupFolder = CreateBackupFolder(selected.ComPort, "qcn");
                    string subTag = subscription == -1 ? "legacy" : "nv" + (subscription + 1);
                    string ext = useXml ? ".xqcn" : ".qcn";
                    string filePath = Path.Combine(backupFolder, (partial ? "qcn_partial_" : "qcn_backup_") + selected.ComPort + "_" + subTag + ext);
                    await Task.Run(() =>
                    {
                        if (_service.IsCancelled) throw new OperationCanceledException();
                        QcnFile.Save(filePath, records);
                    });
                    swReadQcn.Stop();
                    string sha = ComputeFileSha256(filePath);
                    File.WriteAllText(Path.Combine(backupFolder, "manifest.txt"),
                        "Format: " + (useXml ? "XQCN" : "QCN") + " (numbered NV backup)\r\nPort: " + selected.ComPort +
                        "\r\nSubscription: " + subscription + "\r\nRange: 0-" + maxId +
                        (partial ? "\r\nPartial backup" : "") +
                        (rejected.Count > 0 ? "\r\nNV status 6, skipped IDs: " + string.Join(", ", rejected) : "") +
                        (commandErrors.Count > 0 ? "\r\nDIAG 0x14, skipped IDs: " + string.Join(", ", commandErrors) : "") +
                        "\r\nRecords: " + records.Count + "\r\nFile: " + Path.GetFileName(filePath) +
                        "\r\nSHA256: " + sha + "\r\nUTC: " + DateTime.UtcNow.ToString("o"));
                    AppendLogField("Saved path", filePath);
                    AppendLogField("NV records saved", records.Count.ToString());
                    AppendLogField("SHA-256", sha);
                    AppendLogField("Operation time", string.Format("{0:00}:{1:00}", swReadQcn.Elapsed.Minutes, swReadQcn.Elapsed.Seconds));
                    if (partial) AppendLogRaw("#964308", "Partial QCN saved. NV status 6: " + rejected.Count + " | DIAG 0x14: " + commandErrors.Count + ". See manifest.txt.");
                    else AppendLogRaw("#1B8A5A", "Numbered NV records saved and verified for the selected range.");
                    readComplete = true;
                }
                catch (OperationCanceledException) { AppendLogRaw("#D32F2F", "READ QCN cancelled before saving."); }
                catch (Exception ex)
                {
                    AppendLogRaw("#D32F2F", "READ QCN: " + ex.Message);
                    if (rejected.Count > 0) AppendLogRaw("#964308", "NV status 6 (bad parameter) for " + rejected.Count + " items. First NV ID: " + rejected[0]);
                    if (commandErrors.Count > 0) AppendLogRaw("#964308", "DIAG 0x14 for " + commandErrors.Count + " items. First NV ID: " + commandErrors[0]);
                }
                finally
                {
                    _rightWorkspace.IsEnabled = true;
                    EndOperation(!readComplete);
                    if (readComplete && rejected.Count + commandErrors.Count > 0)
                    {
                        _progressText.Text = "Partial backup";
                        _progressText.Foreground = B("#964308");
                    }
                    if (readComplete) OpenBackupFolder("QCN backup folder", backupFolder);
                }
                return;
            }

            string operation = compare ? "Compare QCN" : "WRITE QCN";
            var dialog = new OpenFileDialog { Filter = "Qualcomm NV backups (*.qcn;*.xqcn)|*.qcn;*.xqcn", Title = operation };
            if (!_pickFile(dialog)) return;
            string path = dialog.FileName;
            List<NvRecord> source;
            QcnFile.Archive archive;
            try
            {
                archive = await Task.Run(() => QcnFile.Inspect(path));
                source = archive.SelectRecords(subscription, skipImei, identityOnly);
            }
            catch (Exception ex)
            {
                AppendLog("#D32F2F", operation + ": " + ex.Message);
                return;
            }

            if (!SelectionMatches(selected, portVersion)) return;
            int targetCount = source.Count;
            string message = string.Format("{0} numbered NV records on {1} ({2}).\n{3} other NV records, {4} EFS pairs and {5} provisioning pairs excluded.\n",
                targetCount, selected.DisplayLabel, DiagNvSession.ArrayLabel(subscription), archive.Records.Count - targetCount, archive.EfsPairs, archive.ProvisioningPairs);
            message += source.Any(r => r.Item == 550) ? "Includes the original IMEI (NV 550).\n" : "IMEI (NV 550) excluded or absent.\n";
            if (!compare)
            {
                message += "\nConfirm this backup belongs to this exact phone and subscription. Array numbers do not prove physical SIM order. A rollback backup will be saved before writing. Restore selected NV records?";
                if (MessageBox.Show(this, message, operation, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return;
                if (!SelectionMatches(selected, portVersion)) return;
            }
            else AppendLogRaw(ColBluePrimary, message);

            var swWriteQcn = Stopwatch.StartNew();
            string identityState = null;
            bool operationComplete = false;
            StartOperationRaw(operation + " on " + selected.ComPort + " (" + targetCount + " records)");
            _rightWorkspace.IsEnabled = false;
            try
            {
                int restored = await Task.Run(() =>
                {
                    CheckDiagPort(selected);
                    string journalPath = null;
                    string rollbackExt = useXml ? ".xqcn" : ".qcn";
                    using (var session = new DiagNvSession(selected.ComPort))
                    {
                        if (compare) return NvBackupService.Compare(session.Exchange, source, () => _service.IsCancelled,
                            SetProgressPercent, state => identityState = state);
                        return NvBackupService.Restore(session.Exchange, source, skipImei, originals =>
                        {
                            backupFolder = CreateBackupFolder(selected.ComPort, "qcn_rollback");
                            journalPath = Path.Combine(backupFolder, "journal.txt");
                            string rollbackPath = Path.Combine(backupFolder, "rollback_before_write" + rollbackExt);
                            QcnFile.Save(rollbackPath, originals);
                            File.WriteAllText(Path.Combine(backupFolder, "manifest.txt"),
                                "Rollback Format: " + (useXml ? "XQCN" : "QCN") + "\r\nSubscription: " + subscription +
                                "\r\nArray: " + DiagNvSession.ArrayLabel(subscription) +
                                "\r\nPort: " + selected.ComPort + "\r\nRecords: " + originals.Count +
                                "\r\nSkipImei: " + skipImei + "\r\nSHA256: " + ComputeFileSha256(rollbackPath) +
                                "\r\nUTC: " + DateTime.UtcNow.ToString("o"));
                            CheckDiagPort(selected);
                        }, () => _service.IsCancelled,
                        line => { if (journalPath != null) File.AppendAllText(journalPath, DateTime.UtcNow.ToString("o") + " " + line + Environment.NewLine); },
                        (cur, tot) => SetProgressPercent(cur, tot));
                    }
                });
                swWriteQcn.Stop();
                operationComplete = true;
                AppendLogField("Operation time", string.Format("{0:00}:{1:00}", swWriteQcn.Elapsed.Minutes, swWriteQcn.Elapsed.Seconds));
                if (compare)
                {
                    if (identityState != null) AppendLogField("NV 550", identityState);
                    AppendLogRaw(ColBluePrimary, string.Format("Compared {0} records. {1} identical, {2} different. No writes.", targetCount, targetCount - restored, restored));
                }
                else
                {
                    if (restored == 0) AppendLogRaw("#555555", "WRITE QCN: All selected records already match. Nothing was written.");
                    else AppendLogRaw("#1B8A5A", string.Format("WRITE QCN completed. {0} written and verified, {1} unchanged.", restored, targetCount - restored));
                    if (restored > 0) AppendLogRaw("#555555", "Persistence after reboot and network registration have not been verified.");
                }
            }
            catch (OperationCanceledException) { AppendLogRaw("#D32F2F", operation + " cancelled before writing."); }
            catch (Exception ex) { AppendLogRaw("#D32F2F", operation + ": " + ex.Message); }
            finally
            {
                if (backupFolder != null) AppendLogField("QCN rollback folder", backupFolder);
                _rightWorkspace.IsEnabled = true;
                EndOperation(!operationComplete);
            }
        }

        private async Task RepairOriginalImeiSlotsAsync(List<KeyValuePair<int, string>> slots)
        {
            if (OperationBlocked()) return;
            if (slots == null || slots.Count == 0) { AppendLog("#D32F2F", "Select an NV target."); return; }
            var selected = SelectedDiagPort();
            int portVersion = _portSelectionVersion;
            if (selected == null) { ExplainDiagSelection(); return; }
            string targetSummary = string.Join(", ", slots.Select(s => DiagNvSession.ArrayLabel(s.Key)));
            if (MessageBox.Show(this, "Restore the entered original factory IMEI(s) on " + selected.DisplayLabel + "?\n\nNV target: " + targetSummary + ". Array names do not establish physical SIM order.\nA raw NV backup will be saved before writing. Modem service may be affected. Physical-device validation is pending.",
                "Repair [Diag]", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (!SelectionMatches(selected, portVersion)) return;
            string backupFolder = null;
            var originals = new Dictionary<int, byte[]>();
            var swRepair = Stopwatch.StartNew();
            bool repairComplete = false;
            StartOperationRaw("Repair [Diag] on " + selected.ComPort + " (" + targetSummary + ")");
            _rightWorkspace.IsEnabled = false;
            try
            {
                await Task.Run(() => CheckDiagPort(selected));
                int written = await Task.Run(() => DiagImeiRepair.RepairPortSlots(selected.ComPort, slots, (sub, original) =>
                {
                    originals.Add(sub, original);
                    if (originals.Count != slots.Count) return;
                    backupFolder = CreateBackupFolder(selected.ComPort, "nv550");
                    NvBackupService.SaveRepairBackup(backupFolder, selected, originals);
                    CheckDiagPort(selected);
                }, () => _service.IsCancelled));
                swRepair.Stop();
                repairComplete = true;
                AppendLogField("Operation time", string.Format("{0:00}:{1:00}", swRepair.Elapsed.Minutes, swRepair.Elapsed.Seconds));
                if (written == 0) AppendLogRaw("#555555", "Repair [Diag]: All selected records already match. Nothing was written.");
                else AppendLogRaw("#1B8A5A", string.Format("Repair [Diag] completed. {0} written and verified, {1} unchanged.", written, slots.Count - written));
                if (written > 0) AppendLogRaw("#555555", "Persistence after reboot and network registration have not been verified.");
            }
            catch (OperationCanceledException) { AppendLogRaw("#D32F2F", "Repair cancelled before writing."); }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Repair [Diag]: " + ex.Message); }
            finally
            {
                if (backupFolder != null) AppendLogField("NV backup folder", backupFolder);
                _rightWorkspace.IsEnabled = true;
                EndOperation(!repairComplete);
            }
        }

        private async Task InstallLocalMiDiagAsync()
        {
            var serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;
            var dialog = new OpenFileDialog { Filter = "Android APK (*.apk)|*.apk", Title = "Select your local MiDiag APK", FileName = "midiag.apk" };
            if (!string.IsNullOrEmpty(_lastApkDir) && Directory.Exists(_lastApkDir))
                dialog.InitialDirectory = _lastApkDir;
            if (!ChooseTargetFile(dialog, ActionTargetMode.Adb)) return;
            _lastApkDir = Path.GetDirectoryName(dialog.FileName);
            ComPortInfo detectedPort = null;
            bool ambiguous = false;
            try
            {
                using (var file = File.OpenRead(dialog.FileName))
                using (var hash = SHA256.Create())
                {
                    if (file.ReadByte() != 'P' || file.ReadByte() != 'K') throw new InvalidDataException("Missing APK archive header.");
                    file.Position = 0;
                    string digest = BitConverter.ToString(await Task.Run(() => hash.ComputeHash(file))).Replace("-", "");
                    AppendLogField("Selected APK SHA-256", digest);
                    if (_isBusy || SelectedAdbSerial() != serial) throw new IOException("ADB selection changed or busy. Retry.");
                    var request = new SafeActionRequest { Mode = ActionTargetMode.Adb, Serial = serial,
                        ActionId = "adb_install_apk", Title = "Install local APK on " + serial, LocalFilePath = dialog.FileName };
                    var preview = SafetyGuard.EvaluateActionSafety(request);
                    if (!ConfirmDialog.Show(this, preview) || preview.Blocked) return;
                    if (_isBusy || _isScanning || SelectedAdbSerial() != serial || _adbDevices[_adbCombo.SelectedIndex].State != "device")
                        throw new IOException("Check the authorized ADB device and try again.");
                    StartOperationRaw("Installing local APK on " + serial);
                    _rightWorkspace.IsEnabled = false;
                    try
                    {
                        var result = await Task.Run(() => _service.ExecuteSafeAction(request));
                        if (!DiagPortProbe.InstallConfirmed(result))
                            throw new IOException(DiagPortProbe.FormatInstallFailure(result));
                        AppendLogRaw("#1B8A5A", "APK installed. Open the helper on the phone.");
                        AppendLogRaw(ColBluePrimary, "Waiting up to 30 seconds for a Diagnostics port...");
                        var timer = Stopwatch.StartNew();
                        while (timer.Elapsed.TotalSeconds < 30 && !_service.IsCancelled)
                        {
                            var ports = await Task.Run(() => _service.ListComPorts().Where(DiagPortProbe.IsCandidate).ToList());
                            if (_service.IsCancelled) return;
                            if (ports.Count > 0)
                            {
                                foreach (var port in ports) AppendLogField("Diagnostics candidate", port.DisplayLabel);
                                ambiguous = ports.Count > 1;
                                if (ambiguous) AppendLogRaw("#964308", "Multiple Diagnostics ports found. Select the target in the PORT list.");
                                else
                                {
                                    detectedPort = ports[0];
                                    AppendLogRaw(ColBluePrimary, "Diagnostics port detected. Select DIAG in Operation Mode and use Read Info.");
                                }
                                break;
                            }
                            await Task.Delay(1000);
                        }
                        if (detectedPort == null && !ambiguous && !_service.IsCancelled) AppendLogRaw("#D32F2F", "No Diagnostics port detected. Retry Scan PORT.");
                    }
                    finally { _rightWorkspace.IsEnabled = true; EndOperation(detectedPort == null); }
                }
            }
            catch (Exception ex) { AppendLog("#D32F2F", "MiDiag: " + ex.Message); }
            await RefreshAllConnectionsAsync(quiet: true);
            if (ambiguous) { _choosePort = true; _portCombo.SelectedIndex = -1; }
            if (detectedPort == null) return;
            int idx = _comPorts.FindIndex(p => DiagPortProbe.IsCandidate(p) && p.ComPort == detectedPort.ComPort && p.PnpDeviceId == detectedPort.PnpDeviceId);
            _portCombo.SelectedIndex = idx >= 0 ? _fastbootDevices.Count + idx : -1;
        }

        private async Task OpenDeveloperOptionsAsync()
        {
            if (_isBusy || _isScanning) return;
            string serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;
            StartOperationRaw("Developer Options", true);
            bool complete = false;
            try
            {
                var response = await Task.Run(() => _service.ReadRawShellDiagnostic(serial,
                    "am start -W --user current -a android.settings.APPLICATION_DEVELOPMENT_SETTINGS"));
                if (_service.IsCancelled || !HasAndroid(serial)) return;
                if (!OutputParsers.ActivityOpened(response))
                    throw new IOException("Android did not confirm Developer Options on this device.");
                AppendLogRaw("#1B8A5A", "Developer Options opened. No settings changed.");
                complete = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private async Task DisableXiaomiUpdatesAsync()
        {
            if (_isBusy || _isScanning) return;
            string serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;
            if (MessageBox.Show(this, "Disable the Xiaomi updater on " + serial +
                "?\nIf Android refuses, OpenDFT will try removing the updater for user 0. You may miss security updates.",
                "Disable Update(adb)", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (_isBusy || _isScanning || !HasAndroid(serial)) { AppendLogRaw("#D32F2F", "Check the ADB target and retry."); return; }
            bool complete = false;
            StartOperationRaw("Disabling Xiaomi updater for user 0...");
            try
            {
                var results = await Task.Run(() => _service.DisableUpdatePackages(serial));
                foreach (var line in results) AppendLogRaw("#222222", line);
                AppendLogRaw("#1B8A5A", "Operation: Disable Update(adb) [Success]");
                complete = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Disable Update(adb) failed: " + ex.Message); }
            finally { EndOperation(!complete); }
        }

        private async Task RestoreXiaomiUpdatesAsync()
        {
            if (_isBusy || _isScanning) return;
            string serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;
            bool complete = false;
            StartOperationRaw("Enabling Xiaomi updater for user 0...");
            try
            {
                var results = await Task.Run(() => _service.RestoreUpdatePackages(serial));
                foreach (var line in results) AppendLogRaw("#222222", line);
                AppendLogRaw("#1B8A5A", "Operation: Enable Update(adb) [Success]");
                complete = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Enable Update(adb) failed: " + ex.Message); }
            finally { EndOperation(!complete); }
        }

        private async Task ExportDiagnosticSnapshotAsync()
        {
            string serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;
            bool complete = false;
            StartOperationRaw("Exporting device & modem metadata snapshot...");
            try
            {
                var info = await Task.Run(() => _service.ReadDeviceDetailedInfo(serial));
                if (_service.IsCancelled || !HasAndroid(serial)) return;
                var props = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "getprop"));
                if (_service.IsCancelled || !HasAndroid(serial)) return;
                if (!props.Success || string.IsNullOrWhiteSpace(props.Stdout))
                    throw new IOException("No system properties received.");
                string outPath = Path.Combine(CreateBackupFolder("ADB", "props"), "device.txt");
                using (var writer = new StreamWriter(new FileStream(outPath, FileMode.CreateNew, FileAccess.Write)))
                    writer.Write("OpenDFT Diagnostic Snapshot\nModel: {0} ({1})\nAndroid: {2}\nModem: {3}\nBootloader: {4}\n\n--- GETPROP ---\n{5}",
                        info.Model, info.Codename, info.AndroidVersion, info.Baseband, info.FlashLocked, props.Stdout);
                complete = true;
                AppendLogRaw("#1B8A5A", "Snapshot saved: " + outPath);
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private string SelectBootImage()
        {
            var dlg = new OpenFileDialog { Filter = "Android boot image with kernel (*.img)|*.img" };
            return ChooseTargetFile(dlg, ActionTargetMode.Fastboot) ? dlg.FileName : null;
        }

        private async Task BrowseAndTempBootImgAsync()
        {
            if (_isBusy || _isScanning) return;
            string serial = SelectedFastbootSerial();
            if (serial == null) { AppendLogRaw("#D32F2F", "Select the Fastboot device in the PORT list."); return; }
            string file = SelectBootImage();
            if (file == null) return;
            if (serial != SelectedFastbootSerial()) { AppendLogRaw("#D32F2F", "Fastboot selection changed."); return; }
            await ConfirmTempBootAsync(file);
        }

        private Task ConfirmTempBootAsync(string path)
        {
            return RunGuardedFastbootAction("fastboot_boot_image", "Temp Boot (RAM)", localFile: path);
        }

        private Task ReadBootloaderAndAvbAsync() { return ReadBootReportAsync(false); }
        private Task ReadBootLayoutAsync() { return ReadBootReportAsync(true); }

        private async Task ReadBootReportAsync(bool includeLayout)
        {
            if (_isBusy || _isScanning) return;
            string serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;
            StartOperationRaw(includeLayout ? "Check Boot Layout" : "OEM Unlock Check", true);
            bool success = false;
            try
            {
                var report = await Task.Run(() => includeLayout ? _service.ReadBootLayout(serial) : _service.ReadBootStatus(serial));
                if (_service.IsCancelled) return;
                if (!HasAndroid(serial)) throw new IOException("ADB device selection changed.");
                foreach (var line in report.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int separator = line.IndexOf(':');
                    if (separator > 0) AppendLogField(line.Substring(0, separator), line.Substring(separator + 1).Trim());
                }
                success = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!success); }
        }

        private Task ReadBatteryDetailedAsync()
        {
            return ReadShellReportAsync("Battery", "dumpsys battery");
        }

        private Task ReadDrmInfoAsync()
        {
            return ReadShellReportAsync("DRM / Widevine", "getprop | grep -iE 'widevine|keymaster|tee|keystore' | head -n 15", "dumpsys media.drm | head -n 30");
        }

        private Task ReadLogcatErrorsAsync()
        {
            return ReadShellReportAsync("Logcat Errors", "logcat -d -t 50 '*:E'");
        }

        private async Task ReadShellReportAsync(string title, params string[] commands)
        {
            if (_isBusy || _isScanning) return;
            string serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;
            StartOperationRaw(title, true);
            bool complete = false;
            try
            {
                foreach (var command in commands)
                {
                    var res = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, command));
                    if (!res.Success || _service.IsCancelled) throw new IOException(res.Error ?? "ADB query failed.");
                    bool logcat = command.StartsWith("logcat ", StringComparison.Ordinal);
                    string error = OutputParsers.CommandError(res.Stderr) ?? (logcat ? null : OutputParsers.CommandError(res.Stdout));
                    if (error != null) throw new IOException("Service unavailable or permission denied. " + error);
                    if (string.IsNullOrWhiteSpace(res.Stdout))
                    {
                        if (logcat) { AppendLogRaw("#444444", "No errors returned."); complete = true; }
                        continue;
                    }
                    foreach (var line in res.Stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Take(50))
                        AppendLogRaw("#222222", line.Trim());
                    complete = true;
                }
                if (!complete) AppendLogRaw("#D32F2F", "No diagnostic data returned.");
            }
            catch (Exception ex) { complete = false; AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private async Task DumpPartitionsToLogAsync()
        {
            await LoadPartitionsAsync(true);
        }

        private async Task CaptureScreenshotAsync()
        {
            string serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;
            if (OperationBlocked()) return;
            var dlg = new SaveFileDialog { Filter = "PNG Image (*.png)|*.png", FileName = "OpenDFT_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png" };
            if (!_pickFile(dlg)) return;
            if (_isBusy || _isScanning || !HasAndroid(serial)) { AppendLog("#D32F2F", "Check the ADB target and retry."); return; }
            string path = dlg.FileName;
            bool complete = false;
            StartOperationRaw("Capturing Screenshot...");
            try
            {
                var res = await Task.Run(() => _service.CaptureScreenshot(serial, path));
                complete = res.Success;
                AppendLogRaw(complete ? "#1B8A5A" : "#D32F2F", complete ? "Saved: " + path : "Failed: " + res.Error);
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private async Task LoadPartitionsAsync(bool log = false)
        {
            if (_isBusy || _isScanning) return;
            string serial = SelectedAdbSerial();
            if (serial == null) { RequireAndroid(serial); return; }
            if (!HasAndroid(serial) && _adbDevices[_adbCombo.SelectedIndex].State != "recovery")
            {
                AppendLog("#D32F2F", "Select an authorized ADB device or recovery.");
                return;
            }
            var view = _partListView;
            if (!log) view.ItemsSource = null;
            StartOperationRaw("Mounted Partitions", true);
            bool complete = false;
            try
            {
                var parts = await Task.Run(() => _service.ListPartitions(serial));
                if (SelectedAdbSerial() != serial) throw new IOException("ADB device selection changed.");
                if (log)
                    foreach (var p in parts) AppendLogField(p.MountedOn, p.Used + " / " + p.Size + " (" + p.UsePercent + ")");
                else view.ItemsSource = parts;
                complete = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private async Task LoadPackagesAsync()
        {
            if (OperationBlocked()) return;
            string serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;
            StartOperationRaw("Listing packages...");
            bool complete = false;
            _packageDevice = null;
            _cachedPackages.Clear();
            _pkgListBox.Items.Clear();
            try
            {
                var packages = await Task.Run(() => _service.ListPackages(serial));
                if (!HasAndroid(serial)) throw new IOException("ADB device selection changed.");
                _cachedPackages = packages;
                _packageDevice = serial;
                ApplyPackageFilter();
                AppendLogField("Packages", _cachedPackages.Count.ToString());
                complete = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private void ApplyPackageFilter()
        {
            if (_pkgListBox == null) return;
            string q = (_pkgFilterBox != null ? _pkgFilterBox.Text : "").Trim();
            _pkgListBox.Items.Clear();
            if (!HasAndroid(_packageDevice)) return;
            int type = _packageType.SelectedIndex;
            foreach (var p in _cachedPackages)
                if ((type == 0 || (type == 1 && !p.IsSystem) || (type == 2 && p.IsSystem) || (type == 3 && p.IsDisabled)) &&
                    (string.IsNullOrEmpty(q) || p.PackageName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))
                    _pkgListBox.Items.Add(p.PackageName + (p.IsDisabled ? " [DISABLED]" : ""));
        }

        private async Task BrowseAndInstallApkAsync()
        {
            string serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;
            var dlg = new OpenFileDialog { Filter = "Android APK (*.apk)|*.apk" };
            if (!ChooseTargetFile(dlg, ActionTargetMode.Adb)) return;
            if (!HasAndroid(serial)) { AppendLog("#D32F2F", "ADB selection changed. Select the APK again."); return; }
            await RunGuardedAdbAction("adb_install_apk", "Install APK", localFile: dlg.FileName);
        }

        private async Task BackupSelectedApkAsync()
        {
            string serial = SelectedAdbSerial();
            if (OperationBlocked()) return;
            if (!HasAndroid(serial) || serial != _packageDevice) { AppendLog("#D32F2F", "Reload packages for the selected device."); return; }
            var packages = _pkgListBox.SelectedItems.Cast<string>().Select(p => p.Split(' ')[0]).Distinct().ToList();
            if (packages.Count == 0) { AppendLog("#D32F2F", "Select at least one app."); return; }
            StartOperationRaw(packages.Count > 1 ? "Backup Mass App" : "Backup APK", true);
            _rightWorkspace.IsEnabled = false;
            string folder = null;
            int done = 0;
            try
            {
                folder = CreateBackupFolder("ADB", "apk");
                for (int i = 0; i < packages.Count; i++)
                {
                    if (_service.IsCancelled) break;
                    var pkg = packages[i];
                    var result = await Task.Run(() => _service.BackupPackageApk(serial, pkg, folder));
                    if (result.Success) done++;
                    AppendLogRaw(result.Success ? "#1B8A5A" : "#D32F2F",
                        pkg + (result.Success ? "  OK" : "  " + (result.Error ?? "Backup failed.")));
                    SetProgressPercent(i + 1, packages.Count);
                }
                AppendLogField("Apps backed up", done + " / " + packages.Count);
            }
            catch (Exception ex) { AppendLog("#D32F2F", ex.Message); }
            finally
            {
                _rightWorkspace.IsEnabled = true;
                EndOperation(done != packages.Count);
                OpenBackupFolder("APK backups", folder);
            }
        }

        private async Task RunGuardedAdbAction(string actionId, string title, string packageName = null, string localFile = null)
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { RequireAndroid(serial); return; }
            if (!SupportsAdbAction(actionId))
            {
                if (actionId == "adb_sideload_zip") AppendLogRaw("#964308", "Select an ADB sideload connection for this action.");
                else RequireAndroid(serial);
                return;
            }
            await ExecuteGuarded(new SafeActionRequest { ActionId = actionId, Title = title, Mode = ActionTargetMode.Adb, Serial = serial, PackageName = packageName, LocalFilePath = localFile });
        }

        private bool SupportsAdbAction(string actionId)
        {
            if (SelectedAdbSerial() == null) return false;
            string state = _adbDevices[_adbCombo.SelectedIndex].State;
            if (actionId == "adb_sideload_zip") return state == "sideload";
            return state == "device" || (state == "recovery" && actionId.StartsWith("adb_reboot_", StringComparison.Ordinal));
        }

        private async Task RunGuardedFastbootAction(string actionId, string title, string partition = null, string localFile = null, string targetSlot = null)
        {
            string serial = SelectedFastbootSerial();
            if (serial == null) { AppendLog("#D32F2F", "Select the Fastboot device in the PORT list."); return; }
            await ExecuteGuarded(new SafeActionRequest { ActionId = actionId, Title = title, Mode = ActionTargetMode.Fastboot, Serial = serial, Partition = partition, LocalFilePath = localFile, TargetSlot = targetSlot });
        }

        private async Task ExecuteGuarded(SafeActionRequest req)
        {
            if (OperationBlocked()) return;
            try
            {
                if (!string.IsNullOrWhiteSpace(req.LocalFilePath))
                    req.LocalFilePath = SafetyGuard.ValidateLocalFilePath(req.LocalFilePath, null);
                // Keep the confirmed input unchanged until the tool exits.
                using (string.IsNullOrWhiteSpace(req.LocalFilePath) ? null : File.OpenRead(req.LocalFilePath))
                    await ConfirmAndExecuteAsync(req);
            }
            catch (Exception ex) { AppendLog("#D32F2F", req.Title + ": " + ex.Message); }
        }

        private async Task ConfirmAndExecuteAsync(SafeActionRequest req)
        {
            int version = req.Mode == ActionTargetMode.Adb ? _adbSelectionVersion : _portSelectionVersion;
            var preview = SafetyGuard.EvaluateActionSafety(req);
            if (!ConfirmDialog.Show(this, preview))
            {
                if (preview.Blocked) AppendLog("#D32F2F", preview.BlockReason);
                else AppendLog("#555555", "Cancelled: " + req.Title);
                return;
            }
            if (_isBusy || _isScanning || version != (req.Mode == ActionTargetMode.Adb ? _adbSelectionVersion : _portSelectionVersion) ||
                req.Serial != (req.Mode == ActionTargetMode.Fastboot ? SelectedFastbootSerial() : SelectedAdbSerial()) ||
                (req.Mode == ActionTargetMode.Adb && !SupportsAdbAction(req.ActionId)))
            {
                AppendLog("#D32F2F", "Device selection or scan state changed. Check the target and try again.");
                return;
            }
            bool completed = false;
            StartOperationRaw(req.Title + "...");
            _rightWorkspace.IsEnabled = false;
            try
            {
                var res = await Task.Run(() => _service.ExecuteSafeAction(req));
                if (req.ActionId == "adb_install_apk" && !DiagPortProbe.InstallConfirmed(res))
                    throw new IOException(DiagPortProbe.FormatInstallFailure(res));
                if (_service.IsCancelled) return;
                completed = res.Success;
                if (res.Success)
                {
                    string combined = string.Join("\n", new[] { res.Stdout, res.Stderr }.Where(s => !string.IsNullOrWhiteSpace(s)));
                    if (preview.Args.Any(arg => arg.StartsWith("am start -a android.intent.action.DIAL ", StringComparison.Ordinal)))
                        AppendLogRaw(ColBluePrimary, "Dialer request sent. Check the phone screen. Use Scan PORT to verify Diagnostics.");
                    else AppendLogRaw("#1B8A5A", string.IsNullOrEmpty(combined) ? req.Title + " -> OK" : combined);
                    if (req.ActionId == "fastboot_boot_image")
                        AppendLogField("Temp Boot", "Fastboot accepted the image. Android startup and root access remain unverified.");
                }
                else AppendLogRaw("#D32F2F", !string.IsNullOrEmpty(res.Error) ? res.Error : (!string.IsNullOrEmpty(res.Stderr) ? res.Stderr : res.Stdout));
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Operation failed: " + ex.Message); }
            finally
            {
                _rightWorkspace.IsEnabled = true;
                EndOperation(!completed);
            }
            await RefreshAllConnectionsAsync(quiet: true);
            if (completed && req.Serial == _packageDevice && HasAndroid(req.Serial) &&
                (req.ActionId == "adb_install_apk" || req.ActionId == "adb_enable_package" ||
                 req.ActionId == "adb_disable_package" || req.ActionId == "adb_uninstall_user0"))
                await LoadPackagesAsync();
        }

        private async Task ScanDriversAsync()
        {
            if (OperationBlocked()) return;
            StartOperationRaw("Windows USB / Platform-Tools Audit", true);
            bool complete = false;
            try
            {
                var tools = await Task.Run(() => _service.GetToolsStatus());
                if (_service.IsCancelled) return;
                AppendLogField("ADB", tools.AdbFound ? tools.AdbPath : "MISSING");
                AppendLogField("Fastboot", tools.FastbootFound ? tools.FastbootPath : "MISSING");
                var pnpItems = await Task.Run(() => DriverService.ListUsbAndProblemDevices());
                if (_service.IsCancelled) return;
                foreach (var item in pnpItems)
                {
                    string device = item.Name + " (" + item.PnpDeviceId + ")";
                    if (item.ErrorCode < 0) AppendLogRaw("#964308", "Unknown driver status: " + device);
                    else if (item.ErrorCode > 0) AppendLogRaw("#D32F2F", "Driver error (Code " + item.ErrorCode + "): " + device);
                    else AppendLogField("USB OK", device);
                }
                if (pnpItems.Count == 0) AppendLogRaw("#555555", "No matching USB devices or driver errors detected.");
                complete = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "USB diagnostics failed: " + ex.Message); }
            finally { EndOperation(!complete); }
        }

        private async Task InstallDetectedLocalDriversAsync()
        {
            if (OperationBlocked()) return;
            var found = DriverService.FindLocalDriverPackages();
            if (found.Count == 0)
            {
                AppendLog("#D32F2F", "No .inf driver files found in 'drivers\\' or Android SDK extras. Use 'Install Driver (.inf / .zip)...' to select your driver archive.");
                return;
            }
            await InstallInfFilesAsync(found);
        }

        private async Task PrepareGoogleDriverAsync()
        {
            if (OperationBlocked()) return;
            StartOperationRaw("Checking Google USB Driver r13 (ADB / Fastboot)...");
            string path = null;
            try
            {
                path = await Task.Run(() => GoogleUsbDriver.ImportLocal(AppDomain.CurrentDomain.BaseDirectory,
                    GoogleUsbDriver.Folder, () => _service.IsCancelled));
                if (_service.IsCancelled) return;
                if (path == null)
                {
                    var choice = MessageBox.Show(this,
                        "Download Google USB Driver r13 (8.3 MB) from dl.google.com?\n\n" +
                        "Review the Android SDK License Agreement on the official Google USB Driver page:\n" +
                        GoogleUsbDriver.Terms + "\n\nYes: I agree to the license and want to download.\n" +
                        "No: Open the terms without downloading.\nCancel: Stop.\n\nInstallation requires separate approval.",
                        "Google USB Driver", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
                    if (choice != MessageBoxResult.Yes)
                    {
                        _service.CancelCurrentOperation();
                        if (choice == MessageBoxResult.No)
                            _openExternal(GoogleUsbDriver.Terms, false);
                        return;
                    }
                    AppendLogField("Downloading", "Google USB Driver r13");
                    path = await Task.Run(() => GoogleUsbDriver.Download(() => _service.IsCancelled));
                }
                if (_service.IsCancelled) return;
                AppendLogField("Verified driver (SHA-256)", path);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { AppendLog("#D32F2F", "Google USB Driver: " + ex.Message); return; }
            finally { EndOperation(path == null); }
            await InstallDriverPackageAsync(path, true);
        }

        private async Task InstallLocalDriverPackageAsync()
        {
            if (OperationBlocked()) return;
            var dlg = new OpenFileDialog
            {
                Filter = "Windows Driver INF or ZIP (*.inf;*.zip)|*.inf;*.zip",
                Title = "Select USB Driver (.inf or .zip archive)"
            };
            if (!string.IsNullOrEmpty(_lastDriverDir) && Directory.Exists(_lastDriverDir))
                dlg.InitialDirectory = _lastDriverDir;
            else if (Directory.Exists(GoogleUsbDriver.Folder))
                dlg.InitialDirectory = GoogleUsbDriver.Folder;
            if (!_pickFile(dlg)) return;
            _lastDriverDir = Path.GetDirectoryName(dlg.FileName);
            await InstallDriverPackageAsync(dlg.FileName, false);
        }

        private async Task InstallDriverPackageAsync(string packagePath, bool verifyGoogle)
        {
            if (OperationBlocked()) return;

            string tempExtractDir = null;
            try
            {
                List<string> infs;
                if (string.Equals(Path.GetExtension(packagePath), ".zip", StringComparison.OrdinalIgnoreCase))
                {
                    string scratch = Path.Combine(Path.GetTempPath(), "OpenDFT_Driver_" + Guid.NewGuid().ToString("N"));
                    if (Directory.Exists(scratch)) throw new IOException("Temporary folder already exists.");
                    tempExtractDir = Directory.CreateDirectory(scratch).FullName;
                    StartOperationRaw("Extracting driver archive: " + Path.GetFileName(packagePath));
                    bool extracted = false;
                    try
                    {
                        infs = await Task.Run(() =>
                        {
                            using (var locked = File.OpenRead(packagePath))
                            {
                                if (verifyGoogle) GoogleUsbDriver.Verify(locked);
                                return DriverService.ExtractDriverZipSafely(packagePath,
                                    Path.Combine(tempExtractDir, "package"), () => _service.IsCancelled);
                            }
                        });
                        if (_service.IsCancelled) return;
                        extracted = true;
                    }
                    catch (OperationCanceledException) { return; }
                    finally { EndOperation(!extracted); }
                }
                else
                {
                    infs = new List<string> { packagePath };
                }
                await InstallInfFilesAsync(infs);
            }
            catch (Exception ex)
            {
                AppendLog("#D32F2F", "Driver package failed: " + ex.Message);
            }
            finally
            {
                if (!string.IsNullOrEmpty(tempExtractDir) && Directory.Exists(tempExtractDir))
                    try { Directory.Delete(tempExtractDir, true); } catch { }
            }
        }

        private async Task InstallInfFilesAsync(List<string> infPaths)
        {
            if (OperationBlocked()) return;
            bool anyInstalled = false;
            foreach (var infPath in infPaths)
            {
                InfDriverMetadata meta;
                try { meta = DriverService.ParseInfMetadata(infPath); }
                catch (Exception ex) { AppendLog("#D32F2F", "Cannot read driver INF: " + ex.Message); return; }
                string vidNote = meta.HardwareVids == "VID_18D1"
                    ? "\nNote: This INF targets VID_18D1 (Google ADB/Fastboot). Qualcomm DIAG ports (VID_05C6) require Qualcomm HS-USB Serial drivers."
                    : "";
                var preview = new CommandPreview
                {
                    ActionId = "windows_install_driver",
                    Title = "Install Windows USB Driver (" + Path.GetFileName(infPath) + ")",
                    Executable = "pnputil.exe",
                    DisplayCommand = "pnputil.exe /add-driver \"" + infPath + "\" /install",
                    Risk = ActionRiskLevel.Medium,
                    Warning = string.Format("Provider: {0}\nClass: {1}\nDriverVer: {2}\nHardware VIDs: {3}\nCatalog (.cat): {4}\nWindows UAC administrator approval is required.{5}",
                        meta.Provider, meta.ClassName, meta.DriverVer, meta.HardwareVids, meta.HasCatalog ? "Present" : "Missing", vidNote)
                };
                if (!ConfirmDialog.Show(this, preview))
                {
                    AppendLog("#555555", "Cancelled driver install: " + Path.GetFileName(infPath));
                    continue;
                }

                StartOperationRaw("Installing driver: " + Path.GetFileName(infPath));
                _rightWorkspace.IsEnabled = false;
                bool installed = false;
                // PnPUtil runs elevated. STOP cannot cancel a Windows driver installation.
                _stopBtn.IsEnabled = false;
                try
                {
                    int exitCode = await Task.Run(() => DriverService.InstallDriverInfElevated(infPath));
                    installed = DriverService.InstallSucceeded(exitCode);
                    if (exitCode == 0)
                        AppendLogRaw("#1B8A5A", "Driver added to store and installed successfully (exit 0).");
                    else if (exitCode == 3010)
                        AppendLogRaw("#1B8A5A", "Driver installed. Restart Windows to finish (exit 3010).");
                    else if (exitCode == 1641)
                        AppendLogRaw("#1B8A5A", "Driver installed. Windows is restarting (exit 1641).");
                    else if (exitCode == 259)
                        AppendLogRaw("#964308", "No matching device or a better driver is already in use (exit 259).");
                    else if (exitCode == 1223)
                        AppendLogRaw("#D32F2F", "Driver install cancelled at UAC prompt (exit 1223).");
                    else
                        AppendLogRaw("#D32F2F", "pnputil.exe exited with code " + exitCode + ".");
                }
                catch (Exception ex)
                {
                    var win32 = ex as System.ComponentModel.Win32Exception;
                    if (win32 != null && win32.NativeErrorCode == 1223)
                    {
                        _service.CancelCurrentOperation();
                        AppendLogRaw("#964308", "Driver installation cancelled at the UAC prompt.");
                    }
                    else AppendLogRaw("#D32F2F", "Driver install error: " + ex.Message);
                }
                finally
                {
                    _rightWorkspace.IsEnabled = true;
                    EndOperation(!installed);
                }
                if (!installed) return;
                anyInstalled = true;
            }
            if (!anyInstalled) return;
            await RefreshAllConnectionsAsync(quiet: true);
            await ScanDriversAsync();
        }

        private void ShowChangelog()
        {
            AppendLogRaw(ColBluePrimary, "=== OpenDFT v4.0 Changelog ===");
            AppendLogRaw("#222222", "• Unique per-brand sub-tabs across all 10 brands (Xiaomi/Qualcomm/Huawei/Oppo/MTK/Samsung/Vivo/Unisoc/Rockchip/Pixel)");
            AppendLogRaw("#222222", "• Clean TelephonyRegistry & Deduplicated Baseband parsers (no raw Java dumps)");
            AppendLogRaw("#222222", "• Authentic DFT Pro Read Info [adb] & Verbatim Dial DIAG PORT Code layout");
            AppendLogRaw("#222222", "• Odin .tar Inspector, Qualcomm rawprogram.xml & MTK Scatter (.txt) Readers");
        }

        private void ShowDialDiagReference()
        {
            _logBox.Document.Blocks.Clear();
            _logHasOperations = false;
            if (_logBox.ActualWidth > 40)
                _logBox.Document.PageWidth = _logBox.ActualWidth - 20;
            else
                _logBox.Document.PageWidth = double.NaN;

            var title = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 2, 0, 8) };
            title.Inlines.Add(new Run("Dial DIAG PORT Code") { Foreground = B("#D32F2F"), FontWeight = FontWeights.SemiBold, FontSize = 11.5 });
            _logBox.Document.Blocks.Add(title);

            foreach (var entry in DeviceDatabase.DiagPortCodes)
            {
                var pHead = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 1) };
                pHead.Inlines.Add(new Run(entry.Item1) { Foreground = B("#1B8A5A"), FontWeight = FontWeights.SemiBold, FontSize = 11 });
                _logBox.Document.Blocks.Add(pHead);

                foreach (var codeLine in entry.Item2)
                {
                    var pCode = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 2) };
                    pCode.Inlines.Add(new Run(codeLine) { Foreground = B("#111111"), FontSize = 10.5 });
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
                if (_logBox.ActualWidth > 40)
                    _logBox.Document.PageWidth = _logBox.ActualWidth - 20;
            }
        }

        private void AppendLog(string colorHex, string message)
        {
            EnsureLogOperationMode();
            var p = new Paragraph { Margin = new Thickness(0, 1, 0, 1) };
            p.Inlines.Add(new Run("[" + DateTime.Now.ToString("HH:mm:ss") + "] ") { Foreground = B("#666666") });
            p.Inlines.Add(new Run(message) { Foreground = B(colorHex) });
            _logBox.Document.Blocks.Add(p);
            _logBox.ScrollToEnd();
        }

        private void AppendLogRaw(string colorHex, string message, bool bold = false)
        {
            EnsureLogOperationMode();
            var p = new Paragraph { Margin = new Thickness(0, 0, 0, 1) };
            p.Inlines.Add(new Run(message) { Foreground = B(colorHex), FontWeight = (bold || colorHex == "#1B8A5A" || colorHex == ColBluePrimary) ? FontWeights.SemiBold : FontWeights.Normal });
            _logBox.Document.Blocks.Add(p);
            _logBox.ScrollToEnd();
        }

        private void AppendLogField(string key, string val)
        {
            EnsureLogOperationMode();
            var p = new Paragraph { Margin = new Thickness(0, 0, 0, 1) };
            p.Inlines.Add(new Run(key + ": ") { Foreground = B("#222222") });
            p.Inlines.Add(new Run(string.IsNullOrEmpty(val) ? "-" : val) { Foreground = B("#1575B8") });
            _logBox.Document.Blocks.Add(p);
            _logBox.ScrollToEnd();
        }

        private void SaveLogToFile()
        {
            try
            {
                var dlg = new SaveFileDialog { Filter = "Text Log (*.txt)|*.txt", FileName = "OpenDFT_Log.txt" };
                if (!_pickFile(dlg)) return;
                var range = new TextRange(_logBox.Document.ContentStart, _logBox.Document.ContentEnd);
                File.WriteAllText(dlg.FileName, range.Text);
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Save log failed: " + ex.Message); }
        }

        private void StartOperationRaw(string msg, bool isHeader = false)
        {
            _operationVersion++;
            _pendingScan = null;
            _service.BeginOperation();
            _isBusy = true;
            _adbCombo.IsEnabled = _portCombo.IsEnabled = _scanAdbBtn.IsEnabled = _scanPortBtn.IsEnabled = false;
            _stopBtn.IsEnabled = true;
            _progressBar.IsIndeterminate = true;
            _progressText.Foreground = B("#111111");
            _progressText.Text = "Running...";
            AppendLogRaw(isHeader ? "#1D6FA5" : "#222222", msg, bold: isHeader);
        }

        private void EndOperation(bool failed = false)
        {
            bool cancelled = _service.IsCancelled;
            _isBusy = false;
            _adbCombo.IsEnabled = _portCombo.IsEnabled = _scanAdbBtn.IsEnabled = _scanPortBtn.IsEnabled = true;
            _stopBtn.IsEnabled = false;
            _progressBar.IsIndeterminate = false;
            _progressBar.Value = cancelled || failed ? 0 : 100;
            _progressText.Foreground = cancelled || failed ? B("#B91C1C") : B("#111111");
            _progressText.Text = cancelled ? "Stopped" : failed ? "Failed" : "100%";
            _service.BeginOperation();
        }
    }
}
