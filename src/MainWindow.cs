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
    public sealed class MainWindow : Window
    {
        private readonly DeviceService _service = new DeviceService();
        private readonly DispatcherTimer _autoTimer;
        private bool _isScanning = false;
        private bool _isBusy = false;
        private bool _logHasOperations = false;

        // Navigation state
        private BrandTab _activeBrand = BrandTab.Xiaomi;
        private string _activeSubTab = "Xiaomi Special";
        private string _activeNestedTab = "Security Tools";
        private string _huaweiNestedTab = "Services";
        private string _mtkNestedTab = "Services";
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
        private ComboBox _qcomProtoCombo;
        private ComboBox _modelCombo;
        private TextBox _modelSearchBox;
        private TextBlock _modelSpecText;
        private Border _xiaomiMtpBanner;
        private TextBox _flashPartBox;
        private TextBox _flashFileBox;
        private TextBox _tempBootImgBox;
        private ComboBox _bootTargetPartCombo;
        private ComboBox _erasePartCombo;
        private TextBox _sideloadZipBox;
        private ListBox _pkgListBox;
        private CheckBox _pkgSystemCheck;
        private TextBox _pkgFilterBox;
        private ListView _partListView;
        private ListView _fwInspectListView;
        private ListBox _odinTarList;
        private List<PackageInfo> _cachedPackages = new List<PackageInfo>();
        private readonly Dictionary<string, RadioButton> _radioOps = new Dictionary<string, RadioButton>();

        // DFT Pro Colors
        private const string ColTopBar = "#5A5E63";
        private const string ColTabInactive = "#646A6F";
        private const string ColTabBorder = "#CCCCCC";
        private const string ColBluePrimary = "#1575B8";
        private const string ColOrangeLogo = "#E67E22";
        private const string ColLogBg = "#F0F0F0";
        private const string ColBorderDark = "#B5B5B5";

        private static readonly Style StyleBlue = ConfirmDialog.CreateButtonStyle("#1575B8", "#1C87D4", "#0E5A91", "#12659E", "#FFFFFF", 2);
        private static readonly Style StyleSlate = ConfirmDialog.CreateButtonStyle("#5A5E63", "#6C7177", "#474B4F", "#474B4F", "#FFFFFF", 2);
        private static readonly Style StyleTopUtil = ConfirmDialog.CreateButtonStyle("#5A5E63", "#6C7177", "#474B4F", "#5A5E63", "#FFFFFF", 2);
        private static readonly Style StyleGray = ConfirmDialog.CreateButtonStyle("#F2F2F2", "#E2E2E2", "#D4D4D4", "#CCCCCC", "#333333", 2);
        private static readonly Style StyleDanger = ConfirmDialog.CreateButtonStyle("#D32F2F", "#E53935", "#B71C1C", "#B71C1C", "#FFFFFF", 2);

        public MainWindow()
        {
            Title = "OpenDFT v4.0";
            Width = 1180;
            Height = 700;
            MinWidth = 780;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = B("#FFFFFF");
            Foreground = B("#222222");
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

            _autoTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
            _autoTimer.Tick += async (s, e) =>
            {
                if (_autoCheck != null && _autoCheck.IsChecked == true && !_isScanning && !_isBusy && !_service.IsCancelled)
                    await RefreshAllConnectionsAsync(quiet: true);
            };

            BuildLayout();
            Loaded += async (s, e) =>
            {
                ShowDialDiagReference();
                var tools = await Task.Run(() => _service.GetToolsStatus());
                AppendStartupStatus(tools.AdbFound ? "#1B8A5A" : "#D32F2F",
                    tools.AdbFound ? "ADB Ready: " + tools.AdbVersion : "ADB NOT FOUND: Place adb.exe in Android SDK platform-tools.");
                await RefreshAllConnectionsAsync(quiet: true);
                _autoTimer.Start();
            };
        }

        private static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        private static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }

        private void BuildLayout()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topBar = BuildTopUtilityBar();
            Grid.SetRow(topBar, 0);
            root.Children.Add(topBar);

            var body = new Grid { Margin = new Thickness(4) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.38, GridUnitType.Star), MinWidth = 310 });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.62, GridUnitType.Star) });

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

        private Border BuildTopUtilityBar()
        {
            var bar = new Border { Background = B(ColTopBar), Padding = new Thickness(6, 0, 10, 0) };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var leftStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            leftStack.Children.Add(CreateTopUtilButton("Screenshot", async () => await CaptureScreenshotAsync()));
            leftStack.Children.Add(CreateTopUtilButton("Install Drivers", () => OpenDriverDiagnostics()));
            leftStack.Children.Add(CreateTopUtilButton("Account", () => AppendLog(ColBluePrimary, "OpenDFT v4.0 Open-Source Community Edition (Offline / Zero Telemetry)")));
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

            var titleTb = new TextBlock
            {
                Text = "OpenDFT",
                Foreground = B(ColOrangeLogo),
                FontSize = 15,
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
                Padding = new Thickness(6, 3, 6, 3),
                FontSize = 11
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
            row0.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            row0.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row0.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });

            _scanAdbBtn = new Button { Content = "Scan ADB", Height = 23, Style = StyleSlate, FontSize = 11 };
            _scanAdbBtn.Click += async (s, e) => await RefreshAllConnectionsAsync(quiet: false);
            Grid.SetColumn(_scanAdbBtn, 0);
            row0.Children.Add(_scanAdbBtn);

            _adbCombo = new ComboBox { Height = 23, Margin = new Thickness(4, 0, 4, 0), Background = Brushes.White, BorderBrush = B(ColBorderDark), FontSize = 11 };
            Grid.SetColumn(_adbCombo, 1);
            row0.Children.Add(_adbCombo);

            var stopContent = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            stopContent.Children.Add(new TextBlock { Text = "✕ ", Foreground = B("#E53935"), FontWeight = FontWeights.Bold, FontSize = 10 });
            stopContent.Children.Add(new TextBlock { Text = "STOP", Foreground = Brushes.White, FontSize = 11 });
            _stopBtn = new Button { Content = stopContent, Height = 23, Style = StyleSlate, IsEnabled = false };
            _stopBtn.Click += (s, e) => { _service.CancelCurrentOperation(); _stopBtn.IsEnabled = false; AppendLog("#D32F2F", "Stopping current operation..."); };
            Grid.SetColumn(_stopBtn, 2);
            row0.Children.Add(_stopBtn);
            Grid.SetRow(row0, 0);
            grid.Children.Add(row0);

            var row1 = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });

            _scanPortBtn = new Button { Content = "Scan PORT", Height = 23, Style = StyleGray, FontSize = 11 };
            _scanPortBtn.Click += async (s, e) => await RefreshAllConnectionsAsync(quiet: false);
            Grid.SetColumn(_scanPortBtn, 0);
            row1.Children.Add(_scanPortBtn);

            _portCombo = new ComboBox { Height = 23, Margin = new Thickness(4, 0, 4, 0), Background = Brushes.White, BorderBrush = B(ColBorderDark), FontSize = 11 };
            Grid.SetColumn(_portCombo, 1);
            row1.Children.Add(_portCombo);

            _autoCheck = new CheckBox { Content = "AUTO", IsChecked = true, Foreground = B("#222222"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            Grid.SetColumn(_autoCheck, 2);
            row1.Children.Add(_autoCheck);
            Grid.SetRow(row1, 1);
            grid.Children.Add(row1);

            var logBorder = new Border { Background = B("#F7F7F7"), BorderBrush = B("#BFBFBF"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 4) };
            _logBox = new RichTextBox
            {
                IsReadOnly = true,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = B("#222222"),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(8, 6, 8, 6)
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

            var progGrid = new Grid { Height = 15 };
            _progressBar = new ProgressBar { Height = 15, Minimum = 0, Maximum = 100, Value = 0, Background = B("#E6E6E6"), Foreground = B("#1E88E5"), BorderBrush = B("#C0C0C0"), BorderThickness = new Thickness(1) };
            _progressText = new TextBlock { Text = "", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = B("#111111"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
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
                var border = new Border { Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 2, 0), BorderThickness = new Thickness(1, 1, 1, 0), Cursor = Cursors.Hand, Child = new TextBlock { Text = b.Item2, FontSize = 11 } };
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
            Grid.SetRow(level1Wrap, 0);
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
                    return new[] { "Xiaomi Special", "Adb Services", "MediaTek", "Flash EDL", "Service EDL", "Make Root", "Fastboot" };
                case BrandTab.Qualcomm:
                    return new[] { "EDL Mode (9008)", "DIAG & Radio", "XML Partition Reader", "ADB / Fastboot" };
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
                    return new[] { "Fastboot / Factory", "Make Root (init_boot)", "ADB Services" };
                default:
                    return new[] { "Services" };
            }
        }

        private void UpdateBrandTabStyles()
        {
            foreach (var kv in _brandTabBorders)
            {
                bool active = kv.Key == _activeBrand;
                kv.Value.Background = B(active ? "#FFFFFF" : ColTabInactive);
                kv.Value.BorderBrush = active ? B(ColTabBorder) : B(ColTabInactive);
                ((TextBlock)kv.Value.Child).Foreground = B(active ? "#222222" : "#FFFFFF");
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
                    Padding = new Thickness(9, 5, 9, 5),
                    Margin = new Thickness(0, 0, 2, 0),
                    Background = B(active ? "#FFFFFF" : ColTabInactive),
                    BorderBrush = active ? B(ColTabBorder) : B(ColTabInactive),
                    BorderThickness = new Thickness(1, 1, 1, 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = sub, FontSize = 11, Foreground = B(active ? "#222222" : "#FFFFFF") }
                };
                string captured = sub;
                border.MouseLeftButtonDown += (s, e) => { _activeSubTab = captured; RebuildSubTabs(); RenderRightWorkspace(); };
                _subTabStrip.Children.Add(border);
            }
        }

        private void SetWorkspace(UIElement content)
        {
            _rightWorkspace.Child = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = content
            };
        }

        private void RenderRightWorkspace()
        {
            // Dispatch per-brand & per-subtab authentically!
            if (_activeBrand == BrandTab.Xiaomi && _activeSubTab == "Xiaomi Special") { RenderXiaomiSpecialWorkspace(); return; }
            if (_activeBrand == BrandTab.Xiaomi && _activeSubTab == "Fastboot") { RenderXiaomiFastbootWorkspace(); return; }
            if (_activeBrand == BrandTab.Huawei) { RenderHuaweiWorkspace(); return; }
            if ((_activeBrand == BrandTab.MediaTek || _activeBrand == BrandTab.Xiaomi) && _activeSubTab == "MediaTek") { RenderMediaTekWorkspace(); return; }
            if (_activeSubTab.Contains("Make Root")) { RenderMakeRootWorkspace(); return; }
            if (_activeSubTab.Contains("XML") || _activeSubTab == "Flash EDL" || _activeSubTab.Contains("Scatter")) { RenderFirmwareInspectorWorkspace(_activeSubTab.Contains("Scatter")); return; }
            if (_activeSubTab == "Flash (Odin)") { RenderSamsungOdinInspectorWorkspace(); return; }
            if (_activeSubTab == "Flash (.pac)") { RenderUnisocPacWorkspace(); return; }
            if (_activeSubTab == "Download / CSC") { RenderSamsungCscDownloadWorkspace(); return; }
            if (_activeSubTab.Contains("DIAG") || _activeSubTab.Contains("Diag")) { RenderDiagBrandWorkspace(); return; }
            if (_activeSubTab == "Fastboot" || _activeSubTab == "Fastboot / Factory" || _activeSubTab.Contains("Fastboot")) { RenderRadioServiceWorkspace(isFastbootMode: true); return; }

            RenderBrandSpecificRadioWorkspace();
        }

        private void RenderXiaomiSpecialWorkspace()
        {
            var mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topSplit = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            topSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(225) });
            topSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            topSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var leftCard = new Border { BorderBrush = B("#D0D0D0"), BorderThickness = new Thickness(1), Background = Brushes.White, Padding = new Thickness(8) };
            var leftStack = new StackPanel();
            leftStack.Children.Add(new TextBlock { Text = "Phone Model: Auto", FontSize = 11, Foreground = B("#333333"), Margin = new Thickness(0, 0, 0, 5) });
            _qcomProtoCombo = new ComboBox { Height = 24, Margin = new Thickness(0, 0, 0, 8), FontSize = 11 };
            _qcomProtoCombo.Items.Add("Auto Detect (ADB / DIAG)");
            _qcomProtoCombo.Items.Add("Qualcomm DIAG COM");
            _qcomProtoCombo.Items.Add("ADB");
            _qcomProtoCombo.Items.Add("Fastboot");
            _qcomProtoCombo.SelectedIndex = 0;
            leftStack.Children.Add(_qcomProtoCombo);
            var repairBox = CreateDftGroupBox("Service");
            var repairStack = new StackPanel();
            var readAdb = new RadioButton { Content = "Read Information [adb]", GroupName = "XiaomiMainService", IsChecked = true, FontSize = 11, Margin = new Thickness(0, 2, 0, 5) };
            var readDiag = new RadioButton { Content = "Read Information [Diag]", GroupName = "XiaomiMainService", FontSize = 11, Margin = new Thickness(0, 2, 0, 5) };
            var scanDiag = new RadioButton { Content = "Scan DIAG / COM Port", GroupName = "XiaomiMainService", FontSize = 11, Margin = new Thickness(0, 2, 0, 5) };
            repairStack.Children.Add(readAdb);
            repairStack.Children.Add(readDiag);
            repairStack.Children.Add(scanDiag);
            var start = CreateDftBlueButton("Start", 28);
            start.Margin = new Thickness(0, 6, 0, 0);
            start.Click += async (s, e) =>
            {
                if (scanDiag.IsChecked == true) await RefreshAllConnectionsAsync(quiet: false);
                else if (_qcomProtoCombo.SelectedIndex == 3) await ReadFullFastbootAsync();
                else if (readDiag.IsChecked == true || _qcomProtoCombo.SelectedIndex == 1) await ReadRadioDiagAsync(requireDiag: true);
                else await ReadFullInfoAdbAsync();
            };
            repairStack.Children.Add(start);
            repairBox.Content = repairStack;
            leftStack.Children.Add(repairBox);
            var imeiGroup = CreateDftGroupBox("Repair [Diag] — Standard NV 550");
            var imeiPanel = new StackPanel();
            imeiPanel.Children.Add(new TextBlock { Text = "Original factory IMEI (15 digits). Non-indexed NV only; SIM 2 is not supported. Hardware validation pending.", TextWrapping = TextWrapping.Wrap, FontSize = 11 });
            var imeiBox = new TextBox { MaxLength = 15, Height = 25, Margin = new Thickness(0, 5, 0, 5) };
            imeiPanel.Children.Add(imeiBox);
            var originalCheck = new CheckBox { Content = new TextBlock { Text = "Restore this device's original factory IMEI", TextWrapping = TextWrapping.Wrap }, FontSize = 11 };
            imeiPanel.Children.Add(originalCheck);
            var repairButton = CreateDftBlueButton("Repair [Diag]", 28);
            repairButton.IsEnabled = false;
            Action updateRepair = () => repairButton.IsEnabled = originalCheck.IsChecked == true && OutputParsers.IsValidImei(imeiBox.Text) && imeiBox.Text != "000000000000000";
            imeiBox.TextChanged += (s, e) => updateRepair();
            originalCheck.Checked += (s, e) => updateRepair();
            originalCheck.Unchecked += (s, e) => updateRepair();
            repairButton.Click += async (s, e) => await RepairOriginalImeiAsync(imeiBox.Text);
            imeiPanel.Children.Add(repairButton);
            imeiGroup.Content = imeiPanel;
            leftStack.Children.Add(imeiGroup);
            var miDiag = CreateDftBlueButton("Install MiDiag.apk...", 25);
            miDiag.Margin = new Thickness(0, 5, 0, 0);
            miDiag.Click += async (s, e) => await InstallLocalMiDiagAsync();
            leftStack.Children.Add(miDiag);

            leftCard.Child = leftStack;
            Grid.SetColumn(leftCard, 0);
            topSplit.Children.Add(leftCard);

            var rightToolsStack = new StackPanel();

            var gbTools = CreateDftGroupBox("Tools");
            var g1 = CreateTwoColumnBlueGrid();
            AddGridBtn(g1, 0, 0, "Read Info [adb]", async () => await ReadFullInfoAdbAsync());
            AddGridBtn(g1, 0, 1, "Read Info [Diag]", async () => await ReadRadioDiagAsync(requireDiag: true));
            AddGridBtn(g1, 1, 0, "Enable Diag", async () => await RunGuardedAdbAction("adb_enable_diag_root", "Enable Diag (Root)"));
            AddGridBtn(g1, 1, 1, "Enable Diag(new)", async () => await RunGuardedAdbAction("adb_enable_diag_new", "Enable Diag(new)"));
            var noRootMenu = new ContextMenu();
            var noRootDiag = AddGridBtn(g1, 2, 0, "Enable Diag(No Root)", async () => await InstallLocalMiDiagAsync());
            noRootDiag.ToolTip = "Select MiDiag APK, install on the phone, then open it on the phone. Right-click for dialer options.";
            noRootMenu.PlacementTarget = noRootDiag;
            noRootMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            AddMenuItem(noRootMenu, "Auto (MIUI / HyperOS)", async () => await EnableXiaomiDiagNoRootAsync());
            AddMenuItem(noRootMenu, "Install local MiDiag APK...", async () => await InstallLocalMiDiagAsync());
            AddMenuItem(noRootMenu, "Open *#*#717717#*#*", async () => await RunGuardedAdbAction("adb_enable_diag_dialer", "Open Xiaomi DIAG dialer"));
            AddMenuItem(noRootMenu, "Open *#*#73694364#*#*", async () => await RunGuardedAdbAction("adb_enable_diag_hyperos_dialer", "Open HyperOS DIAG dialer"));
            noRootDiag.ContextMenu = noRootMenu;

            var rebootBtn = CreateDftBlueButton("Reboot Options  ▾", 25);
            rebootBtn.Margin = new Thickness(0, 0, 0, 4);
            var rebootMenu = new ContextMenu();
            AddMenuItem(rebootMenu, "Reboot Normal System (ADB)", async () => await RunGuardedAdbAction("adb_reboot_system", "Reboot System"));
            AddMenuItem(rebootMenu, "Reboot Recovery / Mi Assistant (ADB)", async () => await RunGuardedAdbAction("adb_reboot_recovery", "Reboot Recovery"));
            AddMenuItem(rebootMenu, "Reboot Bootloader / Fastboot (ADB)", async () => await RunGuardedAdbAction("adb_reboot_bootloader", "Reboot Bootloader"));
            AddMenuItem(rebootMenu, "Reboot Fastbootd (ADB)", async () => await RunGuardedAdbAction("adb_reboot_fastbootd", "Reboot Fastbootd"));
            AddMenuItem(rebootMenu, "Reboot Qualcomm EDL [9008] (ADB)", async () => await RunGuardedAdbAction("adb_reboot_edl", "Reboot EDL 9008"));
            AddMenuItem(rebootMenu, "Reboot System from Fastboot", async () => await RunGuardedFastbootAction("fastboot_reboot", "Fastboot -> Reboot System"));
            rebootBtn.Click += (s, e) => { rebootMenu.PlacementTarget = rebootBtn; rebootMenu.IsOpen = true; };
            Grid.SetRow(rebootBtn, 2);
            Grid.SetColumn(rebootBtn, 2);
            g1.Children.Add(rebootBtn);

            gbTools.Content = g1;
            rightToolsStack.Children.Add(gbTools);

            var gbTwrp = CreateDftGroupBox("TWRP Mode / Root & Backup");
            gbTwrp.Margin = new Thickness(0, 6, 0, 0);
            var g2 = CreateTwoColumnBlueGrid();
            AddGridBtn(g2, 0, 0, "GKI & Boot Check", async () => await RunTempRootAnalysisAsync());
            AddGridBtn(g2, 0, 1, "# Root Device", () => { _activeSubTab = "Make Root"; RebuildSubTabs(); RenderRightWorkspace(); });
            AddGridBtn(g2, 1, 0, "Temp Boot Image (RAM)", async () => await BrowseAndTempBootImgAsync());
            AddGridBtn(g2, 1, 1, "Backup Device Props", async () => await ExportDiagnosticSnapshotAsync());
            AddGridBtn(g2, 2, 0, "Bootloader & AVB Check", async () => await ReadBootloaderAndAvbAsync());
            AddGridBtn(g2, 2, 1, "Read Info [Fastboot]", async () => await ReadFullFastbootAsync());
            gbTwrp.Content = g2;
            rightToolsStack.Children.Add(gbTwrp);

            Grid.SetColumn(rightToolsStack, 2);
            topSplit.Children.Add(rightToolsStack);

            Grid.SetRow(topSplit, 0);
            mainGrid.Children.Add(topSplit);

            var bottomGrid = new Grid();
            bottomGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            bottomGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var nestedWrap = new WrapPanel { Orientation = Orientation.Horizontal, Background = Brushes.White };
            foreach (var nt in new[] { "Security Tools", "QCN Tool", "Mi Asistan", "Partition / Slot", "Apk Manager" })
            {
                bool active = nt == _activeNestedTab;
                var nb = new Border { Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(0, 0, 2, 0), Background = B(active ? "#FFFFFF" : ColTabInactive), BorderBrush = active ? B(ColTabBorder) : B(ColTabInactive), BorderThickness = new Thickness(1, 1, 1, 0), Cursor = Cursors.Hand, Child = new TextBlock { Text = nt, FontSize = 11, Foreground = B(active ? "#222222" : "#FFFFFF") } };
                string cap = nt;
                nb.MouseLeftButtonDown += (s, e) => { _activeNestedTab = cap; RenderXiaomiSpecialWorkspace(); };
                nestedWrap.Children.Add(nb);
            }
            Grid.SetRow(nestedWrap, 0);
            bottomGrid.Children.Add(nestedWrap);

            var nestedHost = new Border { BorderBrush = B(ColTabBorder), BorderThickness = new Thickness(1), Padding = new Thickness(8), Background = Brushes.White };
            if (_activeNestedTab == "Security Tools") nestedHost.Child = BuildNestedSecurityToolsView();
            else if (_activeNestedTab == "QCN Tool") nestedHost.Child = BuildNestedQcnToolView();
            else if (_activeNestedTab == "Mi Asistan") nestedHost.Child = BuildNestedMiAssistantView();
            else if (_activeNestedTab == "Partition / Slot") nestedHost.Child = BuildNestedPartitionsView();
            else nestedHost.Child = BuildNestedApkManagerView();

            Grid.SetRow(nestedHost, 1);
            bottomGrid.Children.Add(nestedHost);
            Grid.SetRow(bottomGrid, 1);
            mainGrid.Children.Add(bottomGrid);

            SetWorkspace(mainGrid);
        }

        private void RenderXiaomiFastbootWorkspace()
        {
            var root = new StackPanel();
            var tabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            foreach (var name in new[] { "Services", "Fastboot Flash" })
            {
                bool active = name == _xiaomiFastbootNestedTab;
                var tab = new Border
                {
                    Padding = new Thickness(12, 6, 12, 6),
                    Margin = new Thickness(0, 0, 3, 0),
                    Background = B(active ? "#FFFFFF" : ColTabInactive),
                    BorderBrush = B(ColTabBorder),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = name, Foreground = B(active ? "#222222" : "#FFFFFF"), FontSize = 11 }
                };
                string selected = name;
                tab.MouseLeftButtonDown += (s, e) => { _xiaomiFastbootNestedTab = selected; RenderXiaomiFastbootWorkspace(); };
                tabs.Children.Add(tab);
            }
            root.Children.Add(tabs);
            if (_xiaomiFastbootNestedTab == "Services")
            {
                var service = CreateDftGroupBox("Fastboot Services");
                var panel = new StackPanel();
                panel.Children.Add(CreateRadioOperationGrid(new[]
                {
                    Tuple.Create("fb_read", "Read Information"),
                    Tuple.Create("fb_slot_a", "Set Active Slot A"),
                    Tuple.Create("fb_slot_b", "Set Active Slot B"),
                    Tuple.Create("fb_reb_sys", "Reboot Device"),
                    Tuple.Create("fb_reb_fbd", "Reboot Fastbootd"),
                    Tuple.Create("ports_scan", "Scan USB Ports")
                }));
                var start = CreateDftBlueButton("Start", 29);
                start.Click += async (s, e) => await ExecuteSelectedRadioOpAsync();
                panel.Children.Add(start);
                service.Content = panel;
                root.Children.Add(service);
                SetWorkspace(root);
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

            var fileList = new ListView { Height = 300, SelectionMode = SelectionMode.Extended, BorderBrush = B(ColTabBorder), FontSize = 11 };
            var columns = new GridView();
            columns.Columns.Add(new GridViewColumn { Header = "Partition", Width = 135, DisplayMemberBinding = new System.Windows.Data.Binding("PartitionName") });
            columns.Columns.Add(new GridViewColumn { Header = "Type", Width = 65, DisplayMemberBinding = new System.Windows.Data.Binding("TypeOrSector") });
            columns.Columns.Add(new GridViewColumn { Header = "Path", Width = 310, DisplayMemberBinding = new System.Windows.Data.Binding("FileName") });
            columns.Columns.Add(new GridViewColumn { Header = "Size", Width = 70, DisplayMemberBinding = new System.Windows.Data.Binding("SizeOrSectors") });
            fileList.View = columns;
            choose.Click += (s, e) =>
            {
                var dialog = new OpenFileDialog { Filter = "Firmware files (*.img;*.bin;*.elf)|*.img;*.bin;*.elf|All files (*.*)|*.*", Title = "Select any file in the firmware folder" };
                if (dialog.ShowDialog() != true) return;
                string folder = Path.GetDirectoryName(dialog.FileName);
                pathBox.Text = folder;
                fileList.Items.Clear();
                try
                {
                    foreach (var file in Directory.GetFiles(folder).Where(p => new[] { ".img", ".bin", ".elf" }.Contains(Path.GetExtension(p).ToLowerInvariant())).Take(500))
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
                catch (Exception ex) { AppendLog("#D32F2F", "Firmware folder cannot be read: " + ex.Message); }
            };
            flashPanel.Children.Add(fileList);
            var flash = CreateDftBlueButton("Flash Selected Image", 27);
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
            SetWorkspace(root);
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
            stack.Children.Add(nestedWrap);

            if (_mtkNestedTab == "Flash")
            {
                stack.Children.Add(BuildScatterOrXmlInspector(isScatter: true));
                SetWorkspace(stack);
                return;
            }

            // GroupBox "Settings" matching screen_mediatek.png!
            var gbSet = CreateDftGroupBox("Settings");
            gbSet.Margin = new Thickness(0, 0, 0, 8);
            var setStack = new StackPanel();
            var chkRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            chkRow.Children.Add(new CheckBox { Content = "USB DK", FontSize = 11, Margin = new Thickness(0, 0, 14, 0) });
            chkRow.Children.Add(new CheckBox { Content = "Comport", IsChecked = true, FontSize = 11, Margin = new Thickness(0, 0, 14, 0) });
            chkRow.Children.Add(new CheckBox { Content = "Set Custom DA (Read Info Only)", IsEnabled = false, FontSize = 11 });
            setStack.Children.Add(chkRow);

            var modRow = new DockPanel();
            modRow.Children.Add(new TextBlock { Text = "Phone Model :  ", VerticalAlignment = VerticalAlignment.Center, FontSize = 11 });
            var mtkCombo = new ComboBox { Height = 23, FontSize = 11 };
            mtkCombo.Items.Add("Auto");
            foreach (var m in DeviceDatabase.Models.Where(x => x.Chipset.IndexOf("MediaTek", StringComparison.OrdinalIgnoreCase) >= 0 || x.Chipset.IndexOf("Dimensity", StringComparison.OrdinalIgnoreCase) >= 0 || x.Chipset.IndexOf("Helio", StringComparison.OrdinalIgnoreCase) >= 0))
                mtkCombo.Items.Add(m.DisplayText);
            mtkCombo.SelectedIndex = 0;
            modRow.Children.Add(mtkCombo);
            setStack.Children.Add(modRow);
            gbSet.Content = setStack;
            stack.Children.Add(gbSet);

            var gbOps = CreateDftGroupBox("Services (MediaTek ADB / Fastboot / Preloader Scan)");
            var opsStack = new StackPanel();
            opsStack.Children.Add(CreateRadioOperationGrid(new[]
            {
                Tuple.Create("adb_read", "Read Information (ADB)"),
                Tuple.Create("fb_read", "Read Information (Fastboot)"),
                Tuple.Create("ports_scan", "Scan MTK BROM / Preloader Port"),
                Tuple.Create("adb_temproot", "Analyze Temp Root & GKI"),
                Tuple.Create("adb_avb", "Check Bootloader / Vbmeta State"),
                Tuple.Create("adb_radio", "Read Baseband / SIM Status"),
                Tuple.Create("adb_dis_upd", "Disable Update(adb)"),
                Tuple.Create("adb_parts", "Dump Partitions (df -h)"),
                Tuple.Create("fb_slot_a", "Set Slot (A)"),
                Tuple.Create("fb_slot_b", "Set Slot (B)"),
                Tuple.Create("adb_reb_rec", "Reboot Recovery"),
                Tuple.Create("adb_reb_bl", "Reboot Bootloader"),
                Tuple.Create("adb_shot", "Capture Screenshot"),
                Tuple.Create("adb_logcat", "Logcat Crash Errors")
            }));
            var startBtn = CreateDftBlueButton("Start", 29);
            startBtn.Margin = new Thickness(0, 8, 0, 0);
            startBtn.Click += async (s, e) => await ExecuteSelectedRadioOpAsync();
            opsStack.Children.Add(startBtn);
            gbOps.Content = opsStack;
            stack.Children.Add(gbOps);

            SetWorkspace(stack);
        }

        private void RenderSamsungOdinInspectorWorkspace()
        {
            var stack = new StackPanel();
            var gb = CreateDftGroupBox("Samsung Flash — Odin Package Inspector (BL / AP / CP / CSC)");
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = "Inspect official Samsung Odin .tar / .tar.md5 firmware archives (verifies internal .img / .bin partition entries cleanly without unsafe flashing) and reboot Samsung devices into Download Mode.",
                FontSize = 11,
                Foreground = B("#444444"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var browseTar = CreateDftBlueButton("Inspect Odin .tar / .tar.md5 File...", 25);
            browseTar.Width = 220;
            browseTar.Margin = new Thickness(0, 0, 8, 0);
            browseTar.Click += (s, e) =>
            {
                var dlg = new OpenFileDialog { Filter = "Samsung Odin Tar (*.tar;*.tar.md5)|*.tar;*.tar.md5" };
                if (dlg.ShowDialog() == true)
                {
                    var items = _service.InspectOdinTarHeaders(dlg.FileName);
                    _odinTarList.Items.Clear();
                    foreach (var it in items) _odinTarList.Items.Add(it);
                    AppendLog("#1B8A5A", string.Format("Odin TAR '{0}': {1} entries found.", Path.GetFileName(dlg.FileName), items.Count));
                }
            };
            btnRow.Children.Add(browseTar);

            var rebDl = CreateDftBlueButton("Reboot Download Mode (ADB)", 25);
            rebDl.Width = 190;
            rebDl.Click += async (s, e) => await RunGuardedAdbAction("adb_reboot_download", "Samsung Reboot Download Mode");
            btnRow.Children.Add(rebDl);
            sp.Children.Add(btnRow);

            _odinTarList = new ListBox { Height = 280, Background = B("#FAFAFA"), BorderBrush = B("#CCCCCC"), FontFamily = new FontFamily("Consolas"), FontSize = 11 };
            sp.Children.Add(_odinTarList);

            gb.Content = sp;
            stack.Children.Add(gb);
            SetWorkspace(stack);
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
            var gb = CreateDftGroupBox("Unisoc (SPD) Firmware Inspector (.pac) & Port Status");
            var sp = new StackPanel();

            var cpuRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            cpuRow.Children.Add(new TextBlock { Text = "Unisoc CPU :  ", VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 });
            var cpuCombo = new ComboBox { Height = 24, FontSize = 11 };
            foreach (var cpu in new[] { "Auto Detect", "Unisoc T820 (UMS9620)", "Unisoc T760", "Unisoc T616 / T612 / T606", "Unisoc SC9863A" }) cpuCombo.Items.Add(cpu);
            cpuCombo.SelectedIndex = 0;
            cpuRow.Children.Add(cpuCombo);
            sp.Children.Add(cpuRow);

            var pacBtn = CreateDftBlueButton("Inspect .pac Firmware Size & Signature", 26);
            pacBtn.Width = 250;
            pacBtn.HorizontalAlignment = HorizontalAlignment.Left;
            pacBtn.Click += (s, e) =>
            {
                var dlg = new OpenFileDialog { Filter = "Spreadtrum PAC (*.pac)|*.pac" };
                if (dlg.ShowDialog() == true)
                {
                    var fi = new FileInfo(dlg.FileName);
                    AppendLog(ColBluePrimary, string.Format("PAC Package: {0} | Size: {1:0.0} MB", fi.Name, fi.Length / (1024.0 * 1024.0)));
                }
            };
            sp.Children.Add(pacBtn);
            gb.Content = sp;
            stack.Children.Add(gb);
            SetWorkspace(stack);
        }

        private void RenderDiagBrandWorkspace()
        {
            var stack = new StackPanel();
            var gb = CreateDftGroupBox(_activeBrand + " — " + _activeSubTab);
            var sp = new StackPanel();

            sp.Children.Add(new TextBlock
            {
                Text = "Trigger vendor USB Diagnostic mode over ADB/Dialer & inspect baseband/telephony health cleanly.",
                FontSize = 11,
                Foreground = B("#444444"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var row = new WrapPanel { Orientation = Orientation.Horizontal };
            var rBtn = CreateDftBlueButton("Read Baseband & Parsed Telephony", 26);
            rBtn.Width = 220;
            rBtn.Margin = new Thickness(0, 0, 8, 6);
            rBtn.Click += async (s, e) => await ReadRadioDiagAsync();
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
            else
            {
                var bQr = CreateDftBlueButton("Enable Diag (Root)", 26);
                bQr.Width = 150;
                bQr.Margin = new Thickness(0, 0, 8, 6);
                bQr.Click += async (s, e) => await RunGuardedAdbAction("adb_enable_diag_root", "Enable Diag (Root)");
                row.Children.Add(bQr);

                var bQn = CreateDftBlueButton("Enable Diag(new)", 26);
                bQn.Width = 150;
                bQn.Margin = new Thickness(0, 0, 8, 6);
                bQn.Click += async (s, e) => await RunGuardedAdbAction("adb_enable_diag_new", "Enable Diag(new)");
                row.Children.Add(bQn);
            }

            var scanP = CreateDftBlueButton("Scan Windows COM Ports", 26);
            scanP.Width = 180;
            scanP.Margin = new Thickness(0, 0, 8, 6);
            scanP.Click += async (s, e) => await RefreshAllConnectionsAsync(quiet: false);
            row.Children.Add(scanP);

            sp.Children.Add(row);
            gb.Content = sp;
            stack.Children.Add(gb);
            SetWorkspace(stack);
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

            var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var loadBtn = CreateDftBlueButton(isScatter ? "Inspect MTK Scatter (.txt)" : "Inspect Qualcomm rawprogram*.xml", 26);
            loadBtn.Width = 240;
            loadBtn.Margin = new Thickness(0, 0, 8, 0);
            loadBtn.Click += (s, e) =>
            {
                var dlg = new OpenFileDialog { Filter = isScatter ? "MTK Scatter (*.txt)|*.txt" : "Qualcomm rawprogram XML (*.xml)|*.xml" };
                if (dlg.ShowDialog() == true)
                {
                    try
                    {
                        string content = File.ReadAllText(dlg.FileName);
                        var items = isScatter ? OutputParsers.ParseMtkScatterFile(content) : OutputParsers.ParseQualcommRawprogramXml(content);
                        _fwInspectListView.ItemsSource = items;
                        AppendLog("#1B8A5A", string.Format("Parsed '{0}' -> {1} partition entries.", Path.GetFileName(dlg.FileName), items.Count));
                    }
                    catch (Exception ex) { AppendLog("#D32F2F", "Parse error: " + ex.Message); }
                }
            };
            top.Children.Add(loadBtn);

            if (!isScatter)
            {
                var edlBtn = CreateDftBlueButton("Reboot to EDL [9008] (ADB)", 26);
                edlBtn.Width = 190;
                edlBtn.Click += async (s, e) => await RunGuardedAdbAction("adb_reboot_edl", "Reboot Qualcomm EDL 9008");
                top.Children.Add(edlBtn);
            }
            Grid.SetRow(top, 0);
            grid.Children.Add(top);

            _fwInspectListView = new ListView { Height = 360, Background = B("#FAFAFA"), BorderBrush = B("#CCCCCC"), FontSize = 11 };
            var gv = new GridView();
            gv.Columns.Add(new GridViewColumn { Header = "Partition", Width = 140, DisplayMemberBinding = new System.Windows.Data.Binding("PartitionName") });
            gv.Columns.Add(new GridViewColumn { Header = "Filename", Width = 180, DisplayMemberBinding = new System.Windows.Data.Binding("FileName") });
            gv.Columns.Add(new GridViewColumn { Header = "Type / Start", Width = 120, DisplayMemberBinding = new System.Windows.Data.Binding("TypeOrSector") });
            gv.Columns.Add(new GridViewColumn { Header = "Size / Sectors", Width = 130, DisplayMemberBinding = new System.Windows.Data.Binding("SizeOrSectors") });
            _fwInspectListView.View = gv;
            Grid.SetRow(_fwInspectListView, 1);
            grid.Children.Add(_fwInspectListView);
            return grid;
        }

        private void RenderMakeRootWorkspace()
        {
            var stack = new StackPanel();
            var gb = CreateDftGroupBox(_activeBrand + " > " + _activeSubTab + " — Make Root / Temp Root");
            var sp = new StackPanel();

            sp.Children.Add(new TextBlock
            {
                Text = "Click 'Auto with adb' to inspect Android 13–15 init_boot / boot / vendor_boot layout, GKI kernel version (KernelSU / APatch / Magisk) & Bootloader lock state. When Bootloader is unlocked, 'Temp Boot Root (RAM)' runs 'fastboot boot' temporarily in RAM without flashing permanent storage.",
                Foreground = B("#444444"),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var autoRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var analyzeBtn = CreateDftBlueButton("Auto with adb (Analyze Temp Root / GKI)", 26);
            analyzeBtn.Width = 280;
            analyzeBtn.Margin = new Thickness(0, 0, 8, 0);
            analyzeBtn.Click += async (s, e) => await RunTempRootAnalysisAsync();
            autoRow.Children.Add(analyzeBtn);

            _bootTargetPartCombo = new ComboBox { Width = 130, Height = 26, FontSize = 11 };
            _bootTargetPartCombo.Items.Add("init_boot.img");
            _bootTargetPartCombo.Items.Add("boot.img");
            _bootTargetPartCombo.Items.Add("vendor_boot.img");
            _bootTargetPartCombo.SelectedIndex = 0;
            autoRow.Children.Add(_bootTargetPartCombo);
            sp.Children.Add(autoRow);

            sp.Children.Add(new TextBlock { Text = "Patched Image (.img) for Temp RAM Boot (fastboot boot):", FontSize = 11, Foreground = B("#333333"), Margin = new Thickness(0, 0, 0, 4) });
            var dock = new StackPanel();
            var browse = new Button { Content = "Browse .img", Width = 88, Height = 25, Margin = new Thickness(6, 0, 6, 0), Style = StyleGray, FontSize = 11 };
            browse.Click += (s, e) => { var dlg = new OpenFileDialog { Filter = "Boot / Init_Boot Image (*.img)|*.img" }; if (dlg.ShowDialog() == true) _tempBootImgBox.Text = dlg.FileName; };

            var bootBtn = CreateDftBlueButton("Temp Boot Root (RAM)", 25);
            bootBtn.Width = 155;
            bootBtn.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_boot_image", "Temp RAM Boot (.img)", localFile: _tempBootImgBox.Text);
            _tempBootImgBox = new TextBox { Height = 25, BorderBrush = B(ColBorderDark), Padding = new Thickness(4, 2, 4, 2) };
            dock.Children.Add(_tempBootImgBox);
            var actionRow = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            actionRow.Children.Add(browse);
            actionRow.Children.Add(bootBtn);
            dock.Children.Add(actionRow);
            sp.Children.Add(dock);

            gb.Content = sp;
            stack.Children.Add(gb);
            SetWorkspace(stack);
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
                Tuple.Create("adb_temproot", "Analyze Temp Root & GKI"),
                Tuple.Create("adb_avb", "Check Bootloader & AVB"),
                Tuple.Create("adb_radio", "Read Baseband / Telephony"),
                Tuple.Create("adb_dis_upd", "Disable Update(adb)"),
                Tuple.Create("adb_battery", "Battery & Charging Telemetry"),
                Tuple.Create("adb_drm", "DRM / Widevine Info"),
                Tuple.Create("adb_shot", "Capture Screenshot (PNG)"),
                Tuple.Create("adb_logcat", "Logcat Errors (*:E)"),
                Tuple.Create("adb_parts", "Dump Partitions (df -h)"),
                Tuple.Create("adb_wifi", "Wireless ADB (tcpip 5555)"),
                Tuple.Create("adb_reb_rec", "Reboot Recovery"),
                Tuple.Create("adb_reb_bl", "Reboot Bootloader / Fastboot")
            }));

            var startBtn = CreateDftBlueButton("Start", 29);
            startBtn.Margin = new Thickness(0, 8, 0, 0);
            startBtn.Click += async (s, e) => await ExecuteSelectedRadioOpAsync();
            inner.Children.Add(startBtn);

            gb.Content = inner;
            stack.Children.Add(gb);
            SetWorkspace(stack);
        }

        private void RenderRadioServiceWorkspace(bool isFastbootMode)
        {
            var stack = new StackPanel();
            var gb = CreateDftGroupBox(_activeBrand + " > " + _activeSubTab + " — Services");
            var inner = new StackPanel();

            inner.Children.Add(CreateRadioOperationGrid(isFastbootMode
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
                    Tuple.Create("adb_read", "Read Information (ADB)"),
                    Tuple.Create("adb_temproot", "Temp Root & GKI Check"),
                    Tuple.Create("adb_avb", "Bootloader & AVB Check"),
                    Tuple.Create("adb_radio", "Read Baseband / SIM Status"),
                    Tuple.Create("adb_dis_upd", "Disable Update(adb)"),
                    Tuple.Create("adb_shot", "Capture Screenshot"),
                    Tuple.Create("adb_logcat", "Logcat Errors"),
                    Tuple.Create("adb_reb_edl", "Reboot EDL (9008)")
                }));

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
                Grid.SetRow(rb, i % rows);
                Grid.SetColumn(rb, i / rows);
                grid.Children.Add(rb);
            }
            return grid;
        }

        private UIElement BuildNestedSecurityToolsView()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            var leftStack = new StackPanel();
            var searchRow = new Grid { Margin = new Thickness(0, 2, 0, 6) };
            searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var searchBorder = new Border { BorderBrush = B(ColBorderDark), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2), Background = Brushes.White, Height = 25 };
            var sDock = new DockPanel();
            sDock.Children.Add(new TextBlock { Text = "🔍", Margin = new Thickness(5, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 11 });
            _modelSearchBox = new TextBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center, FontSize = 11 };
            _modelSearchBox.TextChanged += (s, e) => PopulateModelCombo(_modelSearchBox.Text);
            sDock.Children.Add(_modelSearchBox);
            searchBorder.Child = sDock;
            Grid.SetColumn(searchBorder, 0);
            searchRow.Children.Add(searchBorder);

            _modelCombo = new ComboBox { Height = 25, FontSize = 11 };
            _modelCombo.SelectionChanged += (s, e) => UpdateModelSpecLabel();
            Grid.SetColumn(_modelCombo, 2);
            searchRow.Children.Add(_modelCombo);
            leftStack.Children.Add(searchRow);

            _modelSpecText = new TextBlock { FontSize = 11, Foreground = B("#444444"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6) };
            leftStack.Children.Add(_modelSpecText);
            PopulateModelCombo("");

            var extraBtnRow = new StackPanel { Orientation = Orientation.Horizontal };
            var drmBtn = CreateDftBlueButton("DRM / Widevine Info", 25);
            drmBtn.Width = 135;
            drmBtn.Margin = new Thickness(0, 0, 6, 0);
            drmBtn.Click += async (s, e) => await ReadDrmInfoAsync();
            extraBtnRow.Children.Add(drmBtn);

            var logcatBtn = CreateDftBlueButton("Logcat Errors [*:E]", 25);
            logcatBtn.Width = 130;
            logcatBtn.Click += async (s, e) => await ReadLogcatErrorsAsync();
            extraBtnRow.Children.Add(logcatBtn);
            leftStack.Children.Add(extraBtnRow);

            Grid.SetColumn(leftStack, 0);
            grid.Children.Add(leftStack);

            var rightStack = new StackPanel();
            var bNet = CreateDftBlueButton("Repair Network (Radio Check)", 26);
            bNet.Margin = new Thickness(0, 0, 0, 5);
            bNet.Click += async (s, e) => await ReadRadioDiagAsync();
            rightStack.Children.Add(bNet);

            var bDisUpd = CreateDftBlueButton("Disable Update(adb)", 26);
            bDisUpd.Margin = new Thickness(0, 0, 0, 5);
            bDisUpd.Click += async (s, e) => await DisableXiaomiUpdatesAsync();
            rightStack.Children.Add(bDisUpd);

            var bRestoreUpd = CreateDftBlueButton("Enable Update(adb)", 26);
            bRestoreUpd.Margin = new Thickness(0, 0, 0, 5);
            bRestoreUpd.Click += async (s, e) => await RestoreXiaomiUpdatesAsync();
            rightStack.Children.Add(bRestoreUpd);

            var bBlStatus = CreateDftBlueButton("Account / Bootloader Status", 26);
            bBlStatus.Click += async (s, e) => await ReadBootloaderAndAvbAsync();
            rightStack.Children.Add(bBlStatus);

            Grid.SetColumn(rightStack, 2);
            grid.Children.Add(rightStack);
            return grid;
        }

        private UIElement BuildNestedQcnToolView()
        {
            var gb = CreateDftGroupBox("QCN Tool — Device & Backup Checks");
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = "Select a Qualcomm backup to record its size and SHA-256 fingerprint before any restore work. QCN and MediaTek NVRAM use different formats.",
                FontSize = 11,
                Foreground = B("#555555"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var g = CreateTwoColumnBlueGrid();
            AddGridBtn(g, 0, 0, "Read DIAG / Radio Status", async () => await ReadRadioDiagAsync(requireDiag: true));
            AddGridBtn(g, 0, 1, "Select QCN / xQCN Backup", () =>
            {
                var dlg = new OpenFileDialog { Filter = "Qualcomm QCN (*.qcn;*.xqcn)|*.qcn;*.xqcn" };
                if (dlg.ShowDialog() == true)
                {
                    try
                    {
                        var fi = new FileInfo(dlg.FileName);
                        AppendLogRaw(ColBluePrimary, "Selected Qualcomm Backup");
                        AppendLogField("File Name", fi.Name);
                        AppendLogField("Size", string.Format("{0:0.0} KB ({1} bytes)", fi.Length / 1024.0, fi.Length));
                        using (var stream = fi.OpenRead())
                        using (var sha = SHA256.Create())
                            AppendLogField("SHA-256", BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""));
                        AppendLogRaw(ColBluePrimary, "Operation: Backup File Checked");
                    }
                    catch (Exception ex) { AppendLog("#D32F2F", "QCN backup cannot be read: " + ex.Message); }
                }
            });
            AddGridBtn(g, 1, 0, "List Device Partitions", async () => await DumpPartitionsToLogAsync());
            AddGridBtn(g, 1, 1, "Export Device Snapshot", async () => await ExportDiagnosticSnapshotAsync());
            sp.Children.Add(g);
            gb.Content = sp;
            return gb;
        }

        private UIElement BuildNestedPartitionsView()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var controls = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            var row1 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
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
            _erasePartCombo.Items.Add("cache"); _erasePartCombo.Items.Add("metadata"); _erasePartCombo.SelectedIndex = 0;
            row1.Children.Add(_erasePartCombo);

            var eraseBtn = new Button { Content = "Safe Erase", Width = 80, Height = 24, Style = StyleDanger, FontSize = 11 };
            eraseBtn.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_erase_partition", "Safe Erase: " + _erasePartCombo.SelectedItem, partition: Convert.ToString(_erasePartCombo.SelectedItem ?? "cache"));
            row1.Children.Add(eraseBtn);
            controls.Children.Add(row1);

            var row2 = new DockPanel();
            _flashPartBox = new TextBox { Width = 88, Height = 24, Text = "recovery", BorderBrush = B(ColBorderDark), Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(0, 0, 6, 0) };
            DockPanel.SetDock(_flashPartBox, Dock.Left); row2.Children.Add(_flashPartBox);
            var flashBtn = CreateDftBlueButton("Flash .img", 24); flashBtn.Width = 78;
            flashBtn.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_flash_partition", "Flash: " + _flashPartBox.Text, partition: _flashPartBox.Text, localFile: _flashFileBox.Text);
            DockPanel.SetDock(flashBtn, Dock.Right); row2.Children.Add(flashBtn);
            var browseBtn = new Button { Content = "...", Width = 30, Height = 24, Margin = new Thickness(4, 0, 4, 0), Style = StyleGray };
            browseBtn.Click += (s, e) => { var dlg = new OpenFileDialog { Filter = "Image Files (*.img)|*.img" }; if (dlg.ShowDialog() == true) _flashFileBox.Text = dlg.FileName; };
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
            sp.Children.Add(new TextBlock { Text = "Mi Assistant / ADB Sideload Official Recovery OTA Update (.zip)", Foreground = B("#222222"), FontSize = 12, Margin = new Thickness(0, 0, 0, 4) });
            sp.Children.Add(new TextBlock { Text = "Connect device in Recovery > 'Connect with MiAssistant' (appears as 'sideload'), select official signed .zip and click Start.", Foreground = B("#555555"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var browse = new Button { Content = "Browse .zip", Width = 85, Height = 25, Style = StyleGray, Margin = new Thickness(6, 0, 0, 0) };
            browse.Click += (s, e) => { var dlg = new OpenFileDialog { Filter = "Official Recovery ZIP (*.zip)|*.zip" }; if (dlg.ShowDialog() == true) _sideloadZipBox.Text = dlg.FileName; };
            DockPanel.SetDock(browse, Dock.Right); dock.Children.Add(browse);
            _sideloadZipBox = new TextBox { Height = 25, BorderBrush = B(ColBorderDark), Padding = new Thickness(5, 2, 5, 2) };
            dock.Children.Add(_sideloadZipBox);
            sp.Children.Add(dock);
            var flashZipBtn = CreateDftBlueButton("Start ADB Sideload (.zip)", 26); flashZipBtn.Width = 200; flashZipBtn.HorizontalAlignment = HorizontalAlignment.Left;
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

            var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
            _pkgSystemCheck = new CheckBox { Content = "System Apps", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), FontSize = 11 };
            top.Children.Add(_pkgSystemCheck);
            _pkgFilterBox = new TextBox { Width = 140, Height = 23, Margin = new Thickness(0, 0, 6, 0), BorderBrush = B(ColBorderDark), FontSize = 11 };
            _pkgFilterBox.TextChanged += (s, e) => ApplyPackageFilter();
            top.Children.Add(_pkgFilterBox);
            var listBtn = CreateDftBlueButton("List Packages", 23); listBtn.Width = 96; listBtn.Margin = new Thickness(0, 0, 6, 0);
            listBtn.Click += async (s, e) => await LoadPackagesAsync();
            top.Children.Add(listBtn);
            var installBtn = CreateDftBlueButton("Install APK", 23); installBtn.Width = 84;
            installBtn.Click += async (s, e) => await BrowseAndInstallApkAsync();
            top.Children.Add(installBtn);
            Grid.SetRow(top, 0); grid.Children.Add(top);

            _pkgListBox = new ListBox { Height = 165, Background = B("#FAFAFA"), BorderBrush = B("#CCCCCC"), FontFamily = new FontFamily("Consolas"), FontSize = 11 };
            Grid.SetRow(_pkgListBox, 1); grid.Children.Add(_pkgListBox);

            var bottom = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
            var disBtn = CreateDftBlueButton("Disable (User 0)", 23); disBtn.Width = 108; disBtn.Margin = new Thickness(0, 0, 5, 0);
            disBtn.Click += async (s, e) => { string pkg = SelectedPackageName(); if (pkg != null) await RunGuardedAdbAction("adb_disable_package", "Disable: " + pkg, packageName: pkg); };
            bottom.Children.Add(disBtn);
            var enBtn = CreateDftBlueButton("Enable", 23); enBtn.Width = 70; enBtn.Margin = new Thickness(0, 0, 5, 0);
            enBtn.Click += async (s, e) => { string pkg = SelectedPackageName(); if (pkg != null) await RunGuardedAdbAction("adb_enable_package", "Enable: " + pkg, packageName: pkg); };
            bottom.Children.Add(enBtn);
            var pullBtn = new Button { Content = "Backup APK", Width = 88, Height = 23, Margin = new Thickness(0, 0, 5, 0), Style = StyleSlate, FontSize = 11 };
            pullBtn.Click += async (s, e) => await BackupSelectedApkAsync();
            bottom.Children.Add(pullBtn);
            var unBtn = new Button { Content = "Uninstall", Width = 78, Height = 23, Style = StyleDanger, FontSize = 11 };
            unBtn.Click += async (s, e) => { string pkg = SelectedPackageName(); if (pkg != null) await RunGuardedAdbAction("adb_uninstall_user0", "Uninstall: " + pkg, packageName: pkg); };
            bottom.Children.Add(unBtn);
            Grid.SetRow(bottom, 2); grid.Children.Add(bottom);
            return grid;
        }

        private async Task ExecuteSelectedRadioOpAsync()
        {
            string selected = _radioOps.FirstOrDefault(kv => kv.Value.IsChecked == true).Key;
            if (string.IsNullOrEmpty(selected)) return;

            switch (selected)
            {
                case "adb_read": await ReadFullInfoAdbAsync(); break;
                case "adb_temproot": await RunTempRootAnalysisAsync(); break;
                case "adb_avb": await ReadBootloaderAndAvbAsync(); break;
                case "adb_radio": await ReadRadioDiagAsync(); break;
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
                case "fb_erase_cache": await RunGuardedFastbootAction("fastboot_erase_partition", "Safe Erase cache", partition: "cache"); break;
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
            if (_modelCombo.Items.Count > 0) _modelCombo.SelectedIndex = 0;
        }

        private void UpdateModelSpecLabel()
        {
            if (_modelSpecText == null || _modelCombo == null) return;
            var spec = _modelCombo.SelectedItem as DeviceModelSpec;
            _modelSpecText.Text = spec != null ? string.Format("Model: {0}  |  SoC: {1}\nKeys: {2}", spec.ModelCode, spec.Chipset, spec.BootloaderKeys) : "";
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

        private static Button CreateDftBlueButton(string text, double height)
        {
            return new Button { Content = text, Height = height, Style = StyleBlue, FontSize = 11, Padding = new Thickness(6, 1, 6, 1) };
        }

        private static Button AddGridBtn(Grid g, int row, int col, string text, Action onClick)
        {
            while (g.RowDefinitions.Count <= row) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var btn = CreateDftBlueButton(text, 25);
            btn.Margin = new Thickness(0, 0, 0, 4);
            btn.Click += (s, e) => onClick();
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

                bool changed = !adbT.Result.Select(d => d.Serial + ":" + d.State).SequenceEqual(_adbDevices.Select(d => d.Serial + ":" + d.State)) ||
                               !fbT.Result.Select(d => d.Serial).SequenceEqual(_fastbootDevices.Select(d => d.Serial)) ||
                               !comT.Result.Select(d => d.PnpDeviceId + ":" + d.ComPort).SequenceEqual(_comPorts.Select(d => d.PnpDeviceId + ":" + d.ComPort));
                string previousAdbSerial = SelectedAdbSerial();
                string previousPortLabel = _portCombo.SelectedItem as string;
                _adbDevices = adbT.Result; _fastbootDevices = fbT.Result; _comPorts = comT.Result;

                _adbCombo.Items.Clear();
                if (_adbDevices.Count == 0) _adbCombo.Items.Add("No ADB Device");
                else foreach (var d in _adbDevices) _adbCombo.Items.Add(d.DisplayLabel);
                int adbIndex = _adbDevices.FindIndex(d => d.Serial == previousAdbSerial);
                _adbCombo.SelectedIndex = adbIndex >= 0 ? adbIndex : 0;

                _portCombo.Items.Clear();
                foreach (var f in _fastbootDevices) _portCombo.Items.Add("[FASTBOOT] " + f.DisplayLabel);
                foreach (var c in _comPorts) _portCombo.Items.Add(c.DisplayLabel);
                if (_portCombo.Items.Count == 0) _portCombo.Items.Add("No Fastboot / COM / USB Port");
                int portIndex = previousPortLabel == null ? -1 : _portCombo.Items.IndexOf(previousPortLabel);
                _portCombo.SelectedIndex = portIndex >= 0 ? portIndex : 0;

                bool xiaomiMtp = _adbDevices.Count == 0 && _comPorts.Any(p => p.IsXiaomiMtpWithoutAdb);
                if (_xiaomiMtpBanner != null) _xiaomiMtpBanner.Visibility = xiaomiMtp ? Visibility.Visible : Visibility.Collapsed;

                if (!quiet || (changed && (_adbDevices.Count > 0 || _fastbootDevices.Count > 0)))
                {
                    if (_adbDevices.Count > 0 || _fastbootDevices.Count > 0 || _comPorts.Count > 0)
                        AppendLog("#1B8A5A", string.Format("Connected -> ADB: {0} | Fastboot: {1} | COM/USB: {2}", _adbDevices.Count, _fastbootDevices.Count, _comPorts.Count));
                    else if (!quiet)
                        AppendLog("#D32F2F", "Waiting for device... No ADB, Fastboot or COM port detected.");
                }
            }
            finally { _isScanning = false; }
        }

        private string SelectedAdbSerial()
        {
            if (_adbDevices.Count == 0 || _adbCombo.SelectedIndex < 0 || _adbCombo.SelectedIndex >= _adbDevices.Count) return null;
            return _adbDevices[_adbCombo.SelectedIndex].Serial;
        }

        private string SelectedFastbootSerial()
        {
            if (_fastbootDevices.Count == 0) return null;
            int index = _portCombo.SelectedIndex;
            if (index >= 0 && index < _fastbootDevices.Count) return _fastbootDevices[index].Serial;
            return _fastbootDevices.Count == 1 ? _fastbootDevices[0].Serial : null;
        }

        private string SelectedPackageName()
        {
            if (_pkgListBox == null || _pkgListBox.SelectedItem == null) { AppendLog("#D32F2F", "Select a package first."); return null; }
            string raw = _pkgListBox.SelectedItem.ToString();
            int idx = raw.IndexOf(' ');
            return idx > 0 ? raw.Substring(0, idx) : raw;
        }

        // EXACT DFT PRO LOG OUTPUT (matches screen / cd2c872f.jpg: Bold blue header, charcoal label, bright blue value!)
        private async Task ReadFullInfoAdbAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected! Enable USB Debugging first."); return; }

            var sw = Stopwatch.StartNew();
            StartOperationRaw("Read Information [adb]", isHeader: true);
            try
            {
                var info = await Task.Run(() => _service.ReadDeviceDetailedInfo(serial));
                sw.Stop();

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
                AppendLogField("IMEI 1", info.Imei1ReadOnly);
                AppendLogField("IMEI 2", info.Imei2ReadOnly);
                AppendLogField("Modem", info.Baseband);
                AppendLogField("SIM / Operator", string.Format("{0} ({1})", info.SimState, info.OperatorName));
                if (info.SamsungCsc != "-" || info.KnoxWarrantyBit != "-")
                    AppendLogField("Samsung CSC / Knox", string.Format("{0} / {1} (OneUI: {2})", info.SamsungCsc, info.KnoxWarrantyBit, info.OneUiVersion));
                AppendLogField("RAM / Storage", string.Format("{0} | {1}", info.RamTotal, info.DataStorageSummary));
                AppendLogField("Battery", string.Format("{0} | {1} | {2}", info.BatteryLevel, info.BatteryStatus, info.BatteryTemp));
                AppendLogField("Operation time", string.Format("{0:00}:{1:00}", sw.Elapsed.Minutes, sw.Elapsed.Seconds));
                AppendLogRaw("#1B8A5A", "Operation: Read Info [Success]");
            }
            catch (Exception ex) { AppendLog("#D32F2F", "Error: " + ex.Message); }
            EndOperation();
        }

        private async Task ReadFullFastbootAsync()
        {
            string serial = SelectedFastbootSerial();
            if (serial == null) { AppendLog("#D32F2F", "No Fastboot device connected! Boot into Fastboot first."); return; }

            var sw = Stopwatch.StartNew();
            StartOperationRaw("Connecting via Fastboot [" + serial + "]...");
            try
            {
                var info = await Task.Run(() => _service.ReadFastbootInfo(serial));
                sw.Stop();
                AppendLogField("Product", info.Product ?? "-");
                AppendLogField("Variant", info.Variant ?? "-");
                AppendLogField("Unlocked", info.BootloaderUnlocked ?? "-");
                AppendLogField("Secure", info.Secure ?? "-");
                AppendLogField("Current Slot", string.Format("{0} (Count: {1})", info.CurrentSlot ?? "-", info.SlotCount ?? "-"));
                AppendLogField("Anti-Rollback", info.AntiVersion ?? "-");
                foreach (var kv in info.RawVars.Take(25)) AppendLogField("var." + kv.Key, kv.Value);
                AppendLogRaw("#444444", string.Format("Elapsed time : {0:00}:{1:00}", sw.Elapsed.Minutes, sw.Elapsed.Seconds));
                AppendLogRaw("#1B8A5A", "Operation: Read Info [Fastboot] [Success]");
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Fastboot read failed: " + ex.Message); }
            finally { EndOperation(); }
        }

        private async Task ReadRadioDiagAsync(bool requireDiag = false)
        {
            string serial = SelectedAdbSerial();
            int comIndex = _portCombo.SelectedIndex - _fastbootDevices.Count;
            ComPortInfo selectedPort = comIndex >= 0 && comIndex < _comPorts.Count
                ? _comPorts[comIndex] : null;
            ComPortInfo diagPort = DiagPortProbe.IsCandidate(selectedPort) ? selectedPort : null;
            if (requireDiag && diagPort == null)
            {
                AppendLogRaw("#D32F2F", "Scan PORT and select the Diagnostics COM port. EDL 9008 is not DIAG.");
                return;
            }
            if (requireDiag)
            {
                var probe = await Task.Run(() => DiagPortProbe.ReadVersion(diagPort.ComPort));
                AppendLogRaw(probe.Success ? "#1B8A5A" : "#D32F2F", probe.Success ? probe.Stdout : probe.Error);
                if (!probe.Success || serial == null) return;
                AppendLogField("Separate ADB source", serial);
            }
            if (serial == null)
            {
                if (_comPorts.Count > 0)
                {
                    AppendLogRaw(ColBluePrimary, "=== Active Windows COM / USB Ports ===");
                    foreach (var c in _comPorts) AppendLogField(c.ChipHint, c.DisplayLabel);
                }
                else AppendLog("#D32F2F", "No ADB or Diag COM device connected.");
                return;
            }

            StartOperationRaw("Reading Radio / Baseband / Telephony...");
            try
            {
                var report = await Task.Run(() => _service.RefreshRadioDiagnostics(serial));
                AppendLogRaw(ColBluePrimary, "=== Radio / Baseband / SIM Telemetry ===");
                foreach (var l in report.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    AppendLogRaw("#222222", l);
                AppendLogRaw("#1B8A5A", "Operation: Read Info [ADB Radio] [Success]");
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Radio read failed: " + ex.Message); }
            finally { EndOperation(); }
        }

        private async Task EnableXiaomiDiagNoRootAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "Connect an ADB device before opening a DIAG dialer code."); return; }
            var os = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "getprop ro.mi.os.version.name", 5000));
            string version = (os.Stdout ?? "").Trim();
            bool newerHyperOs = System.Text.RegularExpressions.Regex.IsMatch(version, @"^(?:OS)?[23]\.", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            AppendLogRaw(ColBluePrimary, "Xiaomi OS: " + (version.Length == 0 ? "Unknown" : version));
            await RunGuardedAdbAction(newerHyperOs ? "adb_enable_diag_hyperos_dialer" : "adb_enable_diag_dialer",
                newerHyperOs ? "Open HyperOS DIAG code" : "Open Xiaomi DIAG code");
            AppendLogRaw("#555555", "If the port does not appear, check the phone's dialer screen and scan COM ports. A local MiDiag APK can be selected from this button's right-click menu.");
        }

        private async Task RepairOriginalImeiAsync(string imei)
        {
            if (_isBusy || _isScanning) { AppendLog("#D32F2F", "Wait for the current operation or scan."); return; }
            int index = _portCombo.SelectedIndex - _fastbootDevices.Count;
            var selected = index >= 0 && index < _comPorts.Count ? _comPorts[index] : null;
            if (!DiagPortProbe.IsCandidate(selected)) { AppendLog("#D32F2F", "Select the target Diagnostics COM port first."); return; }
            if (MessageBox.Show(this, "Restore the entered factory IMEI on " + selected.DisplayLabel + "?\n\nUses standard, non-indexed NV 550. The SIM mapping is determined by modem firmware. This does not select SIM 2.\nA raw NV backup will be saved before writing. Modem service may be affected. Physical-device validation is pending.",
                "Repair [Diag]", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            string backupFolder = null;
            StartOperationRaw("Repair [Diag] on " + selected.ComPort);
            _rightWorkspace.IsEnabled = false;
            _scanAdbBtn.IsEnabled = false; _scanPortBtn.IsEnabled = false;
            _portCombo.IsEnabled = false; _adbCombo.IsEnabled = false;
            try
            {
                await Task.Run(() => DiagImeiRepair.RepairPort(selected.ComPort, imei, original =>
                {
                    backupFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OpenDFT", "Backups",
                        DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + selected.ComPort + "_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                    Directory.CreateDirectory(backupFolder);
                    string filePath = Path.Combine(backupFolder, "nv550.original.bin");
                    using (var file = new FileStream(filePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    { file.Write(original, 0, original.Length); file.Flush(true); }
                    using (var sha = SHA256.Create())
                        File.WriteAllText(Path.Combine(backupFolder, "manifest.txt"), "Format: raw 128-byte NV 550 (not QCN)\r\nPort: " + selected.ComPort +
                            "\r\nPNP: " + selected.PnpDeviceId + "\r\nUTC: " + DateTime.UtcNow.ToString("o") +
                            "\r\nSHA256: " + BitConverter.ToString(sha.ComputeHash(original)).Replace("-", ""));
                    if (!File.ReadAllBytes(filePath).SequenceEqual(original)) throw new IOException("Backup verification failed.");
                }, () => _service.IsCancelled));
                AppendLogRaw("#1B8A5A", "Repair [Diag]: NV write acknowledged and read-back matched.");
                AppendLogRaw("#555555", "Persistence after reboot and network registration have not been verified.");
            }
            catch (OperationCanceledException) { AppendLogRaw("#D32F2F", "Repair cancelled before writing."); }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Repair [Diag]: " + ex.Message); }
            finally
            {
                _rightWorkspace.IsEnabled = true;
                _scanAdbBtn.IsEnabled = true; _scanPortBtn.IsEnabled = true;
                _portCombo.IsEnabled = true; _adbCombo.IsEnabled = true;
                EndOperation();
                if (backupFolder != null)
                {
                    AppendLogField("NV backup folder", backupFolder);
                    try { Process.Start(new ProcessStartInfo(backupFolder) { UseShellExecute = true }); }
                    catch (Exception ex) { AppendLog("#555555", "Could not open backup folder: " + ex.Message); }
                }
            }
        }

        private async Task InstallLocalMiDiagAsync()
        {
            var serial = SelectedAdbSerial();
            if (_isBusy || serial == null || _adbDevices[_adbCombo.SelectedIndex].State != "device")
            {
                AppendLog("#D32F2F", "Select an authorized ADB device while idle.");
                return;
            }
            var dialog = new OpenFileDialog { Filter = "Android APK (*.apk)|*.apk", Title = "Select your local MiDiag APK", FileName = "midiag.apk" };
            if (dialog.ShowDialog(this) != true) return;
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
                    StartOperationRaw("Installing local APK on " + serial);
                    _rightWorkspace.IsEnabled = false;
                    try
                    {
                        var result = await Task.Run(() => _service.ExecuteSafeAction(request));
                        if (!DiagPortProbe.InstallConfirmed(result))
                            throw new IOException("Install not confirmed. " + result.Error + " " + result.Stderr + " " + result.Stdout);
                        AppendLogRaw("#1B8A5A", "APK installed. Open the helper on the phone.");
                        AppendLogRaw(ColBluePrimary, "Waiting up to 30 seconds for a Diagnostics port...");
                        var timer = Stopwatch.StartNew();
                        bool detected = false;
                        while (timer.Elapsed.TotalSeconds < 30 && !_service.IsCancelled)
                        {
                            var ports = await Task.Run(() => _service.ListComPorts().Where(DiagPortProbe.IsCandidate).ToList());
                            if (_service.IsCancelled) return;
                            if (ports.Count > 0)
                            {
                                foreach (var port in ports) AppendLogField("Diagnostics candidate", port.DisplayLabel);
                                AppendLogRaw(ColBluePrimary, "Select the matching port and click Read Info [Diag] to verify.");
                                detected = true;
                                break;
                            }
                            await Task.Delay(1000);
                        }
                        if (!detected && !_service.IsCancelled) AppendLogRaw("#D32F2F", "No Diagnostics port detected. Retry Scan PORT.");
                    }
                    finally { _rightWorkspace.IsEnabled = true; EndOperation(); }
                }
            }
            catch (Exception ex) { AppendLog("#D32F2F", "MiDiag: " + ex.Message); }
            await RefreshAllConnectionsAsync(quiet: true);
        }

        private async Task RunTempRootAnalysisAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "Connect device with ADB to analyze Temp Root / GKI."); return; }

            StartOperationRaw("Analyzing Kernel GKI, Bootloader & Temp Root suitability...");
            try
            {
                var report = await Task.Run(() => _service.ReadTempRootAnalysis(serial));
                AppendLogRaw(ColBluePrimary, "=== Make Root / Temp Root Suitability ===");
                foreach (var l in report.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)) AppendLogRaw("#222222", l);
                AppendLogRaw("#1B8A5A", "Operation: Temp Root Check [Success]");
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Temp Root analysis failed: " + ex.Message); }
            finally { EndOperation(); }
        }

        private async Task DisableXiaomiUpdatesAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }
            StartOperationRaw("Disabling Xiaomi updater for user 0...");
            try
            {
                var results = await Task.Run(() => _service.DisableUpdatePackages(serial));
                foreach (var line in results) AppendLogRaw("#222222", line);
                AppendLogRaw("#1B8A5A", "Operation: Disable Update(adb) [Success]");
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Disable Update(adb) failed: " + ex.Message); }
            finally { EndOperation(); }
        }

        private async Task RestoreXiaomiUpdatesAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }
            StartOperationRaw("Enabling Xiaomi updater for user 0...");
            try
            {
                var results = await Task.Run(() => _service.RestoreUpdatePackages(serial));
                foreach (var line in results) AppendLogRaw("#222222", line);
                AppendLogRaw("#1B8A5A", "Operation: Enable Update(adb) [Success]");
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Enable Update(adb) failed: " + ex.Message); }
            finally { EndOperation(); }
        }

        private async Task ExportDiagnosticSnapshotAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }

            StartOperationRaw("Exporting device & modem metadata snapshot...");
            var info = await Task.Run(() => _service.ReadDeviceDetailedInfo(serial));
            var props = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "getprop"));
            string outPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                string.Format("OpenDFT_{0}_{1}.txt", info.Codename, DateTime.Now.ToString("yyyyMMdd_HHmmss")));

            File.WriteAllText(outPath,
                string.Format("OpenDFT Diagnostic Snapshot\nModel: {0} ({1})\nAndroid: {2}\nModem: {3}\nBootloader: {4}\n\n--- GETPROP ---\n{5}",
                info.Model, info.Codename, info.AndroidVersion, info.Baseband, info.FlashLocked, props.Stdout));
            AppendLogRaw("#1B8A5A", "Snapshot saved: " + outPath);
            EndOperation();
        }

        private async Task BrowseAndTempBootImgAsync()
        {
            var dlg = new OpenFileDialog { Filter = "Boot / Init_Boot Image (*.img)|*.img" };
            if (dlg.ShowDialog() == true)
                await RunGuardedFastbootAction("fastboot_boot_image", "Temp RAM Boot (fastboot boot)", localFile: dlg.FileName);
        }

        private async Task ReadBootloaderAndAvbAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }

            StartOperationRaw("Checking Bootloader & Verified Boot...");
            var info = await Task.Run(() => _service.ReadDeviceDetailedInfo(serial));
            AppendLogRaw(ColBluePrimary, "=== Bootloader & AVB Status ===");
            AppendLogField("Flash Locked", info.FlashLocked);
            AppendLogField("Verified Boot", info.VerifiedBootState);
            AppendLogField("VBMeta State", info.VbmetaState);
            AppendLogField("Root State", info.RootStatus);
            AppendLogRaw("#1B8A5A", "Operation: Bootloader Check [Success]");
            EndOperation();
        }

        private async Task ReadBatteryDetailedAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }
            StartOperationRaw("Reading Battery...");
            var res = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "dumpsys battery"));
            foreach (var line in (res.Stdout ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)) AppendLogRaw("#222222", "  " + line);
            EndOperation();
        }

        private async Task ReadDrmInfoAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }
            StartOperationRaw("Querying Widevine / Keymaster...");
            var res = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "dumpsys media.drm | head -n 30"));
            var tee = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "getprop | grep -iE 'widevine|keymaster|tee|keystore' | head -n 15"));
            AppendLogRaw(ColBluePrimary, "=== DRM / Keystore ===");
            foreach (var l in ((tee.Stdout ?? "") + "\n" + (res.Stdout ?? "")).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Take(25))
                AppendLogRaw("#222222", "  " + l);
            EndOperation();
        }

        private async Task ReadLogcatErrorsAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }
            StartOperationRaw("Pulling Logcat Errors (*:E)...");
            var res = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "logcat -d -t 50 *:E"));
            foreach (var l in (res.Stdout ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Take(40))
                AppendLogRaw("#7F1D1D", l);
            EndOperation();
        }

        private async Task DumpPartitionsToLogAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }
            StartOperationRaw("Scanning Partitions (df -h)...");
            var parts = await Task.Run(() => _service.ListPartitions(serial));
            foreach (var p in parts)
                AppendLogRaw("#222222", string.Format("{0,-26} {1,6} {2,6} {3,6} ({4}) -> {5}", p.Filesystem, p.Size, p.Used, p.Available, p.UsePercent, p.MountedOn));
            EndOperation();
        }

        private async Task CaptureScreenshotAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }
            var dlg = new SaveFileDialog { Filter = "PNG Image (*.png)|*.png", FileName = "OpenDFT_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png" };
            if (dlg.ShowDialog() != true) return;
            StartOperationRaw("Capturing Screenshot...");
            var res = await Task.Run(() => _service.CaptureScreenshot(serial, dlg.FileName));
            AppendLogRaw(res.Success ? "#1B8A5A" : "#D32F2F", res.Success ? "Saved: " + dlg.FileName : "Failed: " + res.Error);
            EndOperation();
        }

        private async Task LoadPartitionsAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }
            StartOperationRaw("Scanning partitions...");
            _partListView.ItemsSource = await Task.Run(() => _service.ListPartitions(serial));
            EndOperation();
        }

        private async Task LoadPackagesAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }
            bool sys = _pkgSystemCheck != null && _pkgSystemCheck.IsChecked == true;
            StartOperationRaw("Listing packages...");
            _cachedPackages = await Task.Run(() => _service.ListPackages(serial, sys));
            ApplyPackageFilter();
            AppendLogRaw("#1B8A5A", _cachedPackages.Count + " packages loaded.");
            EndOperation();
        }

        private void ApplyPackageFilter()
        {
            if (_pkgListBox == null) return;
            string q = (_pkgFilterBox != null ? _pkgFilterBox.Text : "").Trim();
            _pkgListBox.Items.Clear();
            foreach (var p in _cachedPackages)
                if (string.IsNullOrEmpty(q) || p.PackageName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    _pkgListBox.Items.Add(p.PackageName + (p.IsDisabled ? " [DISABLED]" : ""));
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
            StartOperationRaw("Backing up APK: " + pkg);
            var res = await Task.Run(() => _service.BackupPackageApk(serial, pkg, dstFolder));
            AppendLogRaw(res.Success ? "#1B8A5A" : "#D32F2F", res.Success ? "Saved:\n" + res.Stdout : "Error: " + res.Error);
            EndOperation();
        }

        private async Task RunGuardedAdbAction(string actionId, string title, string packageName = null, string localFile = null)
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { AppendLog("#D32F2F", "No ADB device connected."); return; }
            await ExecuteGuarded(new SafeActionRequest { ActionId = actionId, Title = title, Mode = ActionTargetMode.Adb, Serial = serial, PackageName = packageName, LocalFilePath = localFile });
        }

        private async Task RunGuardedFastbootAction(string actionId, string title, string partition = null, string localFile = null, string targetSlot = null)
        {
            string serial = SelectedFastbootSerial();
            if (serial == null) { AppendLog("#D32F2F", "No Fastboot device connected."); return; }
            await ExecuteGuarded(new SafeActionRequest { ActionId = actionId, Title = title, Mode = ActionTargetMode.Fastboot, Serial = serial, Partition = partition, LocalFilePath = localFile, TargetSlot = targetSlot });
        }

        private async Task ExecuteGuarded(SafeActionRequest req)
        {
            var preview = SafetyGuard.EvaluateActionSafety(req);
            if (!ConfirmDialog.Show(this, preview))
            {
                if (preview.Blocked) AppendLog("#D32F2F", preview.BlockReason);
                else AppendLog("#555555", "Cancelled: " + req.Title);
                return;
            }
            StartOperationRaw(req.Title + "...");
            try
            {
                var res = await Task.Run(() => _service.ExecuteSafeAction(req));
                if (res.Success) AppendLogRaw("#1B8A5A", string.IsNullOrEmpty(res.Stdout) ? req.Title + " -> OK" : res.Stdout);
                else AppendLogRaw("#D32F2F", !string.IsNullOrEmpty(res.Error) ? res.Error : res.Stderr);
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", "Operation failed: " + ex.Message); }
            finally { EndOperation(); }
        }

        private void OpenDriverDiagnostics()
        {
            AppendLogRaw(ColBluePrimary, "=== Windows USB / Platform-Tools Audit ===");
            var tools = _service.GetToolsStatus();
            AppendLogField("ADB", tools.AdbFound ? tools.AdbPath : "MISSING");
            AppendLogField("Fastboot", tools.FastbootFound ? tools.FastbootPath : "MISSING");
            foreach (var c in _comPorts) AppendLogField(c.ChipHint, c.Name + " (" + c.PnpDeviceId + ")");
            try { Process.Start("devmgmt.msc"); } catch { }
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

        private void AppendStartupStatus(string colorHex, string message)
        {
            var p = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
            p.Inlines.Add(new Run(message) { Foreground = B(colorHex), FontWeight = FontWeights.SemiBold, FontSize = 10.5 });
            _logBox.Document.Blocks.Add(p);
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
            var dlg = new SaveFileDialog { Filter = "Text Log (*.txt)|*.txt", FileName = "OpenDFT_Log.txt" };
            if (dlg.ShowDialog() == true)
            {
                var range = new TextRange(_logBox.Document.ContentStart, _logBox.Document.ContentEnd);
                File.WriteAllText(dlg.FileName, range.Text);
            }
        }

        private void StartOperationRaw(string msg, bool isHeader = false)
        {
            _service.BeginOperation();
            _isBusy = true;
            _stopBtn.IsEnabled = true;
            _progressBar.IsIndeterminate = true;
            _progressText.Foreground = B("#111111");
            _progressText.Text = "Running...";
            AppendLogRaw(isHeader ? "#1D6FA5" : "#222222", msg, bold: isHeader);
        }

        private void EndOperation()
        {
            bool cancelled = _service.IsCancelled;
            _isBusy = false;
            _stopBtn.IsEnabled = false;
            _progressBar.IsIndeterminate = false;
            _progressBar.Value = cancelled ? 0 : 100;
            _progressText.Foreground = Brushes.White;
            _progressText.Text = cancelled ? "Stopped" : "100%";
            _service.BeginOperation();
        }
    }
}
