using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace OpenDFT
{
    public sealed class MainWindow : Window
    {
        private readonly DeviceService _service = new DeviceService();

        // State
        private MainTab _activeTab = MainTab.Xiaomi;
        private int _activeSubTab = 0;
        private bool _dryRun = false;
        private List<AdbDevice> _adbDevices = new List<AdbDevice>();
        private List<FastbootDevice> _fastbootDevices = new List<FastbootDevice>();
        private List<ComPortInfo> _comPorts = new List<ComPortInfo>();

        // UI Controls
        private readonly Dictionary<MainTab, Border> _tabButtons = new Dictionary<MainTab, Border>();
        private ComboBox _adbCombo;
        private ComboBox _fastbootCombo;
        private TextBlock _usbSummaryText;
        private Border _xiaomiHintBanner;
        private StackPanel _subTabBar;
        private Border _workspaceHost;
        private RichTextBox _logBox;
        private ProgressBar _progressBar;
        private TextBlock _statusText;
        private TextBlock _adbBadge;
        private TextBlock _fbBadge;
        private Button _dryRunBtn;

        // Device Info labels
        private TextBlock _infoModel;
        private TextBlock _infoAndroid;
        private TextBlock _infoBaseband;
        private TextBlock _infoBattery;
        private TextBlock _infoSecurity;

        // Dynamic tab controls
        private TextBox _flashPartBox;
        private TextBox _flashFileBox;
        private ComboBox _erasePartCombo;
        private ListBox _pkgListBox;
        private CheckBox _pkgSystemCheck;
        private ListView _partListView;
        private ListView _portListView;

        public MainWindow()
        {
            Title = "OpenDFT v2.0 — Native Android Service & Diagnostics";
            Width = 1220;
            Height = 760;
            MinWidth = 1040;
            MinHeight = 660;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = B("#1E2128");
            Foreground = B("#E2E8F0");
            FontFamily = new FontFamily("Segoe UI");

            BuildLayout();
            Loaded += async (s, e) => await InitializeAsync();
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
            var rootGrid = new Grid();
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left Vertical Brand Sidebar
            var sidebar = BuildSidebar();
            Grid.SetColumn(sidebar, 0);
            rootGrid.Children.Add(sidebar);

            // Right Main Area
            var mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Module Tabs
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Device Bar
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Xiaomi Hint Banner
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Workspace + Log

            var tabBar = BuildTopTabBar();
            Grid.SetRow(tabBar, 0);
            mainGrid.Children.Add(tabBar);

            var devBar = BuildDeviceBar();
            Grid.SetRow(devBar, 1);
            mainGrid.Children.Add(devBar);

            _xiaomiHintBanner = BuildXiaomiHintBanner();
            Grid.SetRow(_xiaomiHintBanner, 2);
            mainGrid.Children.Add(_xiaomiHintBanner);

            // Split Workspace (Left) and Operation Log (Right)
            var bodyGrid = new Grid { Margin = new Thickness(10) };
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.55, GridUnitType.Star) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            var leftCol = BuildLeftWorkspace();
            Grid.SetColumn(leftCol, 0);
            bodyGrid.Children.Add(leftCol);

            var rightCol = BuildLogPanel();
            Grid.SetColumn(rightCol, 2);
            bodyGrid.Children.Add(rightCol);

            Grid.SetRow(bodyGrid, 3);
            mainGrid.Children.Add(bodyGrid);

            Grid.SetColumn(mainGrid, 1);
            rootGrid.Children.Add(mainGrid);

            Content = rootGrid;
        }

        private Border BuildSidebar()
        {
            var bar = new Border
            {
                Background = B("#14161D"),
                BorderBrush = B("#262A36"),
                BorderThickness = new Thickness(0, 0, 1, 0)
            };

            var dock = new DockPanel { Margin = new Thickness(0, 10, 0, 10) };

            var logoBorder = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(8),
                Background = B("#007ACC"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 14),
                Child = new TextBlock
                {
                    Text = "OD",
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold,
                    FontSize = 18,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            DockPanel.SetDock(logoBorder, Dock.Top);
            dock.Children.Add(logoBorder);

            var titleLbl = new TextBlock
            {
                Text = "OpenDFT",
                Foreground = B("#94A3B8"),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 16)
            };
            DockPanel.SetDock(titleLbl, Dock.Top);
            dock.Children.Add(titleLbl);

            // Tool status badges
            _adbBadge = new TextBlock
            {
                Text = "● ADB",
                Foreground = B("#64748B"),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 4)
            };
            DockPanel.SetDock(_adbBadge, Dock.Top);
            dock.Children.Add(_adbBadge);

            _fbBadge = new TextBlock
            {
                Text = "● FB",
                Foreground = B("#64748B"),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 16)
            };
            DockPanel.SetDock(_fbBadge, Dock.Top);
            dock.Children.Add(_fbBadge);

            // Bottom Dry-Run & Version
            var verLbl = new TextBlock
            {
                Text = "v2.0\nNATIVE",
                TextAlignment = TextAlignment.Center,
                Foreground = B("#475569"),
                FontSize = 9.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 10, 0, 0)
            };
            DockPanel.SetDock(verLbl, Dock.Bottom);
            dock.Children.Add(verLbl);

            _dryRunBtn = new Button
            {
                Content = "LIVE",
                Width = 50,
                Height = 26,
                Background = B("#1E293B"),
                Foreground = B("#38BDF8"),
                BorderBrush = B("#0284C7"),
                BorderThickness = new Thickness(1),
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Cursor = Cursors.Hand,
                ToolTip = "LIVE / DRY-RUN (Güvenli Simülasyon) modunu değiştir",
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _dryRunBtn.Click += (s, e) =>
            {
                _dryRun = !_dryRun;
                _dryRunBtn.Content = _dryRun ? "DRY" : "LIVE";
                _dryRunBtn.Background = B(_dryRun ? "#3B2F13" : "#1E293B");
                _dryRunBtn.Foreground = B(_dryRun ? "#FBBF24" : "#38BDF8");
                _dryRunBtn.BorderBrush = B(_dryRun ? "#D97706" : "#0284C7");
                Log(_dryRun ? "SAFE" : "INFO", _dryRun
                    ? "Güvenli DRY-RUN (Simülasyon) modu açıldı. Hiçbir cihaza yazma yapılmaz."
                    : "LIVE mod aktif. İşlemler onay sonrası gerçek cihaza uygulanır.");
            };
            DockPanel.SetDock(_dryRunBtn, Dock.Bottom);
            dock.Children.Add(_dryRunBtn);

            bar.Child = dock;
            return bar;
        }

        private Border BuildTopTabBar()
        {
            var bar = new Border
            {
                Background = B("#171921"),
                BorderBrush = B("#262A36"),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };

            var panel = new WrapPanel { Orientation = Orientation.Horizontal };
            var tabs = new[]
            {
                Tuple.Create(MainTab.Xiaomi, "Xiaomi", "MI/FB"),
                Tuple.Create(MainTab.Samsung, "Samsung", "ADB/DL"),
                Tuple.Create(MainTab.MediaTek, "MediaTek", "BROM"),
                Tuple.Create(MainTab.Qualcomm, "Qualcomm", "9008"),
                Tuple.Create(MainTab.Unisoc, "Unisoc", "SPD"),
                Tuple.Create(MainTab.AndroidAdb, "Android / ADB", "GEN"),
                Tuple.Create(MainTab.AppManager, "App Manager", "PKG"),
                Tuple.Create(MainTab.Partitions, "Partitions", "PART"),
                Tuple.Create(MainTab.PortsUsb, "Ports / USB", "COM")
            };

            foreach (var t in tabs)
            {
                var tabEnum = t.Item1;
                var border = new Border
                {
                    Padding = new Thickness(14, 8, 14, 8),
                    Cursor = Cursors.Hand,
                    BorderThickness = new Thickness(0, 0, 0, 2),
                    Background = Brushes.Transparent,
                    BorderBrush = Brushes.Transparent
                };

                var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                stack.Children.Add(new TextBlock
                {
                    Text = t.Item2,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = B("#E2E8F0"),
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                stack.Children.Add(new TextBlock
                {
                    Text = t.Item3,
                    FontSize = 9.5,
                    Foreground = B("#64748B"),
                    HorizontalAlignment = HorizontalAlignment.Center
                });

                border.Child = stack;
                border.MouseLeftButtonDown += (s, e) => SelectMainTab(tabEnum);
                _tabButtons[tabEnum] = border;
                panel.Children.Add(border);
            }

            bar.Child = panel;
            UpdateTabHighlights();
            return bar;
        }

        private Border BuildDeviceBar()
        {
            var bar = new Border
            {
                Background = B("#1B1E26"),
                BorderBrush = B("#262A36"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 8, 12, 8)
            };

            var dock = new DockPanel();

            var refreshBtn = CreateActionButton("Yenile", "#007ACC", 88, 28);
            refreshBtn.Click += async (s, e) => await RefreshDevicesAsync();
            DockPanel.SetDock(refreshBtn, Dock.Right);
            dock.Children.Add(refreshBtn);

            var left = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            left.Children.Add(new TextBlock
            {
                Text = "ADB:",
                Foreground = B("#94A3B8"),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });

            _adbCombo = new ComboBox
            {
                Width = 210,
                Height = 26,
                Margin = new Thickness(0, 0, 14, 0),
                Background = B("#252836"),
                Foreground = B("#0F172A"),
                FontSize = 11.5
            };
            left.Children.Add(_adbCombo);

            left.Children.Add(new TextBlock
            {
                Text = "Fastboot:",
                Foreground = B("#94A3B8"),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });

            _fastbootCombo = new ComboBox
            {
                Width = 180,
                Height = 26,
                Margin = new Thickness(0, 0, 14, 0),
                Background = B("#252836"),
                Foreground = B("#0F172A"),
                FontSize = 11.5
            };
            left.Children.Add(_fastbootCombo);

            _usbSummaryText = new TextBlock
            {
                Text = "COM/USB: Taranıyor...",
                Foreground = B("#38BDF8"),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            left.Children.Add(_usbSummaryText);

            dock.Children.Add(left);
            bar.Child = dock;
            return bar;
        }

        private Border BuildXiaomiHintBanner()
        {
            return new Border
            {
                Visibility = Visibility.Collapsed,
                Background = B("#1E293B"),
                BorderBrush = B("#0284C7"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 7, 12, 7),
                Child = new TextBlock
                {
                    Text = "Xiaomi USB (VID_2717 / MTP) algılandı ancak ADB kapalı: Telefonda Ayarlar > Telefon Hakkında > MIUI/HyperOS Sürümü'ne 7 kez dokunun > Ek Ayarlar > Geliştirici Seçenekleri > USB Hata Ayıklama'yı açıp bilgisayara izin verin.",
                    Foreground = B("#BAE6FD"),
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap
                }
            };
        }

        private Grid BuildLeftWorkspace()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Subtabs
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Content
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Device info strip

            _subTabBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetRow(_subTabBar, 0);
            grid.Children.Add(_subTabBar);

            _workspaceHost = new Border
            {
                Background = B("#181B22"),
                BorderBrush = B("#262A36"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(12)
            };
            Grid.SetRow(_workspaceHost, 1);
            grid.Children.Add(_workspaceHost);

            var infoStrip = BuildDeviceInfoStrip();
            Grid.SetRow(infoStrip, 2);
            grid.Children.Add(infoStrip);

            RenderTabContent();
            return grid;
        }

        private Border BuildDeviceInfoStrip()
        {
            var border = new Border
            {
                Background = B("#171921"),
                BorderBrush = B("#262A36"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 8, 0, 0)
            };

            var grid = new Grid();
            for (int i = 0; i < 5; i++)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _infoModel = AddInfoCell(grid, 0, "MODEL / KOD", "-");
            _infoAndroid = AddInfoCell(grid, 1, "ANDROID / SDK", "-");
            _infoBaseband = AddInfoCell(grid, 2, "BASEBAND / SLOT", "-");
            _infoBattery = AddInfoCell(grid, 3, "BATARYA", "-");
            _infoSecurity = AddInfoCell(grid, 4, "ROOT / SELINUX", "-");

            border.Child = grid;
            return border;
        }

        private TextBlock AddInfoCell(Grid grid, int col, string label, string initial)
        {
            var sp = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = B("#64748B")
            });
            var val = new TextBlock
            {
                Text = initial,
                FontSize = 11.5,
                Foreground = B("#E2E8F0"),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            sp.Children.Add(val);
            Grid.SetColumn(sp, col);
            grid.Children.Add(sp);
            return val;
        }

        private Border BuildLogPanel()
        {
            var panel = new Border
            {
                Background = B("#14161D"),
                BorderBrush = B("#262A36"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4)
            };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header
            var header = new Border
            {
                Background = B("#171921"),
                BorderBrush = B("#262A36"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(10, 7, 10, 7)
            };
            var dock = new DockPanel();
            var clearBtn = CreateActionButton("Temizle", "#252836", 68, 22);
            clearBtn.FontSize = 10.5;
            clearBtn.Click += (s, e) => _logBox.Document.Blocks.Clear();
            DockPanel.SetDock(clearBtn, Dock.Right);
            dock.Children.Add(clearBtn);

            dock.Children.Add(new TextBlock
            {
                Text = ">_ OPERATION LOG",
                Foreground = B("#38BDF8"),
                FontWeight = FontWeights.Bold,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            header.Child = dock;
            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            // Log Box
            _logBox = new RichTextBox
            {
                IsReadOnly = true,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = B("#CBD5E1"),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(8)
            };
            Grid.SetRow(_logBox, 1);
            grid.Children.Add(_logBox);

            // Progress Footer
            var footer = new Border
            {
                Background = B("#171921"),
                BorderBrush = B("#262A36"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(10, 7, 10, 7)
            };
            var fStack = new StackPanel();
            _statusText = new TextBlock
            {
                Text = "Hazır",
                Foreground = B("#94A3B8"),
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 4)
            };
            _progressBar = new ProgressBar
            {
                Height = 6,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Background = B("#252836"),
                Foreground = B("#007ACC"),
                BorderThickness = new Thickness(0)
            };
            fStack.Children.Add(_statusText);
            fStack.Children.Add(_progressBar);
            footer.Child = fStack;
            Grid.SetRow(footer, 2);
            grid.Children.Add(footer);

            panel.Child = grid;
            return panel;
        }

        private void SelectMainTab(MainTab tab)
        {
            _activeTab = tab;
            _activeSubTab = 0;
            UpdateTabHighlights();
            RenderTabContent();
        }

        private void UpdateTabHighlights()
        {
            foreach (var kv in _tabButtons)
            {
                bool active = kv.Key == _activeTab;
                kv.Value.Background = active ? B("#1E2128") : Brushes.Transparent;
                kv.Value.BorderBrush = active ? B("#007ACC") : Brushes.Transparent;
            }
        }

        private void RenderTabContent()
        {
            _subTabBar.Children.Clear();

            if (_activeTab == MainTab.Xiaomi || _activeTab == MainTab.Samsung ||
                _activeTab == MainTab.MediaTek || _activeTab == MainTab.Qualcomm ||
                _activeTab == MainTab.Unisoc || _activeTab == MainTab.AndroidAdb)
            {
                AddSubTabButton(0, "ADB / Fastboot Service");
                AddSubTabButton(1, "Flasher / A-B Slot");
                AddSubTabButton(2, "Baseband / IMEI (Yasal)");

                if (_activeSubTab == 0) RenderServiceView();
                else if (_activeSubTab == 1) RenderFlasherView();
                else RenderLegalImeiView();
            }
            else if (_activeTab == MainTab.AppManager)
            {
                AddSubTabButton(0, "Paket & APK Yöneticisi");
                RenderAppManagerView();
            }
            else if (_activeTab == MainTab.Partitions)
            {
                AddSubTabButton(0, "Disk & Bölüm Haritası");
                RenderPartitionsView();
            }
            else if (_activeTab == MainTab.PortsUsb)
            {
                AddSubTabButton(0, "Windows COM / USB Portları");
                RenderPortsView();
            }
        }

        private void AddSubTabButton(int index, string text)
        {
            bool active = _activeSubTab == index;
            var btn = CreateActionButton(text, active ? "#007ACC" : "#252836", 170, 30);
            btn.Margin = new Thickness(0, 0, 8, 0);
            btn.Click += (s, e) =>
            {
                _activeSubTab = index;
                RenderTabContent();
            };
            _subTabBar.Children.Add(btn);
        }

        private void RenderServiceView()
        {
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var stack = new StackPanel();

            stack.Children.Add(SectionTitle(_activeTab + " — Tanılama & Güvenli Servis İşlemleri"));

            var wrap = new WrapPanel { Orientation = Orientation.Horizontal };

            var bInfo = CreateServiceTile("Read Device Info (ADB)", "Model, Android, Baseband, Batarya oku", "#007ACC");
            bInfo.Click += async (s, e) => await ReadAdbInfoAsync();
            wrap.Children.Add(bInfo);

            var bFbInfo = CreateServiceTile("Read Fastboot Info", "Bootloader kilit, A/B slot, anti-rollback", "#252836");
            bFbInfo.Click += async (s, e) => await ReadFastbootInfoAsync();
            wrap.Children.Add(bFbInfo);

            var bShot = CreateServiceTile("Ekran Görüntüsü Al", "ADB üzerinden PNG ekran görüntüsü kaydet", "#252836");
            bShot.Click += async (s, e) => await CaptureScreenshotAsync();
            wrap.Children.Add(bShot);

            var bRebSys = CreateServiceTile("Reboot System", "ADB cihazını normal başlat", "#252836");
            bRebSys.Click += async (s, e) => await RunGuardedAdbAction("adb_reboot_system", "Reboot System");
            wrap.Children.Add(bRebSys);

            var bRebRec = CreateServiceTile("Reboot Recovery", "Cihazı Recovery moduna al", "#252836");
            bRebRec.Click += async (s, e) => await RunGuardedAdbAction("adb_reboot_recovery", "Reboot Recovery");
            wrap.Children.Add(bRebRec);

            var bRebBl = CreateServiceTile("Reboot Bootloader", "Cihazı Fastboot moduna al", "#252836");
            bRebBl.Click += async (s, e) => await RunGuardedAdbAction("adb_reboot_bootloader", "Reboot Bootloader");
            wrap.Children.Add(bRebBl);

            var bRebEdl = CreateServiceTile("Reboot EDL (9008)", "Qualcomm acil indirme modu iste", "#3B2618");
            bRebEdl.Click += async (s, e) => await RunGuardedAdbAction("adb_reboot_edl", "Reboot EDL (9008)");
            wrap.Children.Add(bRebEdl);

            var bFbReb = CreateServiceTile("Fastboot -> System", "Fastboot modundan çık ve başlat", "#252836");
            bFbReb.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_reboot", "Fastboot Reboot");
            wrap.Children.Add(bFbReb);

            var bFbd = CreateServiceTile("Fastboot -> Fastbootd", "Dinamik bölüm fastbootd moduna geç", "#252836");
            bFbd.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_reboot_fastbootd", "Fastbootd");
            wrap.Children.Add(bFbd);

            stack.Children.Add(wrap);
            scroll.Content = stack;
            _workspaceHost.Child = scroll;
        }

        private void RenderFlasherView()
        {
            var stack = new StackPanel();
            stack.Children.Add(SectionTitle("Güvenli Fastboot Flasher & A/B Slot"));

            // A/B Slot Switcher
            var slotRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            var slotA = CreateActionButton("Set Active Slot A", "#252836", 150, 32);
            slotA.Margin = new Thickness(0, 0, 10, 0);
            slotA.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_set_active", "Set Active Slot A", targetSlot: "a");

            var slotB = CreateActionButton("Set Active Slot B", "#252836", 150, 32);
            slotB.Click += async (s, e) => await RunGuardedFastbootAction("fastboot_set_active", "Set Active Slot B", targetSlot: "b");

            slotRow.Children.Add(slotA);
            slotRow.Children.Add(slotB);
            stack.Children.Add(slotRow);

            // Safe Flash Partition
            stack.Children.Add(new TextBlock
            {
                Text = "Güvenli Partition Flash (.img) — Kritik bölümler (efs, nvram, persist, preloader, modem, vbmeta) korumalıdır:",
                Foreground = B("#94A3B8"),
                FontSize = 11.5,
                Margin = new Thickness(0, 4, 0, 6)
            });

            var flashRow = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            _flashPartBox = new TextBox
            {
                Width = 120,
                Height = 30,
                Text = "recovery",
                Background = B("#252836"),
                Foreground = B("#E2E8F0"),
                BorderBrush = B("#363B4E"),
                Padding = new Thickness(6, 5, 6, 5),
                Margin = new Thickness(0, 0, 8, 0)
            };
            DockPanel.SetDock(_flashPartBox, Dock.Left);
            flashRow.Children.Add(_flashPartBox);

            var flashBtn = CreateActionButton("Flash (.img)", "#007ACC", 110, 30);
            flashBtn.Click += async (s, e) => await RunGuardedFastbootAction(
                "fastboot_flash_partition",
                "Flash Partition: " + _flashPartBox.Text,
                partition: _flashPartBox.Text,
                localFile: _flashFileBox.Text);
            DockPanel.SetDock(flashBtn, Dock.Right);
            flashRow.Children.Add(flashBtn);

            var browseBtn = CreateActionButton("Dosya Seç...", "#252836", 95, 30);
            browseBtn.Margin = new Thickness(6, 0, 6, 0);
            browseBtn.Click += (s, e) =>
            {
                var dlg = new OpenFileDialog { Filter = "Image Files (*.img)|*.img|All Files (*.*)|*.*" };
                if (dlg.ShowDialog() == true) _flashFileBox.Text = dlg.FileName;
            };
            DockPanel.SetDock(browseBtn, Dock.Right);
            flashRow.Children.Add(browseBtn);

            _flashFileBox = new TextBox
            {
                Height = 30,
                Background = B("#252836"),
                Foreground = B("#E2E8F0"),
                BorderBrush = B("#363B4E"),
                Padding = new Thickness(6, 5, 6, 5)
            };
            flashRow.Children.Add(_flashFileBox);
            stack.Children.Add(flashRow);

            // Safe Erase
            stack.Children.Add(new TextBlock
            {
                Text = "Güvenli Wipe / Erase (Yalnızca cache / metadata / userdata):",
                Foreground = B("#94A3B8"),
                FontSize = 11.5,
                Margin = new Thickness(0, 4, 0, 6)
            });

            var eraseRow = new StackPanel { Orientation = Orientation.Horizontal };
            _erasePartCombo = new ComboBox { Width = 160, Height = 30, Margin = new Thickness(0, 0, 10, 0) };
            _erasePartCombo.Items.Add("cache");
            _erasePartCombo.Items.Add("metadata");
            _erasePartCombo.Items.Add("userdata");
            _erasePartCombo.SelectedIndex = 0;
            eraseRow.Children.Add(_erasePartCombo);

            var eraseBtn = CreateActionButton("Güvenli Sil (Erase)", "#991B1B", 150, 30);
            eraseBtn.Click += async (s, e) =>
            {
                string part = Convert.ToString(_erasePartCombo.SelectedItem ?? "cache");
                await RunGuardedFastbootAction("fastboot_erase_partition", "Erase Partition: " + part, partition: part);
            };
            eraseRow.Children.Add(eraseBtn);
            stack.Children.Add(eraseRow);

            _workspaceHost.Child = stack;
        }

        private void RenderLegalImeiView()
        {
            var stack = new StackPanel();
            stack.Children.Add(SectionTitle("Baseband & IMEI Durumu (Salt Okunur / Yasal Uyarı)"));

            var warnCard = new Border
            {
                Background = B("#2A1B1E"),
                BorderBrush = B("#991B1B"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 14),
                Child = new TextBlock
                {
                    Text = "YASAL UYARI (5809 Sayılı Kanun): Türkiye Cumhuriyeti ve pek çok ülkede IMEI değiştirme / klonlama / yazma işlemi kesinlikle yasaktır. OpenDFT, açık kaynaklı ve yasal bir servis aracı olarak IMEI yazma özelliği içermez; yalnızca Baseband / Modem sağlığını salt okunur olarak denetlemenizi sağlar.",
                    Foreground = B("#FECACA"),
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            stack.Children.Add(warnCard);

            var checkBtn = CreateActionButton("Baseband & Modem Durumunu Kontrol Et (ADB)", "#007ACC", 310, 34);
            checkBtn.HorizontalAlignment = HorizontalAlignment.Left;
            checkBtn.Click += async (s, e) => await ReadAdbInfoAsync();
            stack.Children.Add(checkBtn);

            _workspaceHost.Child = stack;
        }

        private void RenderAppManagerView()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            _pkgSystemCheck = new CheckBox
            {
                Content = "Sistem Paketlerini Göster",
                Foreground = B("#CBD5E1"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            top.Children.Add(_pkgSystemCheck);

            var listBtn = CreateActionButton("Paketleri Listele", "#007ACC", 130, 28);
            listBtn.Margin = new Thickness(0, 0, 8, 0);
            listBtn.Click += async (s, e) => await LoadPackagesAsync();
            top.Children.Add(listBtn);

            var apkBtn = CreateActionButton("APK Yükle (.apk)", "#252836", 130, 28);
            apkBtn.Click += async (s, e) =>
            {
                var dlg = new OpenFileDialog { Filter = "Android APK (*.apk)|*.apk" };
                if (dlg.ShowDialog() == true)
                {
                    await RunGuardedAdbAction("adb_install_apk", "APK Yükle", localFile: dlg.FileName);
                }
            };
            top.Children.Add(apkBtn);

            Grid.SetRow(top, 0);
            grid.Children.Add(top);

            _pkgListBox = new ListBox
            {
                Background = B("#14161D"),
                Foreground = B("#E2E8F0"),
                BorderBrush = B("#262A36"),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5
            };
            Grid.SetRow(_pkgListBox, 1);
            grid.Children.Add(_pkgListBox);

            var bottom = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            var disBtn = CreateActionButton("Devre Dışı Bırak", "#252836", 130, 28);
            disBtn.Margin = new Thickness(0, 0, 8, 0);
            disBtn.Click += async (s, e) =>
            {
                string pkg = SelectedPackageName();
                if (pkg != null) await RunGuardedAdbAction("adb_disable_package", "Paket Devre Dışı: " + pkg, packageName: pkg);
            };
            bottom.Children.Add(disBtn);

            var enBtn = CreateActionButton("Etkinleştir", "#252836", 110, 28);
            enBtn.Margin = new Thickness(0, 0, 8, 0);
            enBtn.Click += async (s, e) =>
            {
                string pkg = SelectedPackageName();
                if (pkg != null) await RunGuardedAdbAction("adb_enable_package", "Paket Etkinleştir: " + pkg, packageName: pkg);
            };
            bottom.Children.Add(enBtn);

            var unBtn = CreateActionButton("Kaldır (User 0)", "#991B1B", 130, 28);
            unBtn.Click += async (s, e) =>
            {
                string pkg = SelectedPackageName();
                if (pkg != null) await RunGuardedAdbAction("adb_uninstall_user0", "Paket Kaldır (User 0): " + pkg, packageName: pkg);
            };
            bottom.Children.Add(unBtn);

            Grid.SetRow(bottom, 2);
            grid.Children.Add(bottom);

            _workspaceHost.Child = grid;
        }

        private void RenderPartitionsView()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var scanBtn = CreateActionButton("Bölümleri Tara (df -h)", "#007ACC", 160, 28);
            scanBtn.HorizontalAlignment = HorizontalAlignment.Left;
            scanBtn.Margin = new Thickness(0, 0, 0, 8);
            scanBtn.Click += async (s, e) => await LoadPartitionsAsync();
            Grid.SetRow(scanBtn, 0);
            grid.Children.Add(scanBtn);

            _partListView = CreateDarkListView(new[]
            {
                Tuple.Create("Filesystem", "Filesystem", 170.0),
                Tuple.Create("Size", "Size", 70.0),
                Tuple.Create("Used", "Used", 70.0),
                Tuple.Create("Avail", "Available", 70.0),
                Tuple.Create("Use%", "UsePercent", 65.0),
                Tuple.Create("Mounted On", "MountedOn", 170.0)
            });
            Grid.SetRow(_partListView, 1);
            grid.Children.Add(_partListView);

            _workspaceHost.Child = grid;
        }

        private void RenderPortsView()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var scanBtn = CreateActionButton("Windows COM / USB Portlarını Tara", "#007ACC", 230, 28);
            scanBtn.HorizontalAlignment = HorizontalAlignment.Left;
            scanBtn.Margin = new Thickness(0, 0, 0, 8);
            scanBtn.Click += async (s, e) => await RefreshDevicesAsync();
            Grid.SetRow(scanBtn, 0);
            grid.Children.Add(scanBtn);

            _portListView = CreateDarkListView(new[]
            {
                Tuple.Create("Cihaz / Port", "Name", 220.0),
                Tuple.Create("Chipset", "ChipHint", 110.0),
                Tuple.Create("COM", "ComPort", 65.0),
                Tuple.Create("PNP Device ID", "PnpDeviceId", 230.0)
            });
            _portListView.ItemsSource = _comPorts;
            Grid.SetRow(_portListView, 1);
            grid.Children.Add(_portListView);

            _workspaceHost.Child = grid;
        }

        private static ListView CreateDarkListView(Tuple<string, string, double>[] cols)
        {
            var lv = new ListView
            {
                Background = B("#14161D"),
                Foreground = B("#E2E8F0"),
                BorderBrush = B("#262A36"),
                FontSize = 11.5
            };
            var gv = new GridView();
            foreach (var c in cols)
            {
                gv.Columns.Add(new GridViewColumn
                {
                    Header = c.Item1,
                    Width = c.Item3,
                    DisplayMemberBinding = new System.Windows.Data.Binding(c.Item2)
                });
            }
            lv.View = gv;
            return lv;
        }

        private static TextBlock SectionTitle(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = B("#F1F5F9"),
                FontWeight = FontWeights.SemiBold,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 10)
            };
        }

        private static Button CreateActionButton(string text, string bgHex, double width, double height)
        {
            return new Button
            {
                Content = text,
                Width = width,
                Height = height,
                Background = B(bgHex),
                Foreground = Brushes.White,
                BorderBrush = B("#334155"),
                BorderThickness = new Thickness(1),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
        }

        private static Button CreateServiceTile(string title, string subtitle, string bgHex)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12
            });
            sp.Children.Add(new TextBlock
            {
                Text = subtitle,
                Foreground = B("#CBD5E1"),
                FontSize = 10,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });

            return new Button
            {
                Content = sp,
                Width = 195,
                Height = 64,
                Margin = new Thickness(0, 0, 10, 10),
                Padding = new Thickness(10, 8, 10, 8),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = B(bgHex),
                BorderBrush = B("#334155"),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
        }

        private async Task InitializeAsync()
        {
            Log("INFO", "OpenDFT Native C# WPF başlatıldı.");
            SetBusy(true, "Platform Tools kontrol ediliyor...", 25);

            var tools = await Task.Run(() => _service.GetToolsStatus());
            _adbBadge.Foreground = B(tools.AdbFound ? "#22C55E" : "#EF4444");
            _fbBadge.Foreground = B(tools.FastbootFound ? "#22C55E" : "#EF4444");

            Log(tools.AdbFound ? "OK" : "ERR", tools.AdbFound
                ? "ADB bulundu: " + tools.AdbPath + " (" + tools.AdbVersion + ")"
                : "adb.exe bulunamadı! Android SDK platform-tools kurulu olduğundan emin olun.");

            Log(tools.FastbootFound ? "OK" : "WARN", tools.FastbootFound
                ? "Fastboot bulundu: " + tools.FastbootPath
                : "fastboot.exe bulunamadı.");

            await RefreshDevicesAsync();
        }

        private async Task RefreshDevicesAsync()
        {
            SetBusy(true, "ADB, Fastboot ve WMI USB/COM portları taranıyor...", 45);
            var adbTask = Task.Run(() => _service.ListAdbDevices());
            var fbTask = Task.Run(() => _service.ListFastbootDevices());
            var comTask = Task.Run(() => _service.ListComPorts());

            await Task.WhenAll(adbTask, fbTask, comTask);

            _adbDevices = adbTask.Result;
            _fastbootDevices = fbTask.Result;
            _comPorts = comTask.Result;

            _adbCombo.Items.Clear();
            if (_adbDevices.Count == 0) _adbCombo.Items.Add("-- No ADB Device --");
            else foreach (var d in _adbDevices) _adbCombo.Items.Add(d.DisplayLabel);
            _adbCombo.SelectedIndex = 0;

            _fastbootCombo.Items.Clear();
            if (_fastbootDevices.Count == 0) _fastbootCombo.Items.Add("-- No Fastboot --");
            else foreach (var d in _fastbootDevices) _fastbootCombo.Items.Add(d.DisplayLabel);
            _fastbootCombo.SelectedIndex = 0;

            bool hasXiaomiMtp = _comPorts.Any(p => p.IsXiaomiMtpWithoutAdb);
            _xiaomiHintBanner.Visibility = (_adbDevices.Count == 0 && hasXiaomiMtp)
                ? Visibility.Visible
                : Visibility.Collapsed;

            if (_comPorts.Count > 0)
            {
                var first = _comPorts[0];
                _usbSummaryText.Text = string.Format("USB/COM: {0} ({1})", first.ChipHint, !string.IsNullOrEmpty(first.ComPort) ? first.ComPort : "USB");
            }
            else
            {
                _usbSummaryText.Text = "COM/USB: Cihaz yok";
            }

            if (_portListView != null) _portListView.ItemsSource = _comPorts;

            Log("INFO", string.Format("Tarama tamamlandı -> ADB: {0}, Fastboot: {1}, COM/USB: {2}",
                _adbDevices.Count, _fastbootDevices.Count, _comPorts.Count));

            SetBusy(false, "Hazır", 0);
        }

        private string SelectedAdbSerial()
        {
            if (_adbDevices.Count == 0 || _adbCombo.SelectedIndex < 0 || _adbCombo.SelectedIndex >= _adbDevices.Count)
                return null;
            return _adbDevices[_adbCombo.SelectedIndex].Serial;
        }

        private string SelectedFastbootSerial()
        {
            if (_fastbootDevices.Count == 0 || _fastbootCombo.SelectedIndex < 0 || _fastbootCombo.SelectedIndex >= _fastbootDevices.Count)
                return null;
            return _fastbootDevices[_fastbootCombo.SelectedIndex].Serial;
        }

        private string SelectedPackageName()
        {
            if (_pkgListBox == null || _pkgListBox.SelectedItem == null)
            {
                Log("WARN", "Lütfen listeden bir paket seçin.");
                return null;
            }
            string raw = _pkgListBox.SelectedItem.ToString();
            int idx = raw.IndexOf(' ');
            return idx > 0 ? raw.Substring(0, idx) : raw;
        }

        private async Task ReadAdbInfoAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { Log("WARN", "Bağlı ADB cihazı yok."); return; }

            SetBusy(true, "Cihaz bilgileri okunuyor...", 55);
            try
            {
                var info = await Task.Run(() => _service.ReadDeviceDetailedInfo(serial));
                _infoModel.Text = info.Brand + " " + info.Model + " (" + info.Codename + ")";
                _infoAndroid.Text = "Android " + info.AndroidVersion + " (SDK " + info.SdkVersion + ")";
                _infoBaseband.Text = info.Baseband + " / " + info.AbSlot;
                _infoBattery.Text = info.BatteryLevel + " (" + info.BatteryTemp + ")";
                _infoSecurity.Text = info.RootStatus + " / " + info.Selinux;

                Log("OK", string.Format("{0} {1} ({2}) | Android {3} | Patch: {4}",
                    info.Manufacturer, info.Model, info.Codename, info.AndroidVersion, info.SecurityPatch));
                Log("INFO", "Baseband: " + info.Baseband + " | Bootloader: " + info.Bootloader + " | " + info.ImeiStatus);
            }
            catch (Exception ex)
            {
                Log("ERR", "Bilgi okuma hatası: " + ex.Message);
            }
            SetBusy(false, "Hazır", 0);
        }

        private async Task ReadFastbootInfoAsync()
        {
            string serial = SelectedFastbootSerial();
            if (serial == null) { Log("WARN", "Bağlı Fastboot cihazı yok."); return; }

            SetBusy(true, "Fastboot değişkenleri okunuyor...", 60);
            try
            {
                var info = await Task.Run(() => _service.ReadFastbootInfo(serial));
                Log("OK", string.Format("Fastboot [{0}] Product: {1} | Unlocked: {2} | Slot: {3} | Anti: {4}",
                    info.Serial, info.Product ?? "-", info.BootloaderUnlocked ?? "-", info.CurrentSlot ?? "-", info.AntiVersion ?? "-"));
            }
            catch (Exception ex)
            {
                Log("ERR", "Fastboot okuma hatası: " + ex.Message);
            }
            SetBusy(false, "Hazır", 0);
        }

        private async Task CaptureScreenshotAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { Log("WARN", "Bağlı ADB cihazı yok."); return; }

            var dlg = new SaveFileDialog
            {
                Filter = "PNG Image (*.png)|*.png",
                FileName = "OpenDFT_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png"
            };
            if (dlg.ShowDialog() != true) return;

            SetBusy(true, "Ekran görüntüsü alınıyor...", 70);
            var res = await Task.Run(() => _service.CaptureScreenshot(serial, dlg.FileName));
            Log(res.Success ? "OK" : "ERR", res.Success
                ? "Ekran görüntüsü kaydedildi: " + dlg.FileName
                : "Ekran görüntüsü hatası: " + res.Error);
            SetBusy(false, "Hazır", 0);
        }

        private async Task LoadPackagesAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { Log("WARN", "Bağlı ADB cihazı yok."); return; }

            bool sys = _pkgSystemCheck != null && _pkgSystemCheck.IsChecked == true;
            SetBusy(true, "Paket listesi alınıyor...", 55);
            var pkgs = await Task.Run(() => _service.ListPackages(serial, sys));
            _pkgListBox.Items.Clear();
            foreach (var p in pkgs)
            {
                _pkgListBox.Items.Add(p.PackageName + (p.IsDisabled ? " [DISABLED]" : ""));
            }
            Log("OK", pkgs.Count + " paket listelendi.");
            SetBusy(false, "Hazır", 0);
        }

        private async Task LoadPartitionsAsync()
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { Log("WARN", "Bağlı ADB cihazı yok."); return; }

            SetBusy(true, "Bölümler okunuyor (df -h)...", 55);
            var parts = await Task.Run(() => _service.ListPartitions(serial));
            _partListView.ItemsSource = parts;
            Log("OK", parts.Count + " dosya sistemi bölümü listelendi.");
            SetBusy(false, "Hazır", 0);
        }

        private async Task RunGuardedAdbAction(string actionId, string title, string packageName = null, string localFile = null)
        {
            string serial = SelectedAdbSerial();
            if (serial == null) { Log("WARN", "Bağlı ADB cihazı yok."); return; }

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
            if (serial == null) { Log("WARN", "Bağlı Fastboot cihazı yok."); return; }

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
                if (preview.Blocked) Log("SAFE", preview.BlockReason);
                else Log("INFO", "İşlem kullanıcı tarafından iptal edildi.");
                return;
            }

            SetBusy(true, req.Title + " çalıştırılıyor...", 65);
            var res = await Task.Run(() => _service.ExecuteSafeAction(req));

            if (res.DryRun) Log("SAFE", res.Stdout);
            else if (res.Success) Log("OK", string.IsNullOrEmpty(res.Stdout) ? req.Title + " tamamlandı." : res.Stdout);
            else Log("ERR", !string.IsNullOrEmpty(res.Error) ? res.Error : res.Stderr);

            SetBusy(false, "Hazır", 0);
        }

        private void SetBusy(bool busy, string status, int progress)
        {
            _statusText.Text = status;
            _progressBar.Value = progress;
        }

        private void Log(string level, string message)
        {
            string colorHex = level == "OK" ? "#4ADE80" :
                              level == "ERR" ? "#F87171" :
                              level == "WARN" ? "#FBBF24" :
                              level == "SAFE" ? "#38BDF8" : "#94A3B8";

            var p = new Paragraph { Margin = new Thickness(0, 1, 0, 1) };
            p.Inlines.Add(new Run("[" + DateTime.Now.ToString("HH:mm:ss") + "] ") { Foreground = B("#475569") });
            p.Inlines.Add(new Run("[" + level + "] ") { Foreground = B(colorHex), FontWeight = FontWeights.Bold });
            p.Inlines.Add(new Run(message) { Foreground = B("#E2E8F0") });
            _logBox.Document.Blocks.Add(p);
            _logBox.ScrollToEnd();
        }
    }
}
