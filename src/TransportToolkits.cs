using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace OpenDFT
{
    public sealed partial class MainWindow
    {
        private string[] _scanErrors = new string[3];
        private ListView _fastbootTable;

        // Scan tools have their own process/cancellation state. STOP always belongs to
        // the operation the user started, even if a USB enumeration is still running.
        private readonly DeviceService _scanner = new DeviceService();
        private Task _pendingScan;
        private int _operationVersion;
        private bool _reportScan;

        private sealed class ConnectionScan
        {
            internal readonly string[] Errors = new string[3];
            internal Task<List<AdbDevice>> Adb;
            internal Task<List<FastbootDevice>> Fastboot;
            internal Task<List<ComPortInfo>> Usb;

            internal static ConnectionScan Start(DeviceService scanner)
            {
                var scan = new ConnectionScan();
                scan.Adb = ScanTransportAsync(scanner.ListAdbDevices, scan.Errors, 0);
                scan.Fastboot = ScanTransportAsync(scanner.ListFastbootDevices, scan.Errors, 1);
                scan.Usb = ScanTransportAsync(scanner.ListComPorts, scan.Errors, 2);
                return scan;
            }
        }

        private static async Task<List<T>> ScanTransportAsync<T>(Func<List<T>> scan, string[] errors, int index)
        {
            try { return await Task.Run(scan); }
            catch (Exception ex)
            {
                errors[index] = ex.Message;
                return new List<T>();
            }
        }

        private bool _diagReadMode;

        private GroupBox BuildOperationMode()
        {
            var group = CreateDftGroupBox("Operation Mode");
            group.Margin = new Thickness(0, 0, 0, 5);
            var grid = CreateTwoColumnBlueGrid();
            var modes = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            var adb = new RadioButton { Content = "ADB", Margin = new Thickness(4, 2, 12, 2),
                IsChecked = !_diagReadMode, ToolTip = "Read the selected Android device over ADB." };
            var diag = new RadioButton { Content = "DIAG", Margin = new Thickness(4, 2, 0, 2),
                IsChecked = _diagReadMode, ToolTip = "Read the selected Diagnostics COM port." };
            adb.Checked += (s, e) => _diagReadMode = false;
            diag.Checked += (s, e) => _diagReadMode = true;
            modes.Children.Add(adb);
            modes.Children.Add(diag);
            grid.Children.Add(modes);
            var read = AddGridBtn(grid, 0, 1, "Read Info", async () =>
            {
                if (diag.IsChecked == true) await ReadRadioDiagAsync(requireDiag: true);
                else if (adb.IsChecked == true) await ReadFullInfoAdbAsync();
            }, "\uE946");
            read.Margin = new Thickness(0);
            group.Content = grid;
            return group;
        }

        private void RenderQualcommGeneral()
        {
            var stack = new StackPanel();
            stack.Children.Add(BuildOperationMode());
            AddProcessPanel(stack, new[] {
                Tuple.Create("adb_radio", "Network & SIM"),
                Tuple.Create("diag_menu", "Enable Diag"),
                Tuple.Create("adb_dis_upd", "Disable MI Update"),
                Tuple.Create("adb_en_upd", "Enable MI Update"),
                Tuple.Create("efs_backup", "Backup EFS"),
                Tuple.Create("efs_restore", "Restore EFS"),
                Tuple.Create("efs_verify", "Verify EFS Backup"),
                Tuple.Create("qcn_inspect", "Inspect QCN / XQCN"),
                Tuple.Create("adb_props", "Backup Device Props"),
                Tuple.Create("open_backups", "Open Backups")
            });
            SetWorkspace(stack, true);
        }

        private void AddProcessPanel(StackPanel stack, Tuple<string, string>[] ops)
        {
            var group = CreateDftGroupBox("Process");
            group.Content = CreateRadioOperationGrid(ops);
            stack.Children.Add(group);
            var start = CreateDftBlueButton("Start", 29, "\uE90F");
            start.Margin = new Thickness(0, 8, 0, 8);
            start.Click += async (sender, args) => await ExecuteSelectedRadioOpAsync();
            stack.Children.Add(start);
        }

        private void RenderTransportToolkit(bool fastboot, bool combined)
        {
            var stack = new StackPanel();
            if (combined)
            {
                var tabs = new WrapPanel();
                tabs.Children.Add(NavigationTab("Adb Toolkit", !fastboot, 11, () => RenderTransportToolkit(false, true)));
                tabs.Children.Add(NavigationTab("Fastboot Toolkit", fastboot, 11, () => RenderTransportToolkit(true, true)));
                stack.Children.Add(tabs);
            }
            var ops = fastboot ? new[] {
                Tuple.Create("fb_read", "Read Info"),
                Tuple.Create("fb_parts", "Partition Manager"),
                Tuple.Create("fb_slots", "Slot Status"),
                Tuple.Create("fb_slot_a", "Active Slot A"),
                Tuple.Create("fb_slot_b", "Active Slot B"),
                Tuple.Create("fb_reb_sys", "Reboot System"),
                Tuple.Create("fb_reb_bl", "Reboot Bootloader"),
                Tuple.Create("fb_reb_fbd", "Reboot Fastbootd"),
                Tuple.Create("fb_reb_rec", "Reboot Recovery"),
                Tuple.Create("fb_erase_cache", "Erase Cache…")
            } : new[] {
                Tuple.Create("adb_read", "Read Info"),
                Tuple.Create("adb_radio", "Network & SIM"),
                Tuple.Create("adb_parts", "Mounted Partitions"),
                Tuple.Create("adb_dev_settings", "Developer Options"),
                Tuple.Create("adb_battery", "Battery"),
                Tuple.Create("adb_foreground", "Foreground App"),
                Tuple.Create("adb_shot", "Screenshot"),
                Tuple.Create("adb_logcat", "Logcat Errors"),
                Tuple.Create("adb_reb_sys", "Reboot System"),
                Tuple.Create("adb_reb_bl", "Reboot Bootloader"),
                Tuple.Create("adb_reb_fbd", "Reboot Fastbootd"),
                Tuple.Create("adb_reb_rec", "Reboot Recovery"),
                Tuple.Create("adb_reb_side", "Reboot Sideload"),
                Tuple.Create("adb_drm", "DRM / Widevine"),
                Tuple.Create("ports_scan", "Scan PORT")
            };
            if (!fastboot && _activeBrand == BrandTab.Qualcomm)
            {
                var adb = new List<Tuple<string, string>>(ops);
                adb.InsertRange(3, new[] {
                    Tuple.Create("adb_dis_upd", "Disable MI Update"),
                    Tuple.Create("adb_en_upd", "Enable MI Update"),
                    Tuple.Create("efs_backup", "Backup EFS"),
                    Tuple.Create("efs_restore", "Restore EFS"),
                    Tuple.Create("efs_verify", "Verify EFS Backup")
                });
                ops = adb.ToArray();
            }
            AddProcessPanel(stack, ops);
            if (fastboot)
            {
                _fastbootTable = new ListView { Height = 220, Visibility = Visibility.Collapsed };
                stack.Children.Add(_fastbootTable);
            }
            else stack.Children.Add(BuildBootChecks());
            SetWorkspace(stack, true);
        }

        private GroupBox BuildBootChecks()
        {
            var group = CreateDftGroupBox("Bootloader & Root");
            var grid = CreateTwoColumnBlueGrid();
            AddGridBtn(grid, 0, 0, "OEM Unlock Check", async () => await ReadBootloaderAndAvbAsync(), "\uE72E")
                .ToolTip = "Read OEM unlock support, bootloader state and Verified Boot. No unlock or reset.";
            AddGridBtn(grid, 0, 1, "Check Boot Layout", async () => await ReadBootLayoutAsync(), "\uE946")
                .ToolTip = "Read the active slot, visible boot partitions and kernel. No image is started.";
            AddGridBtn(grid, 1, 0, "Check Root", async () => await CheckRootAsync(false), "\uE946");
            AddGridBtn(grid, 1, 1, "Verify After Reboot", async () => await CheckRootAsync(true), "\uE72C");
            group.Content = grid;
            return group;
        }

        private async Task ShowFastbootTableAsync(bool slots)
        {
            if (_isBusy || _isScanning) return;
            string serial = SelectedFastbootSerial();
            var table = _fastbootTable;
            if (table != null) table.Visibility = Visibility.Collapsed;
            if (serial == null) { AppendLogRaw("#D32F2F", "Select the Fastboot device in the PORT list."); return; }
            StartOperationRaw(slots ? "Slot Status" : "Partition Manager", true);
            bool complete = false;
            try
            {
                var info = await Task.Run(() => _service.ReadFastbootInfo(serial));
                string[] labels = slots ? new[] { "Slot", "Successful", "Unbootable", "Retries" }
                    : new[] { "Partition", "Size (bytes)", "Type", "Logical" };
                var rows = OutputParsers.FastbootRows(info, slots);
                if (slots && !string.IsNullOrEmpty(info.CurrentSlot)) AppendLogField("Active slot", info.CurrentSlot);
                if (rows.Count == 0) throw new IOException("Fastboot did not report " + (slots ? "slot health." : "partition details."));
                if (serial != SelectedFastbootSerial() || table != _fastbootTable || table == null)
                    throw new IOException("Target or view changed. Scan again.");
                var view = new GridView();
                for (int i = 0; i < labels.Length; i++)
                    view.Columns.Add(new GridViewColumn { Header = labels[i], Width = i == 0 ? 160 : 116,
                        DisplayMemberBinding = new Binding("[" + i + "]") });
                table.View = view;
                table.ItemsSource = rows;
                table.Visibility = Visibility.Visible;
                AppendLogField(slots ? "Slots" : "Partitions", rows.Count.ToString());
                complete = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private async Task InspectOtaAsync(string path)
        {
            if (!File.Exists(path)) { AppendLogRaw("#D32F2F", "Select an OTA ZIP first."); return; }
            StartOperationRaw("Inspect OTA ZIP", true);
            bool complete = false;
            try
            {
                var fields = await Task.Run(() => OutputParsers.InspectOta(path));
                foreach (var field in fields) AppendLogField(field.Key, field.Value);
                AppendLogField("Signature", "Not checked");
                complete = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private bool HasAndroid(string serial)
        {
            return serial != null && SelectedAdbSerial() == serial && _adbDevices[_adbCombo.SelectedIndex].State == "device";
        }

        private bool RequireAndroid(string serial)
        {
            if (OperationBlocked()) return false;
            if (HasAndroid(serial)) return true;
            if (_scanErrors[0] != null) AppendLogRaw("#D32F2F", "ADB scan failed. Check the platform tools and retry Scan ADB.");
            else if (_adbDevices.Count == 0) AppendLogRaw("#964308", "No ADB device found. Connect an authorized ADB device and use Scan ADB.");
            else if (_adbCombo.SelectedIndex < 0 || _adbCombo.SelectedIndex >= _adbDevices.Count)
                AppendLogRaw("#964308", "Select your device in the ADB list. The previous connection may have changed.");
            else if (serial == null) AppendLogRaw("#964308", "Duplicate ADB serial. Disconnect the extra connection and use Scan ADB.");
            else
            {
                string state = _adbDevices[_adbCombo.SelectedIndex].State;
                if (state == "unauthorized" || state == "authorizing")
                    AppendLogRaw("#964308", "ADB is unauthorized. Unlock the phone and allow USB debugging.");
                else if (state == "offline" || state == "connecting" || state == "detached")
                    AppendLogRaw("#964308", "ADB is " + state + ". Check the USB connection and use Scan ADB.");
                else AppendLogRaw("#964308", "ADB is in " + state + " mode. Start Android to use this action.");
            }
            return false;
        }

        private async Task ReadForegroundAsync()
        {
            string serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;
            StartOperationRaw("Foreground App", true);
            bool complete = false;
            try
            {
                foreach (var command in new[] { "dumpsys activity activities", "dumpsys window windows" })
                {
                    var result = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, command));
                    if (_service.IsCancelled) return;
                    string app = result.Success ? OutputParsers.ForegroundComponent(result.Stdout) : null;
                    if (app == null) continue;
                    AppendLogField("Package", app.Split('/')[0]);
                    AppendLogField("Activity", app.Split('/')[1]);
                    complete = true;
                    return;
                }
                AppendLogRaw("#D32F2F", "No foreground application reported.");
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private void AddSmartTestButton(Grid grid)
        {
            var button = AddGridBtn(grid, 0, 0, "Enable Diag", async () => await OpenSmartTestAsync(), "\uE7E8");
            button.ToolTip = "Open the Xiaomi MTB main screen or Smart Test Config. Select the USB mode on the phone.";
            var menu = new ContextMenu();
            AddMenuItem(menu, "Smart Test Config", async () => await OpenSmartTestAsync());
            AddMenuItem(menu, "Enable Diag (Root)", async () => await RunGuardedAdbAction("adb_enable_diag_root", "Enable Diag (Root)"));
            button.ContextMenu = menu;
        }

        private Task OpenSmartTestAsync()
        {
            return OpenXiaomiTestAsync(true);
        }

        private Task OpenHardwareTestAsync()
        {
            return OpenXiaomiTestAsync(false);
        }

        private async Task OpenXiaomiTestAsync(bool modemPanel)
        {
            string serial = SelectedAdbSerial();
            if (!RequireAndroid(serial)) return;
            StartOperationRaw(modemPanel ? "Smart Test Config" : "Hardware Test (Xiaomi)", true);
            _rightWorkspace.IsEnabled = false;
            bool complete = false;
            try
            {
                Func<string, ActionResult> shell = command =>
                {
                    if (_service.IsCancelled) throw new OperationCanceledException();
                    return _service.ReadRawShellDiagnostic(serial, command, 15000);
                };
                string component = await Task.Run(() => modemPanel
                    ? DeviceService.OpenSmartTest(shell) : DeviceService.OpenHardwareTest(shell));
                if (_service.IsCancelled || !HasAndroid(serial)) return;
                AppendLogField("Opened", component == DeviceService.MtbMainScreen ? "Xiaomi MTB main screen" :
                    modemPanel ? "Smart Test Config" : "Xiaomi CIT");
                if (modemPanel) AppendLogRaw(ColBluePrimary, "Check the phone, then use Scan PORT to verify Diagnostics.");
                complete = true;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally
            {
                _rightWorkspace.IsEnabled = true;
                EndOperation(!complete);
            }
        }

    }
}
